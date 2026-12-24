param([string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-string-costs-win-x64",
      [string]$PreviousArchive='benchmarks/results/2026-12-24-memory-primitives-win-x64')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请等待测试或 Rust 编译结束后再计时。' }
    if(($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or $env:SHARPEST_TARGET_FEATURES -or
        ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) { throw '固定 x86-64、无额外特性及 O2。' }
    $root=(Get-Location).Path
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
    $archive=(Resolve-Path -LiteralPath $PreviousArchive).Path
    py -X utf8 "$archive/verify.py"
    if($LASTEXITCODE -ne 0) { throw '旧编译器归档复核失败。' }
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet build benchmarks/variant-patterns/host/Host.csproj -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    New-Item -ItemType Directory -Path "$output/native","$output/host","$output/process-sampling","$output/boundaries","$output/compilers" | Out-Null
    $baseline=Join-Path $root ('artifacts/string-costs-parent-'+[Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $baseline | Out-Null
    Copy-Item src/Sharpest.Cli/bin/Release/net10.0/* -Destination $baseline -Recurse
    $previousSources=Join-Path $archive 'sources'
    if(!(Test-Path -LiteralPath "$previousSources/lib/Sharpest.Text/Utf8.sp")) {
        $previousSources=Join-Path $baseline 'sources'
        [IO.Compression.ZipFile]::ExtractToDirectory("$archive/verification/sources.zip",$previousSources)
    }
    $previousManifest=Get-Content -Raw "$archive/verification/manifest.json" | ConvertFrom-Json -AsHashtable
    foreach($path in $previousManifest.Sources.Keys) {
        if($path.StartsWith('src/') -and $path -ne 'src/Sharpest.Compiler/Runtime/Text.sp' -and
            (Get-FileHash -LiteralPath $path).Hash -ne $previousManifest.Sources[$path]) { throw "非运行库实现源码改变：$path" }
    }
    foreach($name in @('sharpest.dll','Sharpest.Ownership.dll')) {
        Copy-Item "$archive/verification/assemblies/$name" -Destination "$baseline/$name"
        Copy-Item "$baseline/$name" -Destination "$output/compilers/previous-$name"
    }
    Copy-Item "$archive/verification/assemblies/cli-compiler.dll" -Destination "$baseline/Sharpest.Compiler.dll"
    Copy-Item "$baseline/Sharpest.Compiler.dll" -Destination "$output/compilers/previous.dll"
    Copy-Item "$archive/verification/manifest.json" -Destination "$output/compilers/previous-manifest.json"
    Copy-Item src/Sharpest.Cli/bin/Release/net10.0/Sharpest.Compiler.dll -Destination "$output/compilers/sharpest.dll"
    Copy-Item "$previousSources/lib/Sharpest.Text/Utf8.sp" -Destination "$output/compilers/previous-Utf8.sp"
    Copy-Item "$previousSources/src/Sharpest.Compiler/Runtime/Text.sp" -Destination "$output/compilers/previous-Text.sp"
    Copy-Item lib/Sharpest.Text/Utf8.sp -Destination "$output/compilers/sharpest-Utf8.sp"
    Copy-Item src/Sharpest.Compiler/Runtime/Text.sp -Destination "$output/compilers/sharpest-Text.sp"
    Copy-Item benchmarks/variant-patterns/host/bin/Release/net10.0/* -Destination "$output/host" -Exclude '*.pdb'
    $exports=@('--export','construct4=Sharpest.StringBench.Kernels.Construct4','--export','scan=Sharpest.StringBench.Kernels.Scan',
        '--export','equal=Sharpest.StringBench.Kernels.Equal','--export','literal=Sharpest.StringBench.Kernels.Literal',
        '--export','compare=Sharpest.StringBench.CostKernels.Compare','--export','construct=Sharpest.StringBench.CostKernels.Construct',
        '--export','prefix=Sharpest.StringBench.Boundary.Prefix')
    foreach($impl in @('previous','sharpest')) {
        $cli=if($impl -eq 'previous') { "$baseline/sharpest.dll" } else { "$root/src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll" }
        $utf8=if($impl -eq 'previous') { "$previousSources/lib/Sharpest.Text/Utf8.sp" } else { 'lib/Sharpest.Text/Utf8.sp' }
        dotnet $cli build-library benchmarks/strings/Kernels.sp benchmarks/strings/CostKernels.sp benchmarks/strings/Boundary.sp $utf8 @exports --profile release -o "$output/native/$impl.dll"
        if($LASTEXITCODE -ne 0) { throw "Sharpest 构建失败：$impl" }
    }
    $rustVersion=@(rustc -vV)
    if($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '固定 Rust 1.98.1。' }
    rustc benchmarks/strings/costs.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir "$output/native"
    if($LASTEXITCODE -ne 0) { throw 'Rust 构建失败。' }
    & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory "$output/native"
    $codegen=Get-Content -Raw "$output/native/codegen/manifest.json" | ConvertFrom-Json
    & $codegen.Dumper /nologo /disasm:nobytes "$output/native/previous.dll" | Set-Content "$output/native/codegen/previous.disasm.txt" -Encoding utf8
    if($LASTEXITCODE -ne 0) { throw '旧产物反汇编失败。' }
    & $codegen.Dumper /nologo /headers /exports /imports /pdata "$output/native/previous.dll" | Set-Content "$output/native/codegen/previous.pe.txt" -Encoding utf8
    if($LASTEXITCODE -ne 0) { throw '旧产物元数据读取失败。' }
    [ordered]@{ RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);
        PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count } |
        ConvertTo-Json -Depth 5 | Set-Content "$output/process-sampling/machine.json" -Encoding utf8
    $env:DOTNET_TieredCompilation='0'; $env:DOTNET_TieredPGO='0'
    foreach($impl in @('Previous','Sharpest','Rust')) {
        dotnet "$output/host/Host.dll" string-boundaries "$output/native/$($impl.ToLowerInvariant()).dll" $impl 0 "$output/boundaries/$impl.json.gz"
        if($LASTEXITCODE -ne 0) { throw "边界输出错误：$impl" }
    }
    $order=@()
    $implementations=@('Previous','Sharpest','Rust')
    for($index=0;$index -lt 7;$index++) {
        for($step=0;$step -lt 3;$step++) {
            $impl=$implementations[($index+$step)%3]
            $order+=[ordered]@{ ProcessIndex=$index;Implementation=$impl }
            dotnet "$output/host/Host.dll" string-costs "$output/native/$($impl.ToLowerInvariant()).dll" $impl $index "$output/process-sampling/$index-$impl.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$impl" }
        }
        Write-Output "已完成第 $($index+1)/7 组独立计时进程。"
    }
    $order | ConvertTo-Json | Set-Content "$output/process-sampling/order.json" -Encoding utf8
    [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;ParentCommit=(git rev-parse HEAD);RustVersion=$rustVersion;
        PreviousArchive=$PreviousArchive.Replace('\','/');PreviousManifestSHA256=(Get-FileHash "$archive/verification/manifest.json").Hash;
        PreviousCompilerSHA256=(Get-FileHash "$output/compilers/previous.dll").Hash;
        CurrentCompilerSHA256=(Get-FileHash "$output/compilers/sharpest.dll").Hash;
        Settings=@{Target='x86_64-pc-windows-msvc';CPU='x86-64';Optimization='O2';SharpestLLVM='20.1.2'};
        Scope='18 selected end-to-end string tasks; allocation, buffer initialization, validation, counting/comparison, drop, FFI and output capture included. Not isolated equality throughput or full language acceptance.'} |
        ConvertTo-Json -Depth 6 | Set-Content "$output/origin.json" -Encoding utf8
    py -X utf8 "$PSScriptRoot/analyze-string-costs.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '独立时序复核失败。' }
}
finally {
    $env:DOTNET_TieredCompilation=$previousTiered; $env:DOTNET_TieredPGO=$previousPGO
    Pop-Location
}
