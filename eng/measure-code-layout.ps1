param([string]$OutputDirectory='artifacts/code-layout-evidence')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请等待回归和编译结束。' }
    $root=(Get-Location).Path
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
    $parent=(Resolve-Path 'benchmarks/results/2026-12-24-cpu-startup-win-x64').Path
    $primary="$parent/primary"
    py -X utf8 "$parent/verify.py" $parent *> artifacts/code-layout-parent-verify.log
    if($LASTEXITCODE -ne 0) { throw '父证据复核失败。' }
    dotnet restore benchmarks/code-layout/LayoutProbe.csproj --locked-mode
    if($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
    dotnet build benchmarks/code-layout/LayoutProbe.csproj -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    New-Item -ItemType Directory -Path "$output/host","$output/timing-host","$output/objects","$output/sources/eng","$output/sources/benchmarks/code-layout","$output/checks","$output/sampling" | Out-Null
    foreach($name in @('archive.json','analysis.json')) { Copy-Item -LiteralPath "$primary/$name" -Destination "$output/parent-$name" }
    Get-ChildItem benchmarks/code-layout/bin/Release/net10.0 -File | Copy-Item -Destination "$output/host"
    Copy-Item "$primary/timing-host/*" -Destination "$output/timing-host"
    Copy-Item -LiteralPath "$primary/native/Production/O2/append.dll.obj" -Destination "$output/objects/append.obj"
    Copy-Item -LiteralPath "$primary/native/Production/O2/append.dll.startup.obj" -Destination "$output/objects/append.startup.obj"
    $sources=@('eng/measure-code-layout.ps1','eng/analyze-code-layout.py','eng/test-code-layout-evidence.py',
        'eng/analyze-cpu-startup.py','eng/analyze-string-append-costs.py','eng/verify-stack-probes.py',
        'benchmarks/code-layout/Program.cs','benchmarks/code-layout/LayoutProbe.csproj','benchmarks/code-layout/packages.lock.json',
        'benchmarks/strings/AppendProbe.cs','benchmarks/strings/host/Program.cs')
    $hashes=[ordered]@{}
    foreach($path in $sources) {
        $snapshot="$output/sources/$path"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $path -Destination $snapshot
        $hashes[$path]=(Get-FileHash -LiteralPath $snapshot).Hash
    }
    $controls=@{Current='Production/O2/append';Previous='Previous/O2/append';Rust='Rust/rust'}
    foreach($name in $controls.Keys) {
        New-Item -ItemType Directory -Path "$output/native/$name" | Out-Null
        Copy-Item -LiteralPath "$primary/native/$($controls[$name]).dll" -Destination "$output/native/$name/append.dll"
        if($name -ne 'Rust') { Copy-Item -LiteralPath "$primary/native/$($controls[$name])-symbols.map" -Destination "$output/native/$name/append.map" }
    }
    $dispatch=(Get-Content -LiteralPath 'benchmarks/results/2026-12-24-cpu-dispatch-win-x64/build.json' -Raw | ConvertFrom-Json).Tools
    foreach($tool in $dispatch) {
        if((Get-FileHash -LiteralPath $tool.Path).Hash -ne $tool.SHA256) { throw '工具链已经改变，请重新建立父证据。' }
    }
    py -X utf8 eng/analyze-code-layout.py $output --prepare
    if($LASTEXITCODE -ne 0) { throw '诊断对象生成失败。' }
    $links=@()
    foreach($padding in @(16,32,48)) {
        $name="Pad$padding"
        New-Item -ItemType Directory -Path "$output/native/$name" | Out-Null
        $arguments=@('/nologo','/machine:x64','/dll','/entry:sharpest_dll_entry','/nodefaultlib','/opt:ref','/opt:icf','/Brepro',
            "/out:$output/native/$name/append.dll","/map:$output/native/$name/append.map","$output/objects/append.obj",
            $dispatch[3].Path,$dispatch[1].Path,$dispatch[2].Path,"$output/objects/append.startup.obj","$output/objects/pad$padding.obj",'/include:padding')
        foreach($export in @('append','concat_loop','self_append','dynamic_append')) { $arguments+="/export:$export=sharpest_export_$export" }
        & $dispatch[0].Path @arguments
        if($LASTEXITCODE -ne 0) { throw "诊断变体链接失败：$name" }
        $links+=[ordered]@{Implementation=$name;Padding=$padding;Arguments=$arguments}
    }
    [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$false;ParentCommit=(git rev-parse HEAD);
        SourcesSHA256=$hashes;Links=$links;Tools=$dispatch;
        Scope='Diagnostic COFF padding before CRT code; unchanged program/startup objects and CPU policy. No production padding or process-memory claim.'} |
        ConvertTo-Json -Depth 7 | Set-Content "$output/origin.json" -Encoding utf8
    Copy-Item eng/analyze-code-layout.py "$output/verify.py"
    py -X utf8 "$output/verify.py" $output --images-only
    if($LASTEXITCODE -ne 0) { throw '隔离条件不成立，停止采样。' }
    $dumpbin=Join-Path (Split-Path -Parent $dispatch[0].Path) 'dumpbin.exe'
    foreach($binary in Get-ChildItem "$output/native" -Recurse -File -Filter '*.dll') {
        & $dumpbin /nologo /headers /exports /imports /pdata $binary.FullName | Set-Content "$($binary.FullName).pe.txt" -Encoding utf8
        if($LASTEXITCODE -ne 0) { throw 'PE 检查失败。' }
        & $dumpbin /nologo /disasm:nobytes $binary.FullName | Set-Content "$($binary.FullName).disasm.txt" -Encoding utf8
        if($LASTEXITCODE -ne 0) { throw '反汇编失败。' }
    }
    [ordered]@{RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);PowerScheme=@(powercfg /getactivescheme)} |
        ConvertTo-Json -Depth 5 | Set-Content "$output/sampling/machine.json" -Encoding utf8
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    $implementations=@('Current','Pad16','Pad32','Pad48','Previous','Rust')
    foreach($name in $implementations) {
        dotnet "$output/host/LayoutProbe.dll" check $output $name -1 "$output/checks/$name.json.gz"
        if($LASTEXITCODE -ne 0) { throw "正确性检查失败：$name" }
    }
    $order=@()
    for($index=0;$index -lt 7;$index++) {
        $sequence=@(for($step=0;$step -lt 6;$step++) { $implementations[($index+$step)%6] })
        if($index%2) { [array]::Reverse($sequence) }
        foreach($name in $sequence) {
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$name}
            dotnet "$output/host/LayoutProbe.dll" costs $output $name $index "$output/sampling/$index-$name.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$name" }
        }
        Write-Output "完成代码位置干预第 $($index+1)/7 组。"
    }
    $order | ConvertTo-Json | Set-Content "$output/sampling/order.json" -Encoding utf8
    py -X utf8 "$output/verify.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '独立复核失败。' }
}
finally { $env:DOTNET_TieredCompilation=$previousTiered;$env:DOTNET_TieredPGO=$previousPGO;Pop-Location }
