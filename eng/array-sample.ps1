param([Parameter(Mandatory)][string]$InputDirectory,
      [Parameter(Mandatory)][ValidateSet('Sharpest', 'Rust')][string]$Implementation,
      [Parameter(Mandatory)][int]$ProcessIndex,
      [Parameter(Mandatory)][string]$ResultPath)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $ResultPath) { throw "采样结果已存在：$ResultPath" }
$inputRoot = (Resolve-Path -LiteralPath $InputDirectory).Path
Add-Type -Path (Join-Path $inputRoot 'sources/benchmarks/arrays/Probe.cs')
$binary = Join-Path $inputRoot "native/$($Implementation.ToLowerInvariant()).dll"
$samples = [ArrayProbe]::Measure($binary)
[ordered]@{ PrimaryBaseline='Rust'; FullAcceptance=$false; ProcessIndex=$ProcessIndex; Implementation=$Implementation;
    RecordedAt=(Get-Date).ToString('o'); PID=$PID; BinarySHA256=(Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash;
    ProbeSHA256=(Get-FileHash -LiteralPath (Join-Path $inputRoot 'sources/benchmarks/arrays/Probe.cs') -Algorithm SHA256).Hash;
    WarmupsPerKernel=10; CallsPerBatch=32; Samples=$samples } |
    ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $ResultPath -Encoding utf8
