param([string]$OutputDirectory="artifacts/copy-provider-final",
      [ValidateSet("All","Prepare","Measure")][string]$Phase="All")
$ErrorActionPreference="Stop"
Push-Location (Split-Path -Parent $PSScriptRoot)
$savedTiered=$env:DOTNET_TieredCompilation;$savedPGO=$env:DOTNET_TieredPGO
try {
    if(Get-Process -Name testhost,rustc -ErrorAction SilentlyContinue) { throw "等待回归和编译结束。" }
    $root=(Get-Location).Path;$output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    $baseline=(Resolve-Path "benchmarks/results/2026-12-25-scoped-append-win-x64/primary").Path
    $env:DOTNET_TieredCompilation="0";$env:DOTNET_TieredPGO="0"
    if($Phase -ne "Measure") {
        if(Test-Path -LiteralPath $output) { throw "证据目录已存在。" }
        New-Item -ItemType Directory -Path "$output/sources","$output/baselines","$output/native","$output/host","$output/sampling" | Out-Null
        Copy-Item "$baseline/archive.json" "$output/baselines/scoped.json"
        $baselineOrigin=Get-Content "$baseline/origin.json" -Raw | ConvertFrom-Json
        foreach($source in $baselineOrigin.SourcesSHA256.psobject.Properties | Where-Object Name -like "src/*") {
            if((Get-FileHash -LiteralPath $source.Name).Hash -ne $source.Value) { throw "编译器源码改变：$($source.Name)" }
        }
        $paths=@(Get-ChildItem benchmarks/copy-provider -File | ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) }) +
            @("eng/measure-copy-provider.ps1","eng/analyze-copy-provider.py","eng/test-copy-provider-evidence.py",
              "eng/analyze-string-append-costs.py","eng/analyze-append-lengths.py","eng/verify-stack-probes.py",
              "benchmarks/append-lengths/Kernels.sp","benchmarks/append-lengths/kernels.rs",
              "benchmarks/retained-objects/host/HeapObservation.cs","Directory.Build.props","global.json")
        $hashes=[ordered]@{}
        foreach($path in $paths) {
            $destination=Join-Path $output "sources/$path";New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
            Copy-Item -LiteralPath $path -Destination $destination;$hashes[$path.Replace([IO.Path]::DirectorySeparatorChar,'/')]=(Get-FileHash -LiteralPath $destination).Hash
        }
        Get-ChildItem "benchmarks/copy-provider/bin/Release/net10.0" -File | Where-Object Extension -ne ".pdb" | Copy-Item -Destination "$output/host"
        Copy-Item "$baseline/dynamic/native/Candidate/O2/length.dll" "$output/native/Sharpest.dll"
        Copy-Item "$baseline/dynamic/native/Rust/O2/length.dll" "$output/native/Rust.dll"
        foreach($pair in @(@("Sharpest","Candidate"),@("Rust","Rust"))) {
            foreach($extension in @("ll")) {
                Copy-Item "$baseline/dynamic/native/$($pair[1])/O2/length.$extension" "$output/native/$($pair[0]).$extension"
            }
        }
        [ordered]@{SharpestCopyCallRVA=5461;SharpestCopyRVA=7008} | ConvertTo-Json | Set-Content "$output/controls.json" -Encoding utf8
        foreach($name in @("Sharpest","Rust","RustStatic")) {
            foreach($mode in @("check","guard","heap")) {
                dotnet "$output/host/CopyProviderBench.dll" $mode $output $name -1 "$output/$mode-$name.json.gz"
                if($LASTEXITCODE -ne 0) { throw "$mode/$name 失败。" }
            }
        }
        $provider=[IO.Compression.GZipStream]::new([IO.File]::OpenRead("$output/check-Rust.json.gz"),[IO.Compression.CompressionMode]::Decompress)
        try { $reader=[IO.StreamReader]::new($provider);$observed=($reader.ReadToEnd() | ConvertFrom-Json).Provider.Before } finally { $provider.Dispose() }
        [ordered]@{PrimaryBaseline="Rust";FullAcceptance=$false;CompilerChanged=$false;ParentCommit=(git rev-parse HEAD);
            Scope="Frozen O2 append loops; diagnostic Rust memcpy IAT substitution only. No production change or process-memory claim.";
            SourcesSHA256=$hashes;CompilerSourcesSHA256=$baselineOrigin.SourcesSHA256;
            HostFilesSHA256=(@{ } );OriginalProvider=$observed} | ConvertTo-Json -Depth 8 | Set-Content "$output/origin.json" -Encoding utf8
        $origin=Get-Content "$output/origin.json" -Raw | ConvertFrom-Json
        Get-ChildItem "$output/host" -File | ForEach-Object { $origin.HostFilesSHA256 | Add-Member -NotePropertyName $_.Name -NotePropertyValue (Get-FileHash $_.FullName).Hash }
        $origin | ConvertTo-Json -Depth 8 | Set-Content "$output/origin.json" -Encoding utf8
    }
    py -X utf8 eng/analyze-copy-provider.py $output --worktree $root --prepared
    if($LASTEXITCODE -ne 0) { throw "准备证据校验失败。" }
    if($Phase -eq "Prepare") { return }
    [ordered]@{RecordedAt=(Get-Date).ToString("o");OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);PowerScheme=@(powercfg /getactivescheme)} |
        ConvertTo-Json -Depth 5 | Set-Content "$output/machine.json" -Encoding utf8
    $order=@();$implementations=@("Sharpest","Rust","RustStatic")
    for($index=0;$index -lt 7;$index++) {
        $sequence=@(for($step=0;$step -lt 3;$step++) { $implementations[($index+$step)%3] });if($index%2) { [array]::Reverse($sequence) }
        foreach($name in $sequence) {
            $order+=[ordered]@{ProcessIndex=$index;Implementation=$name}
            dotnet "$output/host/CopyProviderBench.dll" costs $output $name $index "$output/sampling/$index-$name.json.gz"
            if($LASTEXITCODE -ne 0) { throw "计时失败：$index/$name" }
        }
        Write-Output "完成第 $($index+1)/7 组。"
    }
    $order | ConvertTo-Json | Set-Content "$output/sampling/order.json" -Encoding utf8
    py -X utf8 eng/analyze-copy-provider.py $output --worktree $root --save
    if($LASTEXITCODE -ne 0) { throw "正式分析失败。" }
}
finally { $env:DOTNET_TieredCompilation=$savedTiered;$env:DOTNET_TieredPGO=$savedPGO;Pop-Location }
