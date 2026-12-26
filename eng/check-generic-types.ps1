param([string]$OutputDirectory = 'artifacts/generic-types')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $genericTypeOutput = [IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $genericTypeOutput) { throw "使用全新输出目录，避免覆盖已有证据：$genericTypeOutput" }
    New-Item -ItemType Directory -Path $genericTypeOutput | Out-Null
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet restore benchmarks/generic-types/Host.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
    dotnet build benchmarks/generic-types/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll layout benchmarks/generic-types/Kernels.sp benchmarks/generic-types/Layout.sp | Set-Content -LiteralPath (Join-Path $genericTypeOutput 'sharpest-layout.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 布局探针失败。' }
    rustc --version --verbose | Set-Content -LiteralPath (Join-Path $genericTypeOutput 'rust-version.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 工具链不可用。' }
    foreach ($genericTypeLevel in @(0, 2)) {
        $genericTypeProfile = if ($genericTypeLevel -eq 0) { 'dev' } else { 'release' }
        $genericTypeSharpest = Join-Path $genericTypeOutput "sharpest-o$genericTypeLevel.dll"
        $genericTypeRust = Join-Path $genericTypeOutput "rust_o$genericTypeLevel.dll"
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/generic-types/Kernels.sp --profile $genericTypeProfile -o $genericTypeSharpest --export choose_pair=Api.Select --export pack=Api.Pack --export replace=Api.Replace --timings (Join-Path $genericTypeOutput "sharpest-o$genericTypeLevel.json")
        if ($LASTEXITCODE -ne 0) { throw 'Sharpest 泛型类型库构建失败。' }
        rustc benchmarks/generic-types/reference.rs --edition=2024 --crate-type=cdylib -C "opt-level=$genericTypeLevel" -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,obj,llvm-ir,asm --crate-name "rust_o$genericTypeLevel" --out-dir $genericTypeOutput
        if ($LASTEXITCODE -ne 0) { throw 'Rust 泛型类型库构建失败。' }
        dotnet benchmarks/generic-types/bin/Release/net10.0/Host.dll $genericTypeSharpest $genericTypeRust | Set-Content -LiteralPath (Join-Path $genericTypeOutput "outputs-o$genericTypeLevel.json")
        if ($LASTEXITCODE -ne 0) { throw '泛型类型输出对照失败。' }
    }
    rustc benchmarks/generic-types/reference.rs --edition=2024 --cfg layout_probe -C opt-level=2 -C panic=abort -o (Join-Path $genericTypeOutput 'layout.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局探针构建失败。' }
    & (Join-Path $genericTypeOutput 'layout.exe') | Set-Content -LiteralPath (Join-Path $genericTypeOutput 'rust-layout.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局探针失败。' }
}
finally { Pop-Location }
