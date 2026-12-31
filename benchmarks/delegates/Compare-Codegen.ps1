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
& dotnet $cli build-library (Join-Path $PSScriptRoot 'InferredKernels.sp') --export callback_select=Kernels.Select --profile release -o (Join-Path $output 'sharpest-inferred.dll')
if ($LASTEXITCODE -ne 0) { throw 'Sharpest inferred method group kernel build failed.' }
& dotnet $cli build-library (Join-Path $PSScriptRoot 'BorrowedKernels.sp') --export callback_select=Kernels.Select --profile release -o (Join-Path $output 'sharpest-borrowed.dll')
if ($LASTEXITCODE -ne 0) { throw 'Sharpest borrowed result kernel build failed.' }
$optional = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'OptionalKernels.sp') -Raw
$explicit = $optional.Replace('=> transform(value);', '=> transform(value, 3);')
if ($explicit -eq $optional) { throw 'Optional call marker not found.' }
$explicitPath = Join-Path $output 'ExplicitKernels.sp'
Set-Content -LiteralPath $explicitPath -Value $explicit -Encoding utf8
foreach ($kernel in @(@((Join-Path $PSScriptRoot 'OptionalKernels.sp'), 'sharpest-optional'), @($explicitPath, 'sharpest-explicit'))) {
    & dotnet $cli build-library $kernel[0] --export callback_select=Kernels.Select --profile release -o (Join-Path $output ($kernel[1] + '.dll'))
    if ($LASTEXITCODE -ne 0) { throw "$($kernel[1]) kernel build failed." }
}
if ((Get-FileHash (Join-Path $output 'sharpest-optional.ll')).Hash -ne (Get-FileHash (Join-Path $output 'sharpest-explicit.ll')).Hash) {
    throw 'Omitted and explicit delegate arguments produced different LLVM IR.'
}
foreach ($kernel in @(@('rust.rs', 'rust'), @('inferred.rs', 'rust-inferred'), @('borrowed.rs', 'rust-borrowed'), @('optional.rs', 'rust-optional'))) {
    & rustc (Join-Path $PSScriptRoot $kernel[0]) --crate-type lib --edition 2024 -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=obj -o (Join-Path $output ($kernel[1] + '.obj'))
    if ($LASTEXITCODE -ne 0) { throw "$($kernel[1]) kernel build failed." }
    & rustc (Join-Path $PSScriptRoot $kernel[0]) --crate-type cdylib --edition 2024 -C opt-level=2 -C panic=abort -C target-cpu=x86-64 -o (Join-Path $output ($kernel[1] + '.dll'))
    if ($LASTEXITCODE -ne 0) { throw "$($kernel[1]) probe library build failed." }
}
if (!('DelegateCodegenProbe' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'Probe.cs') }
foreach ($name in @('sharpest', 'sharpest-generic', 'rust', 'sharpest-optional', 'sharpest-explicit', 'rust-optional')) {
    [DelegateCodegenProbe]::Verify((Join-Path $output "$name.dll"))
}
foreach ($name in @('sharpest-inferred', 'rust-inferred')) {
    [DelegateCodegenProbe]::Verify((Join-Path $output "$name.dll"), $true)
}
foreach ($name in @('sharpest-borrowed', 'rust-borrowed')) {
    [DelegateCodegenProbe]::VerifyBorrowed((Join-Path $output "$name.dll"))
}

$locator = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$installation = & $locator -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if ($LASTEXITCODE -ne 0 -or !$installation) { throw 'MSVC x64 tools not found.' }
$toolset = Get-ChildItem -LiteralPath (Join-Path $installation 'VC/Tools/MSVC') -Directory |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
$dumpbin = Join-Path $toolset.FullName 'bin/Hostx64/x64/dumpbin.exe'
foreach ($name in @('sharpest', 'sharpest-generic', 'rust', 'sharpest-inferred', 'rust-inferred', 'sharpest-borrowed', 'rust-borrowed', 'sharpest-optional', 'sharpest-explicit', 'rust-optional')) {
    & $dumpbin /nologo /disasm /relocations /symbols (Join-Path $output "$name.obj") |
        Set-Content -LiteralPath (Join-Path $output "$name.asm") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "$name disassembly failed." }
    $stream = [IO.File]::OpenRead((Join-Path $output "$name.obj"))
    $reader = [Reflection.PortableExecutable.PEReader]::new($stream)
    try { $objectCode = ($reader.PEHeaders.SectionHeaders | Where-Object Name -eq '.text' | Measure-Object SizeOfRawData -Sum).Sum }
    finally { $reader.Dispose(); $stream.Dispose() }
    $stream = [IO.File]::OpenRead((Join-Path $output "$name.dll"))
    $reader = [Reflection.PortableExecutable.PEReader]::new($stream)
    try {
        $linkedCode = ($reader.PEHeaders.SectionHeaders | Where-Object Name -eq '.text' | Measure-Object VirtualSize -Sum).Sum
        $imageSize = $reader.PEHeaders.PEHeader.SizeOfImage
    }
    finally { $reader.Dispose(); $stream.Dispose() }
    Write-Output "$name`: object .text sum=$objectCode; linked .text virtual=$linkedCode; DLL bytes=$((Get-Item (Join-Path $output "$name.dll")).Length); PE SizeOfImage=$imageSize"
}
Write-Output "Code-generation artifacts: $output"
