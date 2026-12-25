param([string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-borrow-projection-costs-win-x64")
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请先等待测试或编译结束。' }
    $root=(Get-Location).Path
    $parent=Join-Path $root 'benchmarks/results/2026-12-25-borrow-projection-win-x64'
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw "证据目录已存在：$output" }
    py -X utf8 "$parent/verification/verify.py"
    if($LASTEXITCODE -ne 0) { throw '父轮归档复核失败。' }
    New-Item -ItemType Directory -Path $output,"$output/host","$output/check","$output/heap","$output/process-sampling" | Out-Null
    dotnet restore benchmarks/borrow-projection/host/Host.csproj --locked-mode
    if($LASTEXITCODE -ne 0) { throw '宿主锁定还原失败。' }
    dotnet build benchmarks/borrow-projection/host/Host.csproj -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    Copy-Item -LiteralPath "$parent/primary/native" -Destination "$output/native" -Recurse
    Copy-Item benchmarks/borrow-projection/host/bin/Release/net10.0/* -Destination "$output/host" -Exclude '*.pdb'
    $sources=@('benchmarks/borrow-projection/Kernels.sp','benchmarks/borrow-projection/main.rs',
        'benchmarks/borrow-projection/host/Program.cs','benchmarks/borrow-projection/host/Host.csproj',
        'benchmarks/borrow-projection/host/packages.lock.json','benchmarks/retained-objects/host/HeapObservation.cs',
        'eng/measure-borrow-projection-costs.ps1','eng/analyze-borrow-projection-costs.py','eng/check-borrow-projection-costs.py',
        'eng/analyze-variant-pattern-costs.py','Directory.Build.props','global.json') +
        @(Get-ChildItem src/Sharpest.Compiler/*.cs,src/Sharpest.Ownership/*.cs,src/*/*.csproj,src/*/packages.lock.json,src/Sharpest.Cli/Program.cs |
            ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) })
    $hashes=[ordered]@{}
    foreach($source in $sources) {
        $source=$source.Replace('\','/')
        $snapshot=Join-Path $output "sources/$source"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $source -Destination $snapshot
        $hashes["sources/$source"]=(Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash
    }
    foreach($file in @(Get-ChildItem "$output/native","$output/host" -Recurse -File)) {
        $hashes[[IO.Path]::GetRelativePath($output,$file.FullName).Replace('\','/')]=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    [ordered]@{PrimaryBaseline='Rust';SupplementaryBaseline='DotNetJIT';FullAcceptance=$false;CompilerChanged=$false;
        ParentCommit=(git rev-parse HEAD);PrimaryArchive=[IO.Path]::GetRelativePath($output,$parent).Replace('\','/');
        ParentArchiveSHA256=(Get-FileHash -LiteralPath "$parent/archive.json" -Algorithm SHA256).Hash;
        Settings='Frozen parent O0/O2 images; release timing; no heap hook during timing; rotating three implementations';SHA256=$hashes} |
        ConvertTo-Json -Depth 7 | Set-Content -LiteralPath "$output/provenance.json" -Encoding utf8
    [ordered]@{OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);
        PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/process-sampling/machine.json" -Encoding utf8
    $hostDll="$output/host/Host.dll"
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    foreach($profile in @('dev','release')) {
        foreach($implementation in @('Sharpest','Rust')) {
            dotnet $hostDll check "$output/native/$profile/$($implementation.ToLowerInvariant()).dll" $implementation 0 "$output/check/$profile-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "边界检查失败：$profile/$implementation" }
        }
    }
    $order=@()
    for($index=0;$index -lt 7;$index++) {
        $kinds=@('Sharpest','Rust','DotNetJIT')
        for($step=0;$step -lt 3;$step++) {
            $implementation=$kinds[($index+$step)%3]
            $binary=if($implementation -eq 'DotNetJIT') { '-' } else { "$output/native/release/$($implementation.ToLowerInvariant()).dll" }
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$implementation}
            dotnet $hostDll costs $binary $implementation $index "$output/process-sampling/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$implementation" }
        }
        Write-Output "已完成第 $($index+1)/7 组独立计时进程。"
    }
    $order | ConvertTo-Json | Set-Content -LiteralPath "$output/process-sampling/order.json" -Encoding utf8
    foreach($implementation in @('Sharpest','Rust')) {
        dotnet $hostDll heap "$output/native/release/$($implementation.ToLowerInvariant()).dll" $implementation 0 "$output/heap/$implementation.json.gz"
        if($LASTEXITCODE -ne 0) { throw "原产物堆观察失败：$implementation" }
    }
    py -X utf8 "$PSScriptRoot/analyze-borrow-projection-costs.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '独立核验失败。' }
} finally {
    $env:DOTNET_TieredCompilation=$previousTiered;$env:DOTNET_TieredPGO=$previousPGO
    Pop-Location
}
