$ErrorActionPreference = 'Stop'
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('Sharpest.BenchmarkTests/' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
try {
    $suitePath = Join-Path $testRoot 'suite.json'
    @{ id='analysis-test'; seed=19; samplesPerCasePerProcess=2; cases=@(@{ name='integer' }, @{ name='structs' }) } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $suitePath -Encoding utf8
    foreach ($scenario in @('rust-slow', 'smoke', 'missing', 'duplicate', 'invalid', 'worst-case')) {
        $directory = Join-Path $testRoot $scenario
        New-Item -ItemType Directory -Path $directory | Out-Null
        $count = if ($scenario -eq 'smoke') { 1 } else { 7 }
        for ($process = 0; $process -lt $count; $process++) {
            $samples = @(foreach ($case in @('integer', 'structs')) {
                for ($block = 0; $block -lt 2; $block++) {
                    foreach ($implementation in @('Sharpest', 'Rust', 'JIT', 'NativeAOT')) {
                        $elapsed = switch ($implementation) { 'Rust' { 1.0 }; 'JIT' { 3.0 }; 'NativeAOT' { 4.0 }; default { 1.2 } }
                        if ($scenario -eq 'worst-case' -and $implementation -eq 'Sharpest') { $elapsed = if ($case -eq 'integer') { 0.5 } else { 2.0 } }
                        @{ Case=$case; Implementation=$implementation; Block=$block; ElapsedMs=$elapsed }
                    }
                }
            })
            if ($process -eq 0 -and $scenario -eq 'missing') { $samples = $samples[1..($samples.Count - 1)] }
            if ($process -eq 0 -and $scenario -eq 'duplicate') { $samples[-1] = $samples[0] }
            @{ Suite='analysis-test'; ProcessIndex=$process; Samples=$samples } | ConvertTo-Json -Depth 6 |
                Set-Content -LiteralPath (Join-Path $directory "result-$process.json") -Encoding utf8
        }
        if ($scenario -eq 'invalid') { 'Invalid test batch.' | Set-Content -LiteralPath (Join-Path $directory 'INVALID.md') }
        if ($scenario -in @('missing', 'duplicate', 'invalid')) {
            $rejected = $false
            try { $null = & "$PSScriptRoot/analyze-steady-state.ps1" -InputDirectory $directory -SuitePath $suitePath }
            catch { $rejected = $true }
            if (!$rejected) { throw "分析器错误接受 $scenario。" }
            continue
        }
        $analysis = & "$PSScriptRoot/analyze-steady-state.ps1" -InputDirectory $directory -SuitePath $suitePath
        if ($analysis.PrimaryBaseline -ne 'Rust' -or $analysis.FullPerformanceAcceptance) { throw '主目标或完整验收标记错误。' }
        switch ($scenario) {
            'rust-slow' {
                if ($analysis.RustAggregate.ExploratoryGeomeanWithin110 -ne $false) { throw '快于 .NET 不得遮蔽 Rust 主目标失败。' }
                if ([Math]::Abs($analysis.RustAggregate.GeometricMeanPairedRatio - 1.2) -gt 1e-10) { throw '常量输入的几何均值不正确。' }
                foreach ($case in $analysis.Cases) {
                    if ([Math]::Abs($case.PrimaryRustComparison.AdjustedUpper - 1.2) -gt 1e-10) { throw '常量进程的重采样上界不正确。' }
                    if ($false -in $case.SupplementalDotnet.Comparisons.SupplementalSpeedGatePass) { throw '.NET 补充比较应独立通过。' }
                }
            }
            'smoke' {
                if ($analysis.ConfidenceEligible -or $null -ne $analysis.RustAggregate.AdjustedUpper -or
                    $null -ne $analysis.RustAggregate.ExploratoryGeomeanWithin110) { throw 'Smoke 不应提供置信验收结论。' }
            }
            'worst-case' {
                if ([Math]::Abs($analysis.RustAggregate.GeometricMeanPairedRatio - 1.0) -gt 1e-10 -or
                    !($analysis.Cases | Where-Object Case -eq 'structs').RustCaseReviewRequired) { throw '几何均值不得隐藏最差案例。' }
            }
        }
    }
    Write-Output '基准分析验证通过：Rust 失败独立于 .NET、已知几何均值/上界、smoke、最差项、缺样、重复和无效批次。'
}
finally {
    $resolved = [IO.Path]::GetFullPath($testRoot)
    $allowed = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) 'Sharpest.BenchmarkTests')) + [IO.Path]::DirectorySeparatorChar
    if (!$resolved.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw '测试清理路径超出指定临时目录。' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
