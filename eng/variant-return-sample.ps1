param([Parameter(Mandatory)][string]$Binary,
      [Parameter(Mandatory)][string]$RecursiveBinary,
      [Parameter(Mandatory)][string]$Implementation,
      [Parameter(Mandatory)][int]$ProcessIndex,
      [Parameter(Mandatory)][string]$SourceDirectory,
      [int]$Samples=15,
      [Parameter(Mandatory)][string]$ResultPath)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $ResultPath) { throw '采样结果已存在。' }
$binaryPath=(Resolve-Path -LiteralPath $Binary).Path
$recursivePath=(Resolve-Path -LiteralPath $RecursiveBinary).Path
Add-Type -Path "$SourceDirectory/Measure.cs"
$samplesResult=[VariantReturnMeasure]::Run($binaryPath,$recursivePath,$ProcessIndex,$Samples)
$record=[ordered]@{ PrimaryBaseline='Rust';FullAcceptance=$false;Implementation=$Implementation;ProcessIndex=$ProcessIndex;
    PID=$PID;RecordedAt=(Get-Date).ToString('o');BinarySHA256=(Get-FileHash -LiteralPath $binaryPath -Algorithm SHA256).Hash;
    RecursiveBinarySHA256=(Get-FileHash -LiteralPath $recursivePath -Algorithm SHA256).Hash;
    HostRuntime=[System.Runtime.InteropServices.RuntimeInformation]::FrameworkDescription;
    HostArchitecture=[System.Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString();
    StopwatchFrequency=[System.Diagnostics.Stopwatch]::Frequency;Warmups=10;SamplesPerCase=$Samples;Samples=$samplesResult }
$json=$record | ConvertTo-Json -Depth 7 -Compress
$file=[IO.File]::Create([IO.Path]::GetFullPath($ResultPath))
try {
    $gzip=[IO.Compression.GZipStream]::new($file,[IO.Compression.CompressionLevel]::Optimal,$true)
    try {
        $bytes=[Text.Encoding]::UTF8.GetBytes($json)
        $gzip.Write($bytes,0,$bytes.Length)
    }
    finally { $gzip.Dispose() }
}
finally { $file.Dispose() }
