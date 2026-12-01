[CmdletBinding()]
param(
    [string]$EditorPath,
    # Defaults to JezeroVR/Prototype, or JezeroVR/Quest with -BuildAndroid so the
    # PC workspace's BC7 import is never switched to Android.
    [string]$WindowsWorkspace,
    [ValidateSet('d3d11', 'd3d12', 'default')]
    [string]$GraphicsApi = 'd3d11',
    [ValidateRange(1, 64)]
    [int]$JobWorkerCount = 2,
    [ValidateRange(0, 60)]
    [int]$StartupTimeoutMinutes = 5,
    [switch]$RebuildLibrary,
    [switch]$ResumePreparation,
    [switch]$RunTests,
    [switch]$BuildWindows,
    [switch]$BuildAndroid,
    [switch]$PrepareOnly,
    # Re-import every terrain tile even when the export is unchanged.
    [switch]$ReimportTerrain,
    # Full detail only for the central N x N tiles (0 = all); the overview always covers the site.
    [ValidateRange(0, 64)]
    [int]$DetailTiles = 0
)
$ErrorActionPreference = 'Stop'
if (-not $WindowsWorkspace) {
    $WindowsWorkspace = Join-Path $env:LOCALAPPDATA $(if ($BuildAndroid) { 'JezeroVR/Quest' } else { 'JezeroVR/Prototype' })
}
if ($BuildAndroid -and $BuildWindows) { throw 'Build Windows and Android from separate workspaces: run the launcher once for each.' }
# An Android workspace imports, tests and builds with Android active, so tile
# textures are compressed once, directly to ASTC.
$targetArguments = if ($BuildAndroid) { @('-buildTarget', 'Android') } else { @() }
if ($RebuildLibrary -and $ResumePreparation) { throw '-ResumePreparation needs the existing imported assets; omit -RebuildLibrary.' }
$root = Split-Path -Parent $PSScriptRoot
if (-not $EditorPath) {
    $editors = Join-Path $env:ProgramFiles 'Unity/Hub/Editor'
    $candidates = @(
        (Join-Path $editors '6000.3.27f2-x86_64/Editor/Unity.exe'),
        (Join-Path $editors '6000.3.27f2/Editor/Unity.exe')
    )
    $EditorPath = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (-not $EditorPath -or -not (Test-Path -LiteralPath $EditorPath)) {
    throw 'Unity 6000.3.27f2 was not found. Pass -EditorPath with the full path to Unity.exe.'
}
$sourceProject = Join-Path $root 'unity'
$hasReal = Test-Path -LiteralPath (Join-Path $sourceProject 'Assets/Jezero/Import/jezero/manifest.json')
$hasCalibration = Test-Path -LiteralPath (Join-Path $sourceProject 'Assets/Jezero/Import/calibration/manifest.json')
if (-not $hasReal -and -not $hasCalibration) {
    throw 'No terrain export. Using the installed project Python environment, run: python -m jezero.cli calibration --output unity/Assets/Jezero/Import/calibration. See docs/BUILDING.md.'
}
# Use a disposable Windows-local workspace to avoid Unity's UNC/WSL filesystem
# and asset-database issues. Authored source remains in the Git repository.
$project = Join-Path $WindowsWorkspace 'unity'
$logs = Join-Path $WindowsWorkspace 'logs'
$packageCache = Join-Path $WindowsWorkspace 'PackageCache'
$temporaryFiles = Join-Path $WindowsWorkspace 'Temp'
New-Item -ItemType Directory -Force -Path $project, $logs, $packageCache, $temporaryFiles | Out-Null
$project = (Resolve-Path -LiteralPath $project).ProviderPath
$logs = (Resolve-Path -LiteralPath $logs).ProviderPath
$packageCache = (Resolve-Path -LiteralPath $packageCache).ProviderPath
$temporaryFiles = (Resolve-Path -LiteralPath $temporaryFiles).ProviderPath
# Hub can stay open. An Editor holding this project's lock must close before
# copying source or moving the import cache. A stale, unlocked file is harmless.
$projectLock = Join-Path $project 'Temp/UnityLockfile'
if (Test-Path -LiteralPath $projectLock) {
    try {
        $lockProbe = [System.IO.File]::Open($projectLock, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        $lockProbe.Dispose()
    } catch {
        throw "The prototype workspace is locked or its Unity lock file is inaccessible. Close the Unity Editor using $project before retrying. Unity Hub may remain open. $($_.Exception.Message)"
    }
}
Write-Host "Unity project: $project"
Write-Host "Package cache: $packageCache"
Write-Host "Temporary files: $temporaryFiles"
Write-Host "Editor graphics API: $GraphicsApi; maximum job workers: $JobWorkerCount"
try {
    $drive = [System.IO.DriveInfo]::new([System.IO.Path]::GetPathRoot($project))
    $availableGB = $drive.AvailableFreeSpace / 1GB
    $totalFreeGB = $drive.TotalFreeSpace / 1GB
    Write-Host ('Windows free space: {0:N1} GB available to this user; {1:N1} GB total free on {2}' -f $availableGB, $totalFreeGB, $drive.Name)
    if ($availableGB -lt 10) {
        Write-Warning 'Less than 10 GB is available to this Windows user. Package extraction and Unity imports may fail; select a workspace on a drive with more space or free space before continuing.'
    }
} catch {
    Write-Warning "Could not read Windows drive/quota free space: $($_.Exception.Message)"
}
# This machine has repeatedly stalled before project loading while these same
# system queries time out. Detect that known condition before another Unity run.
# The diagnostic bounds its child queries and does not change Windows settings.
Write-Host 'Checking Windows system queries before starting Unity...'
$hostCheckBegan = [DateTime]::UtcNow
& (Join-Path $PSScriptRoot 'Check-UnityHost.ps1') -WindowsWorkspace $WindowsWorkspace
$hostReportPath = Join-Path $logs 'host-status.json'
$hostReport = Get-Content -Raw -LiteralPath $hostReportPath | ConvertFrom-Json
$failedHostChecks = @($hostReport.Probes | Where-Object { $_.Status -ne 'Responded' })
if (([DateTime]$hostReport.CheckedUtc).ToUniversalTime() -lt $hostCheckBegan -or
    @($hostReport.Probes).Count -ne 2 -or $failedHostChecks.Count -gt 0) {
    throw "Windows system queries did not pass the startup check. Unity has not been started. Read $hostReportPath; a Windows restart previously restored these queries, but a recurring failure needs host/provider investigation. Do not rebuild the terrain Library for this condition."
}
foreach ($name in @('Assets', 'Packages', 'ProjectSettings')) {
    # Generated terrain belongs to each workspace (it depends on -DetailTiles); never
    # copy a checkout's stale copy over it.
    & robocopy.exe (Join-Path $sourceProject $name) (Join-Path $project $name) /E /R:1 /W:1 /NFL /NDL /NJH /NJS /XD (Join-Path $sourceProject 'Assets/Jezero/Generated') | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Could not copy $name to the Windows workspace" }
}
$previousLog = Join-Path $logs 'prepare.log'
$recoveryRecord = Join-Path $logs 'import-cache-recovery.json'
$automaticRecovery = $false
if (-not $ResumePreparation -and -not $RebuildLibrary -and -not (Test-Path -LiteralPath $recoveryRecord) -and
    (Test-Path -LiteralPath (Join-Path $project 'Library')) -and (Test-Path -LiteralPath $previousLog)) {
    $failedImport = Select-String -LiteralPath $previousLog -Pattern 'Could not create asset from .+: File could not be read' | Select-Object -Last 1
    $previousCrash = Select-String -LiteralPath $previousLog -SimpleMatch 'Crash!!!' -Quiet
    if ($failedImport -and $previousCrash) {
        $RebuildLibrary = $true
        $automaticRecovery = $true
        Write-Host 'The previous run crashed after a texture-import read failure. Rebuilding the Library once, with a backup.'
    }
}
if ($RebuildLibrary) {
    $library = Join-Path $project 'Library'
    if (Test-Path -LiteralPath $library) {
        $backupRoot = Join-Path $WindowsWorkspace 'LibraryBackups'
        New-Item -ItemType Directory -Force -Path $backupRoot | Out-Null
        $backup = Join-Path $backupRoot ('Library-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
        try { Move-Item -LiteralPath $library -Destination $backup }
        catch { throw "Could not preserve the old Library. Close Unity Editors using this workspace and retry. $($_.Exception.Message)" }
        @{
            utc = [DateTime]::UtcNow.ToString('o')
            trigger = $(if ($automaticRecovery) { 'automatic recovery after texture-import crash' } else { 'explicit -RebuildLibrary' })
            backup = $backup
        } | ConvertTo-Json | Set-Content -LiteralPath $recoveryRecord -Encoding UTF8
        Write-Host "Preserved the previous import cache at: $backup"
        Write-Host 'Unity will regenerate its Library; the first import can take several minutes.'
    }
}
function Invoke-Editor([string[]]$ExtraArguments, [string]$LogName, [switch]$LeaveRunning) {
    $logPath = Join-Path $logs $LogName
    if (Test-Path -LiteralPath $logPath) {
        $history = Join-Path $logs 'history'
        New-Item -ItemType Directory -Force -Path $history | Out-Null
        $archive = Join-Path $history (([System.IO.Path]::GetFileNameWithoutExtension($LogName)) + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.log')
        Move-Item -LiteralPath $logPath -Destination $archive
    }
    # This JSON is an observation from one preparation, not an import checkpoint.
    # Preserve it as history so an early startup stall cannot display last run's
    # "Prototype prepared" phase as if it belonged to this attempt.
    if ($LogName -eq 'prepare.log') {
        $progressPath = Join-Path $logs 'prepare-progress.json'
        if (Test-Path -LiteralPath $progressPath) {
            $history = Join-Path $logs 'history'
            New-Item -ItemType Directory -Force -Path $history | Out-Null
            $archive = Join-Path $history ('prepare-progress-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.json')
            Move-Item -LiteralPath $progressPath -Destination $archive
        }
    }
    $arguments = @('-projectPath', ('"{0}"' -f $project), '-logFile', ('"{0}"' -f $logPath), '-job-worker-count', "$JobWorkerCount")
    if ($GraphicsApi -ne 'default') { $arguments += "-force-$GraphicsApi" }
    $arguments += $ExtraArguments
    $options = @{ FilePath = $EditorPath; ArgumentList = $arguments; WorkingDirectory = $project; PassThru = $true }
    # Override cache/temp only for processes launched here. Child processes inherit
    # these values; restore the caller's environment even if Unity fails.
    $childEnvironment = @{ UPM_CACHE_ROOT = $packageCache; TEMP = $temporaryFiles; TMP = $temporaryFiles }
    $previousEnvironment = @{}
    try {
        foreach ($name in $childEnvironment.Keys) {
            $previousEnvironment[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
            [Environment]::SetEnvironmentVariable($name, $childEnvironment[$name], 'Process')
        }
        $process = Start-Process @options
        [void]$process.Handle
    } finally {
        foreach ($name in $previousEnvironment.Keys) {
            [Environment]::SetEnvironmentVariable($name, $previousEnvironment[$name], 'Process')
        }
    }
    if (-not $LeaveRunning) {
        Write-Host "Unity PID $($process.Id): $LogName"
        $startupBegan = [DateTime]::UtcNow
        $startupComplete = $false
        $nextUpdate = [DateTime]::UtcNow.AddSeconds(30)
        while (-not $process.WaitForExit(1000)) {
            if ([DateTime]::UtcNow -ge $nextUpdate) {
                $nextUpdate = [DateTime]::UtcNow.AddSeconds(30)
                $logAge = 'not created yet'
                if (Test-Path -LiteralPath $logPath) {
                    $logAge = '{0:N1} minutes ago' -f ([DateTime]::UtcNow - (Get-Item -LiteralPath $logPath).LastWriteTimeUtc).TotalMinutes
                    if (-not $startupComplete) {
                        # This marker precedes project loading in the pinned Editor.
                        $startupComplete = [bool](Select-String -LiteralPath $logPath -SimpleMatch 'COMMAND LINE ARGUMENTS:' -Quiet)
                    }
                }
                if (-not $startupComplete -and $StartupTimeoutMinutes -gt 0 -and
                    ([DateTime]::UtcNow - $startupBegan).TotalMinutes -ge $StartupTimeoutMinutes) {
                    $process.Kill()
                    [void]$process.WaitForExit(5000)
                    throw "Unity PID $($process.Id) did not finish early startup within $StartupTimeoutMinutes minutes and was stopped. It did not reach project preparation or tests. Read $logPath and run scripts/Check-UnityHost.ps1. No Library rebuild is needed for this startup timeout."
                }
                $phase = ''
                $progressPath = Join-Path $logs 'prepare-progress.json'
                if ($startupComplete -and $LogName -eq 'prepare.log' -and (Test-Path -LiteralPath $progressPath)) {
                    try {
                        $progress = Get-Content -Raw -LiteralPath $progressPath | ConvertFrom-Json
                        if (([DateTime]$progress.updatedUtc).ToUniversalTime() -ge $startupBegan) { $phase = $progress.phase }
                    } catch { }
                }
                $startupLabel = if ($startupComplete) { '' } else { 'Unity startup has not reached project loading.' }
                Write-Host "Waiting for $LogName (PID $($process.Id)); log last changed $logAge. $startupLabel $phase"
            }
        }
    }
    if (-not $LeaveRunning -and $process.ExitCode -ne 0) {
        $unsignedExit = [BitConverter]::ToUInt32([BitConverter]::GetBytes([int]$process.ExitCode), 0)
        $exitHex = '0x{0:X8}' -f $unsignedExit
        $details = @()
        if (Test-Path -LiteralPath $logPath) {
            $lines = @(Get-Content -LiteralPath $logPath)
            $tail = @($lines | Select-Object -Last 80)
            $details = @($tail | Select-String -Pattern 'ENOSPC|TAR_ENTRY_ERROR|error CS\d+|Exception|error occurred|Aborting' | Select-Object -Last 8 | ForEach-Object { $_.Line.Trim() })
            $crash = $lines | Select-String -SimpleMatch 'Crash!!!' | Select-Object -First 1
            if ($crash) {
                # The DLL list can occupy the entire log tail. Keep the actual
                # import/operation immediately preceding the native crash visible.
                $begin = [Math]::Max(0, $crash.LineNumber - 7)
                $details = @($lines[$begin..($crash.LineNumber - 1)])
                $stackStart = $lines | Select-String -SimpleMatch 'OUTPUTTING STACK TRACE' | Select-Object -Last 1
                if ($stackStart) {
                    $end = [Math]::Min($lines.Count - 1, $stackStart.LineNumber + 10)
                    $details += $lines[($stackStart.LineNumber - 1)..$end]
                }
            }
            if ($details.Count -eq 0) { $details = @($tail | Select-Object -Last 12) }
        }
        $summary = $details -join [Environment]::NewLine
        if ($summary -match 'ENOSPC|no space left') {
            Write-Warning 'Unity reported insufficient storage while writing files. Check the Windows user-available space/quota and the cache/temp paths printed above.'
        }
        if ($exitHex -eq '0xC0000005') {
            Write-Warning 'Unity suffered a native access violation. The import context and native stack below help distinguish it from package/storage or C# errors.'
        }
        $crashRoot = Join-Path $temporaryFiles 'Unity/Editor/Crashes'
        if (Test-Path -LiteralPath $crashRoot) {
            $latestCrash = Get-ChildItem -LiteralPath $crashRoot -Directory | Where-Object { $_.LastWriteTime -ge $process.StartTime } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
            if ($latestCrash) { Write-Host "Crash report: $($latestCrash.FullName)" }
        }
        throw "Unity failed with exit $($process.ExitCode) ($exitHex). Read $logPath$([Environment]::NewLine)$summary"
    }
}
$exportName = if ($hasReal) { 'jezero' } else { 'calibration' }
$exportPath = Join-Path $project "Assets/Jezero/Import/$exportName"
$prepareMethod = if ($ResumePreparation) { 'Jezero.Editor.PrototypeBuilder.ResumePreparation' } else { 'Jezero.Editor.PrototypeBuilder.CreatePrototype' }
$prepareArguments = @('-batchmode', '-quit') + $targetArguments + @('-executeMethod', $prepareMethod, '-terrainExport', ('"{0}"' -f $exportPath))
if ($ReimportTerrain) { $prepareArguments += '-forceTerrainImport' }
if ($DetailTiles -gt 0) { $prepareArguments += @('-detailTiles', "$DetailTiles") }
Invoke-Editor $prepareArguments 'prepare.log'
if ($RunTests) {
    $testResults = Join-Path $logs 'editmode-results.xml'
    if (Test-Path -LiteralPath $testResults) {
        $history = Join-Path $logs 'history'
        New-Item -ItemType Directory -Force -Path $history | Out-Null
        Move-Item -LiteralPath $testResults -Destination (Join-Path $history ('editmode-results-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.xml'))
    }
    # Exercise the startup smoke test in desktop mode even if a headset is
    # connected. This does not change the interactive Editor's XR configuration.
    Invoke-Editor (@('-batchmode') + $targetArguments + @('-jezero-desktop', '-runTests', '-testPlatform', 'EditMode', '-testResults', ('"{0}"' -f $testResults))) 'tests.log'
    if (-not (Test-Path -LiteralPath $testResults)) { throw 'Unity did not produce test results' }
    [xml]$results = Get-Content -Raw -LiteralPath $testResults
    if ($results.'test-run'.result -ne 'Passed') { throw "Unity tests did not pass: $testResults" }
}
if ($BuildWindows) {
    Invoke-Editor @('-batchmode', '-quit', '-executeMethod', 'Jezero.Editor.PrototypeBuilder.BuildWindows') 'build-windows.log'
}
if ($BuildAndroid) {
    if (-not (Test-Path -LiteralPath (Join-Path (Split-Path $EditorPath) 'Data/PlaybackEngines/AndroidPlayer'))) {
        throw 'This Editor installation has no Android Build Support module'
    }
    Invoke-Editor @('-batchmode', '-quit', '-buildTarget', 'Android', '-executeMethod', 'Jezero.Editor.PrototypeBuilder.BuildAndroid') 'build-android.log'
    $apk = Join-Path $WindowsWorkspace 'builds/Android/JezeroVR.apk'
    Write-Host ('Quest app: {0} ({1:N2} GB). Install from a laptop with: adb install -r JezeroVR.apk' -f $apk, ((Get-Item -LiteralPath $apk).Length / 1GB))
}
Write-Host "Windows workspace: $WindowsWorkspace"
Write-Host "Logs and test results: $logs"
if ($hasReal) { Write-Host 'Terrain: real Jezero export (Assets/Jezero/Import/jezero).' } else { Write-Host 'Terrain: synthetic calibration data, not Mars. Run the prepare pipeline for real terrain.' }
if (-not $PrepareOnly) {
    Invoke-Editor @('-executeMethod', 'Jezero.Editor.PrototypeBuilder.OpenPrototype') 'editor.log' -LeaveRunning
}
