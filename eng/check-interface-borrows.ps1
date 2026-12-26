param([string]$OutputDirectory = 'artifacts/interface-borrows')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if ($env:SHARPEST_TARGET_CPU -or $env:SHARPEST_TARGET_FEATURES -or $env:SHARPEST_LLVM_PASSES) {
        throw '本探针固定默认通用 x86-64 和 O0/O2。'
    }
    $borrowOutput = [IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $borrowOutput) { throw "使用全新输出目录，避免覆盖证据：$borrowOutput" }
    New-Item -ItemType Directory -Path $borrowOutput | Out-Null
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet restore benchmarks/interface-borrows/Host.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
    dotnet build benchmarks/interface-borrows/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    py -X utf8 benchmarks/interface-borrows/verify.py generate (Join-Path $borrowOutput 'inputs.bin')
    if ($LASTEXITCODE -ne 0) { throw '输入矩阵生成失败。' }
    rustc --version --verbose | Set-Content -Encoding utf8 -LiteralPath (Join-Path $borrowOutput 'rust-version.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 工具链不可用。' }
    dotnet --info | Set-Content -Encoding utf8 -LiteralPath (Join-Path $borrowOutput 'dotnet-info.txt')
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll layout benchmarks/interface-borrows/Kernels.sp benchmarks/interface-borrows/Layout.sp | Set-Content -Encoding utf8 -LiteralPath (Join-Path $borrowOutput 'sharpest-layout.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 布局失败。' }
    $borrowVswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    $borrowVs = & $borrowVswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if ($LASTEXITCODE -ne 0) { throw 'MSVC discovery failed.' }
    $borrowTools = Get-ChildItem -LiteralPath (Join-Path $borrowVs 'VC/Tools/MSVC') -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    $borrowDumpbin = Join-Path $borrowTools.FullName 'bin/Hostx64/x64/dumpbin.exe'
    [ordered]@{Path=$borrowDumpbin;Sha256=(Get-FileHash -LiteralPath $borrowDumpbin -Algorithm SHA256).Hash} | ConvertTo-Json | Set-Content -Encoding utf8 -LiteralPath (Join-Path $borrowOutput 'dumper.json')
    foreach ($borrowLevel in @(0, 2)) {
        $borrowProfile = if ($borrowLevel -eq 0) { 'dev' } else { 'release' }
        $borrowSharpest = Join-Path $borrowOutput "sharpest-o$borrowLevel.dll"
        $borrowRust = Join-Path $borrowOutput "rust_o$borrowLevel.dll"
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/interface-borrows/Kernels.sp --profile $borrowProfile -o $borrowSharpest --export choose=BorrowProbe.Choose --export direct=BorrowProbe.Direct --export owned=BorrowProbe.Owned
        if ($LASTEXITCODE -ne 0) { throw 'Sharpest 借用接口库构建失败。' }
        rustc benchmarks/interface-borrows/reference.rs --edition=2024 --crate-type=cdylib -C "opt-level=$borrowLevel" -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,obj,llvm-ir,asm --crate-name "rust_o$borrowLevel" --out-dir $borrowOutput
        if ($LASTEXITCODE -ne 0) { throw 'Rust 借用 trait 库构建失败。' }
        foreach ($borrowLibrary in @($borrowSharpest, $borrowRust)) {
            $borrowName = [IO.Path]::GetFileNameWithoutExtension($borrowLibrary)
            $borrowHash = (Get-FileHash -LiteralPath $borrowLibrary -Algorithm SHA256).Hash
            & $borrowDumpbin /nologo /disasm:nobytes $borrowLibrary | Set-Content -Encoding utf8 -LiteralPath (Join-Path $borrowOutput "$borrowName.disasm.txt")
            if ($LASTEXITCODE -ne 0) { throw 'Disassembly failed.' }
            & $borrowDumpbin /nologo /headers /exports /imports /pdata $borrowLibrary | Set-Content -Encoding utf8 -LiteralPath (Join-Path $borrowOutput "$borrowName.pe.txt")
            if ($LASTEXITCODE -ne 0) { throw 'PE inspection failed.' }
            if ((Get-FileHash -LiteralPath $borrowLibrary -Algorithm SHA256).Hash -ne $borrowHash) { throw 'Library changed.' }

            dotnet benchmarks/interface-borrows/bin/Release/net10.0/Host.dll $borrowLibrary (Join-Path $borrowOutput 'inputs.bin') | Set-Content -Encoding utf8 -LiteralPath (Join-Path $borrowOutput "$borrowName.json")
            if ($LASTEXITCODE -ne 0) { throw '原生输出或实际堆观察失败。' }
        }
    }
    rustc benchmarks/interface-borrows/reference.rs --edition=2024 --cfg layout_probe -C opt-level=2 -C panic=abort -o (Join-Path $borrowOutput 'layout.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局构建失败。' }
    & (Join-Path $borrowOutput 'layout.exe') | Set-Content -Encoding utf8 -LiteralPath (Join-Path $borrowOutput 'rust-layout.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局失败。' }
    py -X utf8 benchmarks/interface-borrows/verify.py verify $borrowOutput | Set-Content -Encoding utf8 -LiteralPath (Join-Path $borrowOutput 'verification.json')
    if ($LASTEXITCODE -ne 0) { throw '独立完整输出复核失败。' }
}
finally { Pop-Location }
