param([switch]$Rerun)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root = 'benchmarks/results/2026-12-24-reallocation-win-x64'
    $exe = 'benchmarks/reallocation/host/bin/Release/net10.0/win-x64/Host.exe'
    $summary = Get-Content -LiteralPath (Join-Path $root 'summary.json') -Raw | ConvertFrom-Json
    foreach ($export in @('grow','shrink')) {
        foreach ($count in @(257,65536)) {
            foreach ($kind in @('sharpest','rust')) {
                $path = Join-Path $root "heap-observation/$kind-$export-$count.json"
                $row = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
                $expectedOutput = if ($count -eq 257) { 16519 } else { 32768 }
                $expectedReallocations = if ($export -eq 'grow' -and $count -eq 257) { 7 } elseif ($export -eq 'grow') { 14 } else { 1 }
                $expectedPeak = if ($export -eq 'grow' -and $count -eq 257) { 2048 } elseif ($export -eq 'grow') { 262144 } elseif ($count -eq 257) { 2060 } else { 524292 }
                $expectedResize = if ($export -eq 'grow' -and $count -eq 257) { 4064 } elseif ($export -eq 'grow') { 524256 } elseif ($count -eq 257) { 1028 } else { 262144 }
                $expectedTotal = if ($export -eq 'grow') { 16 } elseif ($count -eq 257) { 2060 } else { 524292 }
                $dllPath = Join-Path $root "native/$kind.dll"
                $dllHash = (Get-FileHash -LiteralPath $dllPath -Algorithm SHA256).Hash
                $summaryHash = $summary.SHA256."native/$kind.dll"
                if ($dllHash -ne $summaryHash) { throw "Frozen DLL fingerprint mismatch: $kind" }
                if ($row.PrimaryBaseline -ne 'Rust' -or $row.Export -ne $export -or $row.Count -ne $count -or
                    $row.Seed -ne 7 -or $row.Output -ne $expectedOutput -or $row.Allocations -ne 1 -or
                    $row.Frees -ne 1 -or $row.Reallocations -ne $expectedReallocations -or
                    $row.TotalRequestedBytes -ne $expectedTotal -or $row.RemainingRequestedBytes -ne 0 -or
                    $row.PeakLiveBlocks -ne 1 -or
                    $row.PeakLiveRequestedBytes -ne $expectedPeak -or $row.PeakLiveHeapBytes -ne $expectedPeak -or
                    $row.TotalResizeRequestedBytes -ne $expectedResize -or $row.RemainingBlocks -ne 0) {
                    throw "Heap observation mismatch: $kind/$export/$count"
                }
                if ($Rerun) {
                    $dll = "benchmarks/results/2026-12-24-reallocation-win-x64/native/$kind.dll"
                    $actual = (& $exe $dll $export $count 7 | ConvertFrom-Json)
                    foreach ($field in @('Output','Allocations','Frees','Reallocations','TotalRequestedBytes','TotalResizeRequestedBytes','PeakLiveRequestedBytes','PeakLiveHeapBytes','RemainingBlocks','RemainingRequestedBytes','PeakLiveBlocks')) {
                        if ($actual.$field -ne $row.$field) { throw "Rerun mismatch: $kind/$export/$count/$field" }
                    }
                }
            }
        }
    }
    'Reallocation heap observations verified.'
} finally { Pop-Location }
