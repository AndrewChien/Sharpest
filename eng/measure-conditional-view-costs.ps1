param([string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-conditional-view-costs-win-x64")
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请先等待测试或编译结束。' }
    $root=(Get-Location).Path
    $parent=Join-Path $root 'benchmarks/results/2026-12-25-conditional-views-win-x64-all-branches'
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw "证据目录已存在：$output" }
    py -X utf8 "$parent/verification/verify.py" --worktree
    if($LASTEXITCODE -ne 0) { throw '父轮归档或工作区输入复核失败。' }
    if((Get-FileHash benchmarks/conditional-views/Kernels.sp).Hash -ne
       (Get-FileHash "$parent/sources/benchmarks/conditional-views/Kernels.sp").Hash) { throw '共享 C# 输入与冻结负载不一致。' }
    dotnet restore benchmarks/conditional-views/host/Host.csproj --locked-mode
    if($LASTEXITCODE -ne 0) { throw '宿主锁定还原失败。' }
    dotnet build benchmarks/conditional-views/host/Host.csproj -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    New-Item -ItemType Directory -Path $output,"$output/host","$output/check","$output/heap","$output/memory","$output/process-sampling" | Out-Null
    Copy-Item -LiteralPath "$parent/native","$parent/sources" -Destination $output -Recurse
    Copy-Item benchmarks/conditional-views/host/bin/Release/net10.0/* -Destination "$output/host" -Exclude '*.pdb'
    $sources=@('benchmarks/conditional-views/host/Program.cs','benchmarks/conditional-views/host/Host.csproj',
        'benchmarks/conditional-views/host/packages.lock.json','benchmarks/retained-objects/host/HeapObservation.cs',
        'eng/measure-conditional-view-costs.ps1','eng/analyze-conditional-view-costs.py','eng/check-conditional-view-costs.py',
        'eng/analyze-variant-pattern-costs.py')
    foreach($source in $sources) {
        $snapshot=Join-Path $output "sources/$source"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $source -Destination $snapshot
    }
    $hashes=[ordered]@{}
    foreach($file in Get-ChildItem "$output/native","$output/host","$output/sources" -Recurse -File) {
        $hashes[[IO.Path]::GetRelativePath($output,$file.FullName).Replace('\','/')]=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$false;FreshFullCompilerRegression=$false;
        ParentCommit=(git rev-parse HEAD);PrimaryArchive=[IO.Path]::GetRelativePath($output,$parent).Replace('\','/');
        ParentArchiveSHA256=(Get-FileHash -LiteralPath "$parent/archive.json" -Algorithm SHA256).Hash;
        Settings='Frozen parent dev O0/release O2 images; no LTO/PGO; independent sequential hosts; timing excludes heap hooks';SHA256=$hashes} |
        ConvertTo-Json -Depth 7 | Set-Content -LiteralPath "$output/provenance.json" -Encoding utf8
    $env:DOTNET_TieredCompilation='0'; $env:DOTNET_TieredPGO='0'
    $overrides=@{}
    Get-ChildItem Env: | Where-Object { $_.Name -match '^(DOTNET_|COMPlus_)' } | ForEach-Object { $overrides[$_.Name]=$_.Value }
    [ordered]@{OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);
        PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count;
        RuntimeOverrides=$overrides} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/process-sampling/machine.json" -Encoding utf8
    $hostDll="$output/host/Host.dll"
    foreach($profile in @('dev','release')) {
        foreach($implementation in @('Sharpest','Rust')) {
            dotnet $hostDll check "$output/native/$profile/$($implementation.ToLowerInvariant()).dll" $implementation 0 - "$output/check/$profile-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "边界输出失败：$profile/$implementation" }
        }
    }
    $order=@()
    for($index=0;$index -lt 7;$index++) {
        $implementations=if($index%2 -eq 0) { @('Sharpest','Rust') } else { @('Rust','Sharpest') }
        foreach($implementation in $implementations) {
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$implementation}
            dotnet $hostDll costs "$output/native/release/$($implementation.ToLowerInvariant()).dll" $implementation $index - "$output/process-sampling/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$implementation" }
        }
        Write-Output "已完成第 $($index+1)/7 对计时进程。"
    }
    $order | ConvertTo-Json | Set-Content -LiteralPath "$output/process-sampling/order.json" -Encoding utf8
    foreach($implementation in @('Sharpest','Rust')) {
        dotnet $hostDll heap "$output/native/release/$($implementation.ToLowerInvariant()).dll" $implementation 0 - "$output/heap/$implementation.json.gz"
        if($LASTEXITCODE -ne 0) { throw "原产物堆观察失败：$implementation" }
    }
    $memoryOrder=@()
    foreach($export in @('read','mutate','nested')) {
        for($index=0;$index -lt 7;$index++) {
            $kinds=@('Empty','Sharpest','Rust')
            for($step=0;$step -lt 3;$step++) {
                $implementation=$kinds[($step+$index)%3]
                $binary=if($implementation -eq 'Empty') { '-' } else { "$output/native/release/$($implementation.ToLowerInvariant()).dll" }
                $memoryOrder+=[ordered]@{Export=$export;ProcessIndex=$index;Implementation=$implementation}
                dotnet $hostDll memory $binary $implementation $index $export "$output/memory/$export-$index-$implementation.json.gz"
                if($LASTEXITCODE -ne 0) { throw "内存观察失败：$export/$index/$implementation" }
            }
        }
    }
    $memoryOrder | ConvertTo-Json | Set-Content -LiteralPath "$output/memory/order.json" -Encoding utf8
    py -X utf8 "$PSScriptRoot/analyze-conditional-view-costs.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '独立分析失败。' }
    py -X utf8 "$PSScriptRoot/check-conditional-view-costs.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '独立破坏检查失败。' }
} finally {
    $env:DOTNET_TieredCompilation=$previousTiered; $env:DOTNET_TieredPGO=$previousPGO
    Pop-Location
}
