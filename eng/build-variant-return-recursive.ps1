param([Parameter(Mandatory)][string]$Compiler,
      [Parameter(Mandatory)][string]$OutputPath)
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if(($env:SHARPEST_TARGET_CPU -and $env:SHARPEST_TARGET_CPU -ne 'x86-64') -or
       $env:SHARPEST_TARGET_FEATURES -or
       ($env:SHARPEST_LLVM_PASSES -and $env:SHARPEST_LLVM_PASSES -ne 'default<O2>')) {
        throw '本实验固定 x86-64、空额外特性和 O2；请先清除不匹配的 Sharpest 覆盖。'
    }
    $root=(Get-Location).Path
    foreach($name in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) {
        [void][Reflection.Assembly]::LoadFrom("$root/src/Sharpest.Cli/bin/Release/net10.0/$name")
    }
    [void][Runtime.InteropServices.NativeLibrary]::Load("$root/src/Sharpest.Cli/bin/Release/net10.0/runtimes/win-x64/native/libLLVM.dll")
    $compilerPath=(Resolve-Path -LiteralPath $Compiler).Path
    [void][Reflection.Assembly]::LoadFrom($compilerPath)
    $source=[Sharpest.Compiler.SourceFile]::new('Recursive.sp',(Get-Content benchmarks/variants/Recursive.sp -Raw))
    $compilation=[Sharpest.Compiler.Compilation]::CreateLibrary([Sharpest.Compiler.SourceFile[]]@($source))
    if(!$compilation.Success) { throw ($compilation.Diagnostics | Out-String) }
    $exports=[Sharpest.Compiler.NativeExport[]]@([Sharpest.Compiler.NativeExport]::new('recursive','Sharpest.Variants.Recursive.Run'))
    [Sharpest.Compiler.NativeBuild]::BuildLibraryAsync($compilation,[IO.Path]::GetFullPath($OutputPath),$exports,$true,$null).GetAwaiter().GetResult() | Out-Null
    [ordered]@{ RecordedAt=(Get-Date).ToString('o');Compiler=$compilerPath;
        CompilerSHA256=(Get-FileHash -LiteralPath $compilerPath -Algorithm SHA256).Hash;
        SourceSHA256=(Get-FileHash benchmarks/variants/Recursive.sp -Algorithm SHA256).Hash } |
        ConvertTo-Json | Set-Content -LiteralPath ([IO.Path]::ChangeExtension([IO.Path]::GetFullPath($OutputPath),'.build.json')) -Encoding utf8
}
finally { Pop-Location }
