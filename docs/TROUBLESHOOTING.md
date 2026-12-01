# Troubleshooting

## Running the app

| Problem | Fix |
| --- | --- |
| Picture on the monitor but not in the headset | Close Jezero VR. Start Link in the headset first (Quick Settings → Link), then start Jezero VR again. |
| Headset black, frozen, or "Link disconnected" | Replug the cable at the headset, start Link again, then restart Jezero VR. |
| Controllers missing | Press a button on each controller to wake it; check the batteries. |
| Model left huge, tiny or at an odd height | Press **R** / Reset on the panel, or restart the app. |
| Want mouse and keyboard with a headset plugged in | Start the app with `-jezero-desktop`. |

The headset charges slowly, if at all, over a Link cable. For long sessions use
a battery pack.

## Unity launcher

Logs are in `%LOCALAPPDATA%\JezeroVR\Prototype\logs`. `prepare.log` is the first
place to look, followed by `tests.log` and `editmode-results.xml`. Older logs are
moved to `logs\history\` at the start of each run.

### Is it still working?

The launcher prints Unity's PID and the age of the current log every 30 seconds.
The import writes its phase and tile progress to `logs\prepare-progress.json`.
From a second terminal:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Check-Prototype.ps1
```

This samples Unity's CPU use for five seconds and writes `logs\status.json`. It
never stops a process. Unity processes from other projects can appear in the
list, and one idle sample does not on its own mean Unity is stuck.

### "Project is open in another Editor"

The launcher checks Unity's lock file before copying anything. Close the Editor
that has the workspace open. Hub can stay open.

### Unity hangs during startup

If Unity hasn't reached project loading within five minutes, the launcher stops
its own batch Editor and reports a startup timeout. `-StartupTimeoutMinutes N`
changes the limit; `0` disables it.

On one development machine this was linked to Windows management (WMI) queries
hanging. The launcher runs a quick check before starting Unity. To run it by hand:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Check-UnityHost.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Check-UnityHost.ps1 -Detailed
```

If the queries time out, restarting Windows has restored them before. Run the
`-Detailed` version *before* restarting to capture a report
(`logs\host-details.json`). Neither script changes any system settings.

### Unity crashes while importing textures

Retry with a fresh import cache:

```powershell
.\scripts\Open-Prototype.ps1 -RunTests -RebuildLibrary
```

This moves the old `Library` to `LibraryBackups\` (nothing is deleted) and lets
Unity rebuild it. After an unreadable-texture crash, the launcher does this
automatically once, recording the attempt in `logs\import-cache-recovery.json`.
Delete old backups yourself when you no longer need them.

### Terrain imported, but preparation stalled afterwards

End the stuck Unity process, then reuse the imported terrain:

```powershell
.\scripts\Open-Prototype.ps1 -RunTests -ResumePreparation
```

This verifies the export and import checkpoint and skips the terrain import. Do
not combine it with `-RebuildLibrary`.

### Low disk space errors

Unity's package cache and temporary files are kept inside the workspace. The
launcher prints the free space available to your account. If the system drive is
tight, move everything with `-WindowsWorkspace D:\JezeroVR`.

### Editor graphics

The launcher uses Direct3D 11 and two import workers by default, because they
were the most stable while diagnosing import crashes. On a desktop GPU,
`-JobWorkerCount 8` is safe and faster. `-GraphicsApi default` lets Unity choose
the graphics API. These options affect only the Editor, not builds.
