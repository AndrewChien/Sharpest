param([string]$OutputDirectory = "benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-owned-objects-win-x64")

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
    $native = Join-Path $root "artifacts/owned-objects/$(Split-Path -Leaf $output)"
    foreach ($directory in @($output, $native)) {
        if ((Test-Path -LiteralPath $directory) -and (Get-ChildItem -LiteralPath $directory -Force | Select-Object -First 1)) {
            throw "结果目录已有内容，必须保留历史证据：$directory"
        }
        New-Item -ItemType Directory -Force -Path $directory | Out-Null
    }
    dotnet restore src/Sharpest.Cli --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'CLI 还原失败。' }
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/owned-objects/Kernels.cs --export owned=Sharpest.OwnedObjects.Kernels.Owned --export borrowed=Sharpest.OwnedObjects.Kernels.Borrowed --export nested=Sharpest.OwnedObjects.Kernels.Nested --export inline_owned=Sharpest.OwnedObjects.Kernels.InlineOwned --export partial_owned=Sharpest.OwnedObjects.Kernels.PartialOwned --export transfer_owned=Sharpest.OwnedObjects.Kernels.TransferOwned --profile release -o "$native/sharpest.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 对象库构建失败。' }
    $rustVersion = rustc -vV
    if ($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '本实验固定 Rust 1.98.1。' }
    rustc benchmarks/owned-objects/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $native
    if ($LASTEXITCODE -ne 0) { throw 'Rust 对象库构建失败。' }
    & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $native
    rustc benchmarks/owned-objects/layout/main.rs --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 -o "$native/layout-probe.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局探针构建失败。' }
    & "$native/layout-probe.exe" | Set-Content -LiteralPath "$native/codegen/rust.layout.txt" -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局探针执行失败。' }
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll layout benchmarks/owned-objects/Kernels.cs benchmarks/owned-objects/layout/Program.cs | Set-Content -LiteralPath "$native/codegen/sharpest.layout.txt" -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 布局报告失败。' }
    Add-Type -Path benchmarks/owned-objects/Probe.cs
    $probe = [OwnedObjectProbe]::Run("$native/sharpest.dll", "$native/rust.dll")
    $borrowedProbe = [OwnedObjectProbe]::RunBorrowed("$native/sharpest.dll", "$native/rust.dll")
    $nestedProbe = [OwnedObjectProbe]::RunNested("$native/sharpest.dll", "$native/rust.dll")
    $inlineProbe = [OwnedObjectProbe]::RunInlineOwned("$native/sharpest.dll", "$native/rust.dll")
    $partialProbe = [OwnedObjectProbe]::RunPartialOwned("$native/sharpest.dll", "$native/rust.dll")
    $transferProbe = [OwnedObjectProbe]::RunTransferOwned("$native/sharpest.dll", "$native/rust.dll")
    $hashes = [ordered]@{}
    $sourceFiles = @(
        'benchmarks/owned-objects/Kernels.cs', 'benchmarks/owned-objects/main.rs',
        'benchmarks/owned-objects/Probe.cs', 'benchmarks/owned-objects/layout/Program.cs',
        'benchmarks/owned-objects/layout/main.rs', 'eng/owned-objects.ps1', 'eng/inspect-codegen.ps1',
        'src/Sharpest.Cli/Program.cs', 'src/Sharpest.Cli/Sharpest.Cli.csproj', 'src/Sharpest.Cli/packages.lock.json',
        'src/Sharpest.Compiler/Sharpest.Compiler.csproj', 'src/Sharpest.Compiler/packages.lock.json',
        'src/Sharpest.Ownership/Sharpest.Ownership.csproj', 'src/Sharpest.Ownership/packages.lock.json',
        'Directory.Build.props', 'global.json'
    ) + @(Get-ChildItem src/Sharpest.Compiler/*.cs, src/Sharpest.Ownership/*.cs | ForEach-Object { [IO.Path]::GetRelativePath($root, $_.FullName) })
    foreach ($source in $sourceFiles) {
        $hashes[$source] = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
        $snapshot = Join-Path $output "sources/$source"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $source -Destination $snapshot
    }
    foreach ($file in @(Get-ChildItem -LiteralPath $native -File) + @(Get-ChildItem -LiteralPath "$native/codegen" -File)) {
        $hashes[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    $medians = [ordered]@{}
    $borrowedMedians = [ordered]@{}
    $nestedMedians = [ordered]@{}
    $inlineMedians = [ordered]@{}
    $partialMedians = [ordered]@{}
    $transferMedians = [ordered]@{}
    foreach ($implementation in @('Sharpest', 'Rust')) {
        $values = @($probe.Samples | Where-Object Implementation -eq $implementation | Sort-Object ElapsedMs)
        $medians[$implementation] = $values[[int][Math]::Floor($values.Count / 2)].ElapsedMs
        $borrowedValues = @($borrowedProbe.Samples | Where-Object Implementation -eq $implementation | Sort-Object ElapsedMs)
        $borrowedMedians[$implementation] = $borrowedValues[[int][Math]::Floor($borrowedValues.Count / 2)].ElapsedMs
        $nestedValues = @($nestedProbe.Samples | Where-Object Implementation -eq $implementation | Sort-Object ElapsedMs)
        $nestedMedians[$implementation] = $nestedValues[[int][Math]::Floor($nestedValues.Count / 2)].ElapsedMs
        $inlineValues = @($inlineProbe.Samples | Where-Object Implementation -eq $implementation | Sort-Object ElapsedMs)
        $inlineMedians[$implementation] = $inlineValues[[int][Math]::Floor($inlineValues.Count / 2)].ElapsedMs
        $partialValues = @($partialProbe.Samples | Where-Object Implementation -eq $implementation | Sort-Object ElapsedMs)
        $partialMedians[$implementation] = $partialValues[[int][Math]::Floor($partialValues.Count / 2)].ElapsedMs
        $transferValues = @($transferProbe.Samples | Where-Object Implementation -eq $implementation | Sort-Object ElapsedMs)
        $transferMedians[$implementation] = $transferValues[[int][Math]::Floor($transferValues.Count / 2)].ElapsedMs
    }
    [ordered]@{
        RecordedAt = (Get-Date).ToString('o')
        Scope = 'owned-object correctness / layout / codegen; single-process timing smoke'
        PrimaryBaseline = 'Rust'
        FullAcceptance = $false
        NativeDirectory = $native
        Settings = @{ Target = 'x86_64-pc-windows-msvc'; CPU = 'x86-64'; SharpestLLVM = '20.1.2'; Sharpest = 'default<O2>, codegen Default (2)'; Rust = $rustVersion; RustOptions = 'opt-level=2, panic=abort, no LTO/PGO' }
        Probe = $probe
        MediansMs = $medians
        SharpestOverRustMedian = $medians.Sharpest / $medians.Rust
        Borrowed = @{ Probe=$borrowedProbe; MediansMs=$borrowedMedians; SharpestOverRustMedian=$borrowedMedians.Sharpest/$borrowedMedians.Rust }
        Nested = @{ Probe=$nestedProbe; MediansMs=$nestedMedians; SharpestOverRustMedian=$nestedMedians.Sharpest/$nestedMedians.Rust }
        InlineOwned = @{ Probe=$inlineProbe; MediansMs=$inlineMedians; SharpestOverRustMedian=$inlineMedians.Sharpest/$inlineMedians.Rust }
        PartialOwned = @{ Probe=$partialProbe; MediansMs=$partialMedians; SharpestOverRustMedian=$partialMedians.Sharpest/$partialMedians.Rust }
        TransferOwned = @{ Probe=$transferProbe; MediansMs=$transferMedians; SharpestOverRustMedian=$transferMedians.Sharpest/$transferMedians.Rust }
        SHA256 = $hashes
        Notes = @(
            '双方均允许消除可证明不需要的堆分配；没有仅给 Rust 添加 black_box 或强制分配。',
            '布局来自引用受测类型的探针；观察机器码与优化后 IR 中实际保留的分配，不能从源码 new/Box 次数推断运行分配数。',
            '计时为一个 PowerShell 宿主内的随机交错 15 对样本，含原生委托边界；仅 smoke，无跨进程区间和最终性能结论。',
            '不计启动、构建或 oracle；没有测量独立进程 RSS、堆高水位、分配器元数据和完整依赖体积。',
            '原始样本、双方实测 DLL、反汇编、IR、布局、指纹和编译器源码快照保留。'
        )
    } | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath "$output/summary.json" -Encoding utf8
    Write-Output "已校验 $($probe.ValidatedOutputs) 个输出；Sharpest/Rust 中位比 $($medians.Sharpest / $medians.Rust)（仅 smoke）。"
    Write-Output "借用递归另校验 $($borrowedProbe.ValidatedOutputs) 个输出；Sharpest/Rust 中位比 $($borrowedMedians.Sharpest / $borrowedMedians.Rust)（仅 smoke）。"
    Write-Output "嵌套拥有字段另校验 $($nestedProbe.ValidatedOutputs) 个输出；Sharpest/Rust 中位比 $($nestedMedians.Sharpest / $nestedMedians.Rust)（仅 smoke）。"
    Write-Output "拥有型 struct 另校验 $($inlineProbe.ValidatedOutputs) 个输出；Sharpest/Rust 中位比 $($inlineMedians.Sharpest / $inlineMedians.Rust)（仅 smoke）。"
    Write-Output "字段移出另校验 $($partialProbe.ValidatedOutputs) 个输出；Sharpest/Rust 中位比 $($partialMedians.Sharpest / $partialMedians.Rust)（仅 smoke）。"
    Write-Output "字段转移赋值另校验 $($transferProbe.ValidatedOutputs) 个输出；Sharpest/Rust 中位比 $($transferMedians.Sharpest / $transferMedians.Rust)（仅 smoke）。"
    Write-Output "对象主对照证据：$output"
}
finally { Pop-Location }
