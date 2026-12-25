param(
    [string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-storage-reuse-win-x64",
    [string]$ValidationDirectory=''
)
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$savedTiered=$env:DOTNET_TieredCompilation
$savedPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '等待测试和编译完成后再测量。' }
    if($env:SHARPEST_TARGET_CPU -or $env:SHARPEST_TARGET_FEATURES -or $env:SHARPEST_LLVM_PASSES) { throw '固定默认 x86-64/O2。' }
    if(!$ValidationDirectory) {
        $ValidationDirectory="artifacts/storage-reuse-validation-$(Get-Date -Format 'yyyy-MM-dd-HHmmss')"
        & "$PSScriptRoot/verify-storage-reuse.ps1" -OutputDirectory $ValidationDirectory
    }
    $root=(Get-Location).Path
    $parent='benchmarks/results/2026-12-25-borrow-projection-costs-win-x64'
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw "证据目录已存在：$output" }
    $tested=Get-Content "$ValidationDirectory/tested-inputs.json" -Raw | ConvertFrom-Json
    foreach($entry in $tested.SHA256.PSObject.Properties) {
        if((Get-FileHash -LiteralPath $entry.Name -Algorithm SHA256).Hash -ne $entry.Value) { throw "回归输入或程序集已变化：$($entry.Name)" }
    }
    New-Item -ItemType Directory -Path $output,"$output/host","$output/check","$output/process-sampling","$output/compile-sampling","$output/verification" | Out-Null
    Copy-Item "$ValidationDirectory/verify-final.log","$ValidationDirectory/tested-inputs.json" -Destination "$output/verification"
    Copy-Item tests/Sharpest.Compiler.Tests/TestResults/sharpest.trx -Destination "$output/verification/full-release.trx"
    foreach($source in $tested.SHA256.PSObject.Properties.Name | Where-Object { $_ -match '/bin/' }) {
        $destination=Join-Path $output "verification/assemblies/$source"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
        Copy-Item -LiteralPath $source -Destination $destination
    }
    if(Test-Path "$ValidationDirectory/diagnostics") { Copy-Item "$ValidationDirectory/diagnostics" -Destination "$output/verification/diagnostics" -Recurse }
    Copy-Item "$parent/host/*" -Destination "$output/host"
    $sources=@($tested.SHA256.PSObject.Properties.Name | Where-Object { $_ -notmatch '/bin/' }) +
        @('benchmarks/borrow-projection/Kernels.sp','benchmarks/borrow-projection/main.rs','benchmarks/storage-reuse/Scalar.sp',
          'benchmarks/borrow-projection/host/Program.cs','benchmarks/borrow-projection/host/Host.csproj',
          'benchmarks/borrow-projection/host/packages.lock.json','benchmarks/retained-objects/host/HeapObservation.cs',
          'eng/measure-storage-reuse.ps1','eng/verify-storage-reuse.ps1','eng/analyze-storage-reuse.py','eng/check-storage-reuse.py','eng/analyze-borrow-projection-costs.py',
          'eng/analyze-variant-pattern-costs.py','eng/verify-ref-local-codegen.py','eng/inspect-codegen.ps1')
    foreach($source in $sources | Sort-Object -Unique) {
        $destination=Join-Path $output "sources/$source"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
        Copy-Item -LiteralPath $source -Destination $destination
    }
    foreach($profile in @('dev','release')) {
        $native="$output/native/$profile"
        New-Item -ItemType Directory -Path $native | Out-Null
        Copy-Item "$parent/native/$profile/rust*" -Destination $native
        Copy-Item "$parent/native/$profile/sharpest.dll" -Destination "$native/previous.dll"
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/borrow-projection/Kernels.sp --export fields=Sharpest.BorrowProjection.Kernels.Fields --export rebuild=Sharpest.BorrowProjection.Kernels.Rebuild --profile $profile -o "$native/sharpest.dll"
        if($LASTEXITCODE -ne 0) { throw "Sharpest $profile 构建失败。" }
        & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $native
    }
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    foreach($profile in @('dev','release')) {
        foreach($kind in @('Sharpest','Rust','Previous')) {
            dotnet "$output/host/Host.dll" check "$output/native/$profile/$($kind.ToLowerInvariant()).dll" $kind 0 "$output/check/$profile-$kind.json.gz"
            if($LASTEXITCODE -ne 0) { throw "边界检查失败：$profile/$kind" }
        }
    }
    [ordered]@{OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);
        PowerScheme=@(powercfg /getactivescheme)} | ConvertTo-Json -Depth 5 | Set-Content "$output/process-sampling/machine.json" -Encoding utf8
    $order=@()
    for($index=0;$index -lt 7;$index++) {
        $kinds=@('Sharpest','Rust','Previous','DotNetJIT')
        for($step=0;$step -lt 4;$step++) {
            $kind=$kinds[($index+$step)%4]
            $binary=if($kind -eq 'DotNetJIT') { '-' } else { "$output/native/release/$($kind.ToLowerInvariant()).dll" }
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$kind}
            dotnet "$output/host/Host.dll" costs $binary $kind $index "$output/process-sampling/$index-$kind.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$kind" }
        }
        Write-Output "已完成第 $($index+1)/7 组独立计时进程。"
    }
    $order | ConvertTo-Json | Set-Content "$output/process-sampling/order.json" -Encoding utf8
    $builds=@()
    foreach($index in -2..6) {
        foreach($case in @('projection','scalar')) {
            $variants=if(($index -band 1) -eq 0) { @('Candidate','O2Only') } else { @('O2Only','Candidate') }
            foreach($variant in $variants) {
                $directory="$output/compile-sampling/$index-$case-$variant"
                New-Item -ItemType Directory -Path $directory | Out-Null
                $arguments=@('src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library')
                if($case -eq 'projection') {
                    $arguments+=@('benchmarks/borrow-projection/Kernels.sp','--export','fields=Sharpest.BorrowProjection.Kernels.Fields','--export','rebuild=Sharpest.BorrowProjection.Kernels.Rebuild')
                } else { $arguments+=@('benchmarks/storage-reuse/Scalar.sp','--export','run=StorageReuse.Scalar.Run') }
                $arguments+=@('--profile','release','-o',"$directory/sharpest.dll")
                $env:SHARPEST_LLVM_PASSES=if($variant -eq 'O2Only') { 'default<O2>' } else { $null }
                $clock=[Diagnostics.Stopwatch]::StartNew()
                $messages=@(dotnet @arguments 2>&1)
                $clock.Stop()
                if($LASTEXITCODE -ne 0) { throw "构建采样失败：$index/$case/$variant" }
                $messages | Set-Content "$directory/build.log" -Encoding utf8
                $builds+=[ordered]@{Index=$index;Case=$case;Variant=$variant;Warmup=($index -lt 0);
                    ElapsedTicks=$clock.ElapsedTicks;Frequency=[Diagnostics.Stopwatch]::Frequency;
                    Directory=[IO.Path]::GetRelativePath($output,$directory).Replace('\','/')}
            }
        }
    }
    $env:SHARPEST_LLVM_PASSES=$null
    $builds | ConvertTo-Json -Depth 4 | Set-Content "$output/compile-sampling/samples.json" -Encoding utf8
    $hashes=[ordered]@{}
    foreach($file in Get-ChildItem -LiteralPath $output -Recurse -File) {
        $hashes[[IO.Path]::GetRelativePath($output,$file.FullName).Replace('\','/')]=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    [ordered]@{PrimaryBaseline='Rust';SupplementaryBaseline='DotNetJIT';FullAcceptance=$false;CompilerChanged=$true;
        ParentCommit=(git rev-parse HEAD);ParentArchive=[IO.Path]::GetRelativePath($output,(Resolve-Path $parent).Path).Replace('\','/');
        ParentArchiveSHA256=(Get-FileHash "$parent/archive.json" -Algorithm SHA256).Hash;SHA256=$hashes} |
        ConvertTo-Json -Depth 6 | Set-Content "$output/provenance.json" -Encoding utf8
    py -X utf8 "$PSScriptRoot/analyze-storage-reuse.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '独立证据复核失败。' }
} finally {
    $env:DOTNET_TieredCompilation=$savedTiered;$env:DOTNET_TieredPGO=$savedPGO;$env:SHARPEST_LLVM_PASSES=$null
    Pop-Location
}
