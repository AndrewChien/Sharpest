param([Parameter(Mandatory)][string]$NativeDirectory)

$ErrorActionPreference = 'Stop'
$nativeRoot = (Resolve-Path -LiteralPath $NativeDirectory).Path
$output = Join-Path $nativeRoot 'codegen'
if (Test-Path -LiteralPath $output) { throw "代码生成证据目录已存在：$output" }
$linker = $env:SHARPEST_LINKER
if (!$linker) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    $installation = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if ($LASTEXITCODE -ne 0) { throw 'MSVC 发现失败。' }
    $version = Get-ChildItem -LiteralPath (Join-Path $installation 'VC/Tools/MSVC') -Directory |
        Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    $linker = Join-Path $version.FullName 'bin/Hostx64/x64/link.exe'
}
$dumpbin = Join-Path (Split-Path -Parent $linker) 'dumpbin.exe'
if (!(Test-Path -LiteralPath $dumpbin)) { throw "找不到 dumpbin：$dumpbin" }
New-Item -ItemType Directory -Path $output | Out-Null
$binaries = @()
foreach ($implementation in @('sharpest', 'rust')) {
    $binary = Join-Path $nativeRoot "$implementation.dll"
    $hash = (Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash
    $assembly = & $dumpbin /nologo /disasm:nobytes $binary
    if ($LASTEXITCODE -ne 0) { throw "反汇编失败：$binary" }
    $assembly | Set-Content -LiteralPath (Join-Path $output "$implementation.disasm.txt") -Encoding utf8
    $metadata = & $dumpbin /nologo /headers /exports /imports /pdata $binary
    if ($LASTEXITCODE -ne 0) { throw "PE 元数据读取失败：$binary" }
    $metadata | Set-Content -LiteralPath (Join-Path $output "$implementation.pe.txt") -Encoding utf8
    if ((Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash -ne $hash) { throw "读取期间二进制发生改变：$binary" }
    $binaries += [ordered]@{ Implementation = $implementation; Path = $binary; SHA256 = $hash }
}
[ordered]@{
    PrimaryBaseline = 'Rust'
    RecordedAt = (Get-Date).ToString('o')
    Dumper = $dumpbin
    DumperSHA256 = (Get-FileHash -LiteralPath $dumpbin -Algorithm SHA256).Hash
    Binaries = $binaries
    Notes = @(
        'Disassembly comes from the actual measured DLLs; no recompilation is used for this evidence.',
        'Use export RVAs and .pdata ranges where available to identify hot functions; Rust CRT startup is outside kernel timing.',
        '*.ll is Sharpest input IR; *.codegen.ll is its post-pipeline module before instruction selection. rust.ll/rust.s come from the rustc invocation that also links rust.dll.',
        'Instruction count or identical assembly does not replace output checks, timing, live-heap measurement or deployment closure accounting.'
    )
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'manifest.json') -Encoding utf8
Write-Host "Sharpest / Rust 代码生成证据：$output"
