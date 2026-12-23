param([Parameter(Mandatory)][string]$InputDirectory)
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root=(Resolve-Path -LiteralPath $InputDirectory).Path
    $output=Join-Path $root 'process-sampling'
    if(Test-Path -LiteralPath $output) { throw '采样目录已存在。' }
    New-Item -ItemType Directory -Path $output | Out-Null
    Copy-Item -LiteralPath "$PSScriptRoot/reallocation-sample.ps1","$PSScriptRoot/analyze-reallocation.py",'benchmarks/reallocation/Measure.cs',$PSCommandPath -Destination $output
    for($index=0;$index -lt 7;$index++) {
        $order=switch($index % 3) { 0 { @('Sharpest','Rust','Before') } 1 { @('Rust','Before','Sharpest') } 2 { @('Before','Sharpest','Rust') } }
        foreach($implementation in $order) {
            pwsh -NoProfile -File "$output/reallocation-sample.ps1" -InputDirectory $root -Implementation $implementation -ProcessIndex $index -ResultPath "$output/$index-$implementation.json"
            if($LASTEXITCODE -ne 0) { throw "采样失败：$index/$implementation" }
        }
    }
    py "$output/analyze-reallocation.py" $root --save
    if($LASTEXITCODE -ne 0) { throw '采样核验失败。' }
}
finally { Pop-Location }
