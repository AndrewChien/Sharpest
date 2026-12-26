param([string]$OutputDirectory = 'artifacts/csv-entity-mapping')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $mappingOutput = [IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $mappingOutput) { throw "输出目录已存在：$mappingOutput" }
    New-Item -ItemType Directory -Path $mappingOutput | Out-Null
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet restore benchmarks/csv-entity-mapping/Host.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
    dotnet build benchmarks/csv-entity-mapping/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    $mappingSources = @('benchmarks/csv-entity-mapping/Kernels.sp', 'modules/TinyCsvParser/CsvEntityMapping.sp', 'modules/TinyCsvParser/CsvFieldMapping.sp', 'modules/TinyCsvParser/CsvFieldConverters.sp', 'modules/TinyCsvParser/CsvRow.sp', 'modules/TinyCsvParser/CsvOptions.sp', 'modules/TinyCsvParser/CsvFieldRange.sp', 'lib/Sharpest.Text/Utf16Parser.sp', 'lib/Sharpest.Text/Utf16String.sp')
    $mappingHost = 'benchmarks/csv-entity-mapping/bin/Release/net10.0/Host.dll'
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll layout @mappingSources benchmarks/csv-entity-mapping/Layout.sp | Set-Content -LiteralPath (Join-Path $mappingOutput 'sharpest-layout.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 布局失败。' }
    rustc --version --verbose | Set-Content -LiteralPath (Join-Path $mappingOutput 'rust-version.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 工具链不可用。' }
    dotnet $mappingHost csharp (Join-Path $mappingOutput 'csharp.jsonl.gz') | Set-Content -LiteralPath (Join-Path $mappingOutput 'csharp.json')
    if ($LASTEXITCODE -ne 0) { throw '共享 C# 源码对照失败。' }
    foreach ($mappingLevel in @(0, 2)) {
        $mappingProfile = if ($mappingLevel -eq 0) { 'dev' } else { 'release' }
        $mappingSharpest = Join-Path $mappingOutput "sharpest-o$mappingLevel.dll"
        $mappingRust = Join-Path $mappingOutput "rust_o$mappingLevel.dll"
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library @mappingSources --profile $mappingProfile -o $mappingSharpest --export map=EntityProbe.Map --export direct_map=EntityProbe.Direct --export buffer=EntityProbe.Buffer --export direct_buffer=EntityProbe.DirectBuffer
        if ($LASTEXITCODE -ne 0) { throw 'Sharpest 实体映射库构建失败。' }
        rustc benchmarks/csv-entity-mapping/reference.rs --edition=2024 --crate-type=cdylib -C "opt-level=$mappingLevel" -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,obj,llvm-ir,asm --crate-name "rust_o$mappingLevel" --out-dir $mappingOutput
        if ($LASTEXITCODE -ne 0) { throw 'Rust 实体映射库构建失败。' }
        foreach ($mappingLibrary in @($mappingSharpest, $mappingRust)) {
            $mappingName = [IO.Path]::GetFileNameWithoutExtension($mappingLibrary)
            dotnet $mappingHost $mappingLibrary (Join-Path $mappingOutput "$mappingName.jsonl.gz") | Set-Content -LiteralPath (Join-Path $mappingOutput "$mappingName.json")
            if ($LASTEXITCODE -ne 0) { throw '实体映射输出或堆观察失败。' }
        }
    }
    rustc benchmarks/csv-entity-mapping/reference.rs --edition=2024 --cfg layout_probe -C opt-level=2 -C panic=abort -o (Join-Path $mappingOutput 'layout.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局构建失败。' }
    & (Join-Path $mappingOutput 'layout.exe') | Set-Content -LiteralPath (Join-Path $mappingOutput 'rust-layout.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局程序失败。' }
}
finally { Pop-Location }
