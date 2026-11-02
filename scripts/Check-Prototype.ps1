[CmdletBinding()]
param(
    [string]$WindowsWorkspace = (Join-Path $env:LOCALAPPDATA 'JezeroVR/Prototype'),
    [ValidateRange(1, 30)]
    [int]$SampleSeconds = 5
)
$ErrorActionPreference = 'Stop'
$logs = Join-Path $WindowsWorkspace 'logs'
Write-Host 'Checking Unity processes using Get-Process (no WMI/CIM query)...'
$before = @{}
$processes = @(Get-Process -Name Unity, UnityShaderCompiler, bee_backend, UnityPackageManager -ErrorAction SilentlyContinue)
Write-Host "Found $($processes.Count) Unity/worker processes. Sampling for $SampleSeconds seconds..."
foreach ($item in $processes) {
    try {
        $before[$item.Id] = @{ Cpu = $item.TotalProcessorTime.TotalSeconds; Started = $item.StartTime }
    } catch { Write-Host "Could not sample PID $($item.Id): $($_.Exception.Message)" }
}
Start-Sleep -Seconds $SampleSeconds
$rows = @()
foreach ($item in @(Get-Process -Name Unity, UnityShaderCompiler, bee_backend, UnityPackageManager -ErrorAction SilentlyContinue)) {
    try {
        $previous = $before[$item.Id]
        $delta = $null
        if ($previous -and $previous.Started -eq $item.StartTime) {
            $delta = [Math]::Round($item.TotalProcessorTime.TotalSeconds - $previous.Cpu, 3)
        }
        $rows += [pscustomobject]@{
            ProcessId = $item.Id; Name = $item.ProcessName
            CpuSecondsDelta = $delta
            MemoryGB = [Math]::Round($item.WorkingSet64 / 1GB, 2)
            Started = $item.StartTime.ToString('o')
        }
    } catch { Write-Host "PID $($item.Id) exited or could not be sampled." }
}
$logRows = @()
foreach ($name in @('prepare.log', 'tests.log', 'editmode-results.xml', 'editor.log')) {
    $path = Join-Path $logs $name
    if (Test-Path -LiteralPath $path) {
        $file = Get-Item -LiteralPath $path
        $logRows += [pscustomobject]@{
            Name = $name; Bytes = $file.Length; ModifiedUtc = $file.LastWriteTimeUtc.ToString('o')
            AgeMinutes = [Math]::Round(([DateTime]::UtcNow - $file.LastWriteTimeUtc).TotalMinutes, 1)
        }
    }
}
$report = [pscustomobject]@{
    CheckedUtc = [DateTime]::UtcNow.ToString('o'); SampleSeconds = $SampleSeconds
    Processes = $rows; Logs = $logRows
    Scope = 'All local Unity/worker processes; other projects may be included. This command never stops a process.'
}
$progressPath = Join-Path $logs 'prepare-progress.json'
if (Test-Path -LiteralPath $progressPath) {
    try {
        $progress = Get-Content -Raw -LiteralPath $progressPath | ConvertFrom-Json
        Write-Host "Last preparation phase: $($progress.phase) (UTC $($progress.updatedUtc))"
    } catch { Write-Host 'Preparation progress file is being updated; check again shortly.' }
}
if ($rows.Count -eq 0) { Write-Host 'No matching Unity/worker processes were found.' }
else { $rows | Format-Table -AutoSize | Out-Host }
$logRows | Format-Table -AutoSize | Out-Host
Write-Host 'CPU activity does not prove useful progress; zero CPU in one short sample does not prove a deadlock.'
if (Test-Path -LiteralPath $logs) {
    $path = Join-Path $logs 'status.json'
    $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $path -Encoding UTF8
    Write-Host "Report saved to: $path"
}
