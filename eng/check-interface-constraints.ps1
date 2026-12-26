param([string]$OutputDirectory = 'artifacts/interface-constraints')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $interfaceOutput = [IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $interfaceOutput) { throw "使用全新输出目录，避免覆盖已有证据：$interfaceOutput" }
    New-Item -ItemType Directory -Path $interfaceOutput | Out-Null
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet restore benchmarks/interface-constraints/Host.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
    dotnet build benchmarks/interface-constraints/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    $interfaceSources = @('benchmarks/interface-constraints/Kernels.sp', 'modules/TinyCsvParser/CsvFieldConverters.sp', 'lib/Sharpest.Text/Utf16Parser.sp')
    $interfaceHost = 'benchmarks/interface-constraints/bin/Release/net10.0/InterfaceConstraintHost.dll'
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll layout @interfaceSources benchmarks/interface-constraints/Layout.sp | Set-Content -LiteralPath (Join-Path $interfaceOutput 'sharpest-layout.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 布局探针失败。' }
    rustc --version --verbose | Set-Content -LiteralPath (Join-Path $interfaceOutput 'rust-version.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 工具链不可用。' }
    foreach ($interfaceReference in @('original', 'csharp')) {
        dotnet $interfaceHost $interfaceReference $interfaceReference (Join-Path $interfaceOutput "$interfaceReference.gz") | Set-Content -LiteralPath (Join-Path $interfaceOutput "$interfaceReference.json")
        if ($LASTEXITCODE -ne 0) { throw '原始／C# 泛型接口对照失败。' }
    }
    $interfaceBinaries = @()
    foreach ($interfaceLevel in @(0, 2)) {
        $interfaceProfile = if ($interfaceLevel -eq 0) { 'dev' } else { 'release' }
        $interfaceSharpest = Join-Path $interfaceOutput "sharpest-o$interfaceLevel.dll"
        $interfaceRust = Join-Path $interfaceOutput "rust_o$interfaceLevel.dll"
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library @interfaceSources --profile $interfaceProfile -o $interfaceSharpest --export convert=InterfaceConversions.Convert --export buffer=InterfaceConversions.Buffer --timings (Join-Path $interfaceOutput "sharpest-o$interfaceLevel.json")
        if ($LASTEXITCODE -ne 0) { throw 'Sharpest 接口库构建失败。' }
        rustc benchmarks/interface-constraints/reference.rs --edition=2024 --crate-type=cdylib -C "opt-level=$interfaceLevel" -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,obj,llvm-ir,asm --crate-name "rust_o$interfaceLevel" --out-dir $interfaceOutput
        if ($LASTEXITCODE -ne 0) { throw 'Rust trait 库构建失败。' }
        foreach ($interfaceLibrary in @($interfaceSharpest, $interfaceRust)) {
            $interfaceName = [IO.Path]::GetFileNameWithoutExtension($interfaceLibrary)
            dotnet $interfaceHost $interfaceLibrary $interfaceName (Join-Path $interfaceOutput "$interfaceName.gz") | Set-Content -LiteralPath (Join-Path $interfaceOutput "$interfaceName-outputs.json")
            if ($LASTEXITCODE -ne 0) { throw '接口输出对照失败。' }
            $interfaceBinaries += [pscustomobject]@{Path=$interfaceLibrary; Sha256=(Get-FileHash -LiteralPath $interfaceLibrary -Algorithm SHA256).Hash}
        }
    }
    $interfaceBinaries | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $interfaceOutput 'binaries.json')
    rustc benchmarks/interface-constraints/reference.rs --edition=2024 --cfg layout_probe -C opt-level=2 -C panic=abort -o (Join-Path $interfaceOutput 'layout.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局构建失败。' }
    & (Join-Path $interfaceOutput 'layout.exe') | Set-Content -LiteralPath (Join-Path $interfaceOutput 'rust-layout.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局探针失败。' }
}
finally { Pop-Location }
