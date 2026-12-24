param([string]$OutputDirectory='artifacts/append-lengths-evidence',
      [ValidateSet('All','Prepare','Measure')][string]$Phase='All')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousPath=$env:PATH
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请等待回归或 Rust 编译结束。' }
    if(($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or $env:SHARPEST_TARGET_FEATURES -or
       ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) { throw '固定通用 x86-64/O2。' }
    $root=(Get-Location).Path
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    $bin=Join-Path $root 'benchmarks/append-lengths/bin/Release/net10.0'
    $env:PATH=(Join-Path $bin 'runtimes/win-x64/native')+';'+$previousPath
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    $current=(Resolve-Path 'benchmarks/results/2026-12-24-small-copy-win-x64/primary').Path
    $previous=(Resolve-Path 'benchmarks/results/2026-12-24-cpu-startup-win-x64/primary').Path
    if($Phase -ne 'Measure') {
        if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
        dotnet restore benchmarks/append-lengths/LengthBench.csproj --locked-mode
        if($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
        dotnet build benchmarks/append-lengths/LengthBench.csproj -c Release --no-restore
        if($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
        New-Item -ItemType Directory -Path "$output/hosts/Current","$output/hosts/Previous","$output/sources","$output/baselines","$output/build","$output/timing","$output/memory","$output/heap" | Out-Null
        foreach($name in @('Current','Previous')) {
            Get-ChildItem $bin -File | Where-Object { $_.Extension -ne '.pdb' } | Copy-Item -Destination "$output/hosts/$name"
            Copy-Item "$current/host/Sharpest.Ownership.dll" "$output/hosts/$name/Sharpest.Ownership.dll" -Force
        }
        Copy-Item "$current/host/Sharpest.Compiler.dll" "$output/hosts/Current/Sharpest.Compiler.dll" -Force
        Copy-Item "$previous/hosts/Production/Sharpest.Compiler.dll" "$output/hosts/Previous/Sharpest.Compiler.dll" -Force
        Copy-Item "$current/archive.json" "$output/baselines/current.json"
        Copy-Item "$previous/archive.json" "$output/baselines/previous.json"
        Copy-Item "$current/regression/full.trx" "$output/baselines/full.trx"
        Copy-Item "$current/regression/full.log" "$output/baselines/full.log"
        Copy-Item "$previous/sources/src/Sharpest.Compiler/LlvmEmitter.Text.cs" "$output/baselines/Previous.Text.cs"
        $a=(Get-Content "$current/archive.json" -Raw | ConvertFrom-Json).SHA256
        $b=(Get-Content "$previous/archive.json" -Raw | ConvertFrom-Json).SHA256
        if((Get-FileHash "$output/hosts/Current/Sharpest.Compiler.dll").Hash -ne $a.'host/Sharpest.Compiler.dll' -or
           (Get-FileHash "$output/hosts/Previous/Sharpest.Compiler.dll").Hash -ne $b.'hosts/Production/Sharpest.Compiler.dll') { throw '冻结编译器指纹不匹配。' }
        $sources=@(git ls-files -- src Directory.Build.props global.json NuGet.Config) +
            @('benchmarks/retained-objects/host/HeapObservation.cs','eng/analyze-string-append-costs.py','eng/verify-stack-probes.py',
              'eng/measure-append-lengths.ps1','eng/analyze-append-lengths.py','eng/test-append-length-evidence.py') +
            @(Get-ChildItem benchmarks/append-lengths -File | ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) })
        $hashes=[ordered]@{}
        foreach($path in $sources | Sort-Object -Unique) {
            $destination=Join-Path $output "sources/$path"
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
            Copy-Item -LiteralPath $path -Destination $destination
            $hashes[$path.Replace('\','/')]=(Get-FileHash -LiteralPath $destination).Hash
        }
        $version=@(rustc -vV)
        if($LASTEXITCODE -ne 0 -or $version -notcontains 'release: 1.98.1') { throw '固定 Rust 1.98.1。' }
        $tools=@((Get-Content "$current/origin.json" -Raw | ConvertFrom-Json).Tools)
        $rustRoot=rustc --print sysroot
        foreach($path in @((Join-Path $rustRoot 'bin/rustc.exe'),(Join-Path $bin 'runtimes/win-x64/native/libLLVM.dll'))) {
            $file=Get-Item -LiteralPath $path
            $tools+=@{Path=$file.FullName;Bytes=$file.Length;SHA256=(Get-FileHash -LiteralPath $path).Hash}
        }
        foreach($tool in $tools) { if((Get-FileHash -LiteralPath $tool.Path).Hash -ne $tool.SHA256) { throw '工具链改变。' } }
        [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$false;FreshFullCompilerRegression=$false;
            ParentCommit=(git rev-parse HEAD);SourcesSHA256=$hashes;Tools=$tools;RustVersion=$version;
            Scope='Dynamic ASCII suffix lengths; independent native EXE process memory and separate original-DLL heap observation. Not full language acceptance.'} |
            ConvertTo-Json -Depth 7 | Set-Content "$output/origin.json" -Encoding utf8
        foreach($name in @('Current','Previous','Rust')) {
            $hostName=if($name -eq 'Previous') { 'Previous' } else { 'Current' }
            dotnet "$output/hosts/$hostName/LengthBench.dll" build $output $name -1 "$output/build/$name.json.gz"
            if($LASTEXITCODE -ne 0) { throw "原生产物构建失败：$name" }
            dotnet "$output/hosts/$hostName/LengthBench.dll" check $output $name -1 "$output/build/$name-check.json.gz"
            if($LASTEXITCODE -ne 0) { throw "输出检查失败：$name" }
            dotnet "$output/hosts/$hostName/LengthBench.dll" heap $output $name -1 "$output/heap/$name.json.gz"
            if($LASTEXITCODE -ne 0) { throw "堆观察失败：$name" }
        }
        $dumpbin=Join-Path (Split-Path -Parent $tools[0].Path) 'dumpbin.exe'
        foreach($binary in Get-ChildItem "$output/native" -Recurse -File | Where-Object { $_.Extension -in @('.exe','.dll') }) {
            & $dumpbin /nologo /headers /exports /imports /pdata $binary.FullName | Set-Content "$($binary.FullName).pe.txt" -Encoding utf8
            if($LASTEXITCODE -ne 0) { throw 'PE 检查失败。' }
            & $dumpbin /nologo /disasm:nobytes $binary.FullName | Set-Content "$($binary.FullName).disasm.txt" -Encoding utf8
            if($LASTEXITCODE -ne 0) { throw '反汇编失败。' }
        }
    }
    if($Phase -eq 'Prepare') { Write-Output '构建/正确性/堆观察已完成，尚未正式采样。';return }
    $origin=Get-Content "$output/origin.json" -Raw | ConvertFrom-Json
    foreach($source in $origin.SourcesSHA256.psobject.Properties) {
        if((Get-FileHash -LiteralPath (Join-Path $root $source.Name)).Hash -ne $source.Value) { throw '准备后源码改变，请另建完整批次。' }
    }
    foreach($tool in $origin.Tools) { if((Get-FileHash -LiteralPath $tool.Path).Hash -ne $tool.SHA256) { throw '准备后工具链改变。' } }
    [ordered]@{RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);PowerScheme=@(powercfg /getactivescheme)} |
        ConvertTo-Json -Depth 5 | Set-Content "$output/machine.json" -Encoding utf8
    foreach($mode in @('memory','costs')) {
        $order=@();$implementations=@('Current','Previous','Rust')
        for($index=0;$index -lt 7;$index++) {
            $sequence=@(for($step=0;$step -lt 3;$step++) { $implementations[($index+$step)%3] })
            if($index%2) { [array]::Reverse($sequence) }
            foreach($name in $sequence) {
                $hostName=if($name -eq 'Previous') { 'Previous' } else { 'Current' }
                $directory=if($mode -eq 'costs') { 'timing' } else { 'memory' }
                $order+=[ordered]@{ProcessIndex=$index;Implementation=$name}
                dotnet "$output/hosts/$hostName/LengthBench.dll" $mode $output $name $index "$output/$directory/$index-$name.json.gz"
                if($LASTEXITCODE -ne 0) { throw "采样失败：$mode/$index/$name" }
            }
            Write-Output "完成 $mode 第 $($index+1)/7 组。"
        }
        $order | ConvertTo-Json | Set-Content "$output/$directory/order.json" -Encoding utf8
    }
    Copy-Item eng/analyze-append-lengths.py "$output/verify.py"
    py -X utf8 "$output/verify.py" $output --worktree $root --save
    if($LASTEXITCODE -ne 0) { throw '独立分析失败。' }
}
finally { $env:PATH=$previousPath;$env:DOTNET_TieredCompilation=$previousTiered;$env:DOTNET_TieredPGO=$previousPGO;Pop-Location }
