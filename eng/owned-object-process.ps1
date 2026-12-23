param(
    [Parameter(Mandatory)][string]$InputDirectory,
    [Parameter(Mandatory)][string]$OutputPath,
    [Parameter(Mandatory)][int]$ProcessIndex
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $OutputPath) { throw '进程报告已存在。' }
$summary = Get-Content -LiteralPath (Join-Path $InputDirectory 'summary.json') -Raw | ConvertFrom-Json
Add-Type -Path (Join-Path $InputDirectory 'sources/benchmarks/owned-objects/Probe.cs')
$sharpest = Join-Path $summary.NativeDirectory 'sharpest.dll'
$rust = Join-Path $summary.NativeDirectory 'rust.dll'
[ordered]@{
    Suite='owned-objects-v1'
    ProcessIndex=$ProcessIndex
    ProcessId=$PID
    RecordedAt=(Get-Date).ToString('o')
    HostVersion=[Environment]::Version.ToString()
    Owned=[OwnedObjectProbe]::Run($sharpest,$rust)
    Borrowed=[OwnedObjectProbe]::RunBorrowed($sharpest,$rust)
} | ConvertTo-Json -Depth 9 | Set-Content -LiteralPath $OutputPath -Encoding utf8
