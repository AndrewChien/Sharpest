param([string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-cpu-startup-win-x64")
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$previousPath=$env:PATH
$previousTiered=$env:DOTNET_TieredCompilation
$previousPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请等待回归和 Rust 编译结束后再计时。' }
    if(($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or $env:SHARPEST_TARGET_FEATURES -or
        ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) { throw '需要通用 x86-64 和 O2。' }
    $root=(Get-Location).Path
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
    $parent=Join-Path $root 'benchmarks/results/2026-12-24-cpu-dispatch-win-x64'
    py -X utf8 "$parent/verify.py" $parent *> artifacts/cpu-startup-parent-verification.log
    if($LASTEXITCODE -ne 0) { throw '父证据复核失败。' }
    dotnet restore benchmarks/cpu-startup/StartupProbe.csproj --locked-mode
    if($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
    dotnet build benchmarks/cpu-startup/StartupProbe.csproj -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    New-Item -ItemType Directory -Path "$output/hosts/Production","$output/hosts/Previous","$output/timing-host","$output/native/Rust","$output/sources","$output/sampling","$output/regression" | Out-Null
    $bin=Join-Path $root 'benchmarks/cpu-startup/bin/Release/net10.0'
    foreach($implementation in @('Production','Previous')) {
        Get-ChildItem -LiteralPath $bin -File | Copy-Item -Destination "$output/hosts/$implementation"
    }
    Copy-Item -LiteralPath "$parent/host/Sharpest.Compiler.dll" -Destination "$output/hosts/Previous/Sharpest.Compiler.dll"
    Copy-Item "$parent/timing-host/*" -Destination "$output/timing-host"
    Copy-Item -LiteralPath "$parent/baseline/rust.dll" -Destination "$output/native/Rust/rust.dll"
    Copy-Item -LiteralPath "$parent/archive.json" -Destination "$output/parent-archive.json"
    $sources=@(git ls-files -- src tests examples lib Directory.Build.props global.json Sharpest.sln) +
        @('src/Sharpest.Compiler/NativeCpuStartup.cs','tests/Sharpest.Compiler.Tests/CpuStartupTests.cs',
          'benchmarks/strings/AppendKernels.sp','benchmarks/strings/AppendProbe.cs','benchmarks/memory-primitives/Probe.cs',
          'benchmarks/memory-primitives/Kernels.sp','benchmarks/strings/host/Program.cs',
          'eng/measure-cpu-startup.ps1','eng/analyze-cpu-startup.py','eng/test-cpu-startup-evidence.py',
          'eng/analyze-string-append-costs.py','eng/verify-stack-probes.py','eng/verify.ps1','docs/rfcs/0035-native-cpu-startup.md') +
        @(Get-ChildItem benchmarks/cpu-startup -File | ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) })
    $hashes=[ordered]@{}
    foreach($path in $sources | Sort-Object -Unique) {
        $snapshot=Join-Path $output "sources/$path"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $path -Destination $snapshot
        $hashes[$path.Replace('\','/')]=(Get-FileHash -LiteralPath $snapshot).Hash
    }
    Copy-Item -LiteralPath tests/Sharpest.Compiler.Tests/TestResults/sharpest.trx -Destination "$output/regression/full.trx"
    Copy-Item -LiteralPath tests/Sharpest.Compiler.Tests/TestResults/cpu-startup-focused.trx -Destination "$output/regression/focused.trx"
    foreach($log in Get-ChildItem artifacts -File -Filter 'cpu-startup-focused*.log') { Copy-Item -LiteralPath $log.FullName -Destination "$output/regression" }
    Copy-Item -LiteralPath artifacts/cpu-startup-full-verify.log -Destination "$output/regression/full.log"
    New-Item -ItemType Directory -Path "$output/regression/examples" | Out-Null
    Get-ChildItem artifacts/verify -File | Copy-Item -Destination "$output/regression/examples"
    $env:PATH=(Join-Path $bin 'runtimes/win-x64/native')+';'+$previousPath
    $env:DOTNET_TieredCompilation='0';$env:DOTNET_TieredPGO='0'
    foreach($implementation in @('Previous','Production')) {
        dotnet "$output/hosts/$implementation/StartupProbe.dll" build $output $implementation
        if($LASTEXITCODE -ne 0) { throw "构建观察失败：$implementation" }
        dotnet "$output/hosts/$implementation/StartupProbe.dll" check $output $implementation
        if($LASTEXITCODE -ne 0) { throw "输出或分派检查失败：$implementation" }
    }
    $vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    $linker=$env:SHARPEST_LINKER
    if(!$linker) {
        $installation=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
        $version=Get-ChildItem -LiteralPath (Join-Path $installation 'VC/Tools/MSVC') -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
        $linker=Join-Path $version.FullName 'bin/Hostx64/x64/link.exe'
    }
    $dumpbin=Join-Path (Split-Path -Parent $linker) 'dumpbin.exe'
    foreach($binary in Get-ChildItem "$output/native" -Recurse -File | Where-Object Extension -In '.dll','.exe') {
        & $dumpbin /nologo /headers /exports /imports /pdata $binary.FullName | Set-Content -LiteralPath "$($binary.FullName).pe.txt" -Encoding utf8
        if($LASTEXITCODE -ne 0) { throw 'PE 检查失败。' }
        & $dumpbin /nologo /disasm:nobytes $binary.FullName | Set-Content -LiteralPath "$($binary.FullName).disasm.txt" -Encoding utf8
        if($LASTEXITCODE -ne 0) { throw '反汇编失败。' }
    }
    [ordered]@{RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);
        PowerScheme=@(powercfg /getactivescheme)} | ConvertTo-Json -Depth 5 | Set-Content "$output/sampling/machine.json" -Encoding utf8
    $order=@()
    foreach($mode in @('costs','startup')) {
        $implementations=if($mode -eq 'costs') { @('Production','Previous','Rust') } else { @('Production','Previous') }
        for($index=0;$index -lt 7;$index++) {
            for($step=0;$step -lt $implementations.Count;$step++) {
                $implementation=$implementations[($index+$step)%$implementations.Count]
                $hostImplementation=if($implementation -eq 'Previous') { 'Previous' } else { 'Production' }
                $order+=[ordered]@{Mode=$mode;ProcessIndex=$index;Implementation=$implementation}
                dotnet "$output/hosts/$hostImplementation/StartupProbe.dll" $mode $output $implementation $index "$output/sampling/$mode-$index-$implementation.json.gz"
                if($LASTEXITCODE -ne 0) { throw "采样失败：$mode/$index/$implementation" }
            }
            Write-Output "完成 $mode 第 $($index+1)/7 组。"
        }
    }
    $order | ConvertTo-Json | Set-Content "$output/sampling/order.json" -Encoding utf8
    [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;CompilerChanged=$true;ParentCommit=(git rev-parse HEAD);
        ParentArchiveSHA256=(Get-FileHash -LiteralPath "$output/parent-archive.json").Hash;SourcesSHA256=$hashes;
        PreviousCompilerSHA256=(Get-FileHash -LiteralPath "$parent/host/Sharpest.Compiler.dll").Hash;
        RustSHA256=(Get-FileHash -LiteralPath "$parent/baseline/rust.dll").Hash;
        TimingHostSHA256=(Get-FileHash -LiteralPath "$parent/timing-host/Host.dll").Hash;
        Scope='Production on-demand CRT CPU startup; same generated program objects, Rust primary, steady state and warmed DLL/EXE startup reported separately. No cold-start or full memory claim.'} |
        ConvertTo-Json -Depth 6 | Set-Content "$output/origin.json" -Encoding utf8
    Copy-Item -LiteralPath eng/analyze-cpu-startup.py -Destination "$output/verify.py"
    py -X utf8 "$output/verify.py" $output --worktree $root --save
    if($LASTEXITCODE -ne 0) { throw '独立复核失败。' }
}
finally { $env:PATH=$previousPath;$env:DOTNET_TieredCompilation=$previousTiered;$env:DOTNET_TieredPGO=$previousPGO;Pop-Location }
