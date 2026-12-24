param([string]$OutputDirectory = "benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-variants-win-x64")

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
    $native = Join-Path $root "artifacts/variants/$(Split-Path -Leaf $output)"
    foreach ($directory in @($output, $native)) {
        if (Test-Path -LiteralPath $directory) { throw "证据目录已存在：$directory" }
        New-Item -ItemType Directory -Path $directory | Out-Null
    }
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    $source = 'benchmarks/variants/Kernels.sp'
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library $source --export scalar=Sharpest.Variants.Kernels.Scalar --export fields=Sharpest.Variants.Kernels.Fields --export owned=Sharpest.Variants.Kernels.Owned --export niche=Sharpest.Variants.Kernels.Niche --export both=Sharpest.Variants.Kernels.Both --export boolean=Sharpest.Variants.Kernels.Boolean --export embedded=Sharpest.Variants.Kernels.Embedded --profile release -o "$native/sharpest.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 库构建失败。' }
    $rustVersion = rustc -vV
    if ($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '本实验固定 Rust 1.98.1。' }
    rustc benchmarks/variants/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $native
    if ($LASTEXITCODE -ne 0) { throw 'Rust 库构建失败。' }
    & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $native
    # Include every layout-only type in a real O0 module so NativeLlvm validates
    # its actual LLVM representation before optimization can erase the type.
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library $source benchmarks/variants/Layout.sp --export scalar=Sharpest.Variants.Kernels.Scalar --profile dev -o "$native/layout-validation.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest LLVM 布局核对失败。' }
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll layout $source benchmarks/variants/Layout.sp | Set-Content -LiteralPath "$native/codegen/sharpest.layout.txt" -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 布局检查失败。' }
    rustc benchmarks/variants/main.rs --crate-name layout_probe --crate-type bin --cfg layout_probe --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 -o "$native/layout.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局构建失败。' }
    & "$native/layout.exe" | Set-Content -LiteralPath "$native/codegen/rust.layout.txt" -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局执行失败。' }
    Add-Type -Path benchmarks/variants/Probe.cs
    $outputs = [VariantProbe]::Run("$native/sharpest.dll", "$native/rust.dll")
    $outputs | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/outputs.json" -Encoding utf8
    $hashes = [ordered]@{}
    $sources = @($source, 'benchmarks/variants/main.rs', 'benchmarks/variants/Probe.cs', 'benchmarks/variants/Layout.sp',
        'eng/variant-codegen.ps1', 'eng/inspect-codegen.ps1', 'eng/verify-variant-codegen.py',
        'src/Sharpest.Cli/Program.cs', 'Directory.Build.props', 'global.json') +
        @(Get-ChildItem src/Sharpest.Compiler/*.cs, src/Sharpest.Ownership/*.cs, src/*/*.csproj, src/*/packages.lock.json |
            ForEach-Object { [IO.Path]::GetRelativePath($root, $_.FullName) })
    foreach ($path in $sources) {
        $snapshot = Join-Path $output "sources/$path"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $path -Destination $snapshot
        $hashes[$path] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    }
    foreach ($file in @(Get-ChildItem -LiteralPath $native -File) + @(Get-ChildItem -LiteralPath "$native/codegen" -File)) {
        $snapshot = Join-Path $output ("native/" + [IO.Path]::GetRelativePath($native, $file.FullName))
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $snapshot
        $hashes["native/" + [IO.Path]::GetRelativePath($native, $file.FullName)] = (Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash
    }
    $hashes['outputs.json'] = (Get-FileHash -LiteralPath "$output/outputs.json" -Algorithm SHA256).Hash
    [ordered]@{ RecordedAt=(Get-Date).ToString('o'); PrimaryBaseline='Rust'; FullAcceptance=$false;
        Scope='Option/Result correctness, layouts and Rust code generation only; no timing or process-memory claim';
        NativeDirectory=$native; ValidatedOutputs=$outputs.Count; RustVersion=$rustVersion;
        Settings=@{ Target='x86_64-pc-windows-msvc'; CPU='x86-64'; SharpestLLVM='20.1.2';
            Sharpest='default<O2>, codegen Default (2)'; RustOptions='opt-level=2, panic=abort, no LTO/PGO' };
        SHA256=$hashes } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$output/summary.json" -Encoding utf8
    Write-Output "Option/Result / Rust：$($outputs.Count) 个输出已核对，证据：$output"
}
finally { Pop-Location }
