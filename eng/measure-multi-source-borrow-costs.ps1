param([string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-multi-source-costs-win-x64",
      [string]$ParentGateDirectory='benchmarks/results/2026-12-25-conditional-ref-win-x64/verification')
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请先等待测试或编译结束。' }
    if($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64' -or
       $env:SHARPEST_TARGET_FEATURES -or $env:SHARPEST_LLVM_PASSES) { throw '本实验使用默认 x86-64/O2 配置，不能覆盖 LLVM 配置。' }
    $root=(Get-Location).Path
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw "证据目录已存在：$output" }
    New-Item -ItemType Directory -Path $output,"$output/host","$output/check","$output/heap","$output/memory","$output/process-sampling" | Out-Null
    dotnet restore benchmarks/multi-source-borrows/host/Host.csproj --locked-mode
    if($LASTEXITCODE -ne 0) { throw '宿主锁定还原失败。' }
    dotnet build benchmarks/multi-source-borrows/host/Host.csproj -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    $rustVersion=rustc -vV
    if($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '本实验固定 Rust 1.98.1。' }
    foreach($profile in @('dev','release')) {
        $native="$output/native/$profile"
        New-Item -ItemType Directory -Path $native | Out-Null
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/multi-source-borrows/Kernels.sp benchmarks/multi-source-borrows/Retained.sp --export scalar=Sharpest.MultiSourceBorrows.Kernels.Scalar --export fields=Sharpest.MultiSourceBorrows.Kernels.Fields --export owned=Sharpest.MultiSourceBorrows.Kernels.Owned --export retained=Sharpest.MultiSourceBorrows.RetainedKernels.Retained --profile $profile -o "$native/sharpest.dll"
        if($LASTEXITCODE -ne 0) { throw "Sharpest $profile 构建失败。" }
        $optimization=if($profile -eq 'release') { '2' } else { '0' }
        rustc benchmarks/multi-source-borrows/costs.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C "opt-level=$optimization" -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $native
        if($LASTEXITCODE -ne 0) { throw "Rust $profile 构建失败。" }
        & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $native
    }
    Copy-Item benchmarks/multi-source-borrows/host/bin/Release/net10.0/* -Destination "$output/host" -Exclude '*.pdb'
    $hostDll="$output/host/Host.dll"
    $sources=@('benchmarks/multi-source-borrows/Kernels.sp','benchmarks/multi-source-borrows/Retained.sp',
        'benchmarks/multi-source-borrows/main.rs','benchmarks/multi-source-borrows/costs.rs',
        'benchmarks/multi-source-borrows/host/Host.csproj','benchmarks/multi-source-borrows/host/packages.lock.json',
        'benchmarks/multi-source-borrows/host/Program.cs','benchmarks/retained-objects/host/HeapObservation.cs',
        'eng/measure-multi-source-borrow-costs.ps1','eng/analyze-multi-source-borrow-costs.py','eng/check-multi-source-borrow-costs.py',
        'eng/analyze-variant-pattern-costs.py','eng/verify-ref-local-codegen.py','eng/inspect-codegen.ps1',
        'Directory.Build.props','global.json') +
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
    [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$false;ParentCommit=(git rev-parse HEAD);
        Target='x86_64-pc-windows-msvc';CPU='x86-64';SharpestLLVM='20.1.2';RustVersion=$rustVersion;
        Settings='dev O0, release O2; no LTO/PGO; one native implementation per independent host';SHA256=$hashes} |
        ConvertTo-Json -Depth 7 | Set-Content -LiteralPath "$output/provenance.json" -Encoding utf8
    [ordered]@{OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);
        PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/process-sampling/machine.json" -Encoding utf8
    $env:DOTNET_TieredCompilation='0'; $env:DOTNET_TieredPGO='0'
    foreach($profile in @('dev','release')) {
        foreach($implementation in @('Sharpest','Rust')) {
            dotnet $hostDll check "$output/native/$profile/$($implementation.ToLowerInvariant()).dll" $implementation 0 "$output/check/$profile-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "边界输出失败：$profile/$implementation" }
        }
    }
    $order=@()
    for($index=0;$index -lt 7;$index++) {
        $implementations=if($index%2 -eq 0) { @('Sharpest','Rust') } else { @('Rust','Sharpest') }
        foreach($implementation in $implementations) {
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$implementation}
            dotnet $hostDll costs "$output/native/release/$($implementation.ToLowerInvariant()).dll" $implementation $index "$output/process-sampling/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$implementation" }
        }
        Write-Output "已完成第 $($index+1)/7 对计时进程。"
    }
    $order | ConvertTo-Json | Set-Content -LiteralPath "$output/process-sampling/order.json" -Encoding utf8
    foreach($implementation in @('Sharpest','Rust')) {
        dotnet $hostDll heap "$output/native/release/$($implementation.ToLowerInvariant()).dll" $implementation 0 "$output/heap/$implementation.json.gz"
        if($LASTEXITCODE -ne 0) { throw "原产物堆观察失败：$implementation" }
    }
    $memoryOrder=@()
    for($index=0;$index -lt 7;$index++) {
        $kinds=@('Empty','Sharpest','Rust')
        for($step=0;$step -lt 3;$step++) {
            $implementation=$kinds[($step+$index)%3]
            $binary=if($implementation -eq 'Empty') { '-' } else { "$output/native/release/$($implementation.ToLowerInvariant()).dll" }
            $memoryOrder+=[ordered]@{ProcessIndex=$index;Implementation=$implementation}
            dotnet $hostDll memory $binary $implementation $index "$output/memory/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "内存观察失败：$index/$implementation" }
        }
    }
    $memoryOrder | ConvertTo-Json | Set-Content -LiteralPath "$output/memory/order.json" -Encoding utf8
    py -X utf8 "$PSScriptRoot/analyze-multi-source-borrow-costs.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '独立核验失败。' }
    py -X utf8 "$PSScriptRoot/check-multi-source-borrow-costs.py" $output --parent-gate $ParentGateDirectory --save
    if($LASTEXITCODE -ne 0) { throw '独立破坏检查失败。' }
} finally {
    $env:DOTNET_TieredCompilation=$previousTiered; $env:DOTNET_TieredPGO=$previousPGO
    Pop-Location
}
