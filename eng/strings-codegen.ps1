param([string]$OutputDirectory = "benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-strings-win-x64")

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root = (Get-Location).Path
    if (($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or
        $env:SHARPEST_TARGET_FEATURES -or
        ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) { throw '固定 x86-64、无额外特性及 O2。' }
    $output = [IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if (Test-Path -LiteralPath $output) { throw "证据目录已存在：$output" }
    $native = Join-Path $output 'native'
    New-Item -ItemType Directory -Path $native | Out-Null
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/strings/Kernels.sp --export construct4=Sharpest.StringBench.Kernels.Construct4 --export scan=Sharpest.StringBench.Kernels.Scan --export equal=Sharpest.StringBench.Kernels.Equal --export literal=Sharpest.StringBench.Kernels.Literal --profile release -o "$native/sharpest.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 库构建失败。' }
    $rustVersion = rustc -vV
    if ($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '固定 Rust 1.98.1。' }
    rustc benchmarks/strings/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $native
    if ($LASTEXITCODE -ne 0) { throw 'Rust 库构建失败。' }
    & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $native
    Add-Type -Path @('benchmarks/utf8/Probe.cs','benchmarks/strings/Probe.cs')
    @([StringProbe]::Run("$native/sharpest.dll",'Sharpest'),[StringProbe]::Run("$native/rust.dll",'Rust')) |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$output/reports.json" -Encoding utf8
    $module = [Runtime.InteropServices.NativeLibrary]::Load("$native/rust.dll")
    try {
        $address = [Runtime.InteropServices.NativeLibrary]::GetExport($module,'layout')
        $layout = [Runtime.InteropServices.Marshal]::GetDelegateForFunctionPointer($address,[Utf8Probe+Two])
        [ordered]@{SharpestString=16;RustString=$layout.Invoke(0,0);RustStr=$layout.Invoke(1,0);RustCow=$layout.Invoke(2,0)} |
            ConvertTo-Json | Set-Content -LiteralPath "$output/layouts.json" -Encoding utf8
    }
    finally { [Runtime.InteropServices.NativeLibrary]::Free($module) }
    dotnet build benchmarks/retained-objects/host/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '堆观察宿主构建失败。' }
    $hostDirectory = Join-Path $root 'benchmarks/retained-objects/host/bin/Release/net10.0/win-x64'
    $heap = foreach ($implementation in @('sharpest','rust')) {
        foreach ($export in @('scan','equal','literal')) {
            $counts = if ($export -eq 'literal') { @(0,1,2,3,4) } else { @(0,257,65536) }
            $kinds = if ($export -eq 'literal') { @(0) } else { @(0,1,2,3,4) }
            foreach ($count in $counts) {
                foreach ($kind in $kinds) {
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
    $sources = @('lib/Sharpest.Text/Utf8.sp','benchmarks/strings/Kernels.sp','benchmarks/strings/main.rs','benchmarks/strings/Probe.cs','benchmarks/utf8/Probe.cs',
        'eng/strings-codegen.ps1','eng/verify-strings-codegen.py','eng/test-strings-codegen-evidence.py','eng/verify-utf8-codegen.py','eng/verify-ref-local-codegen.py','eng/verify-stack-probes.py','eng/inspect-codegen.ps1',
        'eng/verify.ps1','docs/rfcs/0031-utf8-strings.md','examples/strings/Program.sp','Directory.Build.props','global.json',
        'src/Sharpest.Cli/Program.cs','src/Sharpest.Compiler/Runtime/Text.sp',
        'tests/Sharpest.Compiler.Tests/StringTests.cs','tests/Sharpest.Compiler.Tests/StringCases.cs','tests/Sharpest.Compiler.Tests/ArrayResourceTests.cs','tests/Sharpest.Compiler.Tests/Sharpest.Compiler.Tests.csproj',
        'benchmarks/retained-objects/host/Program.cs','benchmarks/retained-objects/host/HeapObservation.cs','benchmarks/retained-objects/host/Host.csproj','benchmarks/retained-objects/host/packages.lock.json') +
        @(Get-ChildItem src/Sharpest.Compiler/*.cs,src/Sharpest.Ownership/*.cs,src/*/*.csproj,src/*/packages.lock.json | ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) })
    foreach ($path in $sources) {
        $snapshot = Join-Path $output "sources/$path"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $path -Destination $snapshot
        $hashes[$path] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    }
    foreach ($file in Get-ChildItem -LiteralPath $native -File -Recurse) {
        $hashes["native/"+[IO.Path]::GetRelativePath($native,$file.FullName)] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    foreach ($path in @('reports.json','layouts.json','heap-observations.json')) { $hashes[$path] = (Get-FileHash -LiteralPath "$output/$path" -Algorithm SHA256).Hash }
    [ordered]@{ RecordedAt=(Get-Date).ToString('o');PrimaryBaseline='Rust';FullAcceptance=$false;RustVersion=$rustVersion;ParentCommit=(git rev-parse HEAD);
        Settings=@{Target='x86_64-pc-windows-msvc';CPU='x86-64';Optimization='O2';SharpestLLVM='20.1.2'};
        Scope='UTF-8 owning string correctness, layout, codegen and requested heap; no timing or full memory acceptance';SHA256=$hashes } |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$output/summary.json" -Encoding utf8
    py -X utf8 "$PSScriptRoot/verify-strings-codegen.py" $output --save
    if ($LASTEXITCODE -ne 0) { throw '独立 string 验证失败。' }
}
finally { Pop-Location }
