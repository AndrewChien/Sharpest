param([string]$OutputDirectory='artifacts/small-copy-evidence')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousPath=$env:PATH
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请等待回归和编译结束。' }
    if(($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or $env:SHARPEST_TARGET_FEATURES -or
        ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) { throw '固定通用 x86-64 和 O2。' }
    $root=(Get-Location).Path
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
    $parent=(Resolve-Path 'benchmarks/results/2026-12-24-code-layout-win-x64').Path
    $startup=(Resolve-Path 'benchmarks/results/2026-12-24-cpu-startup-win-x64/primary').Path
    py -X utf8 "$parent/verify.py" $parent *> artifacts/small-copy-parent-verify.log
    if($LASTEXITCODE -ne 0) { throw '父证据复核失败。' }
    dotnet restore benchmarks/small-copy/SmallCopyBench.csproj --locked-mode
    if($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
    dotnet build benchmarks/small-copy/SmallCopyBench.csproj -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    New-Item -ItemType Directory -Path "$output/host","$output/timing-host","$output/sources","$output/sampling","$output/regression" | Out-Null
    Copy-Item -LiteralPath "$parent/archive.json" -Destination "$output/parent-archive.json"
    Copy-Item -LiteralPath "$parent/analysis.json" -Destination "$output/parent-analysis.json"
    Copy-Item -LiteralPath "$startup/archive.json" -Destination "$output/startup-archive.json"
    $bin=Join-Path $root 'benchmarks/small-copy/bin/Release/net10.0'
    Get-ChildItem -LiteralPath $bin -File | Copy-Item -Destination "$output/host"
    Copy-Item "$parent/timing-host/*" -Destination "$output/timing-host"
    foreach($name in @('Current','Previous','Pad48','Rust')) {
        New-Item -ItemType Directory -Path "$output/native/$name" | Out-Null
        Copy-Item -LiteralPath "$parent/native/$name/append.dll" -Destination "$output/native/$name"
    }
    $sources=@(git ls-files -- src tests examples lib Directory.Build.props global.json Sharpest.sln) +
        @('tests/Sharpest.Compiler.Tests/SmallStringCopyTests.cs','benchmarks/memory-primitives/SmallCopyProbe.cs',
          'benchmarks/strings/AppendKernels.sp','benchmarks/strings/AppendProbe.cs','benchmarks/strings/host/Program.cs',
          'eng/measure-small-copy.ps1','eng/analyze-small-copy.py','eng/test-small-copy-evidence.py',
          'eng/analyze-string-append-costs.py','eng/verify-stack-probes.py','eng/verify.ps1','docs/rfcs/0036-small-string-copy.md') +
        @(Get-ChildItem benchmarks/small-copy -File | ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) })
    $hashes=[ordered]@{}
    foreach($path in $sources | Sort-Object -Unique) {
        $snapshot=Join-Path $output "sources/$path"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $path -Destination $snapshot
        $hashes[$path.Replace('\','/')]=(Get-FileHash -LiteralPath $snapshot).Hash
    }
    Copy-Item -LiteralPath tests/Sharpest.Compiler.Tests/TestResults/sharpest.trx -Destination "$output/regression/full.trx"
    Copy-Item -LiteralPath tests/Sharpest.Compiler.Tests/TestResults/small-copy-focused.trx -Destination "$output/regression/focused.trx"
    foreach($log in Get-ChildItem artifacts -File -Filter 'small-copy-focused*') { Copy-Item -LiteralPath $log.FullName -Destination "$output/regression" }
    Copy-Item -LiteralPath artifacts/small-copy-full-verify.log -Destination "$output/regression/full.log"
    New-Item -ItemType Directory -Path "$output/regression/examples" | Out-Null
    Get-ChildItem artifacts/verify -File | Copy-Item -Destination "$output/regression/examples"
    $env:PATH=(Join-Path $bin 'runtimes/win-x64/native')+';'+$previousPath
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    dotnet "$output/host/SmallCopyBench.dll" build $output Candidate -1 "$output/build.json.gz"
    if($LASTEXITCODE -ne 0) { throw '候选构建失败。' }
    dotnet "$output/host/SmallCopyBench.dll" check $output Candidate -1 "$output/check.json.gz"
    if($LASTEXITCODE -ne 0) { throw '候选正确性失败。' }
    $tools=(Get-Content -LiteralPath "$parent/origin.json" -Raw | ConvertFrom-Json).Tools
    foreach($tool in $tools) {
        if((Get-FileHash -LiteralPath $tool.Path).Hash -ne $tool.SHA256) { throw '工具链改变，请重建基线。' }
    }
    $dumpbin=Join-Path (Split-Path -Parent $tools[0].Path) 'dumpbin.exe'
    foreach($binary in Get-ChildItem "$output/native" -Recurse -File -Filter '*.dll') {
        & $dumpbin /nologo /headers /exports /imports /pdata $binary.FullName | Set-Content "$($binary.FullName).pe.txt" -Encoding utf8
        if($LASTEXITCODE -ne 0) { throw 'PE 检查失败。' }
        & $dumpbin /nologo /disasm:nobytes $binary.FullName | Set-Content "$($binary.FullName).disasm.txt" -Encoding utf8
        if($LASTEXITCODE -ne 0) { throw '反汇编失败。' }
    }
    [ordered]@{RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);PowerScheme=@(powercfg /getactivescheme)} |
        ConvertTo-Json -Depth 5 | Set-Content "$output/sampling/machine.json" -Encoding utf8
    $order=@();$implementations=@('Candidate','Current','Previous','Pad48','Rust')
    for($index=0;$index -lt 7;$index++) {
        $sequence=@(for($step=0;$step -lt 5;$step++) { $implementations[($index+$step)%5] })
        if($index%2) { [array]::Reverse($sequence) }
        foreach($name in $sequence) {
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$name}
            dotnet "$output/host/SmallCopyBench.dll" costs $output $name $index "$output/sampling/$index-$name.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$name" }
        }
        Write-Output "完成短复制第 $($index+1)/7 组。"
    }
    $order | ConvertTo-Json | Set-Content "$output/sampling/order.json" -Encoding utf8
    [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$true;ParentCommit=(git rev-parse HEAD);SourcesSHA256=$hashes;
        Tools=$tools;Scope='Production string append short-copy candidate; full Rust timing suite and guarded raw-copy checks. No process-memory or startup claim.'} |
        ConvertTo-Json -Depth 6 | Set-Content "$output/origin.json" -Encoding utf8
    Copy-Item eng/analyze-small-copy.py "$output/verify.py"
    py -X utf8 "$output/verify.py" $output --worktree $root --save
    if($LASTEXITCODE -ne 0) { throw '独立复核失败。' }
}
finally { $env:PATH=$previousPath;$env:DOTNET_TieredCompilation=$previousTiered;$env:DOTNET_TieredPGO=$previousPGO;Pop-Location }
