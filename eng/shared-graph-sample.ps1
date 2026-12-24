param([Parameter(Mandatory)][string]$Binary,[Parameter(Mandatory)][string]$Implementation,[Parameter(Mandatory)][int]$ProcessIndex,[Parameter(Mandatory)][string]$SourceDirectory,[Parameter(Mandatory)][string]$ResultPath,[int]$Samples = 12)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $ResultPath) { throw "Sample already exists: $ResultPath" }
$binaryPath = (Resolve-Path -LiteralPath $Binary).Path
Add-Type -Path "$SourceDirectory/Probe.cs", "$SourceDirectory/Measure.cs"
$records = [SharedGraphMeasure]::Run($binaryPath, $ProcessIndex, $Samples)
$record = [ordered]@{ PrimaryBaseline='Rust'; FullAcceptance=$false; Implementation=$Implementation; ProcessIndex=$ProcessIndex; PID=$PID; RecordedAt=(Get-Date).ToString('o'); BinarySHA256=(Get-FileHash -LiteralPath $binaryPath -Algorithm SHA256).Hash; HostRuntime=[Runtime.InteropServices.RuntimeInformation]::FrameworkDescription; HostArchitecture=[Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString(); StopwatchFrequency=[Diagnostics.Stopwatch]::Frequency; WarmupsPerCase=3; SamplesPerCase=$Samples; Samples=$records }
$file = [IO.File]::Create([IO.Path]::GetFullPath($ResultPath))
try { $gzip=[IO.Compression.GZipStream]::new($file,[IO.Compression.CompressionLevel]::Optimal,$true); try { $bytes=[Text.Encoding]::UTF8.GetBytes(($record | ConvertTo-Json -Depth 7 -Compress)); $gzip.Write($bytes,0,$bytes.Length) } finally { $gzip.Dispose() } } finally { $file.Dispose() }
