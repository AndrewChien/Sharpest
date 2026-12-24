param([Parameter(Mandatory)][string]$InputDirectory,
      [string]$BeforeCompiler='benchmarks/results/2026-12-24-stack-probes-win-x64/verification/assemblies/Sharpest.Compiler.dll')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root=(Resolve-Path -LiteralPath $InputDirectory).Path
    $native=Join-Path $root 'recursive/native'
    if(Test-Path -LiteralPath $native) { throw '递归对照目录已存在。' }
    foreach($implementation in @('before','sharpest')) {
        $compiler=if($implementation -eq 'before') { $BeforeCompiler } else { 'src/Sharpest.Compiler/bin/Release/net10.0/Sharpest.Compiler.dll' }
        pwsh -NoProfile -File "$PSScriptRoot/build-variant-return-recursive.ps1" -Compiler $compiler -OutputPath "$native/$implementation.dll"
        if($LASTEXITCODE -ne 0) { throw "Sharpest 递归对照构建失败：$implementation" }
    }
    $version=rustc -vV
    if($LASTEXITCODE -ne 0 -or $version -notcontains 'release: 1.98.1') { throw '本实验固定 Rust 1.98.1。' }
    rustc benchmarks/variants/recursive.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $native
    if($LASTEXITCODE -ne 0) { throw 'Rust 递归对照构建失败。' }
    & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $native
    $inspection=Get-Content -LiteralPath "$native/codegen/manifest.json" -Raw | ConvertFrom-Json
    & $inspection.Dumper /nologo /disasm:nobytes "$native/before.dll" |
        Set-Content -LiteralPath "$native/codegen/before.disasm.txt" -Encoding utf8
    if($LASTEXITCODE -ne 0) { throw '父版本反汇编失败。' }
    Add-Type -Path benchmarks/variants/RecursiveProbe.cs
    [VariantReturnRecursiveProbe]::Run($native) | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$root/recursive/outputs.json" -Encoding utf8
    $version | Set-Content -LiteralPath "$root/recursive/rust-version.txt" -Encoding utf8
    py -X utf8 "$PSScriptRoot/verify-variant-return-recursive.py" $root --save
    if($LASTEXITCODE -ne 0) { throw '递归对照核验失败。' }
}
finally { Pop-Location }
