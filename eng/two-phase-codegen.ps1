param([string]$OutputDirectory = "benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-two-phase-borrows-win-x64")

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
    $native = Join-Path $root "artifacts/two-phase-borrows/$(Split-Path -Leaf $output)"
    foreach ($directory in @($output, $native)) {
        if (Test-Path -LiteralPath $directory) { throw "证据目录已存在：$directory" }
        New-Item -ItemType Directory -Path $directory | Out-Null
    }
    dotnet restore src/Sharpest.Cli --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'CLI 还原失败。' }
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    $source = 'benchmarks/two-phase-borrows/Kernels.sp'
    $explicitSource = Get-Content -LiteralPath $source -Raw
    foreach ($kind in @('Int', 'Point', 'Node')) {
        $expression = if ($kind -eq 'Int') { '(ReadInt(in value)*17+i)&65535' } else { "(Read$kind(in value)+i)&65535" }
        $before = "Set$kind(ref value,$expression);"
        if (!$explicitSource.Contains($before)) { throw "缺少待展开的调用：$before" }
        $explicitSource = $explicitSource.Replace($before, "int next=$expression; Set$kind(ref value,next);")
    }
    $explicitPath = Join-Path $native 'explicit.sp'
    $explicitSource | Set-Content -LiteralPath $explicitPath -Encoding utf8
    $exports = @('--export', 'scalar=Sharpest.TwoPhaseBorrows.Kernels.Scalar',
        '--export', 'copy=Sharpest.TwoPhaseBorrows.Kernels.Copy', '--export', 'owned=Sharpest.TwoPhaseBorrows.Kernels.Owned')
    foreach ($variant in @(@{ Source=$source; Name='sharpest' }, @{ Source=$explicitPath; Name='explicit' })) {
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library $variant.Source @exports --profile release -o "$native/$($variant.Name).dll"
        if ($LASTEXITCODE -ne 0) { throw "Sharpest 库构建失败：$($variant.Name)" }
    }
    $rustVersion = rustc -vV
    if ($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '本实验固定 Rust 1.98.1。' }
    rustc benchmarks/two-phase-borrows/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $native
    if ($LASTEXITCODE -ne 0) { throw 'Rust 库构建失败。' }
    & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $native
    $dumper = (Get-Content -LiteralPath "$native/codegen/manifest.json" -Raw | ConvertFrom-Json).Dumper
    & $dumper /nologo /disasm:nobytes "$native/explicit.dll" | Set-Content -LiteralPath "$native/codegen/explicit.disasm.txt" -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw '显式快照反汇编失败。' }
    & $dumper /nologo /headers /exports /imports /pdata "$native/explicit.dll" | Set-Content -LiteralPath "$native/codegen/explicit.pe.txt" -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw '显式快照 PE 读取失败。' }
    Add-Type -Path benchmarks/two-phase-borrows/Probe.cs
    $outputs = [TwoPhaseCodegenProbe]::Run("$native/sharpest.dll", "$native/explicit.dll", "$native/rust.dll")
    $outputs | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/outputs.json" -Encoding utf8
    $hashes = [ordered]@{}
    $sources = @($source, 'benchmarks/two-phase-borrows/main.rs', 'benchmarks/two-phase-borrows/Probe.cs',
        'eng/two-phase-codegen.ps1', 'eng/inspect-codegen.ps1', 'eng/verify-two-phase-codegen.py',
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
        $hashes[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    $hashes['outputs.json'] = (Get-FileHash -LiteralPath "$output/outputs.json" -Algorithm SHA256).Hash
    [ordered]@{ RecordedAt=(Get-Date).ToString('o'); PrimaryBaseline='Rust'; FullAcceptance=$false;
        Scope='two-phase ref code generation and correctness only; no timing or process-memory claim';
        NativeDirectory=$native; ValidatedOutputs=$outputs.Count; RustVersion=$rustVersion;
        Settings=@{ Target='x86_64-pc-windows-msvc'; CPU='x86-64'; SharpestLLVM='20.1.2';
            Sharpest='default<O2>, codegen Default (2)'; RustOptions='opt-level=2, panic=abort, no LTO/PGO' };
        SHA256=$hashes } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$output/summary.json" -Encoding utf8
    Write-Output "两阶段 ref / 显式快照 / Rust：$($outputs.Count) 个输出已核对，证据：$output"
}
finally { Pop-Location }
