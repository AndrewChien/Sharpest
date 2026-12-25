param([string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-conditional-views-win-x64")
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if($env:SHARPEST_TARGET_CPU -or $env:SHARPEST_TARGET_FEATURES -or $env:SHARPEST_LLVM_PASSES) { throw '本实验使用默认 x86-64/O2。' }
    $root=(Get-Location).Path
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw "证据目录已存在：$output" }
    New-Item -ItemType Directory -Path $output | Out-Null
    $rustVersion=rustc -vV
    if($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '本实验固定 Rust 1.98.1。' }
    Add-Type -Path benchmarks/conditional-views/Probe.cs
    $rows=@()
    foreach($profile in @('dev','release')) {
        $native="$output/native/$profile"
        New-Item -ItemType Directory -Path $native | Out-Null
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/conditional-views/Kernels.sp --export read=Sharpest.ConditionalViews.Kernels.Read --export mutate=Sharpest.ConditionalViews.Kernels.Mutate --export nested=Sharpest.ConditionalViews.Kernels.Nested --profile $profile -o "$native/sharpest.dll"
        if($LASTEXITCODE -ne 0) { throw "Sharpest $profile 构建失败。" }
        $optimization=if($profile -eq 'release') { '2' } else { '0' }
        rustc benchmarks/conditional-views/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C "opt-level=$optimization" -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $native
        if($LASTEXITCODE -ne 0) { throw "Rust $profile 构建失败。" }
        & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $native
        foreach($kind in @('Sharpest','Rust')) { $rows += [ConditionalViewProbe]::Run("$native/$($kind.ToLowerInvariant()).dll",$kind,$profile) }
    }
    $rows | ConvertTo-Json -Depth 4 | Set-Content "$output/outputs.json" -Encoding utf8
    $sources=@('benchmarks/conditional-views/Kernels.sp','benchmarks/conditional-views/main.rs','benchmarks/conditional-views/Probe.cs',
        'eng/conditional-view-codegen.ps1','eng/verify-conditional-views.py','eng/verify-ref-local-codegen.py','eng/inspect-codegen.ps1',
        'Directory.Build.props','global.json') + @(Get-ChildItem src/Sharpest.Compiler/*.cs,src/Sharpest.Ownership/*.cs,src/*/*.csproj,src/*/packages.lock.json,src/Sharpest.Cli/Program.cs |
            ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) })
    foreach($source in $sources) {
        $destination=Join-Path $output "sources/$source"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
        Copy-Item -LiteralPath $source -Destination $destination
    }
    $hashes=[ordered]@{}
    foreach($file in Get-ChildItem $output -Recurse -File) {
        $hashes[[IO.Path]::GetRelativePath($output,$file.FullName).Replace('\','/')]=(Get-FileHash $file.FullName -Algorithm SHA256).Hash
    }
    [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;ParentCommit=(git rev-parse HEAD);
        Target='x86_64-pc-windows-msvc';CPU='x86-64';SharpestLLVM='20.1.2';RustVersion=$rustVersion;
        Scope='Correctness and actual code generation only; no timing or process-memory claim';SHA256=$hashes} |
        ConvertTo-Json -Depth 6 | Set-Content "$output/provenance.json" -Encoding utf8
    py -X utf8 "$PSScriptRoot/verify-conditional-views.py" $output --save --check-damaged
    if($LASTEXITCODE -ne 0) { throw '独立输出、产物或损坏拒绝核验失败。' }
} finally { Pop-Location }
