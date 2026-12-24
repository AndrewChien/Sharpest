param([string]$OutputDirectory="artifacts/variant-patterns/codegen")
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if(($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or
       $env:SHARPEST_TARGET_FEATURES -or
       ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) {
        throw '本实验固定 x86-64、空额外特性和 O2。'
    }
    $output=[IO.Path]::GetFullPath((Join-Path (Get-Location).Path $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
    New-Item -ItemType Directory -Path "$output/native" | Out-Null
    $compiler='src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll'
    dotnet $compiler build-library benchmarks/variant-patterns/Kernels.sp --export scalar=Sharpest.VariantPatterns.Kernels.Scalar --export fields=Sharpest.VariantPatterns.Kernels.Fields --export guarded=Sharpest.VariantPatterns.Kernels.Guarded --export retained=Sharpest.VariantPatterns.Kernels.Retained --profile release -o "$output/native/sharpest.dll"
    if($LASTEXITCODE -ne 0) { throw 'Sharpest 构建失败；请先构建 Release CLI。' }
    $version=rustc -vV
    if($LASTEXITCODE -ne 0 -or $version -notcontains 'release: 1.98.1') { throw '本实验固定 Rust 1.98.1。' }
    rustc benchmarks/variant-patterns/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir "$output/native"
    if($LASTEXITCODE -ne 0) { throw 'Rust 构建失败。' }
    & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory "$output/native"
    Add-Type -Path benchmarks/variant-patterns/Probe.cs
    $rows=[VariantPatternProbe]::Run("$output/native")
    $rows | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$output/outputs.json" -Encoding utf8
    [ordered]@{ RecordedAt=(Get-Date).ToString('o');ParentCommit=(git rev-parse HEAD);
        PrimaryBaseline='Rust';FullAcceptance=$false;ValidatedOutputs=$rows.Count;RustVersion=$version;
        CompilerSHA256=(Get-FileHash src/Sharpest.Cli/bin/Release/net10.0/Sharpest.Compiler.dll -Algorithm SHA256).Hash;
        Settings=@{ Target='x86_64-pc-windows-msvc';CPU='x86-64';SharpestLLVM='20.1.2';
            Sharpest='default<O2>, codegen Default (2)';Rust='opt-level=2, panic=abort, no LTO/PGO' };
        Scope='Option/Result payload patterns, readonly guards and retained allocations against Rust; no timing or process-memory claim' } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/build.json" -Encoding utf8
    Write-Output "variant patterns / Rust：$($rows.Count) 个边界输出已核对。"
}
finally { Pop-Location }
