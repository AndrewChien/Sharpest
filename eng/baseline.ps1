param([ValidateRange(3, 100)][int]$Samples = 7)
$ErrorActionPreference = 'Stop'
if (-not ('SharpestBaselineMemory' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
public static class SharpestBaselineMemory
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Counters
    {
        public uint Size, PageFaultCount;
        public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage;
        public UIntPtr QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool K32GetProcessMemoryInfo(IntPtr process, out Counters counters, uint size);
    public static ulong ReadPeak(IntPtr process)
    {
        if (!K32GetProcessMemoryInfo(process, out var counters, (uint)Marshal.SizeOf<Counters>()))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return counters.PeakWorkingSetSize.ToUInt64();
    }
}
'@
}
$baselineRoot = Split-Path -Parent $PSScriptRoot
Push-Location $baselineRoot
try {
    $baselineOutput = Join-Path $baselineRoot 'artifacts/baseline'
    New-Item -ItemType Directory -Force -Path $baselineOutput | Out-Null
    dotnet build src/Sharpest.Cli -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 编译器构建失败。' }
    $sharpestWatch = [Diagnostics.Stopwatch]::StartNew()
    dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build benchmarks/integer-kernel/Program.sp --profile release -o "$baselineOutput/sharpest.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Sharpest 基线构建失败。' }
    $sharpestWatch.Stop()
    $aotWatch = [Diagnostics.Stopwatch]::StartNew()
    dotnet publish benchmarks/integer-kernel/NativeAot.csproj -c Release -o "$baselineOutput/nativeaot"
    if ($LASTEXITCODE -ne 0) { throw 'NativeAOT 基线构建失败。' }
    $aotWatch.Stop()
    $rustVersion = rustc -vV
    if ($LASTEXITCODE -ne 0 -or $rustVersion -notcontains 'release: 1.98.1') { throw '本批基线固定使用 Rust 1.98.1。' }
    $rustWatch = [Diagnostics.Stopwatch]::StartNew()
    rustc benchmarks/integer-kernel/main.rs --edition 2024 -C opt-level=2 -C panic=abort -C target-cpu=x86-64 -o "$baselineOutput/rust.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Rust 基线构建失败。' }
    $rustWatch.Stop()
    $programs = [ordered]@{
        Sharpest = @{ Path = "$baselineOutput/sharpest.exe"; BuildMs = $sharpestWatch.Elapsed.TotalMilliseconds }
        NativeAOT = @{ Path = "$baselineOutput/nativeaot/NativeAot.exe"; BuildMs = $aotWatch.Elapsed.TotalMilliseconds }
        Rust = @{ Path = "$baselineOutput/rust.exe"; BuildMs = $rustWatch.Elapsed.TotalMilliseconds }
    }
    $results = [ordered]@{}
    $expectedExit = $null
    foreach ($entry in $programs.GetEnumerator()) {
        $processInfo = [Diagnostics.ProcessStartInfo]::new($entry.Value.Path)
        $processInfo.UseShellExecute = $false
        $processInfo.CreateNoWindow = $true
        $runs = @()
        for ($sample = -1; $sample -lt $Samples; $sample++) {
            $runWatch = [Diagnostics.Stopwatch]::StartNew()
            $process = [Diagnostics.Process]::Start($processInfo)
            try {
                # Retain the native process handle so counters remain queryable after this short process exits.
                $baselineProcessHandle = $process.Handle
                if (-not $process.WaitForExit(60000)) { $process.Kill(); throw '基线执行超时。' }
                $runWatch.Stop()
                $peakWorkingSet = [SharpestBaselineMemory]::ReadPeak($baselineProcessHandle)
                if ($null -eq $expectedExit) { $expectedExit = $process.ExitCode }
                if ($process.ExitCode -ne $expectedExit) { throw "输出不一致：$($entry.Key) 返回 $($process.ExitCode)，预期 $expectedExit。" }
                if ($sample -ge 0) {
                    $runs += [ordered]@{ ElapsedMs = $runWatch.Elapsed.TotalMilliseconds; PeakWorkingSetBytes = $peakWorkingSet }
                }
            }
            finally { $process.Dispose() }
        }
        $results[$entry.Key] = [ordered]@{
            ExitCode = $expectedExit
            ExecutableBytes = (Get-Item -LiteralPath $entry.Value.Path).Length
            ObservedBuildMs = $entry.Value.BuildMs
            MedianElapsedMs = ($runs.ElapsedMs | Sort-Object)[[int][Math]::Floor($Samples / 2)]
            Samples = $runs
        }
    }
    $report = [ordered]@{
        RecordedAt = (Get-Date).ToString('o')
        OS = [Runtime.InteropServices.RuntimeInformation]::OSDescription
        Architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
        Processor = (Get-CimInstance Win32_Processor | Select-Object -First 1 -ExpandProperty Name)
        DotnetSdk = (dotnet --version)
        Rust = $rustVersion
        LLVM = '20.1.2'
        Notes = @(
            '早期 smoke 基线，单个整数循环，不代表性能达标或通用语言比较。',
            'ElapsedMs 包含进程启动；PeakWorkingSet 为该 Windows 进程的峰值工作集，不等同于存活堆。',
            '构建计时包含不同的驱动/还原/链接工作，缓存状态未统一，不能据此声称编译更快。',
            '编译器宿主构建不计入 Sharpest 目标构建；各实现优化器与运行库版本不同。',
            '各实现先预热一次再按实现顺序采样；未控制温度、电源、外部负载和运行顺序偏差。'
        )
        Results = $results
    }
    $report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath "$baselineOutput/results.json" -Encoding utf8
    $results.GetEnumerator() | ForEach-Object {
        [pscustomobject]@{ Implementation = $_.Key; ExitCode = $_.Value.ExitCode; Bytes = $_.Value.ExecutableBytes; MedianMs = $_.Value.MedianElapsedMs }
    } | Format-Table -AutoSize
    Write-Output "原始结果：$baselineOutput/results.json"
}
finally { Pop-Location }
