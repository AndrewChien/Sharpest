param([Parameter(Mandatory)][string]$InputDirectory)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root = (Resolve-Path -LiteralPath $InputDirectory).Path
    $native = Join-Path $root 'native'
    $sampling = Join-Path $root 'process-sampling'
    if (Test-Path -LiteralPath $sampling) { throw "Sampling directory already exists: $sampling" }
    $summaryPath = Join-Path $root 'summary.json'
    $summary = Get-Content -LiteralPath $summaryPath -Raw | ConvertFrom-Json
    foreach ($implementation in @('sharpest','rust')) {
        $hash = (Get-FileHash -LiteralPath (Join-Path $native "$implementation.dll") -Algorithm SHA256).Hash
        if ($hash -ne $summary.SHA256."native/$implementation.dll") { throw "Frozen DLL fingerprint mismatch: $implementation" }
    }
    New-Item -ItemType Directory -Path $sampling | Out-Null
    Copy-Item -LiteralPath (Join-Path $root 'sources/benchmarks/shared-graph/Probe.cs') -Destination $sampling
    Copy-Item -LiteralPath 'benchmarks/shared-graph/Measure.cs','eng/shared-graph-sample.ps1','eng/measure-shared-graph.ps1','eng/analyze-shared-graph.py' -Destination $sampling
    $sourceHashes = [ordered]@{}
    foreach ($source in Get-ChildItem -LiteralPath $sampling -File) {
        $sourceHashes[$source.Name] = (Get-FileHash -LiteralPath $source.FullName -Algorithm SHA256).Hash
    }
    [ordered]@{
        PrimaryBaseline = 'Rust'; FullAcceptance = $false; BaselineDirectory = '.'
        BaselineSummarySHA256 = (Get-FileHash -LiteralPath $summaryPath -Algorithm SHA256).Hash
        SamplerSHA256 = $sourceHashes
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $sampling 'provenance.json') -Encoding utf8
    $order = @()
    for ($index = 0; $index -lt 7; $index++) {
        $implementations = if ($index % 2 -eq 0) { @('sharpest','rust') } else { @('rust','sharpest') }
        foreach ($implementation in $implementations) {
            $order += [ordered]@{ ProcessIndex = $index; Implementation = $implementation }
            $arguments = [Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'pwsh.exe'))
            $arguments.UseShellExecute = $false
            foreach ($argument in @('-NoProfile','-NonInteractive','-File',(Join-Path $sampling 'shared-graph-sample.ps1'),
                '-Binary',(Join-Path $native "$implementation.dll"),'-Implementation',$implementation,
                '-ProcessIndex',[string]$index,'-SourceDirectory',$sampling,
                '-ResultPath',(Join-Path $sampling "$index-$implementation.json.gz"))) {
                $arguments.ArgumentList.Add($argument)
            }
            $child = [Diagnostics.Process]::Start($arguments)
            try {
                $child.WaitForExit()
                if ($child.ExitCode -ne 0) { throw "Sampling failed: $index/$implementation (exit $($child.ExitCode))" }
            } finally { $child.Dispose() }
        }
    }
    $order | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $sampling 'order.json') -Encoding utf8
    py -X utf8 eng/analyze-shared-graph.py $root --save
    if ($LASTEXITCODE -ne 0) { throw 'Timing analysis failed.' }
} finally { Pop-Location }
