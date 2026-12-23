param([Parameter(Mandatory)][string]$InputDirectory,
      [Parameter(Mandatory)][ValidateSet('Sharpest','Before','Rust')][string]$Implementation,
      [Parameter(Mandatory)][int]$ProcessIndex,
      [Parameter(Mandatory)][string]$ResultPath)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $ResultPath) { throw '采样结果已存在。' }
$root=(Resolve-Path -LiteralPath $InputDirectory).Path
Add-Type -Path "$root/sources/benchmarks/reallocation/Probe.cs","$root/process-sampling/Measure.cs"
$binary=if($Implementation -eq 'Before') { "$root/before/sharpest.dll" } else { "$root/native/$($Implementation.ToLowerInvariant()).dll" }
$samples=[ReallocationMeasure]::Run($binary,$ProcessIndex)
[ordered]@{ PrimaryBaseline='Rust';FullAcceptance=$false;Implementation=$Implementation;ProcessIndex=$ProcessIndex;
    PID=$PID;RecordedAt=(Get-Date).ToString('o');BinarySHA256=(Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash;
    Warmups=10;CallsPerBatch=32;Samples=$samples } | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $ResultPath -Encoding utf8
