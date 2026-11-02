[CmdletBinding()]
param(
    [string]$WindowsWorkspace = (Join-Path $env:LOCALAPPDATA 'JezeroVR/Prototype'),
    [ValidateRange(5, 30)]
    [int]$TimeoutSeconds = 10,
    [switch]$Detailed
)
$ErrorActionPreference = 'Stop'
$logs = Join-Path $WindowsWorkspace 'logs'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
$results = @()
$checks = @()
foreach ($class in @('Win32_OperatingSystem', 'Win32_ComputerSystem')) {
    $checks += @{ Name = $class; Command = ('Get-CimInstance -ClassName ' + $class + ' -OperationTimeoutSec 5 | Out-Null; @{Status=''Responded''} | ConvertTo-Json -Compress') }
}
if ($Detailed) {
    # The intrinsic namespace query does not use the CIMWin32 provider needed
    # by the two Win32 classes above. Comparing them helps localise a failure.
    $checks += @{
        Name = 'IntrinsicNamespace'
        Command = 'Get-CimInstance -Namespace root -ClassName __NAMESPACE -OperationTimeoutSec 5 | Out-Null; @{Status=''Responded''} | ConvertTo-Json -Compress'
    }
    $checks += @{
        Name = 'ServiceAndProviderSnapshot'
        Command = @'
$service = Get-Service -Name winmgmt
$version = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$processes = @(Get-Process -Name WmiPrvSE,Unity -ErrorAction SilentlyContinue | ForEach-Object {
    $item = $_
    $modules = @()
    $moduleError = ''
    try {
        $modules = @($item.Modules | ForEach-Object { $_.FileName } | Where-Object { $_ })
        if ($modules.Count -eq 0) { $moduleError = 'Module paths unavailable under this user account.' }
    }
    catch { $moduleError = $_.Exception.Message }
    @{Id=$item.Id; Name=$item.ProcessName; CpuSeconds=$item.CPU; MemoryBytes=$item.WorkingSet64; ThreadCount=$item.Threads.Count; Modules=$modules; ModuleReadError=$moduleError}
})
$data = @{ServiceStatus=$service.Status.ToString(); WindowsVersion=$version.DisplayVersion; WindowsBuild=$version.CurrentBuildNumber; UpdateBuildRevision=$version.UBR; Processes=$processes}
@{Status='Responded'; Data=$data} | ConvertTo-Json -Depth 8 -Compress
'@
    }
    $checks += @{
        Name = 'WmiActivityEvents'
        Command = @'
$events = @(Get-WinEvent -FilterHashtable @{LogName='Microsoft-Windows-WMI-Activity/Operational'; StartTime=(Get-Date).AddHours(-2)} -MaxEvents 60 | ForEach-Object {
    @{Id=$_.Id; RecordId=$_.RecordId; TimeUtc=$_.TimeCreated.ToUniversalTime().ToString('o'); Xml=$_.ToXml()}
})
@{Status='Responded'; Data=$events} | ConvertTo-Json -Depth 6 -Compress
'@
    }
}
# Run each WMI call in its own disposable PowerShell process. A provider that
# never responds must not hang the diagnostic caller, as the first checker did.
foreach ($check in $checks) {
    $class = $check.Name
    Write-Host "Checking Windows diagnostic $class (hard limit: $TimeoutSeconds seconds)..."
    $token = [Guid]::NewGuid().ToString('N')
    $output = Join-Path $logs "host-probe-$token.out"
    $errors = Join-Path $logs "host-probe-$token.err"
    $command = '$ErrorActionPreference = ''Stop''; $ProgressPreference = ''SilentlyContinue''; try { ' + $check.Command + '; exit 0 } catch { @{Status=''Failed''; Message=$_.Exception.Message} | ConvertTo-Json -Compress; exit 1 }'
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($command))
    $probe = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList @('-NoProfile', '-NonInteractive', '-EncodedCommand', $encoded) -RedirectStandardOutput $output -RedirectStandardError $errors -PassThru
    [void]$probe.Handle
    $finished = $probe.WaitForExit($TimeoutSeconds * 1000)
    $exitCode = $null
    $status = 'Timed out'
    if ($finished) {
        $exitCode = $probe.ExitCode
        $status = if ($exitCode -eq 0) { 'Responded' } else { 'Failed' }
    } else {
        # Only terminate the helper created above, never the Unity process or a
        # system/WMI service. Keep the report files for diagnosis.
        try { $probe.Kill() } catch { if (-not $probe.HasExited) { throw } }
        [void]$probe.WaitForExit(2000)
    }
    # Plain .NET strings avoid serialising Get-Content's attached provider metadata.
    $detail = if (Test-Path -LiteralPath $errors) { [System.IO.File]::ReadAllText($errors) } else { '' }
    $data = $null
    if ($finished -and (Test-Path -LiteralPath $output)) {
        try {
            $answer = [System.IO.File]::ReadAllText($output) | ConvertFrom-Json
            $status = [string]$answer.Status
            $detail = [string]$answer.Message
            $data = $answer.Data
            if ($detail -match 'timed out') { $status = 'Timed out' }
        } catch { }
    }
    $results += [pscustomobject]@{ Class = $class; Status = $status; ExitCode = $exitCode; Detail = $detail; Data = $data }
    Write-Host ('{0}: {1}' -f $class, $status)
    $probe.Dispose()
}
$report = [pscustomobject]@{
    CheckedUtc = [DateTime]::UtcNow.ToString('o'); Probes = $results
    Note = 'Timeouts/failures are diagnostic evidence, not proof of the cause of a Unity hang. No service, licence or system setting was changed. Detailed mode also reads provider modules and recent WMI events; unavailable details may reflect access restrictions.'
}
$reportName = if ($Detailed) { 'host-details.json' } else { 'host-status.json' }
$path = Join-Path $logs $reportName
$report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $path -Encoding UTF8
Write-Host "Report saved to: $path"
