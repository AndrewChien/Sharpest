param([string]$InputDirectory='benchmarks/results/2026-12-24-variant-returns-win-x64',
      [string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-variant-costs-win-x64")
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请等待测试或 Rust 编译结束后再计时。' }
    $inputRoot=(Resolve-Path -LiteralPath $InputDirectory).Path
    $output=[IO.Path]::GetFullPath((Join-Path (Get-Location).Path $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
    New-Item -ItemType Directory -Path "$output/native","$output/process-sampling" | Out-Null
    foreach($name in @('sharpest','rust')) {
        Copy-Item -LiteralPath "$inputRoot/native/$name.dll" -Destination "$output/native/$name.dll"
    }
    foreach($name in @('MeasureCosts.cs')) {
        Copy-Item -LiteralPath "benchmarks/variants/$name" -Destination "$output/process-sampling/$name"
    }
    foreach($name in @('variant-cost-sample.ps1','analyze-variant-costs.py','measure-variant-costs.ps1')) {
        Copy-Item -LiteralPath "$PSScriptRoot/$name" -Destination "$output/process-sampling/$name"
    }
    [ordered]@{ RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);
        PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count;
        Notes='Sampling reuses frozen production DLLs. No compilation or test process is launched during sampling. Each new process loads only one implementation.' } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/process-sampling/machine.json" -Encoding utf8
    $order=@()
    for($index=0;$index -lt 7;$index++) {
        $implementations=if($index%2 -eq 0) { @('Sharpest','Rust') } else { @('Rust','Sharpest') }
        foreach($implementation in $implementations) {
            $order+=[ordered]@{ ProcessIndex=$index;Implementation=$implementation }
            pwsh -NoProfile -File "$output/process-sampling/variant-cost-sample.ps1" -Binary "$output/native/$($implementation.ToLowerInvariant()).dll" -Implementation $implementation -ProcessIndex $index -SourceDirectory "$output/process-sampling" -ResultPath "$output/process-sampling/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "采样失败：$index/$implementation" }
        }
    }
    $order | ConvertTo-Json | Set-Content -LiteralPath "$output/process-sampling/order.json" -Encoding utf8
    [ordered]@{ PrimaryBaseline='Rust';FullAcceptance=$false;InputDirectory=$inputRoot;
        ParentCommit=(git rev-parse HEAD);SharpestSHA256=(Get-FileHash -LiteralPath "$output/native/sharpest.dll" -Algorithm SHA256).Hash;
        RustSHA256=(Get-FileHash -LiteralPath "$output/native/rust.dll" -Algorithm SHA256).Hash } |
        ConvertTo-Json | Set-Content -LiteralPath "$output/origin.json" -Encoding utf8
    py -X utf8 "$output/process-sampling/analyze-variant-costs.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '采样核验失败。' }
}
finally { Pop-Location }
