param([string]$InputDirectory='benchmarks/results/2026-12-24-variant-patterns-win-x64',
      [string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-variant-pattern-costs-win-x64",
      [string]$PythonExecutable='python')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    $probe=& $PythonExecutable -c 'print("sharpest-python-ready")'
    if($LASTEXITCODE -ne 0 -or $probe -ne 'sharpest-python-ready') { throw '请使用 -PythonExecutable 指向可执行 Python 3，不能使用未生效的应用别名。' }
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请等待测试或 Rust 编译结束后再计时。' }
    $inputRoot=(Resolve-Path -LiteralPath $InputDirectory).Path
    $output=[IO.Path]::GetFullPath((Join-Path (Get-Location).Path $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
    dotnet build benchmarks/variant-patterns/host/Host.csproj -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw '请先还原并构建采样宿主。' }
    New-Item -ItemType Directory -Path "$output/host","$output/process-sampling","$output/heap","$output/memory" | Out-Null
    Copy-Item -LiteralPath "$inputRoot/codegen" -Destination "$output/codegen" -Recurse
    Copy-Item benchmarks/variant-patterns/host/bin/Release/net10.0/* -Destination "$output/host" -Exclude '*.pdb'
    $hostDll="$output/host/Host.dll"
    [ordered]@{ RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);
        PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count;
        Notes='Frozen native images. Host build precedes all sampling. Each worker loads one native implementation. No heap callbacks in timing or working-set processes; host tiering/PGO disabled for consistent FFI loops.' } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/process-sampling/machine.json" -Encoding utf8
    $env:DOTNET_TieredCompilation='0'; $env:DOTNET_TieredPGO='0'
    $order=@()
    for($index=0;$index -lt 7;$index++) {
        $implementations=if($index%2 -eq 0) { @('Sharpest','Rust') } else { @('Rust','Sharpest') }
        foreach($implementation in $implementations) {
            $order+=[ordered]@{ ProcessIndex=$index;Implementation=$implementation }
            dotnet $hostDll costs "$output/codegen/native/$($implementation.ToLowerInvariant()).dll" $implementation $index "$output/process-sampling/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$implementation" }
        }
        Write-Output "已完成第 $($index+1)/7 对独立计时进程。"
    }
    $order | ConvertTo-Json | Set-Content -LiteralPath "$output/process-sampling/order.json" -Encoding utf8
    foreach($implementation in @('Sharpest','Rust')) {
        dotnet $hostDll heap "$output/codegen/native/$($implementation.ToLowerInvariant()).dll" $implementation 0 "$output/heap/$implementation.json.gz"
        if($LASTEXITCODE -ne 0) { throw "原产物堆观察失败：$implementation" }
    }
    $memoryOrder=@()
    for($index=0;$index -lt 7;$index++) {
        $kinds=@('Empty','Sharpest','Rust')
        for($step=0;$step -lt 3;$step++) {
            $implementation=$kinds[($step+$index)%3]
            $binary=if($implementation -eq 'Empty') { '-' } else { "$output/codegen/native/$($implementation.ToLowerInvariant()).dll" }
            $memoryOrder+=[ordered]@{ ProcessIndex=$index;Implementation=$implementation }
            dotnet $hostDll memory $binary $implementation $index "$output/memory/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "进程内存观察失败：$index/$implementation" }
        }
    }
    $memoryOrder | ConvertTo-Json | Set-Content -LiteralPath "$output/memory/order.json" -Encoding utf8
    [ordered]@{ PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$false;FreshFullCompilerRegression=$false;
        InputArchive=$InputDirectory.Replace('\','/');ParentCommit=(git rev-parse HEAD);
        FrozenInputManifestSHA256=(Get-FileHash -LiteralPath "$inputRoot/archive-manifest.json" -Algorithm SHA256).Hash;
        HostSHA256=(Get-FileHash -LiteralPath $hostDll -Algorithm SHA256).Hash;
        SharpestSHA256=(Get-FileHash -LiteralPath "$output/codegen/native/sharpest.dll" -Algorithm SHA256).Hash;
        RustSHA256=(Get-FileHash -LiteralPath "$output/codegen/native/rust.dll" -Algorithm SHA256).Hash } |
        ConvertTo-Json | Set-Content -LiteralPath "$output/origin.json" -Encoding utf8
    & $PythonExecutable -X utf8 "$PSScriptRoot/analyze-variant-pattern-costs.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '原始采样核验失败。' }
}
finally {
    $env:DOTNET_TieredCompilation=$previousTiered; $env:DOTNET_TieredPGO=$previousPGO
    Pop-Location
}
