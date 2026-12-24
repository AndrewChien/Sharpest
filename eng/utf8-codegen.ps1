param([string]$OutputDirectory = "benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-utf8-win-x64")

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root = (Get-Location).Path
    if (($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or
        $env:SHARPEST_TARGET_FEATURES -or
        ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) {
        throw '本实验固定 x86-64、空额外特性和 O2。'
    }
    $output = [IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if (Test-Path -LiteralPath $output) { throw "证据目录已存在：$output" }
    $native = Join-Path $output 'native'
    New-Item -ItemType Directory -Path $native | Out-Null
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library lib/Sharpest.Text/Utf8.sp benchmarks/utf8/Kernels.sp --export decode4=Sharpest.TextBench.Kernels.Decode4 --export count4=Sharpest.TextBench.Kernels.Count4 --export scan=Sharpest.TextBench.Kernels.Scan --export sum=Sharpest.TextBench.Kernels.Sum --profile release -o "$native/sharpest.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 库构建失败。' }
    $rustVersion = rustc -vV
    if ($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '本实验固定 Rust 1.98.1。' }
    rustc benchmarks/utf8/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $native
    if ($LASTEXITCODE -ne 0) { throw 'Rust 库构建失败。' }
    & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $native
    Add-Type -Path benchmarks/utf8/Probe.cs
    $reports = @([Utf8Probe]::Run("$native/sharpest.dll",'Sharpest'),[Utf8Probe]::Run("$native/rust.dll",'Rust'))
    $reports | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$output/reports.json" -Encoding utf8
    dotnet build benchmarks/retained-objects/host/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '堆观察宿主构建失败。' }
    $hostDirectory = Join-Path $root 'benchmarks/retained-objects/host/bin/Release/net10.0/win-x64'
    $heap = foreach ($implementation in @('sharpest','rust')) {
        foreach ($export in @('scan','sum')) {
            foreach ($count in @(0,257,65536)) {
                foreach ($kind in @(0,1,2,3,4)) {
                    $row = & (Join-Path $hostDirectory 'Host.exe') heapbuffer "$native/$implementation.dll" $export $count $kind | ConvertFrom-Json
                    if ($LASTEXITCODE -ne 0) { throw '堆观察失败。' }
                    $row | Add-Member -NotePropertyName Implementation -NotePropertyValue $implementation
                    $row
                }
            }
        }
    }
    $heap | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$output/heap-observations.json" -Encoding utf8
    New-Item -ItemType Directory -Path "$native/observer" | Out-Null
    foreach ($name in @('Host.exe','Host.dll','Host.deps.json','Host.runtimeconfig.json')) {
        Copy-Item -LiteralPath (Join-Path $hostDirectory $name) -Destination "$native/observer"
    }
    $hashes = [ordered]@{}
    $sources = @('lib/Sharpest.Text/Utf8.sp','benchmarks/utf8/Kernels.sp','benchmarks/utf8/main.rs','benchmarks/utf8/Probe.cs',
        'eng/utf8-codegen.ps1','eng/verify-utf8-codegen.py','eng/test-utf8-codegen-evidence.py','eng/inspect-codegen.ps1','eng/verify-ref-local-codegen.py','eng/verify-stack-probes.py',
        'tests/Sharpest.Compiler.Tests/Utf8Tests.cs','tests/Sharpest.Compiler.Tests/Sharpest.Compiler.Tests.csproj',
        'docs/rfcs/0030-utf8-validation.md','examples/utf8/Program.sp','eng/verify.ps1','Directory.Build.props','global.json',
        'src/Sharpest.Cli/Program.cs','benchmarks/retained-objects/host/Program.cs','benchmarks/retained-objects/host/HeapObservation.cs',
        'benchmarks/retained-objects/host/Host.csproj','benchmarks/retained-objects/host/packages.lock.json') +
        @(Get-ChildItem src/Sharpest.Compiler/*.cs,src/Sharpest.Ownership/*.cs,src/*/*.csproj,src/*/packages.lock.json |
            ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) })
    foreach ($path in $sources) {
        $snapshot = Join-Path $output "sources/$path"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $path -Destination $snapshot
        $hashes[$path] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    }
    foreach ($file in Get-ChildItem -LiteralPath $native -File -Recurse) {
        $hashes["native/"+[IO.Path]::GetRelativePath($native,$file.FullName)] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    foreach ($path in @('reports.json','heap-observations.json')) {
        $hashes[$path] = (Get-FileHash -LiteralPath "$output/$path" -Algorithm SHA256).Hash
    }
    [ordered]@{ RecordedAt=(Get-Date).ToString('o'); PrimaryBaseline='Rust'; FullAcceptance=$false; RustVersion=$rustVersion;
        ParentCommit=(git rev-parse HEAD); Settings=@{Target='x86_64-pc-windows-msvc';CPU='x86-64';Optimization='O2';SharpestLLVM='20.1.2'};
        Scope='Strict UTF-8 validation and scalar decoding; no timing or full process-memory acceptance'; SHA256=$hashes } |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$output/summary.json" -Encoding utf8
    py -X utf8 "$PSScriptRoot/verify-utf8-codegen.py" $output --save
    if ($LASTEXITCODE -ne 0) { throw '独立 UTF-8 验证失败。' }
}
finally { Pop-Location }
