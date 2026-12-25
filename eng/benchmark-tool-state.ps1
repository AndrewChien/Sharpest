$ErrorActionPreference = 'Stop'
$names = @('dotnet', 'rustc', 'clang', 'clang-cl', 'link', 'msbuild', 'testhost', 'vstest.console')
$processes = @(Get-Process -Name $names -ErrorAction SilentlyContinue | Sort-Object Id)
$commands = @{}
if ($processes.Count -gt 0) {
    $filter = ($processes | ForEach-Object { "ProcessId = $($_.Id)" }) -join ' OR '
    foreach ($item in Get-CimInstance Win32_Process -Filter $filter -OperationTimeoutSec 10) {
        $commands[[int]$item.ProcessId] = $item.CommandLine
    }
}
$records = @(
    foreach ($process in $processes) {
        $node = [regex]::Match([string]$commands[$process.Id], '(?i)[/-]nodemode:[0-9]+').Value
        [pscustomobject]@{
            Id = $process.Id
            Name = $process.ProcessName
            Created = $process.StartTime.ToUniversalTime().ToString('o')
            CPU100ns = $process.TotalProcessorTime.Ticks
            NodeMode = $node
            NodeFlag = ($process.ProcessName -in @('dotnet', 'MSBuild') -and $node.Length -gt 0)
        }
    }
)
ConvertTo-Json -InputObject $records -Depth 4 -Compress
