param([Parameter(Mandatory)][string]$InputDirectory)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root=(Resolve-Path -LiteralPath $InputDirectory).Path
    $native=Join-Path (Get-Location).Path (Join-Path 'artifacts/shared-graph' (Split-Path -Leaf $root))
    $sampling=Join-Path $root 'process-sampling'
    if(Test-Path -LiteralPath $sampling) { throw "Sampling directory already exists: $sampling" }
    foreach($implementation in @('sharpest','rust')) { if(-not (Test-Path -LiteralPath (Join-Path $native "$implementation.dll") -PathType Leaf)) { throw "Missing DLL: $implementation" } }
    New-Item -ItemType Directory -Path $sampling | Out-Null
    Copy-Item -LiteralPath 'benchmarks/shared-graph/Probe.cs','benchmarks/shared-graph/Measure.cs','eng/shared-graph-sample.ps1' -Destination $sampling
    $order=@()
    for($index=0;$index -lt 7;$index++) {
        $implementations=switch($index%2) { 0 { @('sharpest','rust') } 1 { @('rust','sharpest') } }
        foreach($implementation in $implementations) {
            $order += [ordered]@{ProcessIndex=$index;Implementation=$implementation}
            $samplePath=Join-Path $sampling "$index-$implementation.json.gz"
            $arguments=@('-NoProfile','-NonInteractive','-File',(Join-Path $PSScriptRoot 'shared-graph-sample.ps1'),'-Binary',(Join-Path $native "$implementation.dll"),'-Implementation',$implementation,'-ProcessIndex',[string]$index,'-SourceDirectory',$sampling,'-ResultPath',$samplePath)
            $child=Start-Process -FilePath (Join-Path $PSHOME 'pwsh.exe') -ArgumentList $arguments -NoNewWindow -Wait -PassThru
            if($child.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $samplePath -PathType Leaf)) { throw "Sampling failed: $index/$implementation (exit $($child.ExitCode))" }
        }
    }
    $order | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $sampling 'order.json') -Encoding utf8
    py -X utf8 eng/analyze-shared-graph.py $root
    if($LASTEXITCODE -ne 0) { throw 'Timing analysis failed.' }
} finally { Pop-Location }
