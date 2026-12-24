param([string]$OutputDirectory = "benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-stack-probes-win-x64")

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root = (Get-Location).Path
    if (($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or
        $env:SHARPEST_TARGET_FEATURES -or
        ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) {
        throw '本实验固定 x86-64、空额外特性和 O2；请先清除不匹配的 Sharpest 覆盖。'
    }
    $output = [IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if (Test-Path -LiteralPath $output) { throw "证据目录已存在：$output" }
    New-Item -ItemType Directory -Path $output | Out-Null
    $linker = $env:SHARPEST_LINKER
    if (!$linker) {
        $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
        $installation = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
        if ($LASTEXITCODE -ne 0) { throw 'MSVC 发现失败。' }
        $version = Get-ChildItem -LiteralPath (Join-Path $installation 'VC/Tools/MSVC') -Directory |
            Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
        $linker = Join-Path $version.FullName 'bin/Hostx64/x64/link.exe'
    }
    $dumpbin = Join-Path (Split-Path -Parent $linker) 'dumpbin.exe'
    $runtimeLibrary = $env:SHARPEST_NATIVE_RUNTIME_LIB
    if (!$runtimeLibrary) { $runtimeLibrary = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $linker) '../../../lib/x64/libcmt.lib')) }
    $rustVersion = rustc -vV
    if ($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '本实验固定 Rust 1.98.1。' }
    foreach ($level in @(0, 2)) {
        $directory = Join-Path $output "rust/O$level"
        New-Item -ItemType Directory -Path $directory -Force | Out-Null
        rustc benchmarks/stack-probes/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C "opt-level=$level" -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $directory
        if ($LASTEXITCODE -ne 0) { throw 'Rust 大栈帧库构建失败。' }
    }
    dotnet restore benchmarks/stack-probes/StackProbe.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '实验宿主还原失败。' }
    dotnet run --project benchmarks/stack-probes/StackProbe.csproj -c Release --no-restore -- "$output/native" "$output/rust"
    if ($LASTEXITCODE -ne 0) { throw '栈探测、Sharpest 大表达式或 Rust 输出检查失败。' }
    foreach ($binary in Get-ChildItem -LiteralPath "$output/native", "$output/rust" -Recurse -File | Where-Object Extension -In '.dll', '.exe') {
        & $dumpbin /nologo /disasm $binary.FullName | Set-Content -LiteralPath "$($binary.FullName).disasm.txt" -Encoding utf8
        if ($LASTEXITCODE -ne 0) { throw "反汇编失败：$binary" }
        & $dumpbin /nologo /headers /exports /imports /pdata $binary.FullName | Set-Content -LiteralPath "$($binary.FullName).pe.txt" -Encoding utf8
        if ($LASTEXITCODE -ne 0) { throw "PE 检查失败：$binary" }
    }
    foreach ($mode in @('O0', 'O2')) {
        & $dumpbin /nologo /symbols /relocations "$output/native/$mode/sharpest.obj" |
            Set-Content -LiteralPath "$output/native/$mode/sharpest.obj.symbols.txt" -Encoding utf8
        if ($LASTEXITCODE -ne 0) { throw 'COFF 符号检查失败。' }
    }
    $sources = @('Directory.Build.props', 'global.json', 'eng/toolchain.json', 'eng/stack-probe-codegen.ps1', 'eng/verify-stack-probes.py',
        'tests/Sharpest.Compiler.Tests/StackProbeTests.cs', 'tests/Sharpest.Compiler.Tests/Sharpest.Compiler.Tests.csproj') +
        @(Get-ChildItem benchmarks/stack-probes/* -File | ForEach-Object { [IO.Path]::GetRelativePath($root, $_.FullName) }) +
        @(Get-ChildItem src/Sharpest.Compiler/*.cs, src/Sharpest.Ownership/*.cs, src/Sharpest.Cli/Program.cs, src/*/*.csproj, src/*/packages.lock.json |
            ForEach-Object { [IO.Path]::GetRelativePath($root, $_.FullName) })
    foreach ($path in $sources) {
        $snapshot = Join-Path $output "sources/$path"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $path -Destination $snapshot
    }
    $tools = @($linker, $dumpbin, $runtimeLibrary) | ForEach-Object {
        [ordered]@{ Path=$_; SHA256=(Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash; Bytes=(Get-Item -LiteralPath $_).Length }
    }
    $hashes = [ordered]@{}
    foreach ($file in Get-ChildItem -LiteralPath $output -Recurse -File) {
        $hashes[[IO.Path]::GetRelativePath($output, $file.FullName).Replace('\', '/')] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    [ordered]@{
        RecordedAt=(Get-Date).ToString('o'); PrimaryBaseline='Rust'; FullAcceptance=$false;
        Scope='Windows x64 stack-probe correctness and actual Rust code generation; 256 KiB tests enter at LLVM IR, not source FFI. No timing or process-memory claim.';
        Settings=@{ Target='x86_64-pc-windows-msvc'; CPU='x86-64'; SharpestLLVM='20.1.2'; RustVersion=$rustVersion; Levels=@(0,2); Panic='abort' };
        Tools=$tools; SHA256=$hashes
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$output/summary.json" -Encoding utf8
    Write-Output "Windows 大栈帧 / Rust 证据：$output"
}
finally { Pop-Location }
