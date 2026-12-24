param([string]$InputDirectory='benchmarks/results/2026-12-24-string-append-win-x64',
      [string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-string-append-costs-win-x64")
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请等待测试或 Rust 编译结束后再计时。' }
    $root=(Get-Location).Path
    $inputRoot=(Resolve-Path -LiteralPath $InputDirectory).Path
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
    py -X utf8 "$inputRoot/verify.py" $inputRoot
    if($LASTEXITCODE -ne 0) { throw '冻结原生产物复核失败。' }
    dotnet restore benchmarks/strings/host/Host.csproj --locked-mode
    if($LASTEXITCODE -ne 0) { throw '宿主依赖还原失败。' }
    dotnet build benchmarks/strings/host/Host.csproj -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    New-Item -ItemType Directory -Path "$output/host","$output/process-sampling","$output/memory","$output/heap","$output/sources" | Out-Null
    Copy-Item -LiteralPath $inputRoot -Destination "$output/baseline" -Recurse
    Copy-Item benchmarks/strings/host/bin/Release/net10.0/* -Destination "$output/host" -Exclude '*.pdb'
    $hostDll="$output/host/Host.dll"
    $sources=@('benchmarks/strings/host/Program.cs','benchmarks/strings/host/Host.csproj','benchmarks/strings/host/packages.lock.json',
        'eng/measure-string-append-costs.ps1','eng/analyze-string-append-costs.py','eng/test-string-append-cost-evidence.py')
    $hashes=[ordered]@{}
    foreach($path in $sources) {
        $snapshot=Join-Path $output "sources/$path"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $path -Destination $snapshot
        $hashes[$path]=(Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash
    }
    [ordered]@{ RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);
        PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count;
        Notes='Frozen native DLLs. Host build precedes all sampling. Sequential independent workers, one native implementation per process. Timing and process-memory workers have no heap callbacks. Tiering and PGO disabled.' } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/process-sampling/machine.json" -Encoding utf8
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    $order=@()
    for($index=0;$index -lt 7;$index++) {
        $implementations=if($index%2 -eq 0) { @('Sharpest','Rust') } else { @('Rust','Sharpest') }
        foreach($implementation in $implementations) {
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$implementation}
            dotnet $hostDll costs "$output/baseline/native/$($implementation.ToLowerInvariant()).dll" $implementation $index "$output/process-sampling/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$implementation" }
        }
        Write-Output "已完成第 $($index+1)/7 对独立计时进程。"
    }
    $order | ConvertTo-Json | Set-Content -LiteralPath "$output/process-sampling/order.json" -Encoding utf8
    $memoryOrder=@()
    for($index=0;$index -lt 7;$index++) {
        $implementations=@('Empty','Sharpest','Rust')
        for($step=0;$step -lt 3;$step++) {
            $implementation=$implementations[($index+$step)%3]
            $binary=if($implementation -eq 'Empty') { '-' } else { "$output/baseline/native/$($implementation.ToLowerInvariant()).dll" }
            $memoryOrder+=[ordered]@{ProcessIndex=$index;Implementation=$implementation}
            dotnet $hostDll memory $binary $implementation $index "$output/memory/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "内存观察失败：$index/$implementation" }
        }
    }
    $memoryOrder | ConvertTo-Json | Set-Content -LiteralPath "$output/memory/order.json" -Encoding utf8
    $heap=@()
    foreach($implementation in @('sharpest','rust')) {
        $raw=dotnet exec --runtimeconfig "$output/host/Host.runtimeconfig.json" --depsfile "$output/host/Host.deps.json" "$output/baseline/native/observer/Host.dll" heapbuffer "$output/baseline/native/$implementation.dll" append 1048576 2
        if($LASTEXITCODE -ne 0) { throw "堆观察失败：$implementation" }
        $row=$raw | ConvertFrom-Json
        $row | Add-Member -NotePropertyName Implementation -NotePropertyValue $implementation
        $heap+=$row
    }
    $heap | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$output/heap/observations.json" -Encoding utf8
    [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$false;FreshFullCompilerRegression=$false;
        InputArchive=$InputDirectory.Replace('\','/');ParentCommit=(git rev-parse HEAD);
        BaselineSummarySHA256=(Get-FileHash -LiteralPath "$output/baseline/summary.json" -Algorithm SHA256).Hash;
        HostSHA256=(Get-FileHash -LiteralPath $hostDll -Algorithm SHA256).Hash;
        HostRuntimeConfigSHA256=(Get-FileHash -LiteralPath "$output/host/Host.runtimeconfig.json" -Algorithm SHA256).Hash;
        HostDepsSHA256=(Get-FileHash -LiteralPath "$output/host/Host.deps.json" -Algorithm SHA256).Hash;
        ObserverLaunchProfile='dotnet exec with measurement host runtimeconfig and depsfile';SourcesSHA256=$hashes;
        Scope='32 fixed string append/concat tasks; frozen native images, paired process timing and separate uninstrumented process memory. Not full language acceptance.'} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/origin.json" -Encoding utf8
    py -X utf8 "$PSScriptRoot/analyze-string-append-costs.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '原始采样复核失败。' }
}
finally {
    $env:DOTNET_TieredCompilation=$previousTiered;$env:DOTNET_TieredPGO=$previousPGO
    Pop-Location
}
