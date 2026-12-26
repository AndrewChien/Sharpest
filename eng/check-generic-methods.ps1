param([string]$OutputDirectory = 'artifacts/generic-methods')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $genericOutput = [IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $genericOutput) { throw "使用全新输出目录，避免覆盖已有证据：$genericOutput" }
    New-Item -ItemType Directory -Path $genericOutput | Out-Null
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet restore benchmarks/generic-methods/Host.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
    dotnet build benchmarks/generic-methods/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    rustc --version --verbose | Set-Content -LiteralPath (Join-Path $genericOutput 'rust-version.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 工具链不可用。' }
    foreach ($genericLevel in @(0, 2)) {
        $genericProfile = if ($genericLevel -eq 0) { 'dev' } else { 'release' }
        $genericSharpest = Join-Path $genericOutput "sharpest-o$genericLevel.dll"
        $genericRust = Join-Path $genericOutput "rust_o$genericLevel.dll"
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/generic-methods/Kernels.sp --profile $genericProfile -o $genericSharpest --export keep=Api.Keep --export pick=Api.Pick --export swapped=Api.Swapped --export head_byte=Api.HeadByte --export head_char=Api.HeadChar --timings (Join-Path $genericOutput "sharpest-o$genericLevel.json")
        if ($LASTEXITCODE -ne 0) { throw 'Sharpest 泛型库构建失败。' }
        rustc benchmarks/generic-methods/reference.rs --edition=2024 --crate-type=cdylib -C "opt-level=$genericLevel" -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,obj,llvm-ir,asm --crate-name "rust_o$genericLevel" --out-dir $genericOutput
        if ($LASTEXITCODE -ne 0) { throw 'Rust 泛型库构建失败。' }
        dotnet benchmarks/generic-methods/bin/Release/net10.0/Host.dll $genericSharpest $genericRust | Set-Content -LiteralPath (Join-Path $genericOutput "outputs-o$genericLevel.json")
        if ($LASTEXITCODE -ne 0) { throw '泛型输出对照失败。' }
    }
}
finally { Pop-Location }
