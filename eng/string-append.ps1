param([string]$OutputDirectory = "benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-string-append-win-x64")

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root = (Get-Location).Path
    if (($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or
        $env:SHARPEST_TARGET_FEATURES -or
        ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) { throw '固定 x86-64、无额外特性及 O2。' }
    $output = [IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if (Test-Path -LiteralPath $output) { throw "证据目录已存在：$output" }
    $native = Join-Path $output 'native'
    New-Item -ItemType Directory -Path $native | Out-Null
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/strings/AppendKernels.sp --export append=Sharpest.StringBench.AppendKernels.Append --export concat_loop=Sharpest.StringBench.AppendKernels.ConcatLoop --export self_append=Sharpest.StringBench.AppendKernels.SelfAppend --export dynamic_append=Sharpest.StringBench.AppendKernels.DynamicAppend --profile release -o "$native/sharpest.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 库构建失败。' }
    $rustVersion = rustc -vV
    if ($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '固定 Rust 1.98.1。' }
    rustc benchmarks/strings/append.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir $native
    if ($LASTEXITCODE -ne 0) { throw 'Rust 库构建失败。' }
    & "$PSScriptRoot/inspect-codegen.ps1" -NativeDirectory $native
    Add-Type -Path benchmarks/strings/AppendProbe.cs
    @([StringAppendProbe]::Run("$native/sharpest.dll",'Sharpest'),[StringAppendProbe]::Run("$native/rust.dll",'Rust')) |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$output/reports.json" -Encoding utf8
    dotnet build benchmarks/retained-objects/host/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '堆观察宿主构建失败。' }
    $hostDirectory = Join-Path $root 'benchmarks/retained-objects/host/bin/Release/net10.0/win-x64'
    $observerAssembly = Join-Path $hostDirectory 'Host.dll'
    $heap = @()
    foreach ($implementation in @('sharpest','rust')) {
        foreach ($export in @('append','concat_loop','self_append','dynamic_append')) {
            $counts = if ($export -eq 'self_append') { @(0,1,8,16) } elseif ($export -eq 'concat_loop') { @(0,1,257,4096) } else { @(0,1,257,65536) }
            foreach ($count in $counts) {
                foreach ($kind in 0..3) {
                    $raw = dotnet $observerAssembly heapbuffer "$native/$implementation.dll" $export $count $kind
                    if ($LASTEXITCODE -ne 0) { throw "堆观察失败：$implementation/$export/$count/$kind" }
                    $row = $raw | ConvertFrom-Json
                    $row | Add-Member -NotePropertyName Implementation -NotePropertyValue $implementation
                    $heap += $row
                }
            }
        }
    }
    $heap | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$output/heap-observations.json" -Encoding utf8
    New-Item -ItemType Directory -Path "$native/observer" | Out-Null
    foreach ($name in @('Host.exe','Host.dll','Host.deps.json','Host.runtimeconfig.json')) {
        Copy-Item -LiteralPath (Join-Path $hostDirectory $name) -Destination "$native/observer"
    }
    $sources = @(git ls-files -- src tests examples lib Directory.Build.props Sharpest.sln global.json NuGet.Config) +
        @('benchmarks/strings/AppendKernels.sp','benchmarks/strings/append.rs','benchmarks/strings/AppendProbe.cs',
          'tests/Sharpest.Compiler.Tests/StringAppendTests.cs','eng/string-append.ps1','eng/verify-string-append.py',
          'eng/test-string-append-evidence.py','eng/inspect-codegen.ps1','eng/verify-stack-probes.py','eng/verify.ps1',
          'docs/rfcs/0034-string-append.md','benchmarks/retained-objects/host/Program.cs',
          'benchmarks/retained-objects/host/HeapObservation.cs','benchmarks/retained-objects/host/Host.csproj',
          'benchmarks/retained-objects/host/packages.lock.json')
    foreach ($path in $sources | Sort-Object -Unique) {
        $snapshot = Join-Path $output "sources/$path"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $path -Destination $snapshot
    }
    Copy-Item -LiteralPath eng/verify-string-append.py -Destination "$output/verify.py"
    $hashes = [ordered]@{}
    foreach ($file in Get-ChildItem -LiteralPath $output -File -Recurse) {
        $hashes[[IO.Path]::GetRelativePath($output,$file.FullName).Replace('\','/')] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    [ordered]@{RecordedAt=(Get-Date).ToString('o');PrimaryBaseline='Rust';FullAcceptance=$false;RustVersion=$rustVersion;ParentCommit=(git rev-parse HEAD);
        Settings=@{Target='x86_64-pc-windows-msvc';CPU='x86-64';Optimization='O2';SharpestLLVM='20.1.2'};
        Scope='String append correctness, capacity reuse, native codegen and requested heap; no timing or full memory acceptance';SHA256=$hashes} |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$output/summary.json" -Encoding utf8
    py -X utf8 "$output/verify.py" $output --worktree $root
    if ($LASTEXITCODE -ne 0) { throw '独立追加验证失败。' }
}
finally { Pop-Location }
