param([Parameter(Mandatory)][string]$Binary,
      [Parameter(Mandatory)][ValidateSet('Sharpest','Rust')][string]$Implementation,
      [Parameter(Mandatory)][int]$ProcessIndex,
      [Parameter(Mandatory)][string]$SourceDirectory,
      [Parameter(Mandatory)][string]$ResultPath)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $ResultPath) { throw '采样结果已存在。' }
$binaryPath=(Resolve-Path -LiteralPath $Binary).Path
Add-Type -Path "$SourceDirectory/MeasureCosts.cs"
$samples=[VariantCostMeasure]::Run($binaryPath,$ProcessIndex)
$record=[ordered]@{ PrimaryBaseline='Rust';FullAcceptance=$false;Implementation=$Implementation;ProcessIndex=$ProcessIndex;
    PID=$PID;RecordedAt=(Get-Date).ToString('o');BinarySHA256=(Get-FileHash -LiteralPath $binaryPath -Algorithm SHA256).Hash;
    HostRuntime=[Runtime.InteropServices.RuntimeInformation]::FrameworkDescription;
    HostArchitecture=[Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString();
    StopwatchFrequency=[Diagnostics.Stopwatch]::Frequency;Warmups=10;SamplesPerCase=15;Samples=$samples }
$file=[IO.File]::Create([IO.Path]::GetFullPath($ResultPath))
try {
    $gzip=[IO.Compression.GZipStream]::new($file,[IO.Compression.CompressionLevel]::Optimal,$true)
    try {
        $bytes=[Text.Encoding]::UTF8.GetBytes(($record | ConvertTo-Json -Depth 7 -Compress))
        $gzip.Write($bytes,0,$bytes.Length)
    }
    finally { $gzip.Dispose() }
}
finally { $file.Dispose() }
