param([string]$OutputDirectory="benchmarks/results/$(Get-Date -Format 'yyyy-MM-dd-HHmmss')-memory-primitives-win-x64")
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root=(Get-Location).Path
    if(($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or $env:SHARPEST_TARGET_FEATURES -or
        ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) { throw '固定 x86-64、无额外特性及 O2。' }
    $output=[IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
    if(Test-Path -LiteralPath $output) { throw '证据目录已存在。' }
    New-Item -ItemType Directory -Path $output | Out-Null
    $rustVersion=@(rustc -vV)
    if($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '固定 Rust 1.98.1。' }
    foreach($level in @(0,2)) {
        New-Item -ItemType Directory -Path "$output/rust/O$level" | Out-Null
        rustc benchmarks/memory-primitives/main.rs --crate-name rust --crate-type cdylib --edition 2024 --target x86_64-pc-windows-msvc -C "opt-level=$level" -C panic=abort -C target-cpu=x86-64 --emit=link,llvm-ir,asm --out-dir "$output/rust/O$level"
        if($LASTEXITCODE -ne 0) { throw 'Rust 构建失败。' }
    }
    dotnet restore benchmarks/memory-primitives/MemoryProbe.csproj --locked-mode
    if($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
    dotnet run --project benchmarks/memory-primitives/MemoryProbe.csproj -c Release --no-restore -- "$output/native" "$output/rust" "$root/benchmarks/memory-primitives"
    if($LASTEXITCODE -ne 0) { throw '内存函数、保护页或源码填充验证失败。' }
    $vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    $linker=$env:SHARPEST_LINKER
    if(!$linker) {
        $installation=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
        $version=Get-ChildItem -LiteralPath (Join-Path $installation 'VC/Tools/MSVC') -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
        $linker=Join-Path $version.FullName 'bin/Hostx64/x64/link.exe'
    }
    $dumpbin=Join-Path (Split-Path -Parent $linker) 'dumpbin.exe'
    $runtime=$env:SHARPEST_NATIVE_RUNTIME_LIB
    if(!$runtime) { $runtime=[IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $linker) '../../../lib/x64/libcmt.lib')) }
    $memory=Join-Path (Split-Path -Parent $runtime) 'libvcruntime.lib'
    foreach($binary in Get-ChildItem "$output/native","$output/rust" -Recurse -File | Where-Object Extension -In '.dll','.exe') {
        & $dumpbin /nologo /disasm:nobytes $binary.FullName | Set-Content "$($binary.FullName).disasm.txt" -Encoding utf8
        if($LASTEXITCODE -ne 0) { throw '反汇编失败。' }
        & $dumpbin /nologo /headers /exports /imports /pdata $binary.FullName | Set-Content "$($binary.FullName).pe.txt" -Encoding utf8
        if($LASTEXITCODE -ne 0) { throw 'PE 检查失败。' }
    }
    foreach($object in Get-ChildItem "$output/native" -Recurse -File -Filter '*.obj') {
        & $dumpbin /nologo /symbols /relocations $object.FullName | Set-Content "$($object.FullName).symbols.txt" -Encoding utf8
        if($LASTEXITCODE -ne 0) { throw 'COFF 检查失败。' }
    }
    dotnet build benchmarks/retained-objects/host/Host.csproj -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw '堆观察宿主构建失败。' }
    $heapHost=Join-Path $root 'benchmarks/retained-objects/host/bin/Release/net10.0/win-x64/Host.exe'
    $observer=New-Item -ItemType Directory -Path "$output/observer"
    foreach($name in @('Host.exe','Host.dll','Host.deps.json','Host.runtimeconfig.json')) {
        Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $heapHost) $name) -Destination $observer.FullName
    }
    $heap=foreach($mode in @('O0','O2')) {
        foreach($implementation in @('Sharpest','Rust')) {
            $binary=if($implementation -eq 'Sharpest') { "$output/native/$mode/sharpest.dll" } else { "$output/rust/$mode/rust.dll" }
            foreach($length in @(-1,0,1,4096,65536,262144)) {
                foreach($value in @(0,128,255)) {
                    $row=& $heapHost heapbuffer $binary source_fill $length $value | ConvertFrom-Json
                    if($LASTEXITCODE -ne 0) { throw '实际堆观察失败。' }
                    $row | Add-Member -NotePropertyMembers @{Mode=$mode;Implementation=$implementation}
                    $row
                }
            }
        }
    }
    $heap | ConvertTo-Json -Depth 8 | Set-Content "$output/heap.json" -Encoding utf8
    $tools=@($linker,$dumpbin,$runtime,$memory) | ForEach-Object { [ordered]@{Path=$_;SHA256=(Get-FileHash -LiteralPath $_).Hash;Bytes=(Get-Item -LiteralPath $_).Length} }
    & $dumpbin /nologo /linkermember:2 $memory | Select-String -Pattern '\s(memset|memcpy|memmove)$' |
        ForEach-Object Line | Set-Content "$output/memory-library-symbols.txt" -Encoding utf8
    if($LASTEXITCODE -ne 0) { throw '静态库符号检查失败。' }
    $sources=@('eng/memory-primitives-codegen.ps1','eng/verify-memory-primitives.py','eng/test-memory-primitive-evidence.py',
        'eng/verify-stack-probes.py','eng/verify-ref-local-codegen.py',
        'benchmarks/retained-objects/host/Program.cs','benchmarks/retained-objects/host/HeapObservation.cs',
        'benchmarks/retained-objects/host/Host.csproj','benchmarks/retained-objects/host/packages.lock.json',
        'Directory.Build.props','global.json','src/Sharpest.Compiler/NativeBuild.cs','src/Sharpest.Compiler/NativeLlvm.cs',
        'tests/Sharpest.Compiler.Tests/MemoryPrimitiveTests.cs','tests/Sharpest.Compiler.Tests/Sharpest.Compiler.Tests.csproj')+
        @(Get-ChildItem benchmarks/memory-primitives -File | ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName) })
    foreach($path in $sources) {
        $snapshot=Join-Path $output "sources/$path"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $snapshot) | Out-Null
        Copy-Item -LiteralPath $path -Destination $snapshot
    }
    $hashes=[ordered]@{}
    foreach($file in Get-ChildItem -LiteralPath $output -Recurse -File) {
        $hashes[[IO.Path]::GetRelativePath($output,$file.FullName).Replace('\','/')]=(Get-FileHash -LiteralPath $file.FullName).Hash
    }
    [ordered]@{PrimaryBaseline='Rust';FullAcceptance=$false;ParentCommit=(git rev-parse HEAD);RustVersion=$rustVersion;
        Settings=@{Target='x86_64-pc-windows-msvc';CPU='x86-64';Levels=@(0,2);SharpestLLVM='20.1.2'};
        Scope='Memory intrinsic linking, full-buffer guard cases, overlap, native source fill, actual heap and code generation; no timing or overall memory acceptance.';
        Tools=$tools;SHA256=$hashes} | ConvertTo-Json -Depth 8 | Set-Content "$output/summary.json" -Encoding utf8
    py -X utf8 "$PSScriptRoot/verify-memory-primitives.py" $output --save
    if($LASTEXITCODE -ne 0) { throw '独立验证失败。' }
}
finally {Pop-Location}
