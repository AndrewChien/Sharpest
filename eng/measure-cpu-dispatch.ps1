param([string]$InputDirectory='benchmarks/results/2026-12-24-string-append-win-x64',
      [string]$TimingDirectory='benchmarks/results/2026-12-24-string-append-costs-win-x64',
      [string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-cpu-dispatch-win-x64")
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请等待测试或 Rust 编译结束后再计时。' }
    if(($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or $env:SHARPEST_TARGET_FEATURES -or
        ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) { throw '固定通用 x86-64 和 O2。' }
    $root=(Get-Location).Path
    $inputRoot=(Resolve-Path -LiteralPath $InputDirectory).Path
    $timingRoot=(Resolve-Path -LiteralPath $TimingDirectory).Path
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
    py -X utf8 "$inputRoot/verify.py" $inputRoot
    if($LASTEXITCODE -ne 0) { throw '冻结输入复核失败。' }
    dotnet restore benchmarks/cpu-dispatch/DispatchProbe.csproj --locked-mode
    if($LASTEXITCODE -ne 0) { throw '诊断依赖还原失败。' }
    dotnet build benchmarks/cpu-dispatch/DispatchProbe.csproj -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw '诊断宿主构建失败。' }
    New-Item -ItemType Directory -Path "$output/baseline","$output/host","$output/timing-host","$output/sources","$output/checks","$output/process-sampling" | Out-Null
    foreach($name in @('sharpest.dll','sharpest.obj','rust.dll')) {
        Copy-Item -LiteralPath "$inputRoot/native/$name" -Destination "$output/baseline"
    }
    Copy-Item -LiteralPath "$inputRoot/summary.json" -Destination "$output/baseline/source-manifest.json"
    Copy-Item -LiteralPath "$timingRoot/origin.json" -Destination "$output/baseline/timing-origin.json"
    Copy-Item -LiteralPath "$timingRoot/analysis.json" -Destination "$output/baseline/prior-analysis.json"
    Copy-Item "$timingRoot/host/*" -Destination "$output/timing-host"
    # Native LLVM is needed to rebuild, not to replay observations. Keep the executable host and managed dependencies.
    Get-ChildItem benchmarks/cpu-dispatch/bin/Release/net10.0 -File | Copy-Item -Destination "$output/host"
    $sources=@('Directory.Build.props','global.json','benchmarks/cpu-dispatch/Program.cs','benchmarks/cpu-dispatch/DispatchProbe.csproj',
        'benchmarks/cpu-dispatch/packages.lock.json','benchmarks/memory-primitives/Probe.cs','benchmarks/memory-primitives/intrinsics.ll',
        'benchmarks/strings/AppendProbe.cs','benchmarks/strings/host/Program.cs','benchmarks/strings/host/Host.csproj','benchmarks/strings/host/packages.lock.json',
        'src/Sharpest.Compiler/NativeBuild.cs','src/Sharpest.Compiler/NativeLlvm.cs','eng/measure-cpu-dispatch.ps1',
        'eng/analyze-cpu-dispatch.py','eng/verify-cpu-dispatch.py','eng/test-cpu-dispatch-evidence.py','eng/analyze-string-append-costs.py',
        'eng/verify-memory-primitives.py','eng/verify-stack-probes.py','eng/verify-ref-local-codegen.py')
    $hashes=[ordered]@{}
    foreach($path in $sources) {
        $snapshot=Join-Path $output "sources/$path"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $path -Destination $snapshot
        $hashes[$path]=(Get-FileHash -LiteralPath $snapshot).Hash
    }
    $localHost=Join-Path $root 'benchmarks/cpu-dispatch/bin/Release/net10.0/DispatchProbe.dll'
    dotnet $localHost build $output
    if($LASTEXITCODE -ne 0) { throw '诊断库构建失败。' }
    $build=Get-Content -LiteralPath "$output/build.json" -Raw | ConvertFrom-Json
    $dumpbin=Join-Path (Split-Path -Parent $build.Tools[0].Path) 'dumpbin.exe'
    foreach($binary in Get-ChildItem "$output/native","$output/baseline" -File -Filter '*.dll') {
        & $dumpbin /nologo /disasm:nobytes $binary.FullName | Set-Content -LiteralPath "$($binary.FullName).disasm.txt" -Encoding utf8
        if($LASTEXITCODE -ne 0) { throw '反汇编失败。' }
        & $dumpbin /nologo /headers /exports /imports /pdata $binary.FullName | Set-Content -LiteralPath "$($binary.FullName).pe.txt" -Encoding utf8
        if($LASTEXITCODE -ne 0) { throw 'PE 读取失败。' }
    }
    [ordered]@{RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);
        PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/process-sampling/machine.json" -Encoding utf8
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    $hostDll="$output/host/DispatchProbe.dll"
    $checkOrder=@()
    foreach($fixture in @('strings','O0','O2')) {
        foreach($implementation in @('Default','Initialized')) {
            $checkOrder+=[ordered]@{Fixture=$fixture;Implementation=$implementation}
            dotnet $hostDll check $output $fixture $implementation "$output/checks/$fixture-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "保护页或字符串复核失败：$fixture/$implementation" }
        }
    }
    $checkOrder | ConvertTo-Json | Set-Content -LiteralPath "$output/checks/order.json" -Encoding utf8
    $order=@()
    $implementations=@('Frozen','Default','Initialized','Rust')
    for($index=0;$index -lt 7;$index++) {
        $sequence=@(for($step=0;$step -lt 4;$step++) { $implementations[($index+$step)%4] })
        if($index%2 -ne 0) { [array]::Reverse($sequence) }
        foreach($implementation in $sequence) {
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$implementation}
            dotnet $hostDll costs $output $implementation $index "$output/process-sampling/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$implementation" }
        }
        Write-Output "已完成第 $($index+1)/7 组四方独立进程。"
    }
    $order | ConvertTo-Json | Set-Content -LiteralPath "$output/process-sampling/order.json" -Encoding utf8
    [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$false;ProductionInitializationChanged=$false;
        ParentCommit=(git rev-parse HEAD);InputManifestSHA256=(Get-FileHash -LiteralPath "$output/baseline/source-manifest.json").Hash;
        TimingOriginSHA256=(Get-FileHash -LiteralPath "$output/baseline/timing-origin.json").Hash;
        Scope='CPU dispatch intervention only; identical diagnostic DLL, explicit MSVC detection outside timing. Frozen Sharpest and Rust remain controls. No production, allocation or memory superiority claim.';
        TimingHostSourceSHA256=(Get-FileHash -LiteralPath "$timingRoot/sources/benchmarks/strings/host/Program.cs").Hash;
        SourcesSHA256=$hashes;FullCompilerRegressionRerun=$false} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$output/origin.json" -Encoding utf8
    Copy-Item -LiteralPath eng/verify-cpu-dispatch.py -Destination "$output/verify.py"
    py -X utf8 "$output/verify.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '独立分析失败。' }
}
finally {
    $env:DOTNET_TieredCompilation=$previousTiered;$env:DOTNET_TieredPGO=$previousPGO
    Pop-Location
}
