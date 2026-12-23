param(
    [ValidateRange(1, 100)][int]$Processes = 7,
    [string]$OutputDirectory = "benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-steady-state-win-x64"
)

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root = Get-Location
    if (($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or
        $env:SHARPEST_TARGET_FEATURES -or
        ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) {
        throw 'Rust 主对照批次固定 x86-64、空额外特性和 O2；请先清除不匹配的 Sharpest 实验覆盖。'
    }
    $output = Join-Path $root $OutputDirectory
    $nativeDirectory = Join-Path $root "artifacts/steady-state/$(Split-Path -Leaf $output)"
    foreach ($directory in @($output, $nativeDirectory)) {
        if ((Test-Path -LiteralPath $directory) -and (Get-ChildItem -LiteralPath $directory -Force | Select-Object -First 1)) {
            throw "结果目录已有内容，请选择新的 OutputDirectory 以保留历史证据：$directory"
        }
    }
    New-Item -ItemType Directory -Force -Path $nativeDirectory | Out-Null
    New-Item -ItemType Directory -Force -Path $output | Out-Null

    dotnet restore benchmarks/steady-state/host/Host.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '稳态基准宿主还原失败。' }
    dotnet restore benchmarks/steady-state/aot/NativeAot.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'NativeAOT 基准还原失败。' }
    dotnet build src/Sharpest.Cli -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest CLI 构建失败。' }

    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/steady-state/Kernels.sp --export integer=Sharpest.Benchmarks.Kernels.Integer --export structs=Sharpest.Benchmarks.Kernels.Struct --profile release -o "$nativeDirectory/sharpest.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 稳态库构建失败。' }

    dotnet publish benchmarks/steady-state/aot/NativeAot.csproj -c Release -o "$nativeDirectory/nativeaot" --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'NativeAOT 稳态库构建失败。' }
    Copy-Item -LiteralPath "$nativeDirectory/nativeaot/NativeAot.dll" -Destination "$nativeDirectory/NativeAot.dll" -Force

    $rustVersion = rustc -vV
    if ($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') {
        throw '本批稳态基准固定使用 Rust 1.98.1。'
    }
    rustc benchmarks/steady-state/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $nativeDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Rust 稳态库构建失败。' }
    & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $nativeDirectory
    rustc benchmarks/steady-state/layout/main.rs --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 -o "$nativeDirectory/layout-probe.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局探针构建失败。' }
    & "$nativeDirectory/layout-probe.exe" | Set-Content -LiteralPath "$nativeDirectory/codegen/rust.layout.txt" -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw 'Rust 布局探针执行失败。' }
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll layout benchmarks/steady-state/Kernels.sp benchmarks/steady-state/layout/Program.sp | Set-Content -LiteralPath "$nativeDirectory/codegen/sharpest.layout.txt" -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 布局报告失败。' }

    dotnet build benchmarks/steady-state/host/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '稳态基准宿主构建失败。' }

    $hostDll = Join-Path $root 'benchmarks/steady-state/host/bin/Release/net10.0/win-x64/Host.dll'
    $suite = Join-Path $root 'benchmarks/steady-state/suite.json'
    $suiteDefinition = Get-Content -LiteralPath $suite -Raw | ConvertFrom-Json
    for ($processIndex = 0; $processIndex -lt $Processes; $processIndex++) {
        $resultPath = Join-Path $output "result-$processIndex.json"
        dotnet $hostDll $suite $nativeDirectory $processIndex $resultPath
        if ($LASTEXITCODE -ne 0) { throw "稳态基准进程失败：$processIndex" }
    }

    $analysis = & "$PSScriptRoot/analyze-steady-state.ps1" -InputDirectory $output -SuitePath $suite
    $summary = [ordered]@{
        RecordedAt = (Get-Date).ToString('o')
        Host = [ordered]@{
            OS = [Runtime.InteropServices.RuntimeInformation]::OSDescription
            Architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
            DotnetSdk = (dotnet --version)
            Rust = $rustVersion
            SharpestLlvm = '20.1.2'
            CPU = @(Get-CimInstance Win32_Processor | Select-Object Name, NumberOfCores, NumberOfLogicalProcessors)
            PowerScheme = (powercfg /getactivescheme)
        }
        Suite = $suiteDefinition
        ActualProcesses = $Processes
        NativeDirectory = [string]$nativeDirectory
        CompilerSettings = @{
            TargetTriple = 'x86_64-pc-windows-msvc'
            SharpestCodegenLevel = 'Default (LLVM level 2); IR pipeline default<O2>'
            RustOptLevel = 2
            RustPanic = 'abort'
            RustEmit = 'link,llvm-ir,asm from one rustc invocation'
            TargetCpu = if ($env:SHARPEST_TARGET_CPU) { $env:SHARPEST_TARGET_CPU } else { 'x86-64' }
            TargetFeatures = [string]$env:SHARPEST_TARGET_FEATURES
            LlvmPasses = if ($env:SHARPEST_LLVM_PASSES) { $env:SHARPEST_LLVM_PASSES } else { 'default<O2>' }
        }
        PrimaryBaseline = 'Rust'
        SupplementalBaselines = @('JIT', 'NativeAOT')
        Performance = $analysis
        SourceHashes = @{
            Kernels = (Get-FileHash benchmarks/steady-state/Kernels.sp -Algorithm SHA256).Hash
            Rust = (Get-FileHash benchmarks/steady-state/main.rs -Algorithm SHA256).Hash
            Suite = (Get-FileHash benchmarks/steady-state/suite.json -Algorithm SHA256).Hash
            Host = (Get-FileHash benchmarks/steady-state/host/Program.cs -Algorithm SHA256).Hash
            Script = (Get-FileHash $PSCommandPath -Algorithm SHA256).Hash
            Emitter = (Get-FileHash src/Sharpest.Compiler/LlvmEmitter.cs -Algorithm SHA256).Hash
            Frontend = (Get-FileHash src/Sharpest.Compiler/Frontend.cs -Algorithm SHA256).Hash
            Hir = (Get-FileHash src/Sharpest.Compiler/Hir.cs -Algorithm SHA256).Hash
            Lowering = (Get-FileHash src/Sharpest.Compiler/Lir.cs -Algorithm SHA256).Hash
            DefiniteAssignment = (Get-FileHash src/Sharpest.Compiler/DefiniteAssignment.cs -Algorithm SHA256).Hash
            TypeLayout = (Get-FileHash src/Sharpest.Compiler/Types.cs -Algorithm SHA256).Hash
            NativeLlvm = (Get-FileHash src/Sharpest.Compiler/NativeLlvm.cs -Algorithm SHA256).Hash
            RangeAnalysis = (Get-FileHash src/Sharpest.Compiler/RangeAnalysis.cs -Algorithm SHA256).Hash
            Analysis = (Get-FileHash "$PSScriptRoot/analyze-steady-state.ps1" -Algorithm SHA256).Hash
            Inspection = (Get-FileHash "$PSScriptRoot/inspect-codegen.ps1" -Algorithm SHA256).Hash
            RustLayoutProbe = (Get-FileHash benchmarks/steady-state/layout/main.rs -Algorithm SHA256).Hash
            SharpestLayoutEntry = (Get-FileHash benchmarks/steady-state/layout/Program.sp -Algorithm SHA256).Hash
        }
        BinaryHashes = @{
            Compiler = (Get-FileHash src/Sharpest.Cli/bin/Release/net10.0/Sharpest.Compiler.dll -Algorithm SHA256).Hash
            Host = (Get-FileHash $hostDll -Algorithm SHA256).Hash
            Sharpest = (Get-FileHash "$nativeDirectory/sharpest.dll" -Algorithm SHA256).Hash
            LlvmIr = (Get-FileHash "$nativeDirectory/sharpest.ll" -Algorithm SHA256).Hash
            CodegenIr = (Get-FileHash "$nativeDirectory/sharpest.codegen.ll" -Algorithm SHA256).Hash
            RustLlvmIr = (Get-FileHash "$nativeDirectory/rust.ll" -Algorithm SHA256).Hash
            RustAssembly = (Get-FileHash "$nativeDirectory/rust.s" -Algorithm SHA256).Hash
            NativeAot = (Get-FileHash "$nativeDirectory/NativeAot.dll" -Algorithm SHA256).Hash
            Rust = (Get-FileHash "$nativeDirectory/rust.dll" -Algorithm SHA256).Hash
        }
        Cases = $analysis.Cases
        Notes = @(
            '该批仅覆盖无堆分配的数值和 Copy struct 内核；整体性能验收仍未完成。',
            '内核计时发生在预热后的同一宿主进程内；JIT 是直接托管调用，原生实现通过 C ABI 委托调用，边界成本已包含在原生样本中。',
            '宿主分配和 GC 计数只描述 JIT 宿主进程，不能当作 NativeAOT 或 Sharpest 的堆统计。',
            'Rust 是性能、内存和代码生成的主对照；.NET JIT/NativeAOT 仅为补充比较，分别控制主/补充统计家族。',
            'Rust 全部案例与几何均值作 Bonferroni 校正；不足 7 进程仅作 smoke，完整性能与内存验收均未完成。',
            'Rust 和 Sharpest 使用同一目标和名义 O2；LLVM 版本、前端和后端成本模型仍有差异，具体代码生成配置已记录。',
            "构建输出保留在 $nativeDirectory；原始样本保留在本目录。未控制 CPU 温度、频率和后台负载。"
        )
    }
    $summary | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $output 'summary.json') -Encoding utf8
    $analysis.Cases | Select-Object Case, SharpestMedianMs, RustMedianMs, SharpestOverRustMedian, RustCaseReviewRequired | Format-Table -AutoSize
    $analysis.RustAggregate | Format-List
    Write-Output "稳态原始结果：$output"
}
finally { Pop-Location }


