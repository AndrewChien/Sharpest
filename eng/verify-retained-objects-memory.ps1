param([string]$ResultDirectory = 'benchmarks/results/2026-12-23-retained-objects-memory-win-x64-verified')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $result = (Resolve-Path -LiteralPath $ResultDirectory).Path
    $rows = @(Get-Content -LiteralPath (Join-Path $result 'all.json') -Raw | ConvertFrom-Json)
    if ($rows.Count -ne 21) { throw "Expected 21 process samples, got $($rows.Count)." }
    foreach ($kind in @('empty', 'sharpest', 'rust')) {
        $group = @($rows | Where-Object Kind -eq $kind)
        if ($group.Count -ne 7) { throw "Expected 7 $kind processes, got $($group.Count)." }
        $expected = if ($kind -eq 'empty') { 7 } else { 28357 }
        if (@($group | Where-Object Output -ne $expected).Count -ne 0) { throw "Output mismatch for $kind." }
        foreach ($row in $group) {
            $file = Join-Path $result ($kind + '-' + $row.ProcessIndex + '.json')
            $individual = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
            if ($individual.Output -ne $expected -or $individual.Kind -ne $kind) {
                throw "Individual sample mismatch: $file"
            }
        }
    }
    $expectedMedians = @{
        empty = @(22081536, 22401024, 6488064)
        sharpest = @(23236608, 26660864, 7430144)
        rust = @(23322624, 26738688, 7446528)
    }
    $summary = @(Get-Content -LiteralPath (Join-Path $result 'summary.json') -Raw | ConvertFrom-Json)
    foreach ($item in $summary) {
        $expected = $expectedMedians[$item.Kind]
        if ($item.N -ne 7 -or $item.MedianWorkingSet -ne $expected[0] -or
            $item.MedianPeakWorkingSet -ne $expected[1] -or $item.MedianPrivateBytes -ne $expected[2]) {
            throw "Summary mismatch for $($item.Kind)."
        }
    }
    $sharpestIr = Get-Content 'artifacts/retained-objects/initial/sharpest.codegen.ll' -Raw
    $rustIr = Get-Content 'artifacts/retained-objects/initial/rust.ll' -Raw
    if ($sharpestIr -notmatch 'HeapAlloc\(ptr %heap, i32 8, i64 1028\)' -or
        $rustIr -notmatch '__rust_alloc\(i64 noundef 1028, i64 noundef 4\)') {
        throw 'Expected 1,028-byte allocation calls were not found in optimized IR.'
    }
    Write-Output 'Verified 21 independent process records, 21 output checks, 6 summary metrics, and both optimized IR allocation sizes.'
}
finally { Pop-Location }

