param([string]$OutputDirectory='artifacts/bounded-copy-evidence',
      [ValidateSet('All','Prepare','Measure')][string]$Phase='All')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$savedPath=$env:PATH
$savedTiered=$env:DOTNET_TieredCompilation
$savedPGO=$env:DOTNET_TieredPGO
try {
    if(-not (Get-Content src/Sharpest.Compiler/LlvmEmitter.Text.cs -Raw).Contains('llvm.is.constant.i1') -or
       -not (Get-Content src/Sharpest.Compiler/NativeLlvm.cs -Raw).Contains('simple-loop-unswitch<nontrivial>') -or
       (Get-Content src/Sharpest.Compiler/NativeLlvm.cs -Raw).Contains('OptimizeDynamicAppendLoops')) {
        throw '本轮三个候选均未进入生产。重建实验请使用归档 primary/sources 中的编译器源码及其工具，另建隔离工作区；新的定向追加实验使用 eng/measure-scoped-append.ps1。'
    }
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '等待回归与编译结束后再运行。' }
    if(($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or $env:SHARPEST_TARGET_FEATURES -or
       ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) { throw '固定通用 x86-64/O2。' }
    $root=(Get-Location).Path
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    $fixed=(Resolve-Path 'benchmarks/results/2026-12-24-small-copy-win-x64/primary').Path
    $dynamic=(Resolve-Path 'benchmarks/results/2026-12-24-append-lengths-win-x64/primary').Path
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    if($Phase -ne 'Measure') {
        if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
        New-Item -ItemType Directory -Path "$output/sources","$output/baselines","$output/regression/examples" | Out-Null
        Copy-Item "$fixed/archive.json" "$output/baselines/fixed.json"
        Copy-Item "$dynamic/archive.json" "$output/baselines/dynamic.json"
        $sources=@(git ls-files -- src tests examples lib Directory.Build.props global.json NuGet.Config Sharpest.sln) +
            @('eng/measure-bounded-copy.ps1','eng/analyze-bounded-copy.py','eng/test-bounded-copy-evidence.py','eng/verify-bounded-copy.py',
              'eng/analyze-small-copy.py','eng/analyze-append-lengths.py','eng/analyze-string-append-costs.py',
              'eng/verify-stack-probes.py','eng/verify.ps1','docs/rfcs/0036-small-string-copy.md',
              'benchmarks/memory-primitives/SmallCopyProbe.cs','benchmarks/strings/AppendKernels.sp','benchmarks/strings/AppendProbe.cs',
              'benchmarks/strings/host/Program.cs','benchmarks/retained-objects/host/HeapObservation.cs') +
            @(Get-ChildItem benchmarks/small-copy,benchmarks/append-lengths -File | ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) })
        $hashes=[ordered]@{}
        foreach($path in $sources | Sort-Object -Unique) {
            $destination=Join-Path $output "sources/$path"
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
            Copy-Item -LiteralPath $path -Destination $destination
            $hashes[$path.Replace('\','/')]=(Get-FileHash -LiteralPath $destination).Hash
        }
        foreach($name in @('full','focused')) {
            $trx=if($name -eq 'full') { 'sharpest' } else { 'bounded-copy-third-focused' }
            $log=if($name -eq 'full') { 'bounded-copy-third-full-verify' } else { 'bounded-copy-third-focused' }
            Copy-Item "tests/Sharpest.Compiler.Tests/TestResults/$trx.trx" "$output/regression/$name.trx"
            Copy-Item "artifacts/$log.log" "$output/regression/$name.log"
        }
        Get-ChildItem artifacts/verify -File | Copy-Item -Destination "$output/regression/examples"
        foreach($suite in @('fixed','dynamic')) {
            $project=if($suite -eq 'fixed') { 'benchmarks/small-copy/SmallCopyBench.csproj' } else { 'benchmarks/append-lengths/LengthBench.csproj' }
            dotnet build $project -c Release --no-restore
            if($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
            $bin=Join-Path (Split-Path -Parent $project) 'bin/Release/net10.0'
            $destination="$output/$suite"
            New-Item -ItemType Directory -Path "$destination/host","$destination/sampling","$destination/sources/benchmarks" | Out-Null
            Get-ChildItem $bin -File | Where-Object Extension -ne '.pdb' | Copy-Item -Destination "$destination/host"
            $env:PATH=(Join-Path $root "$bin/runtimes/win-x64/native")+';'+$savedPath
            if($suite -eq 'fixed') {
                New-Item -ItemType Directory -Path "$destination/timing-host" | Out-Null
                Copy-Item "$fixed/timing-host/*" "$destination/timing-host"
                Copy-Item "$output/sources/benchmarks/strings" "$destination/sources/benchmarks" -Recurse
                $controls=@{Current="$fixed/native/Candidate/O2";Previous="$fixed/native/Current";Rust="$fixed/native/Rust"}
                $stem='append';$hostDll='SmallCopyBench.dll'
            } else {
                Copy-Item "$output/sources/benchmarks/append-lengths" "$destination/sources/benchmarks" -Recurse
                $controls=@{Current="$dynamic/native/Current/O2";Previous="$dynamic/native/Previous/O2";Rust="$dynamic/native/Rust/O2"}
                $stem='length';$hostDll='LengthBench.dll'
            }
            foreach($name in @('Current','Previous','Rust')) {
                $target=if($suite -eq 'fixed') { "$destination/native/$name" } else { "$destination/native/$name/O2" }
                New-Item -ItemType Directory -Path $target | Out-Null
                Get-ChildItem $controls[$name] -File -Filter "$stem.*" | Copy-Item -Destination $target
            }
            dotnet "$destination/host/$hostDll" build $destination Candidate -1 "$destination/build.json.gz"
            if($LASTEXITCODE -ne 0) { throw '候选构建失败。' }
            dotnet "$destination/host/$hostDll" check $destination Candidate -1 "$destination/check.json.gz"
            if($LASTEXITCODE -ne 0) { throw '候选输出检查失败。' }
            if($suite -eq 'dynamic') {
                dotnet "$destination/host/$hostDll" heap $destination Candidate -1 "$destination/heap.json.gz"
                if($LASTEXITCODE -ne 0) { throw '候选堆观察失败。' }
            }
        }
        $tools=@((Get-Content "$dynamic/origin.json" -Raw | ConvertFrom-Json).Tools)
        foreach($tool in $tools) { if((Get-FileHash -LiteralPath $tool.Path).Hash -ne $tool.SHA256) { throw '工具链改变。' } }
        $dumpbin=Join-Path (Split-Path -Parent $tools[0].Path) 'dumpbin.exe'
        foreach($binary in Get-ChildItem "$output/fixed/native/Candidate","$output/dynamic/native/Candidate" -Recurse -File | Where-Object Extension -in @('.dll','.exe')) {
            & $dumpbin /nologo /headers /exports /imports /pdata $binary.FullName | Set-Content "$($binary.FullName).pe.txt" -Encoding utf8
            if($LASTEXITCODE -ne 0) { throw 'PE 检查失败。' }
            & $dumpbin /nologo /disasm:nobytes $binary.FullName | Set-Content "$($binary.FullName).disasm.txt" -Encoding utf8
            if($LASTEXITCODE -ne 0) { throw '反汇编失败。' }
        }
        [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$true;ParentCommit=(git rev-parse HEAD);
            SourcesSHA256=$hashes;Tools=$tools;Scope='Compile-time selected append copy, early empty return and late loop unswitch cleanup; separate fixed-fragment and dynamic-length Rust comparisons. No new process-memory claim.'} |
            ConvertTo-Json -Depth 7 | Set-Content "$output/origin.json" -Encoding utf8
    }
    if($Phase -eq 'Prepare') {
        py -X utf8 eng/analyze-bounded-copy.py $output --worktree $root --prepared
        if($LASTEXITCODE -ne 0) { throw '准备证据复核失败。' }
        Write-Output '准备完成，尚未正式计时。';return
    }
    $origin=Get-Content "$output/origin.json" -Raw | ConvertFrom-Json
    foreach($source in $origin.SourcesSHA256.psobject.Properties) {
        if((Get-FileHash -LiteralPath (Join-Path $root $source.Name)).Hash -ne $source.Value) { throw '准备后源码改变。' }
    }
    foreach($tool in $origin.Tools) { if((Get-FileHash -LiteralPath $tool.Path).Hash -ne $tool.SHA256) { throw '准备后工具链改变。' } }
    [ordered]@{RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);PowerScheme=@(powercfg /getactivescheme)} |
        ConvertTo-Json -Depth 5 | Set-Content "$output/machine.json" -Encoding utf8
    foreach($suite in @('fixed','dynamic')) {
        $hostDll=if($suite -eq 'fixed') { 'SmallCopyBench.dll' } else { 'LengthBench.dll' }
        $order=@();$implementations=@('Candidate','Current','Previous','Rust')
        for($index=0;$index -lt 7;$index++) {
            $sequence=@(for($step=0;$step -lt 4;$step++) { $implementations[($index+$step)%4] })
            if($index%2) { [array]::Reverse($sequence) }
            foreach($name in $sequence) {
                $order+=[ordered]@{ProcessIndex=$index;Implementation=$name}
                dotnet "$output/$suite/host/$hostDll" costs "$output/$suite" $name $index "$output/$suite/sampling/$index-$name.json.gz"
                if($LASTEXITCODE -ne 0) { throw "计时失败：$suite/$index/$name" }
            }
            Write-Output "完成 $suite 第 $($index+1)/7 组。"
        }
        $order | ConvertTo-Json | Set-Content "$output/$suite/sampling/order.json" -Encoding utf8
    }
    Copy-Item eng/analyze-bounded-copy.py "$output/verify.py"
    py -X utf8 "$output/verify.py" $output --worktree $root --save
    if($LASTEXITCODE -ne 0) { throw '独立分析失败。' }
}
finally { $env:PATH=$savedPath;$env:DOTNET_TieredCompilation=$savedTiered;$env:DOTNET_TieredPGO=$savedPGO;Pop-Location }
