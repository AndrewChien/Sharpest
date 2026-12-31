$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$output = Join-Path $repo 'artifacts/delegates'
$cli = Join-Path $repo 'src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll'
New-Item -ItemType Directory -Path $output -Force | Out-Null

& dotnet build (Join-Path $repo 'src/Sharpest.Cli/Sharpest.Cli.csproj') -c Release --no-restore --nologo
if ($LASTEXITCODE -ne 0) { throw 'Sharpest CLI build failed.' }
& dotnet $cli build-library (Join-Path $PSScriptRoot 'Kernels.sp') --export callback_select=Kernels.Select --profile release -o (Join-Path $output 'sharpest.dll')
if ($LASTEXITCODE -ne 0) { throw 'Sharpest kernel build failed.' }
& dotnet $cli build-library (Join-Path $PSScriptRoot 'GenericKernels.sp') --export callback_select=Kernels.Select --profile release -o (Join-Path $output 'sharpest-generic.dll')
if ($LASTEXITCODE -ne 0) { throw 'Sharpest generic kernel build failed.' }
& rustc (Join-Path $PSScriptRoot 'rust.rs') --crate-type lib --edition 2024 -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=obj -o (Join-Path $output 'rust.obj')
if ($LASTEXITCODE -ne 0) { throw 'Rust kernel build failed.' }
& rustc (Join-Path $PSScriptRoot 'rust.rs') --crate-type cdylib --edition 2024 -C opt-level=2 -C panic=abort -C target-cpu=x86-64 -o (Join-Path $output 'rust.dll')
if ($LASTEXITCODE -ne 0) { throw 'Rust probe library build failed.' }
if (!('DelegateCodegenProbe' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'Probe.cs') }
foreach ($name in @('sharpest', 'sharpest-generic', 'rust')) {
    [DelegateCodegenProbe]::Verify((Join-Path $output "$name.dll"))
}

$locator = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$installation = & $locator -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if ($LASTEXITCODE -ne 0 -or !$installation) { throw 'MSVC x64 tools not found.' }
$toolset = Get-ChildItem -LiteralPath (Join-Path $installation 'VC/Tools/MSVC') -Directory |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
$dumpbin = Join-Path $toolset.FullName 'bin/Hostx64/x64/dumpbin.exe'
foreach ($name in @('sharpest', 'sharpest-generic', 'rust')) {
    & $dumpbin /nologo /disasm /relocations /symbols (Join-Path $output "$name.obj") |
        Set-Content -LiteralPath (Join-Path $output "$name.asm") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "$name disassembly failed." }
}
Write-Output "Code-generation artifacts: $output"
