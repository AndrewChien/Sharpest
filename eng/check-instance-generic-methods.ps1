param([string]$OutputDirectory = 'artifacts/instance-generic-methods')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if ($env:SHARPEST_TARGET_CPU -or $env:SHARPEST_TARGET_FEATURES -or $env:SHARPEST_LLVM_PASSES) {
        throw '本探针固定默认通用 x86-64 和 O0/O2。'
    }
    $instanceOutput = [IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $instanceOutput) { throw "使用全新输出目录，避免覆盖证据：$instanceOutput" }
    New-Item -ItemType Directory -Path $instanceOutput | Out-Null
    dotnet build src/Sharpest.Cli -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'CLI 构建失败。' }
    dotnet restore benchmarks/instance-generic-methods/Host.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '宿主还原失败。' }
    dotnet build benchmarks/instance-generic-methods/Host.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '宿主构建失败。' }
    py -X utf8 benchmarks/instance-generic-methods/verify.py generate (Join-Path $instanceOutput 'inputs.bin')
    if ($LASTEXITCODE -ne 0) { throw '输入生成失败。' }
    rustc --version --verbose | Set-Content -Encoding utf8 -LiteralPath (Join-Path $instanceOutput 'rust-version.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Rust 工具链不可用。' }
    dotnet --info | Set-Content -Encoding utf8 -LiteralPath (Join-Path $instanceOutput 'dotnet-info.txt')
    $instanceVswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    $instanceVs = & $instanceVswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if ($LASTEXITCODE -ne 0) { throw 'MSVC discovery failed.' }
    $instanceTools = Get-ChildItem -LiteralPath (Join-Path $instanceVs 'VC/Tools/MSVC') -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    $instanceDumpbin = Join-Path $instanceTools.FullName 'bin/Hostx64/x64/dumpbin.exe'
    [ordered]@{Path=$instanceDumpbin;Sha256=(Get-FileHash -LiteralPath $instanceDumpbin -Algorithm SHA256).Hash} | ConvertTo-Json | Set-Content -Encoding utf8 -LiteralPath (Join-Path $instanceOutput 'dumper.json')
    foreach ($instanceLevel in @(0, 2)) {
        $instanceProfile = if ($instanceLevel -eq 0) { 'dev' } else { 'release' }
        $instanceSharpest = Join-Path $instanceOutput "sharpest-o$instanceLevel.dll"
        $instanceRust = Join-Path $instanceOutput "rust_o$instanceLevel.dll"
        dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library benchmarks/instance-generic-methods/Kernels.sp --profile $instanceProfile -o $instanceSharpest --export choose=Api.Choose --export swapped=Api.Swapped --export pack=Api.Pack --export owned=Api.Owned --export buffer=Api.Buffer --export direct=Api.Direct --timings (Join-Path $instanceOutput "sharpest-o$instanceLevel.timings.json")
        if ($LASTEXITCODE -ne 0) { throw 'Sharpest 实例泛型库构建失败。' }
        rustc benchmarks/instance-generic-methods/reference.rs --edition=2024 --crate-type=cdylib -C "opt-level=$instanceLevel" -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,obj,llvm-ir,asm --crate-name "rust_o$instanceLevel" --out-dir $instanceOutput
        if ($LASTEXITCODE -ne 0) { throw 'Rust impl 泛型库构建失败。' }
        foreach ($instanceLibrary in @($instanceSharpest, $instanceRust)) {
            $instanceName = [IO.Path]::GetFileNameWithoutExtension($instanceLibrary)
            & $instanceDumpbin /nologo /disasm:nobytes $instanceLibrary | Set-Content -Encoding utf8 -LiteralPath (Join-Path $instanceOutput "$instanceName.disasm.txt")
            if ($LASTEXITCODE -ne 0) { throw 'Disassembly failed.' }
            & $instanceDumpbin /nologo /headers /exports /imports /pdata $instanceLibrary | Set-Content -Encoding utf8 -LiteralPath (Join-Path $instanceOutput "$instanceName.pe.txt")
            if ($LASTEXITCODE -ne 0) { throw 'PE inspection failed.' }
            dotnet benchmarks/instance-generic-methods/bin/Release/net10.0/Host.dll $instanceLibrary (Join-Path $instanceOutput 'inputs.bin') (Join-Path $instanceOutput "$instanceName.outputs.bin") | Set-Content -Encoding utf8 -LiteralPath (Join-Path $instanceOutput "$instanceName.json")
            if ($LASTEXITCODE -ne 0) { throw '原生值／堆观察失败。' }
        }
    }
    py -X utf8 benchmarks/instance-generic-methods/verify.py verify $instanceOutput | Set-Content -Encoding utf8 -LiteralPath (Join-Path $instanceOutput 'verification.json')
    if ($LASTEXITCODE -ne 0) { throw '完整输出／堆独立复核失败。' }
    py -X utf8 benchmarks/instance-generic-methods/codegen.py $instanceOutput | Set-Content -Encoding utf8 -LiteralPath (Join-Path $instanceOutput 'codegen.json')
    if ($LASTEXITCODE -ne 0) { throw '实际对象代码对照失败。' }
}
finally { Pop-Location }
