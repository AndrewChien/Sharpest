param([string]$OutputDirectory='artifacts/reduced-append-passes-primary',
      [ValidateSet('All','Prepare','Measure')][string]$Phase='All')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$savedPath=$env:PATH;$savedPasses=$env:SHARPEST_LLVM_PASSES
$savedTiered=$env:DOTNET_TieredCompilation;$savedPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '等待构建与回归结束。' }
    if($savedPasses -or $env:SHARPEST_TARGET_CPU -or $env:SHARPEST_TARGET_FEATURES) { throw '需要默认通用 x86-64/O2。' }
    $root=(Get-Location).Path;$output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    $scoped=(Resolve-Path 'benchmarks/results/2026-12-25-scoped-append-win-x64/primary').Path
    $varying=(Resolve-Path 'benchmarks/results/2026-12-25-varying-append-win-x64/primary').Path
    $outlined=(Resolve-Path 'benchmarks/results/2026-12-25-outlined-copy-win-x64/primary').Path
    $tools=@((Get-Content "$scoped/origin.json" -Raw | ConvertFrom-Json).Tools)
    foreach($tool in $tools) {
        if([IO.Path]::GetFileName($tool.Path) -eq 'libLLVM.dll') { $tool.Path=Join-Path $root 'src/Sharpest.Cli/bin/Release/net10.0/runtimes/win-x64/native/libLLVM.dll' }
        if((Get-FileHash -LiteralPath $tool.Path).Hash -ne $tool.SHA256) { throw '固定工具链指纹变化。' }
    }
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    $env:PATH=(Join-Path $root 'src/Sharpest.Cli/bin/Release/net10.0/runtimes/win-x64/native')+';'+$savedPath
    if($Phase -ne 'Measure') {
        if(Test-Path $output) { throw '证据目录已存在。' }
        New-Item -ItemType Directory -Path "$output/sources","$output/baselines/backend-inputs","$output/regression/examples","$output/runtime" | Out-Null
        Copy-Item "$scoped/archive.json" "$output/baselines/scoped.json"
        Copy-Item "$scoped/origin.json" "$output/baselines/scoped-origin.json"
        Copy-Item "$varying/archive.json" "$output/baselines/varying.json"
        Copy-Item "$varying/backend-inputs/*" "$output/baselines/backend-inputs"
        Copy-Item "$scoped/sources/src/Sharpest.Compiler/NativeLlvm.cs" "$output/baselines/NativeLlvm.cs"
        $paths=@(git ls-files -- src tests examples lib Directory.Build.props global.json NuGet.Config Sharpest.sln)+
            @('eng/measure-reduced-append-passes.ps1','eng/analyze-reduced-append-passes.py','eng/test-reduced-pass-evidence.py','eng/verify.ps1','eng/ablate-append-passes.py',
              'eng/analyze-string-append-costs.py','eng/analyze-small-copy.py','eng/analyze-append-lengths.py','eng/analyze-varying-append.py','eng/verify-stack-probes.py')+
            @(git ls-files -- benchmarks/small-copy benchmarks/append-lengths benchmarks/varying-append benchmarks/strings benchmarks/memory-primitives benchmarks/retained-objects/host/HeapObservation.cs)
        $hashes=[ordered]@{}
        foreach($path in $paths | Sort-Object -Unique) {
            $target=Join-Path $output "sources/$path";New-Item -ItemType Directory -Force (Split-Path -Parent $target) | Out-Null
            Copy-Item -LiteralPath $path -Destination $target;$hashes[$path.Replace('\','/')]=(Get-FileHash $target).Hash
        }
        Copy-Item tests/Sharpest.Compiler.Tests/TestResults/sharpest.trx "$output/regression/full.trx"
        Copy-Item tests/Sharpest.Compiler.Tests/TestResults/reduced-pass-focused.trx "$output/regression/focused.trx"
        Copy-Item artifacts/reduced-pass-full.log "$output/regression/full.log"
        Copy-Item artifacts/reduced-pass-focused.log "$output/regression/focused.log"
        Get-ChildItem artifacts/verify -File | Copy-Item -Destination "$output/regression/examples"
        foreach($suite in @('shared','independent')) {
            foreach($name in @('Candidate','Current')) {
                New-Item -ItemType Directory -Path "$output/$suite/host/$name" -Force | Out-Null
                Copy-Item "$varying/host/current/*" "$output/$suite/host/$name"
            }
            Copy-Item src/Sharpest.Compiler/bin/Release/net10.0/Sharpest.Compiler.dll "$output/$suite/host/Candidate" -Force
            Copy-Item src/Sharpest.Ownership/bin/Release/net10.0/Sharpest.Ownership.dll "$output/$suite/host/Candidate" -Force
            New-Item -ItemType Directory "$output/$suite/backend-sampling" | Out-Null
        }
        py -X utf8 eng/analyze-reduced-append-passes.py $output --initialize-inputs
        if($LASTEXITCODE -ne 0) { throw '输入生成失败。' }
        foreach($suite in @(
            @{Name='fixed';Host='SmallCopyBench.dll';Stem='append';Source="$scoped/fixed/host";Current="$scoped/fixed/native/Candidate/O2";Rust="$scoped/fixed/native/Rust"},
            @{Name='dynamic';Host='LengthBench.dll';Stem='length';Source="$outlined/dynamic/host";Current="$scoped/dynamic/native/Candidate/O2";Rust="$scoped/dynamic/native/Rust/O2"},
            @{Name='varying';Host='VaryingAppendBench.dll';Stem='render';Source="$varying/host/current";Current="$varying/native/Current/O2";Rust="$varying/native/Rust/O2"})) {
            $destination="$output/runtime/$($suite.Name)"
            New-Item -ItemType Directory -Path "$destination/host","$destination/sources/benchmarks","$destination/native/Current","$destination/native/Rust" | Out-Null
            Copy-Item "$($suite.Source)/*" "$destination/host"
            Copy-Item src/Sharpest.Compiler/bin/Release/net10.0/Sharpest.Compiler.dll "$destination/host" -Force
            Copy-Item src/Sharpest.Ownership/bin/Release/net10.0/Sharpest.Ownership.dll "$destination/host" -Force
            foreach($inputDirectory in @('strings','append-lengths','varying-append')) { Copy-Item "$output/sources/benchmarks/$inputDirectory" "$destination/sources/benchmarks" -Recurse }
            foreach($name in @('Current','Rust')) { Get-ChildItem "$($suite[$name])/$($suite.Stem).*" -File | Where-Object Extension -notin @('.pdb','.lib','.exp') | Copy-Item -Destination "$destination/native/$name" }
            foreach($mode in @('build','check')+$(if($suite.Name -eq 'fixed') { @() } else { @('heap') })) {
                dotnet "$destination/host/$($suite.Host)" $mode $destination Candidate -1 "$destination/$mode.json.gz"
                if($LASTEXITCODE -ne 0) { throw "$($suite.Name)/$mode 失败。" }
            }
        }
        foreach($suite in @('shared','independent')) {
            foreach($name in @('Candidate','Current','NoLate')) {
                $hostName=if($name -eq 'Current') { 'Current' } else { 'Candidate' }
                $env:SHARPEST_LLVM_PASSES=if($name -eq 'NoLate') { 'default<O2>' } else { $null }
                dotnet "$output/$suite/host/$hostName/VaryingAppendBench.dll" backend "$output/$suite" $name -1 "$output/$suite/preflight-$name.json.gz"
                if($LASTEXITCODE -ne 0) { throw '后端预检查失败。' }
            }
        }
        $env:SHARPEST_LLVM_PASSES=$null
        [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$true;ParentCommit=(git rev-parse HEAD);SourcesSHA256=$hashes;Tools=$tools;
            Scope='Reduced late append passes versus frozen production pipeline; exact runtime images and separate LLVM backend costs. No new runtime timing or process-memory claim.'} |
            ConvertTo-Json -Depth 7 | Set-Content "$output/origin.json" -Encoding utf8
    }
    if(Test-Path "$output/archive.json") { throw '批次已封存。' }
    if(Get-ChildItem "$output/*/backend-sampling/*.json.gz" -ErrorAction SilentlyContinue) { throw '已有正式采样。' }
    py -X utf8 eng/analyze-reduced-append-passes.py $output --prepared --worktree $root
    if($LASTEXITCODE -ne 0) { throw '准备复核失败。' }
    if($Phase -eq 'Prepare') { return }
    [ordered]@{RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);PowerScheme=@(powercfg /getactivescheme)} |
        ConvertTo-Json -Depth 5 | Set-Content "$output/machine.json" -Encoding utf8
    foreach($suite in @('shared','independent')) {
        $names=@('Candidate','Current','NoLate');$order=@()
        for($index=0;$index -lt 7;$index++) {
            $sequence=@(for($step=0;$step -lt 3;$step++) { $names[($index+$step)%3] });if($index%2) { [array]::Reverse($sequence) }
            foreach($name in $sequence) {
                $order+=[ordered]@{ProcessIndex=$index;Implementation=$name}
                $hostName=if($name -eq 'Current') { 'Current' } else { 'Candidate' }
                $env:SHARPEST_LLVM_PASSES=if($name -eq 'NoLate') { 'default<O2>' } else { $null }
                dotnet "$output/$suite/host/$hostName/VaryingAppendBench.dll" backend "$output/$suite" $name $index "$output/$suite/backend-sampling/$index-$name.json.gz"
                if($LASTEXITCODE -ne 0) { throw '后端采样失败。' }
            }
            Write-Output "完成 $suite 第 $($index+1)/7 组。"
        }
        $order | ConvertTo-Json | Set-Content "$output/$suite/backend-sampling/order.json" -Encoding utf8
    }
    $env:SHARPEST_LLVM_PASSES=$null
    py -X utf8 eng/analyze-reduced-append-passes.py $output --worktree $root --save
    if($LASTEXITCODE -ne 0) { throw '后端分析失败。' }
}
finally { $env:PATH=$savedPath;$env:SHARPEST_LLVM_PASSES=$savedPasses;$env:DOTNET_TieredCompilation=$savedTiered;$env:DOTNET_TieredPGO=$savedPGO;Pop-Location }
