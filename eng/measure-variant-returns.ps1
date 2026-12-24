param([Parameter(Mandatory)][string]$InputDirectory)
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw '请等待测试或 Rust 编译结束后再计时。' }
    $root=(Resolve-Path -LiteralPath $InputDirectory).Path
    $output=Join-Path $root 'process-sampling'
    if(Test-Path -LiteralPath $output) { throw '采样目录已存在。' }
    New-Item -ItemType Directory -Path $output | Out-Null
    $before=Join-Path $root 'before'
    New-Item -ItemType Directory -Path $before | Out-Null
    $origin='benchmarks/results/2026-12-24-stack-probes-win-x64/verification/variants/native/sharpest.dll'
    Copy-Item -LiteralPath $origin -Destination "$before/sharpest.dll"
    [ordered]@{ Origin=$origin;ParentCommit='0999548d1ef9ecb235d14bca1aa4dd38c6a29f46';
        SHA256=(Get-FileHash -LiteralPath $origin -Algorithm SHA256).Hash } |
        ConvertTo-Json | Set-Content -LiteralPath "$before/origin.json" -Encoding utf8
    Copy-Item -LiteralPath "$PSScriptRoot/variant-return-sample.ps1","$PSScriptRoot/analyze-variant-returns.py",$PSCommandPath -Destination $output
    Copy-Item -LiteralPath benchmarks/variants/Measure.cs -Destination $output
    [ordered]@{ RecordedAt=(Get-Date).ToString('o');OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);
        PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count;
        Notes='Timing starts after the full test process exits. Each new sampling process loads two DLLs of one implementation; no build or test runs are launched during sampling.' } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output/machine.json" -Encoding utf8
    $orderRecord=@()
    for($index=0;$index -lt 7;$index++) {
        $order=switch($index % 3) { 0 { @('Sharpest','Rust','Before') } 1 { @('Rust','Before','Sharpest') } 2 { @('Before','Sharpest','Rust') } }
        foreach($implementation in $order) {
            $binary=if($implementation -eq 'Before') { "$before/sharpest.dll" } else { "$root/native/$($implementation.ToLowerInvariant()).dll" }
            $recursiveBinary="$root/recursive/native/$($implementation.ToLowerInvariant()).dll"
            $orderRecord+=[ordered]@{ ProcessIndex=$index;Implementation=$implementation }
            pwsh -NoProfile -File "$output/variant-return-sample.ps1" -Binary $binary -RecursiveBinary $recursiveBinary -Implementation $implementation -ProcessIndex $index -SourceDirectory $output -ResultPath "$output/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "采样失败：$index/$implementation" }
        }
    }
    $orderRecord | ConvertTo-Json | Set-Content -LiteralPath "$output/order.json" -Encoding utf8
    py -X utf8 "$output/analyze-variant-returns.py" $root --save
    if($LASTEXITCODE -ne 0) { throw '采样核验失败。' }
}
finally { Pop-Location }
