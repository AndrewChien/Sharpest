param([Parameter(Mandatory)][string]$InputDirectory)
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root=(Resolve-Path -LiteralPath $InputDirectory).Path
    $output=Join-Path $root 'process-sampling'
    if(Test-Path -LiteralPath $output) { throw '采样目录已存在。' }
    $before=Join-Path $root 'before'
    if(-not (Test-Path -LiteralPath $before)) {
        $historical='benchmarks/results/2026-12-24-borrowed-iteration-win-x64'
        Copy-Item -LiteralPath $historical -Destination $before -Recurse
        Copy-Item -LiteralPath "$before/native/sharpest.dll" -Destination "$before/sharpest.dll"
        $files=[ordered]@{}
        foreach($file in Get-ChildItem -LiteralPath $before -Recurse -File) {
            $files[[IO.Path]::GetRelativePath($before,$file.FullName).Replace('\','/')]=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        }
        [ordered]@{ Origin=$historical;OriginGitCommit=(git log -1 --format=%H -- "$historical/summary.json");Files=$files } |
            ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$before/manifest.json" -Encoding utf8
    }
    foreach($binary in @("$root/native/sharpest.dll","$root/native/rust.dll","$before/sharpest.dll")) {
        if(-not (Test-Path -LiteralPath $binary -PathType Leaf)) { throw "缺少待测 DLL：$binary" }
    }
    New-Item -ItemType Directory -Path $output | Out-Null
    Copy-Item -LiteralPath "$PSScriptRoot/borrowed-iteration-sample.ps1","$PSScriptRoot/analyze-borrowed-iteration.py",$PSCommandPath -Destination $output
    foreach($name in @('Probe.cs','Measure.cs')) {
        Copy-Item -LiteralPath "benchmarks/borrowed-iteration/$name" -Destination "$output/$name"
    }
    $orderRecord=@()
    for($index=0;$index -lt 7;$index++) {
        $order=switch($index % 3) { 0 { @('Sharpest','Rust','BeforeBounds') } 1 { @('Rust','BeforeBounds','Sharpest') } 2 { @('BeforeBounds','Sharpest','Rust') } }
        foreach($implementation in $order) {
            $binary=if($implementation -eq 'BeforeBounds') { "$root/before/sharpest.dll" } else { "$root/native/$($implementation.ToLowerInvariant()).dll" }
            $orderRecord+=[ordered]@{ ProcessIndex=$index;Implementation=$implementation }
            pwsh -NoProfile -File "$output/borrowed-iteration-sample.ps1" -Binary $binary -Implementation $implementation -ProcessIndex $index -SourceDirectory $output -ResultPath "$output/$index-$implementation.json.gz"
            if($LASTEXITCODE -ne 0) { throw "采样失败：$index/$implementation" }
        }
    }
    $orderRecord | ConvertTo-Json | Set-Content -LiteralPath "$output/order.json" -Encoding utf8
    py -X utf8 "$output/analyze-borrowed-iteration.py" $root --save
    if($LASTEXITCODE -ne 0) { throw '采样核验失败。' }
}
finally { Pop-Location }
