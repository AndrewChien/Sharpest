param([Parameter(Mandatory)][string]$InputDirectory,
      [ValidateRange(1,100)][int]$Processes=7)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $inputRoot = (Resolve-Path -LiteralPath $InputDirectory).Path
    $output = Join-Path $inputRoot 'process-sampling'
    if (Test-Path -LiteralPath $output) { throw "采样目录已存在：$output" }
    New-Item -ItemType Directory -Path $output | Out-Null
    Copy-Item -LiteralPath $PSCommandPath -Destination "$output/measure-arrays.ps1"
    Copy-Item -LiteralPath "$PSScriptRoot/array-sample.ps1" -Destination "$output/array-sample.ps1"
    Copy-Item -LiteralPath "$PSScriptRoot/analyze-arrays.py" -Destination "$output/analyze-arrays.py"
    for ($index=0; $index -lt $Processes; $index++) {
        $implementations = if ($index % 2 -eq 0) { @('Sharpest','Rust') } else { @('Rust','Sharpest') }
        foreach ($implementation in $implementations) {
            pwsh -NoProfile -File "$output/array-sample.ps1" -InputDirectory $inputRoot -Implementation $implementation -ProcessIndex $index -ResultPath "$output/$index-$implementation.json"
            if ($LASTEXITCODE -ne 0) { throw "数组采样失败：$index/$implementation" }
        }
    }
    py "$output/analyze-arrays.py" $inputRoot --save
    if ($LASTEXITCODE -ne 0) { throw '数组采样独立核验失败。' }
}
finally { Pop-Location }
