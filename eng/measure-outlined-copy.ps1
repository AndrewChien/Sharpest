param([string]$OutputDirectory='artifacts/outlined-copy-primary',
      [ValidateSet('All','Prepare','Measure')][string]$Phase='All')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$savedPath=$env:PATH;$savedTiered=$env:DOTNET_TieredCompilation;$savedPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '等待编译与回归结束。' }
    if($env:SHARPEST_LLVM_PASSES -or $env:SHARPEST_TARGET_CPU -or $env:SHARPEST_TARGET_FEATURES) { throw '固定默认通用 x86-64/O2。' }
    $root=(Get-Location).Path;$output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    $scoped=(Resolve-Path 'benchmarks/results/2026-12-25-scoped-append-win-x64/primary').Path
    $varying=(Resolve-Path 'benchmarks/results/2026-12-25-varying-append-win-x64/primary').Path
    $suites=@(
        @{Name='fixed';Project='benchmarks/small-copy/SmallCopyBench.csproj';Host='SmallCopyBench.dll';Stem='append';Current="$scoped/fixed/native/Candidate/O2";Rust="$scoped/fixed/native/Rust"},
        @{Name='dynamic';Project='benchmarks/append-lengths/LengthBench.csproj';Host='LengthBench.dll';Stem='length';Current="$scoped/dynamic/native/Candidate/O2";Rust="$scoped/dynamic/native/Rust/O2"},
        @{Name='varying';Project='benchmarks/varying-append/VaryingAppendBench.csproj';Host='VaryingAppendBench.dll';Stem='render';Current="$varying/native/Current/O2";Rust="$varying/native/Rust/O2"})
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    if($Phase -ne 'Measure') {
        if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
        New-Item -ItemType Directory -Path "$output/sources","$output/baselines","$output/regression/examples" | Out-Null
        Copy-Item "$scoped/archive.json" "$output/baselines/scoped.json";Copy-Item "$varying/archive.json" "$output/baselines/varying.json"
        Copy-Item "$scoped/sources/src/Sharpest.Compiler/LlvmEmitter.Text.cs" "$output/baselines/Current.Text.cs"
        Copy-Item "$scoped/sources/benchmarks/memory-primitives/SmallCopyProbe.cs" "$output/baselines/Current.SmallCopyProbe.cs"
        Copy-Item "$scoped/sources/benchmarks/small-copy/Program.cs" "$output/baselines/Current.SmallCopyBench.cs"
        Copy-Item "$scoped/sources/tests/Sharpest.Compiler.Tests/SmallStringCopyTests.cs" "$output/baselines/Current.SmallStringCopyTests.cs"
        $paths=@(git ls-files -- src tests examples lib Directory.Build.props global.json NuGet.Config Sharpest.sln) +
            @('eng/measure-outlined-copy.ps1','eng/analyze-outlined-copy.py','eng/test-outlined-copy-evidence.py','eng/verify.ps1',
              'eng/analyze-string-append-costs.py','eng/analyze-append-lengths.py','eng/analyze-varying-append.py','eng/analyze-small-copy.py','eng/verify-stack-probes.py',
              'benchmarks/memory-primitives/SmallCopyProbe.cs','benchmarks/strings/AppendKernels.sp','benchmarks/strings/AppendProbe.cs',
              'benchmarks/strings/host/Program.cs',
              'benchmarks/retained-objects/host/HeapObservation.cs') +
            @(Get-ChildItem benchmarks/small-copy,benchmarks/append-lengths,benchmarks/varying-append -File | ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) })
        $hashes=[ordered]@{}
        foreach($path in $paths | Sort-Object -Unique) {
            $destination=Join-Path $output "sources/$path";New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
            Copy-Item -LiteralPath $path -Destination $destination;$hashes[$path.Replace([IO.Path]::DirectorySeparatorChar,'/')]=(Get-FileHash -LiteralPath $destination).Hash
        }
        Copy-Item tests/Sharpest.Compiler.Tests/TestResults/sharpest.trx "$output/regression/full.trx"
        Copy-Item tests/Sharpest.Compiler.Tests/TestResults/outlined-copy-focused-fixed.trx "$output/regression/focused.trx"
        Copy-Item artifacts/outlined-copy-full.log "$output/regression/full.log";Copy-Item artifacts/outlined-copy-focused-fixed.log "$output/regression/focused.log"
        Get-ChildItem artifacts/verify -File | Copy-Item -Destination "$output/regression/examples"
        foreach($suite in $suites) {
            dotnet build $suite.Project -c Release --no-restore
            if($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
            $bin=Join-Path (Split-Path -Parent $suite.Project) 'bin/Release/net10.0'
            $destination=Join-Path $output $suite.Name
            New-Item -ItemType Directory -Path "$destination/host","$destination/sampling","$destination/sources/benchmarks" | Out-Null
            Get-ChildItem $bin -File | Where-Object Extension -ne '.pdb' | Copy-Item -Destination "$destination/host"
            $env:PATH=(Join-Path $root "$bin/runtimes/win-x64/native")+';'+$savedPath
            Copy-Item "$output/sources/benchmarks/strings","$output/sources/benchmarks/append-lengths","$output/sources/benchmarks/varying-append" "$destination/sources/benchmarks" -Recurse
            if($suite.Name -eq 'fixed') { New-Item -ItemType Directory "$destination/timing-host" | Out-Null;Copy-Item "$scoped/fixed/timing-host/*" "$destination/timing-host" }
            foreach($name in @('Current','Rust')) {
                $target=if($suite.Name -eq 'fixed') { "$destination/native/$name" } else { "$destination/native/$name/O2" }
                New-Item -ItemType Directory -Path $target | Out-Null
                Get-ChildItem $suite[$name] -File | Where-Object { $_.Name -like "$($suite.Stem).*" -and $_.Extension -notin @('.pdb','.lib','.exp') } | Copy-Item -Destination $target
            }
            foreach($mode in @('build','check')+$(if($suite.Name -ne 'fixed') { @('heap') } else { @() })) {
                dotnet "$destination/host/$($suite.Host)" $mode $destination Candidate -1 "$destination/$mode.json.gz"
                if($LASTEXITCODE -ne 0) { throw "$($suite.Name)/$mode 失败。" }
            }
        }
        [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$true;ParentCommit=(git rev-parse HEAD);SourcesSHA256=$hashes;
            Scope='Shared noinline short-copy dispatch for unknown suffix lengths; fixed, dynamic and varying Rust controls. No new process-memory claim.'} |
            ConvertTo-Json -Depth 7 | Set-Content "$output/origin.json" -Encoding utf8
    }
    if(Test-Path "$output/archive.json") { throw '正式批次已封存，请指定新的空目录。' }
    if(Get-ChildItem "$output/*/sampling/*.json.gz" -ErrorAction SilentlyContinue) { throw '已有采样记录，请指定新的空目录。' }
    py -X utf8 eng/analyze-outlined-copy.py $output --worktree $root --prepared
    if($LASTEXITCODE -ne 0) { throw '准备复核失败。' };if($Phase -eq 'Prepare') { return }
    [ordered]@{RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);PowerScheme=@(powercfg /getactivescheme)} |
        ConvertTo-Json -Depth 5 | Set-Content "$output/machine.json" -Encoding utf8
    foreach($suite in $suites) {
        $destination=Join-Path $output $suite.Name;$order=@();$implementations=@('Candidate','Current','Rust')
        for($index=0;$index -lt 7;$index++) {
            $sequence=@(for($step=0;$step -lt 3;$step++) { $implementations[($index+$step)%3] });if($index%2) { [array]::Reverse($sequence) }
            foreach($name in $sequence) {
                $order+=[ordered]@{ProcessIndex=$index;Implementation=$name}
                dotnet "$destination/host/$($suite.Host)" costs $destination $name $index "$destination/sampling/$index-$name.json.gz"
                if($LASTEXITCODE -ne 0) { throw '采样失败。' }
            }
            Write-Output "完成 $($suite.Name) 第 $($index+1)/7 组。"
        }
        $order | ConvertTo-Json | Set-Content "$destination/sampling/order.json" -Encoding utf8
    }
    py -X utf8 eng/analyze-outlined-copy.py $output --worktree $root --save
    if($LASTEXITCODE -ne 0) { throw '正式分析失败。' }
}
finally { $env:PATH=$savedPath;$env:DOTNET_TieredCompilation=$savedTiered;$env:DOTNET_TieredPGO=$savedPGO;Pop-Location }
