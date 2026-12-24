param([switch]$Rerun)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $result = 'benchmarks/results/2026-12-24-retained-objects-heap-win-x64'
    $hostExe = 'benchmarks/retained-objects/host/bin/Release/net10.0/win-x64/Host.exe'
    foreach ($kind in @('sharpest', 'rust')) {
        $file = Join-Path $result ($kind + '.json')
        $row = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        $histogramKey = if ($kind -eq 'sharpest') { '1028/8' } else { '1028/0' }
        if ($row.PrimaryBaseline -ne 'Rust' -or $row.Output -ne 28357 -or $row.Allocations -ne 4098 -or
            $row.Frees -ne 4098 -or $row.Reallocations -ne 0 -or $row.TotalRequestedBytes -ne 4212744 -or
            $row.PeakLiveRequestedBytes -ne 4212744 -or $row.PeakLiveHeapBytes -ne 4212744 -or
            $row.PeakLiveBlocks -ne 4098 -or $row.RemainingBlocks -ne 0 -or $row.RemainingRequestedBytes -ne 0 -or
            $row.AllocationHistogram.PSObject.Properties.Name -notcontains $histogramKey) {
            throw "Archived heap observation failed validation: $kind"
        }
        if ($Rerun) {
            $dll = "artifacts/retained-objects/initial/$kind.dll"
            $actual = (& $hostExe heap $dll 4096 20000 7 | ConvertFrom-Json)
            if ($actual.Output -ne $row.Output -or $actual.Allocations -ne $row.Allocations -or
                $actual.PeakLiveRequestedBytes -ne $row.PeakLiveRequestedBytes -or
                $actual.AllocationHistogram.PSObject.Properties.Name -notcontains $histogramKey) {
                throw "Rerun differs from archived observation: $kind"
            }
        }
    }
    'Retained object heap observations verified.'
} finally { Pop-Location }
