param([string]$OutputDirectory = 'benchmarks/results/2026-12-24-shared-graph-win-x64', [int]$Count = 1048576, [int]$Seed = 7)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if ($Count -lt 0 -or $Count -gt 1048576) { throw 'Count must be in [0, 1048576].' }
    $root = (Get-Location).Path
    $output = [IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    $native = Join-Path $root (Join-Path 'artifacts/shared-graph' (Split-Path -Leaf $output))
    foreach ($directory in @($output,$native)) {
        if (Test-Path -LiteralPath $directory) { throw "Evidence directory already exists: $directory" }
        New-Item -ItemType Directory -Force -Path $directory | Out-Null
    }
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest CLI build failed.' }
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/shared-graph/Kernels.sp --export shared_graph=Sharpest.SharedGraph.Kernels.SharedGraph --profile release -o "$native/sharpest.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest library build failed.' }
    $rustVersion = rustc -vV
    if ($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw 'This experiment pins Rust 1.98.1.' }
    rustc benchmarks/shared-graph/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $native
    if ($LASTEXITCODE -ne 0) { throw 'Rust library build failed.' }
    rustc benchmarks/shared-graph/main.rs --cfg layout_probe --crate-name layout_probe --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 -o "$native/layout-probe.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Rust layout probe build failed.' }
    & "$native/layout-probe.exe" | Set-Content -LiteralPath "$native/rust.layout.txt" -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw 'Rust layout probe failed.' }
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll layout benchmarks/shared-graph/Kernels.sp benchmarks/shared-graph/Layout.sp | Set-Content -LiteralPath "$native/sharpest.layout.txt" -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest layout report failed.' }
    dotnet build benchmarks/retained-objects/host/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Heap observation host build failed.' }
    Add-Type -Path benchmarks/shared-graph/Probe.cs
    $outputs = @()
    foreach ($implementation in @('sharpest','rust')) {
        $dll = Join-Path $native "$implementation.dll"
        foreach ($countCase in @(0,1,257,65536,$Count) | Select-Object -Unique) {
            foreach ($seedCase in @(-17,7,65535)) {
                $row = [SharedGraphProbe]::Run($dll,$implementation,$countCase,$seedCase)
                $outputs += $row
            }
        }
    }
    $outputs | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'outputs.json') -Encoding utf8
    $hostExe = Join-Path $root 'benchmarks/retained-objects/host/bin/Release/net10.0/win-x64/Host.exe'
    $heap = foreach ($implementation in @('sharpest','rust')) {
        & $hostExe heapbuffer (Join-Path $native "$implementation.dll") shared_graph $Count $Seed | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0) { throw "Heap observer failed: $implementation" }
    }
    $heap | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'heap-observations.json') -Encoding utf8
    $hashes = [ordered]@{}
    foreach ($source in @('benchmarks/shared-graph/Kernels.sp','benchmarks/shared-graph/main.rs','benchmarks/shared-graph/Probe.cs','benchmarks/shared-graph/Layout.sp','eng/shared-graph.ps1','benchmarks/retained-objects/host/Program.cs','benchmarks/retained-objects/host/HeapObservation.cs')) {
        $hashes[$source] = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
        $snapshot = Join-Path $output "sources/$source"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $source -Destination $snapshot
    }
    foreach ($file in Get-ChildItem -LiteralPath $native -File) {
        $snapshot = Join-Path $output "native/$($file.Name)"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $snapshot
        $hashes["native/$($file.Name)"] = (Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash
    }
    foreach ($name in @('outputs.json','heap-observations.json')) {
        $hashes[$name] = (Get-FileHash -LiteralPath (Join-Path $output $name) -Algorithm SHA256).Hash
    }
    [ordered]@{
        PrimaryBaseline='Rust'; FullAcceptance=$false; Count=$Count; Seed=$Seed
        ValidatedOutputs=$outputs.Count; HeapObservations=$heap
        RustVersion=$rustVersion; Settings=@{Target='x86_64-pc-windows-msvc';CPU='x86-64';SharpestLLVM='20.1.2';Sharpest='default<O2>, codegen Default (2)';RustOptions='opt-level=2, panic=abort, no LTO/PGO'}
        Scope='arena-backed shared-index graph; correctness and native heap request observation, no timing or process-memory claim'
        SHA256=$hashes
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'summary.json') -Encoding utf8
    Write-Output "Shared graph correctness and heap observations saved to $output"
} finally { Pop-Location }
