param([string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-borrow-projection-win-x64")
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64' -or
       $env:SHARPEST_TARGET_FEATURES -or $env:SHARPEST_LLVM_PASSES) { throw '本实验固定默认 x86-64/O2。' }
    $root=(Get-Location).Path
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw "证据目录已存在：$output" }
    New-Item -ItemType Directory -Path $output | Out-Null
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    $rustVersion=rustc -vV
    if($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '本实验固定 Rust 1.98.1。' }
    Add-Type -Path benchmarks/borrow-projection/Probe.cs
    $outputs=@()
    foreach($profile in @('dev','release')) {
        $native="$output/native/$profile"
        New-Item -ItemType Directory -Path $native | Out-Null
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/borrow-projection/Kernels.sp --export fields=Sharpest.BorrowProjection.Kernels.Fields --export rebuild=Sharpest.BorrowProjection.Kernels.Rebuild --profile $profile -o "$native/sharpest.dll"
        if($LASTEXITCODE -ne 0) { throw "Sharpest $profile 构建失败。" }
        $optimization=if($profile -eq 'release') { '2' } else { '0' }
        rustc benchmarks/borrow-projection/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C "opt-level=$optimization" -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $native
        if($LASTEXITCODE -ne 0) { throw "Rust $profile 构建失败。" }
        & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $native
        $outputs += [BorrowProjectionProbe]::Run("$native/sharpest.dll","$native/rust.dll",$profile)
    }
    $outputs | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/outputs.json" -Encoding utf8
    $sources=@('benchmarks/borrow-projection/Kernels.sp','benchmarks/borrow-projection/main.rs','benchmarks/borrow-projection/Probe.cs',
        'eng/borrow-projection-codegen.ps1','eng/verify-borrow-projection.py','eng/verify-ref-local-codegen.py','eng/inspect-codegen.ps1',
        'Directory.Build.props','global.json') +
        @(Get-ChildItem src/Sharpest.Compiler/*.cs,src/Sharpest.Ownership/*.cs,src/*/*.csproj,src/*/packages.lock.json,src/Sharpest.Cli/Program.cs |
            ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) })
    $hashes=[ordered]@{}
    foreach($source in $sources) {
        $source=$source.Replace('\','/')
        $snapshot=Join-Path $output "sources/$source"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $source -Destination $snapshot
        $hashes["sources/$source"]=(Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash
    }
    foreach($file in @(Get-ChildItem "$output/native" -Recurse -File) + @(Get-Item "$output/outputs.json")) {
        $hashes[[IO.Path]::GetRelativePath($output,$file.FullName).Replace('\','/')]=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;ParentCommit=(git rev-parse HEAD);
        Target='x86_64-pc-windows-msvc';CPU='x86-64';SharpestLLVM='20.1.2';RustVersion=$rustVersion;
        Settings='dev O0, release O2; no LTO/PGO; correctness/code generation only';SHA256=$hashes} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$output/provenance.json" -Encoding utf8
    py -X utf8 "$PSScriptRoot/verify-borrow-projection.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '独立输出/来源核验失败。' }
} finally { Pop-Location }
