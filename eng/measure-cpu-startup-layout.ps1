param([string]$InputDirectory='artifacts/cpu-startup-evidence',
      [string]$OutputDirectory='artifacts/cpu-startup-layout')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请等待回归和编译结束。' }
    $inputRoot=(Resolve-Path -LiteralPath $InputDirectory).Path
    $output=[IO.Path]::GetFullPath((Join-Path (Get-Location).Path $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
    $parent=(Resolve-Path 'benchmarks/results/2026-12-24-cpu-dispatch-win-x64').Path
    New-Item -ItemType Directory -Path "$output/baseline","$output/native","$output/host","$output/timing-host","$output/sources/eng","$output/checks","$output/process-sampling" | Out-Null
    Copy-Item -LiteralPath "$inputRoot/archive.json" -Destination "$output/parent-archive.json"
    Copy-Item -LiteralPath "$parent/archive.json" -Destination "$output/dispatch-archive.json"
    Copy-Item -LiteralPath "$inputRoot/analysis.json" -Destination "$output/parent-analysis.json"
    Copy-Item -LiteralPath "$inputRoot/native/Previous/O2/append.dll" -Destination "$output/baseline/sharpest.dll"
    Copy-Item -LiteralPath "$inputRoot/native/Rust/rust.dll" -Destination "$output/baseline/rust.dll"
    Copy-Item -LiteralPath "$inputRoot/native/Production/O2/append.dll" -Destination "$output/baseline/production.dll"
    Copy-Item -LiteralPath "$inputRoot/native/Production/O2/append.dll.obj" -Destination "$output/native/append.obj"
    Copy-Item -LiteralPath "$inputRoot/native/Production/O2/append.dll.startup.obj" -Destination "$output/native/append.startup.obj"
    Copy-Item "$parent/host/*" -Destination "$output/host"
    Copy-Item "$inputRoot/timing-host/*" -Destination "$output/timing-host"
    foreach($name in @('measure-cpu-startup-layout.ps1','analyze-cpu-startup-layout.py','analyze-cpu-startup.py','analyze-string-append-costs.py','verify-stack-probes.py')) {
        Copy-Item -LiteralPath "eng/$name" -Destination "$output/sources/eng"
    }
    $tools=(Get-Content -LiteralPath "$parent/build.json" -Raw | ConvertFrom-Json).Tools
    $linker=$tools[0].Path
    $arguments=@('/nologo','/machine:x64','/dll','/noentry','/include:sharpest_dll_entry','/nodefaultlib','/opt:ref','/opt:icf','/Brepro',
        "/out:$output/native/diagnostic.dll","/map:$output/native/diagnostic.map","$output/native/append.obj",
        $tools[3].Path,$tools[1].Path,$tools[2].Path,"$output/native/append.startup.obj",
        '/export:cpu_init=__isa_available_init','/export:isa_available=__isa_available,DATA','/export:isa_enabled=__isa_enabled,DATA',
        '/export:isa_inverted=__isa_inverted,DATA','/export:favor=__favor,DATA')
    foreach($name in @('append','concat_loop','self_append','dynamic_append')) { $arguments+="/export:$name=sharpest_export_$name" }
    & $linker @arguments
    if($LASTEXITCODE -ne 0) { throw '诊断链接失败。' }
    [ordered]@{Arguments=$arguments;Tools=$tools;Scope='Same production code/data and RVAs; noentry diagnostic dispatch intervention only.'} |
        ConvertTo-Json -Depth 6 | Set-Content "$output/build.json" -Encoding utf8
    Copy-Item eng/analyze-cpu-startup-layout.py "$output/verify.py"
    py -X utf8 "$output/verify.py" $output --images-only
    if($LASTEXITCODE -ne 0) { throw '生产布局未保持，停止采样。' }
    $dumpbin=Join-Path (Split-Path -Parent $linker) 'dumpbin.exe'
    & $dumpbin /nologo /headers /exports /imports /pdata "$output/native/diagnostic.dll" | Set-Content "$output/native/diagnostic.dll.pe.txt" -Encoding utf8
    if($LASTEXITCODE -ne 0) { throw 'PE 检查失败。' }
    & $dumpbin /nologo /disasm:nobytes "$output/native/diagnostic.dll" | Set-Content "$output/native/diagnostic.dll.disasm.txt" -Encoding utf8
    if($LASTEXITCODE -ne 0) { throw '反汇编失败。' }
    [ordered]@{RecordedAt=(Get-Date).ToString('o');CPU=@(Get-CimInstance Win32_Processor | Select-Object Name);PowerScheme=@(powercfg /getactivescheme)} |
        ConvertTo-Json -Depth 5 | Set-Content "$output/process-sampling/machine.json" -Encoding utf8
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    foreach($implementation in @('Default','Initialized')) {
        dotnet "$output/host/DispatchProbe.dll" check $output strings $implementation "$output/checks/$implementation.json.gz"
        if($LASTEXITCODE -ne 0) { throw '字符串输出检查失败。' }
    }
    $implementations=@('Frozen','Default','Initialized','Rust');$order=@()
    for($index=0;$index -lt 7;$index++) {
        $sequence=@(for($step=0;$step -lt 4;$step++) { $implementations[($index+$step)%4] })
        if($index%2) { [array]::Reverse($sequence) }
        foreach($implementation in $sequence) {
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$implementation}
            dotnet "$output/host/DispatchProbe.dll" costs $output $implementation $index "$output/process-sampling/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "诊断计时失败：$index/$implementation" }
        }
        Write-Output "完成生产布局干预第 $($index+1)/7 组。"
    }
    $order | ConvertTo-Json | Set-Content "$output/process-sampling/order.json" -Encoding utf8
    py -X utf8 "$output/verify.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '独立复核失败。' }
}
finally { $env:DOTNET_TieredCompilation=$previousTiered;$env:DOTNET_TieredPGO=$previousPGO;Pop-Location }
