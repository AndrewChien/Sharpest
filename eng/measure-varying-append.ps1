param([string]$OutputDirectory='artifacts/varying-append-final',
      [ValidateSet('All','Prepare','Measure')][string]$Phase='All')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$savedPath=$env:PATH;$savedTiered=$env:DOTNET_TieredCompilation;$savedPGO=$env:DOTNET_TieredPGO
$savedPasses=$env:SHARPEST_LLVM_PASSES
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '等待回归与编译结束后再运行。' }
    if($env:SHARPEST_TARGET_CPU -or $env:SHARPEST_TARGET_FEATURES -or $env:SHARPEST_LLVM_PASSES) { throw '使用默认通用 x86-64/O2。' }
    $root=(Get-Location).Path;$output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    $baseline=(Resolve-Path 'benchmarks/results/2026-12-25-scoped-append-win-x64/primary').Path
    $prior=(Resolve-Path 'benchmarks/results/2026-12-24-small-copy-win-x64/primary').Path
    $bin=(Resolve-Path 'benchmarks/varying-append/bin/Release/net10.0').Path
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0';$env:PATH="$bin/runtimes/win-x64/native;"+$savedPath
    if($Phase -ne 'Measure') {
        if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
        New-Item -ItemType Directory -Path "$output/sources","$output/baselines","$output/sampling","$output/backend-sampling","$output/host/current","$output/host/prior" | Out-Null
        Copy-Item "$baseline/archive.json" "$output/baselines/current.json"
        Copy-Item "$prior/archive.json" "$output/baselines/prior.json"
        $baselineOrigin=Get-Content "$baseline/origin.json" -Raw | ConvertFrom-Json
        foreach($source in $baselineOrigin.SourcesSHA256.psobject.Properties | Where-Object Name -like 'src/*') {
            if((Get-FileHash -LiteralPath $source.Name).Hash -ne $source.Value) { throw "编译器源码已改变：$($source.Name)" }
        }
        $paths=@(Get-ChildItem benchmarks/varying-append -File | ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) }) +
            @('eng/measure-varying-append.ps1','eng/analyze-varying-append.py','eng/test-varying-append-evidence.py',
              'eng/analyze-string-append-costs.py','eng/verify-stack-probes.py','benchmarks/append-lengths/Kernels.sp','benchmarks/retained-objects/host/HeapObservation.cs')
        $hashes=[ordered]@{}
        foreach($path in $paths) {
            $destination=Join-Path $output "sources/$path";New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
            Copy-Item -LiteralPath $path -Destination $destination;$hashes[$path.Replace('\','/')]=(Get-FileHash -LiteralPath $destination).Hash
        }
        Get-ChildItem $bin -File | Where-Object Extension -ne '.pdb' | Copy-Item -Destination "$output/host/current"
        Copy-Item "$baseline/fixed/host/Sharpest.Compiler.dll","$baseline/fixed/host/Sharpest.Ownership.dll" "$output/host/current" -Force
        Copy-Item "$output/host/current/*" "$output/host/prior"
        Copy-Item "$prior/host/Sharpest.Compiler.dll","$prior/host/Sharpest.Ownership.dll" "$output/host/prior" -Force
        foreach($name in @('Current','Prior','NoLate','Rust')) {
            $hostKind=if($name -eq 'Prior') { 'prior' } else { 'current' }
            $env:SHARPEST_LLVM_PASSES=if($name -eq 'NoLate') { 'default<O2>' } else { $null }
            foreach($mode in @('build','check','heap')) {
                dotnet "$output/host/$hostKind/VaryingAppendBench.dll" $mode $output $name -1 "$output/$mode-$name.json.gz"
                if($LASTEXITCODE -ne 0) { throw "$mode/$name 失败。" }
            }
        }
        $env:SHARPEST_LLVM_PASSES=$null
        $tools=@($baselineOrigin.Tools)
        foreach($tool in $tools) { if((Get-FileHash -LiteralPath $tool.Path).Hash -ne $tool.SHA256) { throw '工具链改变。' } }
        $dumpbin=Join-Path (Split-Path -Parent $tools[0].Path) 'dumpbin.exe'
        foreach($binary in Get-ChildItem "$output/native" -Recurse -Filter render.dll) {
            & $dumpbin /nologo /headers /exports /imports /pdata $binary.FullName | Set-Content "$($binary.FullName).pe.txt" -Encoding utf8
            if($LASTEXITCODE -ne 0) { throw 'PE 检查失败。' }
            & $dumpbin /nologo /disasm:nobytes $binary.FullName | Set-Content "$($binary.FullName).disasm.txt" -Encoding utf8
            if($LASTEXITCODE -ne 0) { throw '反汇编失败。' }
        }
        [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$false;ParentCommit=(git rev-parse HEAD);
            SourcesSHA256=$hashes;CompilerSourcesSHA256=$baselineOrigin.SourcesSHA256;Tools=$tools;RustVersion=@(rustc --version --verbose);
            Scope='Varying-length static UTF-8 fragments with separators; paired native costs and separate identical-IR LLVM backend overhead. No new compiler or process-memory claim.'} |
            ConvertTo-Json -Depth 7 | Set-Content "$output/origin.json" -Encoding utf8
    }
    if($Phase -eq 'Prepare') {
        py -X utf8 eng/analyze-varying-append.py $output --worktree $root --prepared
        if($LASTEXITCODE -ne 0) { throw '准备证据复核失败。' };return
    }
    $origin=Get-Content "$output/origin.json" -Raw | ConvertFrom-Json
    foreach($source in $origin.SourcesSHA256.psobject.Properties) {
        if((Get-FileHash -LiteralPath (Join-Path $root $source.Name)).Hash -ne $source.Value) { throw '准备后源码改变。' }
    }
    foreach($tool in $origin.Tools) { if((Get-FileHash -LiteralPath $tool.Path).Hash -ne $tool.SHA256) { throw '准备后工具链改变。' } }
    [ordered]@{RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);PowerScheme=@(powercfg /getactivescheme)} |
        ConvertTo-Json -Depth 5 | Set-Content "$output/machine.json" -Encoding utf8
    $order=@();$implementations=@('Current','Prior','NoLate','Rust')
    for($index=0;$index -lt 7;$index++) {
        $sequence=@(for($step=0;$step -lt 4;$step++) { $implementations[($index+$step)%4] });if($index%2) { [array]::Reverse($sequence) }
        foreach($name in $sequence) {
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$name}
            dotnet "$output/host/current/VaryingAppendBench.dll" costs $output $name $index "$output/sampling/$index-$name.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$name" }
        }
        Write-Output "完成运行时第 $($index+1)/7 组。"
    }
    $order | ConvertTo-Json | Set-Content "$output/sampling/order.json" -Encoding utf8
    $order=@()
    for($index=0;$index -lt 7;$index++) {
        $sequence=if($index%2) { @('NoLate','Current') } else { @('Current','NoLate') }
        foreach($name in $sequence) {
            $env:SHARPEST_LLVM_PASSES=if($name -eq 'NoLate') { 'default<O2>' } else { $null }
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$name}
            dotnet "$output/host/current/VaryingAppendBench.dll" backend $output $name $index "$output/backend-sampling/$index-$name.json.gz"
            if($LASTEXITCODE -ne 0) { throw "后端计时失败：$index/$name" }
        }
        Write-Output "完成后端第 $($index+1)/7 组。"
    }
    $env:SHARPEST_LLVM_PASSES=$null
    $order | ConvertTo-Json | Set-Content "$output/backend-sampling/order.json" -Encoding utf8
    Copy-Item eng/analyze-varying-append.py "$output/verify.py"
    py -X utf8 "$output/verify.py" $output --worktree $root --save
    if($LASTEXITCODE -ne 0) { throw '独立分析失败。' }
}
finally { $env:PATH=$savedPath;$env:DOTNET_TieredCompilation=$savedTiered;$env:DOTNET_TieredPGO=$savedPGO;$env:SHARPEST_LLVM_PASSES=$savedPasses;Pop-Location }
