param(
    [Parameter(Mandatory)][string]$InputDirectory,
    [ValidateRange(1,100)][int]$Processes=7
)
$ErrorActionPreference = 'Stop'
$inputRoot = (Resolve-Path -LiteralPath $InputDirectory).Path
$summaryPath = Join-Path $inputRoot 'summary.json'
$summary = Get-Content -LiteralPath $summaryPath -Raw | ConvertFrom-Json
if ($summary.PrimaryBaseline -ne 'Rust' -or !$summary.Borrowed) { throw '需要含 borrowed 项的 Rust 主对照批次。' }
$output = Join-Path $inputRoot 'process-sampling'
if (Test-Path -LiteralPath $output) { throw '多进程结果目录已存在，请保留原始证据。' }
function Test-InputHashes {
    foreach ($property in $summary.SHA256.psobject.Properties) {
        $path = if ([IO.Path]::IsPathRooted($property.Name)) { $property.Name } else { Join-Path $inputRoot "sources/$($property.Name)" }
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $property.Value) { throw "输入指纹不一致：$path" }
    }
}
Test-InputHashes
New-Item -ItemType Directory -Path $output | Out-Null
Copy-Item -LiteralPath $summaryPath -Destination (Join-Path $output 'source-summary.json')
$hostScript = Join-Path $output 'owned-object-process.ps1'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'owned-object-process.ps1') -Destination $hostScript
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $output 'measure-owned-objects.ps1')
# Fixed before sampling: two comparisons, process-level paired mean ratios, 10,000 bootstrap draws.
$protocol = [ordered]@{
    PrimaryBaseline='Rust'; Cases=@('Owned','Borrowed'); Processes=$Processes
    SamplesPerImplementationPerCasePerProcess=15; Rounds=100000
    BootstrapUnit='independent sequential host process'; Iterations=10000; Seed=52471
    FamilyAlpha=0.05; Comparisons=2; OneSidedQuantile=0.975
    FullAcceptance=$false
}
$protocol | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'protocol.json') -Encoding utf8
for ($index=0; $index -lt $Processes; $index++) {
    & pwsh -NoProfile -File $hostScript -InputDirectory $inputRoot -OutputPath (Join-Path $output "result-$index.json") -ProcessIndex $index
    if ($LASTEXITCODE -ne 0) { throw "对象采样进程失败：$index；已保留部分结果。" }
    Write-Output "对象主对照进程 $($index+1)/$Processes 完成。"
}
Test-InputHashes
$processReports = @(0..($Processes-1) | ForEach-Object { Get-Content -LiteralPath (Join-Path $output "result-$_.json") -Raw | ConvertFrom-Json })
if (@($processReports.ProcessId | Sort-Object -Unique).Count -ne $Processes) { throw '独立进程标识重复。' }
function Get-Median([double[]]$Values) {
    $sorted = @($Values | Sort-Object)
    $middle = [int][Math]::Floor($sorted.Count/2)
    if ($sorted.Count%2) { return $sorted[$middle] }
    return ($sorted[$middle-1]+$sorted[$middle])/2
}
$cases = [ordered]@{}
foreach ($case in $protocol.Cases) {
    $ratios = [Collections.Generic.List[double]]::new()
    $allSharpest = [Collections.Generic.List[double]]::new()
    $allRust = [Collections.Generic.List[double]]::new()
    foreach ($report in $processReports) {
        if ($report.Suite -ne 'owned-objects-v1' -or $report.$case.ValidatedOutputs -ne 100) { throw '套件或校验计数不符。' }
        $pairs = @($report.$case.Samples | Group-Object Block)
        if ($pairs.Count -ne 15) { throw '缺少计时块。' }
        $blockRatios = foreach ($pair in $pairs) {
            $samples = @($pair.Group)
            if ($samples.Count -ne 2 -or (($samples.Implementation | Sort-Object) -join ',') -ne 'Rust,Sharpest' -or
                @($samples.Seed | Sort-Object -Unique).Count -ne 1 -or @($samples.Output | Sort-Object -Unique).Count -ne 1 -or
                @($samples.Rounds | Sort-Object -Unique).Count -ne 1 -or $samples[0].Rounds -ne 100000) { throw '计时输入输出未配对。' }
            foreach ($sample in $samples) {
                if (![double]::IsFinite([double]$sample.ElapsedMs) -or $sample.ElapsedMs -le 0) { throw '无效计时。' }
            }
            $sharpest = [double]($samples | Where-Object Implementation -eq 'Sharpest').ElapsedMs
            $rust = [double]($samples | Where-Object Implementation -eq 'Rust').ElapsedMs
            $allSharpest.Add($sharpest)
            $allRust.Add($rust)
            $sharpest/$rust
        }
        $ratios.Add(($blockRatios | Measure-Object -Average).Average)
    }
    $upper = $null
    if ($Processes -ge 7) {
        $random = [Random]::new($protocol.Seed)
        $draws = [double[]]::new($protocol.Iterations)
        for ($draw=0; $draw -lt $draws.Length; $draw++) {
            $sum=0.0
            for ($index=0; $index -lt $Processes; $index++) { $sum+=$ratios[$random.Next($Processes)] }
            $draws[$draw]=$sum/$Processes
        }
        [Array]::Sort($draws)
        $upper=$draws[[int][Math]::Ceiling($protocol.OneSidedQuantile*$draws.Length)-1]
    }
    $sharpestMedian=Get-Median $allSharpest.ToArray()
    $rustMedian=Get-Median $allRust.ToArray()
    $cases[$case]=[ordered]@{
        OutputsValidated=$Processes*100
        MediansMs=@{ Sharpest=$sharpestMedian; Rust=$rustMedian }
        SharpestOverRustMedian=$sharpestMedian/$rustMedian
        PerProcessPairedMeanRatios=$ratios.ToArray()
        PairedMeanRatio=($ratios | Measure-Object -Average).Average
        BonferroniOneSidedUpper=$upper
    }
}
$hashes=[ordered]@{ 'source-summary.json'=(Get-FileHash -LiteralPath $summaryPath -Algorithm SHA256).Hash }
Get-ChildItem -LiteralPath $output -File | ForEach-Object { $hashes[$_.Name]=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
[ordered]@{
    RecordedAt=(Get-Date).ToString('o'); Protocol=$protocol; FullAcceptance=$false
    Settings=$summary.Settings; Cases=$cases; SHA256=$hashes
    Notes=@('只对本批两个对象负载做进程级配对比值重采样，不与此前整数/结构体套件合并。',
        '两个单侧比较按 Bonferroni 校正；7 进程的 percentile bootstrap 仍有有限样本覆盖率限制。',
        '同一源码快照、同一 DLL；没有重新编译或改变算法，原始 smoke summary 保持原样。',
        '计时不含启动/加载/oracle；含 native 委托边界；温度、频率和后台负载没有锁定。',
        '没有独立内存、长命对象或真实模块数据，不构成完整语言验收。')
} | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $output 'analysis.json') -Encoding utf8
Write-Output "对象多进程采样完成：$output"
