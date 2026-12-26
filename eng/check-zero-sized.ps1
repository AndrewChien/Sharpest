param([string]$OutputDirectory = 'artifacts/zero-sized')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $zeroOutput = [IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $zeroOutput) { throw "输出目录已存在：$zeroOutput" }
    New-Item -ItemType Directory -Path $zeroOutput | Out-Null
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet restore benchmarks/zero-sized/Host.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
    dotnet build benchmarks/zero-sized/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    $zeroSources = @('benchmarks/zero-sized/Kernels.sp')
    $zeroHost = 'benchmarks/zero-sized/bin/Release/net10.0/Host.dll'
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll layout @zeroSources benchmarks/zero-sized/Layout.sp | Set-Content -LiteralPath (Join-Path $zeroOutput 'sharpest-layout.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 布局失败。' }
    rustc --version --verbose | Set-Content -LiteralPath (Join-Path $zeroOutput 'rust-version.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 工具链不可用。' }
    foreach ($zeroLevel in @(0, 2)) {
        $zeroProfile = if ($zeroLevel -eq 0) { 'dev' } else { 'release' }
        $zeroSharpest = Join-Path $zeroOutput "sharpest-o$zeroLevel.dll"
        $zeroRust = Join-Path $zeroOutput "rust_o$zeroLevel.dll"
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library @zeroSources --profile $zeroProfile -o $zeroSharpest --export run=ZeroSized.Run --export grow=ZeroSized.Grow --export buffer=ZeroSized.Buffer
        if ($LASTEXITCODE -ne 0) { throw 'Sharpest 零大小集合库构建失败。' }
        rustc benchmarks/zero-sized/reference.rs --edition=2024 --crate-type=cdylib -C "opt-level=$zeroLevel" -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,obj,llvm-ir,asm --crate-name "rust_o$zeroLevel" --out-dir $zeroOutput
        if ($LASTEXITCODE -ne 0) { throw 'Rust 零大小集合库构建失败。' }
        foreach ($zeroLibrary in @($zeroSharpest, $zeroRust)) {
            $zeroName = [IO.Path]::GetFileNameWithoutExtension($zeroLibrary)
            dotnet $zeroHost $zeroLibrary | Set-Content -LiteralPath (Join-Path $zeroOutput "$zeroName-outputs.json")
            if ($LASTEXITCODE -ne 0) { throw '零大小集合输出或实际堆观察失败。' }
        }
    }
    rustc benchmarks/zero-sized/reference.rs --edition=2024 --cfg layout_probe -C opt-level=2 -C panic=abort -o (Join-Path $zeroOutput 'layout.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局程序构建失败。' }
    & (Join-Path $zeroOutput 'layout.exe') | Set-Content -LiteralPath (Join-Path $zeroOutput 'rust-layout.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局程序失败。' }
}
finally { Pop-Location }
