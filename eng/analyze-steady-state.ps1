param(
    [Parameter(Mandatory)][string]$InputDirectory,
    [string]$SuitePath,
    [string]$OutputName = 'rust-primary-analysis.json'
)

$ErrorActionPreference = 'Stop'
$inputRoot = (Resolve-Path -LiteralPath $InputDirectory).Path
$destination = Join-Path $inputRoot $OutputName
if (Test-Path -LiteralPath $destination) { throw "分析结果已存在：$destination" }
if (Test-Path -LiteralPath (Join-Path $inputRoot 'INVALID.md')) { throw '该批结果已标为无效，不能重新计算验收结论。' }
$sourceSummary = Join-Path $inputRoot 'summary.json'
$recorded = if (Test-Path -LiteralPath $sourceSummary) { Get-Content -LiteralPath $sourceSummary -Raw | ConvertFrom-Json } else { $null }
if ($null -ne $recorded -and $recorded.AcceptanceEligible -eq $false) { throw '该批结果不具备验收资格。' }
$suite = if ($null -ne $recorded) { $recorded.Suite } elseif ($SuitePath) { Get-Content -LiteralPath $SuitePath -Raw | ConvertFrom-Json } else { throw '新批次需要 SuitePath。' }
$reports = @(Get-ChildItem -LiteralPath $inputRoot -Filter 'result-*.json' | Sort-Object Name)
if ($reports.Count -eq 0) { throw '未找到原始进程样本。' }
$samples = @{}
$processIds = @()
foreach ($file in $reports) {
    $report = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    $processId = [int]$report.ProcessIndex
    if ($report.Suite -ne $suite.id -or $processId -in $processIds) { throw '套件或独立进程标识不一致。' }
    $processIds += $processId
    foreach ($sample in $report.Samples) {
        $key = "$processId/$($sample.Case)/$($sample.Implementation)/$($sample.Block)"
        $elapsed = [double]$sample.ElapsedMs
        if ($samples.ContainsKey($key) -or ![double]::IsFinite($elapsed) -or $elapsed -le 0) { throw "重复或无效样本：$key" }
        $samples[$key] = $elapsed
    }
}
$processIds = @($processIds | Sort-Object)
$expectedCount = $reports.Count * $suite.cases.Count * 4 * $suite.samplesPerCasePerProcess
if ($samples.Count -ne $expectedCount) { throw '样本总数与套件不符。' }
$eligible = $reports.Count -ge 7
$iterations = 10000
$primaryQuantile = 1.0 - 0.05 / ($suite.cases.Count + 1)
$supplementalQuantile = 1.0 - 0.05 / ($suite.cases.Count * 2)

function Get-Median([double[]]$Values) {
    $sorted = @($Values | Sort-Object)
    $middle = [int][Math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2) { return $sorted[$middle] }
    return ($sorted[$middle - 1] + $sorted[$middle]) / 2
}

function Get-Comparison([string]$Case, [string]$Baseline, [int]$Seed, [double]$Quantile) {
    $processRatios = @()
    foreach ($processId in $processIds) {
        $sum = 0.0
        for ($block = 0; $block -lt $suite.samplesPerCasePerProcess; $block++) {
            $sharpestKey = "$processId/$Case/Sharpest/$block"
            $baselineKey = "$processId/$Case/$Baseline/$block"
            if (!$samples.ContainsKey($sharpestKey) -or !$samples.ContainsKey($baselineKey)) { throw "缺少成对样本：$baselineKey" }
            $sum += $samples[$sharpestKey] / $samples[$baselineKey]
        }
        $processRatios += $sum / $suite.samplesPerCasePerProcess
    }
    $upper = $null
    if ($eligible) {
        $random = [Random]::new($Seed)
        $means = [double[]]::new($iterations)
        for ($draw = 0; $draw -lt $iterations; $draw++) {
            for ($index = 0; $index -lt $processIds.Count; $index++) { $means[$draw] += $processRatios[$random.Next($processIds.Count)] }
            $means[$draw] /= $processIds.Count
        }
        $sorted = @($means | Sort-Object)
        $upper = $sorted[[int][Math]::Floor($iterations * $Quantile)]
    }
    [pscustomobject]@{
        Baseline = $Baseline
        ProcessMeanPairedRatios = $processRatios
        RatioMean = [double]($processRatios | Measure-Object -Average).Average
        AdjustedUpper = $upper
        BootstrapSeed = $Seed
    }
}

$cases = @()
$caseIndex = 0
foreach ($case in @($suite.cases.name | Sort-Object)) {
    $medians = @{}
    foreach ($implementation in @('Sharpest', 'Rust', 'JIT', 'NativeAOT')) {
        $values = foreach ($processId in $processIds) {
            for ($block = 0; $block -lt $suite.samplesPerCasePerProcess; $block++) {
                $key = "$processId/$case/$implementation/$block"
                if (!$samples.ContainsKey($key)) { throw "缺少样本：$key" }
                $samples[$key]
            }
        }
        $medians[$implementation] = Get-Median @($values)
    }
    $rust = Get-Comparison $case 'Rust' ([int]$suite.seed + $caseIndex * 397 + 34) $primaryQuantile
    $dotnet = @()
    $baselineIndex = 0
    foreach ($baseline in @('JIT', 'NativeAOT')) {
        $comparison = Get-Comparison $case $baseline ([int]$suite.seed + $caseIndex * 397 + $baselineIndex * 17) $supplementalQuantile
        $comparison | Add-Member -NotePropertyName SupplementalSpeedGatePass -NotePropertyValue $(if ($eligible) { $comparison.AdjustedUpper -lt 1.0 } else { $null })
        $dotnet += $comparison
        $baselineIndex++
    }
    $cases += [pscustomobject]@{
        Case = $case
        SamplesPerImplementation = $reports.Count * $suite.samplesPerCasePerProcess
        SharpestMedianMs = $medians.Sharpest
        RustMedianMs = $medians.Rust
        SharpestOverRustMedian = $medians.Sharpest / $medians.Rust
        PrimaryRustComparison = $rust
        RustCaseReviewRequired = $rust.RatioMean -gt 1.25
        RustCaseUpperWithin125 = if ($eligible) { $rust.AdjustedUpper -le 1.25 } else { $null }
        SupplementalDotnet = [ordered]@{ JitMedianMs = $medians.JIT; NativeAotMedianMs = $medians.NativeAOT; Comparisons = $dotnet }
    }
    $caseIndex++
}
$geomean = [Math]::Exp(($cases | ForEach-Object { [Math]::Log($_.PrimaryRustComparison.RatioMean) } | Measure-Object -Average).Average)
$geoSeed = [int]$suite.seed + 1000003
$geoUpper = $null
if ($eligible) {
    # Resample whole processes jointly across cases, preserving cross-case correlation.
    $random = [Random]::new($geoSeed)
    $draws = [double[]]::new($iterations)
    for ($draw = 0; $draw -lt $iterations; $draw++) {
        $selected = @(for ($index = 0; $index -lt $processIds.Count; $index++) { $random.Next($processIds.Count) })
        $logSum = 0.0
        foreach ($case in $cases) {
            $sum = 0.0
            foreach ($index in $selected) { $sum += $case.PrimaryRustComparison.ProcessMeanPairedRatios[$index] }
            $logSum += [Math]::Log($sum / $processIds.Count)
        }
        $draws[$draw] = [Math]::Exp($logSum / $cases.Count)
    }
    $sorted = @($draws | Sort-Object)
    $geoUpper = $sorted[[int][Math]::Floor($iterations * $primaryQuantile)]
}
$analysis = [ordered]@{
    SchemaVersion = 2
    PrimaryBaseline = 'Rust'
    SupplementalBaselines = @('JIT', 'NativeAOT')
    AnalyzedAt = (Get-Date).ToString('o')
    IndependentProcesses = $reports.Count
    ConfidenceEligible = $eligible
    FullPerformanceAcceptance = $false
    MemoryAcceptance = 'Not measured; shared host and nonallocating kernels cannot establish Rust-level memory use'
    Statistics = [ordered]@{
        Method = 'Percentile bootstrap of mean process-level paired block ratios; geometric mean of case means'
        BootstrapIterations = $iterations
        ResamplingUnit = 'Independent host process; joint process resampling across cases for geometric mean'
        FamilyAlpha = 0.05
        PrimaryFamilyComparisons = $cases.Count + 1
        PrimaryAdjustedQuantile = $primaryQuantile
        SupplementalFamilyComparisons = $cases.Count * 2
        SupplementalAdjustedQuantile = $supplementalQuantile
        MinimumIndependentProcesses = 7
    }
    RustAggregate = [ordered]@{
        GeometricMeanPairedRatio = $geomean
        AdjustedUpper = $geoUpper
        BootstrapSeed = $geoSeed
        Target = 1.10
        ExploratoryGeomeanWithin110 = if ($eligible) { $geoUpper -le 1.10 } else { $null }
        WorstCaseMeanRatio = [double]($cases.PrimaryRustComparison.RatioMean | Measure-Object -Maximum).Maximum
        CaseReviewThreshold = 1.25
    }
    Cases = $cases
    Evidence = [ordered]@{
        SourceSummaryHash = if ($null -ne $recorded) { (Get-FileHash -LiteralPath $sourceSummary -Algorithm SHA256).Hash } else { $null }
        SampleHashes = @($reports | ForEach-Object { [ordered]@{ File = $_.Name; SHA256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } })
        AnalysisScriptHash = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
    }
    Notes = @(
        'Rust is the primary reference for speed, memory and code generation; .NET comparisons are supplemental.',
        'Primary family covers every case and the geometric mean; supplemental .NET comparisons form a separate family, with no combined family-wise claim.',
        'Historical reanalysis uses recorded inputs without altering original samples or summary. This is a retrospective protocol correction, not a new preregistered experiment.',
        'Fewer than seven processes gives smoke estimates only. Bootstrap coverage is limited with few independent processes.',
        'This two-kernel suite does not satisfy full language, heap allocation, reclamation, memory or real-application acceptance.'
    )
}
$analysis | ConvertTo-Json -Depth 14 | Set-Content -LiteralPath $destination -Encoding utf8
[pscustomobject]$analysis
