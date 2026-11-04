# Jezero VR

Moving to another Windows machine? See [the migration guide](docs/MIGRATION.md)
for a fresh Git clone, Windows Python setup, terrain regeneration and the first
Unity run. WSL and file transfers are optional.

A Unity/OpenXR university demonstrator for exploring measured Martian terrain at
1:1 scale and comparing colourised optical, monochrome, elevation, and slope
views. Scientific requirements are in [the design brief](JEZERO_VR_DESIGN_BRIEF.md).

**Prototype status (2 November 2026):** Windows preparation completed successfully,
all **4 Unity EditMode tests passed**, and the launcher opened the Editor. The
Python pipeline's suite contains **32 tests**, including portable checksum paths
for Windows exports. Interactive Play mode,
real Mars data, executable builds and headset operation remain unverified.
Source-download DNS and Windows/WSL process interoperability remain blocked in
the agent session; the user ran the Windows workflow successfully.
The subsequent Play mode report exposed an extra scene camera and an unreadable
desktop world panel. A fix now explicitly opens the Prototype scene and provides
a desktop screen panel; a new startup smoke test enters Play mode. These latest
changes still require a Windows run and visual verification.
The prepared launch dataset is explicitly labelled **synthetic calibration data,
not Mars**. It exercises scale, view switching, terrain holes, LODs, and navigation
without misrepresenting invented relief as observations.

## Try the first prototype

Unity **6000.3.27f2** is pinned. Install that Windows x64 Editor through Hub,
including Android Build Support, SDK, NDK and OpenJDK to retain the standalone
headset option. Sign into Hub and confirm an active licence on the new machine.

Generated assets are excluded from Git. On a fresh Windows clone, install Python
3.12 x64, then use Windows PowerShell in the repository folder:

```powershell
py -3.12 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -e '.[test]'
.\.venv\Scripts\python.exe -m pytest -q
.\.venv\Scripts\python.exe -m jezero.cli calibration --output unity/Assets/Jezero/Import/calibration
.\.venv\Scripts\python.exe -m jezero.cli validate unity/Assets/Jezero/Import/calibration
```

These commands generate explicitly synthetic terrain, not Mars. A WSL/Python
alternative is in the migration guide. The export destination must be empty when
generating; after generation use `validate` to check the existing export.

Close any Unity Editor using the prototype workspace, leave Hub open, then run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/Open-Prototype.ps1 -RunTests
```

The script copies the project to `%LOCALAPPDATA%\JezeroVR\Prototype\unity`, resolves
packages, imports terrain, configures URP/OpenXR, creates the Prototype scene,
runs tests, and explicitly opens the Prototype scene in the Editor. Press **Play**
in that scene. On a new machine, use this normal preparation; omit
`-ResumePreparation` and `-RebuildLibrary`. The first package resolution needs
internet and a working Unity account/licence.

The script imports the real export (`Assets/Jezero/Import/jezero`) when it
exists, otherwise the synthetic calibration set, and its last line says which.
Importing the real 11 km site (484 tiles) takes about 10 minutes the first
time in a workspace, or after the export changes. Later launches detect the unchanged export and skip the tile
import (a few minutes). Add `-ReimportTerrain` to force a full import. On the
RTX loan PC, `-JobWorkerCount 8` is safe and faster than the laptop default of 2.
The Windows preparation/test/open workflow has been verified through the user's
saved logs. The agent cannot directly launch Windows applications in this session.

The launcher prints its Unity PID and updates the console every 30 seconds with
the stage log's age. The importer records named phases and tile progress in
`logs/prepare-progress.json`. Tests start only after preparation finishes.
To inspect a running job from a second terminal without changing it:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/Check-Prototype.ps1
```

This uses local Get-Process calls rather than WMI/CIM, samples CPU for five
seconds, and writes `logs/status.json`. Other projects' Unity processes can appear;
the command never stops one. An idle sample alone is not proof of a deadlock.

If preparation completed terrain import but stalled while creating a scene, the
saved terrain can be reused after ending that stuck batch process:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/Open-Prototype.ps1 -RunTests -ResumePreparation
```

This verifies the export/checkpoint and skips terrain reimport. Do not combine it
with `-RebuildLibrary`. The project now includes an empty bootstrap scene;
ExplorerSession starts at runtime via RuntimeInitializeOnLoadMethod. Preparation
imports that scene asset rather than calling the NewScene API that asserted on
the laptop. The resumed preparation, tests and Editor launch succeeded on
2 November. An empty scene before Play is expected: the session creates its
terrain, camera and interface at runtime. Select the **Game** tab after pressing
**Play** to try it; rendering and interaction still need a live check. The desktop
guide appears at the left with larger text. Press **M** or **Hide guide** to see
more of the landscape. Hold the right mouse button and drag outside the guide
to look around. There is no separate start page. If the wrong scene is open,
use **Jezero > Open prototype scene** before pressing Play. For a small preview,
enlarge the Game tab and choose a resolution that fits the available window.

This Windows-local copy avoids importing Unity's asset database directly over a
WSL/UNC path. Edit authored code in this repository; rerun the script to copy
changes. Logs/results are in `%LOCALAPPDATA%\JezeroVR\Prototype\logs`. If a launch
fails, `prepare.log` is the first useful diagnostic. No Unity test/build success
is claimed until those logs/results exist.

The launcher prints Windows free space available to the current user (which can
differ from total drive free space when a quota applies). Package cache and
temporary extraction files are scoped to `PackageCache/` and `Temp/` inside the
Windows workspace, avoiding reliance on Unity's default cache path. The calling
shell's environment is restored after launch. A failed Unity run prints the
relevant log lines alongside its exit code. `-WindowsWorkspace` can place the
project, cache, temporary files and builds on another Windows drive; it does not
delete or migrate the old workspace/cache.

After the reported native texture-import crash, the launcher defaults to two job
workers and Direct3D 11 for the Editor. These are diagnostic compatibility settings,
not a confirmed fix or a change to the headset build's graphics configuration.
Close Unity Editors using the workspace and retry once with a fresh Library:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/Open-Prototype.ps1 -RunTests -RebuildLibrary
```

`-RebuildLibrary` moves the previous Library into `LibraryBackups/` inside the
Windows workspace and lets Unity regenerate the import cache. It preserves source
assets, global package downloads and previous crash reports. The rebuild may take
several minutes and uses additional disk space while the backup is retained; the
script does not automatically delete backups. Previous stage logs are archived
under `logs/history/` before a new run. Native failures now print the hexadecimal
exit code, the last import operations, native stack and a matching crash folder.
The launcher also checks the project's Unity lock before copying files: Hub can
remain open, but an Editor using this workspace must close. If the previous
prepare run crashed after an unreadable-texture error and no rebuild has yet been
recorded, the launcher automatically performs this backup/rebuild once. It records
the attempt in `logs/import-cache-recovery.json` to avoid rebuilding on every
failed retry. An explicit `-RebuildLibrary` remains available for deliberate
subsequent recovery; no stale lock file or source data is deleted automatically.
Use `-GraphicsApi default` to allow Unity's original API choice, or
`-JobWorkerCount N` to override the worker limit when testing alternatives.
These flags are documented in [Unity's command-line reference](https://docs.unity.com/en-us/engine/6000.3/manual/unity-editor/command-line-arguments/editor).

To prepare without opening, add `-PrepareOnly`. To build Windows, add
`-BuildWindows` (output under `%LOCALAPPDATA%\JezeroVR\Prototype\builds`).

### Standalone Quest 3 build

`-BuildAndroid` uses its own workspace, `%LOCALAPPDATA%\JezeroVR\Quest`, imports
with Android active (ASTC textures, Vulkan, OpenXR Meta Quest feature) and makes
a release APK at `%LOCALAPPDATA%\JezeroVR\Quest\builds\Android\JezeroVR.apk`.
`-DetailTiles N` keeps full detail for the central N x N tiles only; the coarse
overview still covers the whole site. The frame-rate test build is:

```powershell
.\scripts\Open-Prototype.ps1 -PrepareOnly -RunTests -BuildAndroid -DetailTiles 14 -JobWorkerCount 8
```

Install from any Windows machine the headset is plugged into (Developer Mode
on): `adb install -r JezeroVR.apk`. Mirror with
[scrcpy](https://github.com/Genymobile/scrcpy). No automatic installation onto a
headset is performed. Pass `-EditorPath` or `-WindowsWorkspace` to override
installation/workspace paths.

Alternatively open `unity/` in Hub, wait for package resolution, choose
**Jezero > Create prototype (import and configure)**, and press Play. The project
uses its configured OpenXR runtime when a headset is available, and falls back to
mouse/keyboard control otherwise. A desktop build accepts the project's
`-jezero-desktop` flag to stop XR subsystems and force mouse/keyboard control.

**Tabletop mode (2 November 2026).** The site is shown as a miniature on a
turntable (about 1.2 m across, true vertical scale) for a tethered Quest 3. The
whole model is mesh tiles under one scaled transform, so it rotates as a unit;
detailed tiles load near the visitor's head, so leaning in is the zoom.

| Control | Desktop | Quest 3 Touch Plus |
| --- | --- | --- |
| Walk around / lean in | Drag to orbit; scroll zooms towards the cursor (W/S too) | Physically move |
| Pan across the model | Middle-drag, Shift+drag or arrow keys | Physically move |
| Rotate model | Q/E or A/D | Either thumbstick left/right |
| Scientific view | 1–4, C to cycle, or guide | A, or panel |
| Bring panel back | M shows/hides the desktop guide | B |
| Press a panel button | Click in the guide | Point right controller, release trigger |
| Recentre table at current eye level | Guide / F1 panel | Panel |
| Reset visit (view, rotation, table) | R or guide | Panel |
| Demonstrator panel | F1 | Desktop supervisor |
| Screenshot | F12, saved in Unity persistent data | Desktop supervisor |

The headset's guardian remains responsible for physical boundaries. Spectator
viewing uses the normal PC window/mirror for PC VR.

## Early Windows/Unity startup stalls

Earlier retries stopped during native Unity startup, after licence entitlement
resolution and before command-line/project loading or our C# entry point.
Independent Win32_OperatingSystem and Win32_ComputerSystem queries also timed out.
This did not prove that WMI caused Unity to stall. After a Windows restart both
queries responded; after restoring the Hub licence, preparation and tests passed.
The following diagnostics are retained for a recurrence, not a required next step
after a successful launch.

Save other work and restart Windows before another Unity attempt. Then check:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/Check-UnityHost.ps1
```

Each query runs in a disposable child process with a 10-second external timeout.
Only that helper is stopped on timeout; no Windows service or configuration is
changed. The compact results are saved to logs/host-status.json. If both respond,
retry the saved terrain with -ResumePreparation. If they still time out, preserve
the report for host/department IT troubleshooting instead of repeatedly rebuilding
Unity assets.

If these timeouts recur after a successful session, capture the fault before
restarting Windows:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/Check-UnityHost.ps1 -Detailed
```

This adds an intrinsic WMI query, a service/provider-process/module snapshot and
recent WMI activity events. Each of the five checks has its own external timeout;
no Windows settings or services are changed. The separate logs/host-details.json
report records unavailable or restricted details as well. A restart previously
restored responsiveness, but the fault returned after an Editor session; its
underlying cause is still unknown. After recovery, the existing project at
`%LOCALAPPDATA%\JezeroVR\Prototype\unity` can be opened directly through Hub;
choose **Jezero > Open prototype scene** before Play to review copied code without
another batch preparation. The launcher now archives old phase JSON and checks
phase timestamps so an earlier "Prototype prepared" cannot describe a new stall.
It also runs the bounded two-query host check before starting Unity, reporting
the known failure promptly when either query does not respond. These latest
launcher checks still need a Windows run. If WSL reports a vsock error when
launching powershell.exe, use Windows PowerShell directly after recovering the
host; the Windows-local project can be opened through Hub without that bridge.

The launcher now limits early native startup to five minutes if Unity has not yet
printed its command-line marker. On expiry it stops only its own batch Editor and
reports a startup timeout. This is distinct from import/test duration: once that
startup marker appears, the timeout no longer applies. Set -StartupTimeoutMinutes
to override the limit (0 disables it for deliberate diagnostics). Previous logs
are moved into logs/history before launch so stale logs cannot satisfy the marker.

## Acquire and prepare measured terrain

All large data stays in this repository directory but outside Git:
`data/raw/`, `data/intermediate/`, `data/generated/`, `data/qa/`, and Unity's
`Import/` and `Generated/` folders are ignored. The three core catalogue products
total approximately 20 GB, with additional space needed for exports/imports.

In WSL with working network access:

```bash
PYTHONPATH=src python3 -m jezero.cli download
PYTHONPATH=src python3 -m jezero.cli inspect data/raw/*.tif
```

Or download from Windows PowerShell:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/Download-Sources.ps1
```

Both downloaders retain `.part` files for resumption, reject non-TIFF responses,
and check the publisher's colour-file checksum. Raster inspection must follow;
an HTTP success and a TIFF header do not establish scientific validity.

Inspect the metadata report, confirm latitude convention, vertical datum and
elevation units, then record them in `config/site.json` (`vertical_units` must be
`"metres"`) and set `metadata_verified` to true. Do not
guess those values from filenames. The initial crop is a provisional 1024 m square
around the brief's centre, not an approved exploration region.

```bash
PYTHONPATH=src python3 -m jezero.cli prepare --output unity/Assets/Jezero/Import/jezero
PYTHONPATH=src python3 -m jezero.cli validate unity/Assets/Jezero/Import/jezero
```

Inspect `data/qa/candidate_coverage.png` and the exported metadata before approving
the crop. Insufficient core overlap blocks export. The automatic viewpoints are
safe-patch candidates, not verified landform identifications. Source registration,
seams, positional uncertainty, eye-level appearance, and the route need review.
Rerun the Windows launcher to import the measured site instead of calibration.
Export commands require an empty destination to prevent mixing stale datasets;
use a new output directory for iterations and explicitly import that directory.

## Tests and architecture

```bash
MPLCONFIGDIR=/tmp/jezero-matplotlib python3 -m pytest -q
PYTHONPATH=src python3 -m jezero.cli validate unity/Assets/Jezero/Import/calibration
MPLCONFIGDIR=/tmp/jezero-matplotlib python3 scripts/preview_export.py unity/Assets/Jezero/Import/calibration
```

Python reads bounded raster windows, builds a local Mars coordinate frame, keeps
horizontal/vertical metres, derives scientific values before LOD simplification,
and exports masked meshes, textures, landing grids, provenance and SHA-256 hashes.
Unity imports these into native assets. Coarse terrain remains visible while
detailed terrain/colliders load near the visitor or a selected destination. No
GeoTIFF/GDAL dependency is shipped in the application.

The first prototype uses standard `LODGroup`, `Resources.LoadAsync`, and a
distance-bounded neighbourhood. Textures are deliberately uncompressed pending
device-specific validation. The complete fine height/landing grid remains resident;
the present implementation must be profiled before expanding to 6 km or claiming
standalone memory/performance readiness. Mesh skirts are visual only; collision
geometry never contains them. Scientific palettes are unlit and share one range.

See [implementation status and remaining checks](docs/PROTOTYPE_STATUS.md),
[coordinate/export contract](docs/ASSET_FORMAT.md), and
[recorded decisions](docs/IMPLEMENTATION_DECISIONS.md).

## Reuse

Original code is MIT licensed. Third-party data keeps its own terms; in particular
the FU Berlin colour mosaic is CC BY-NC-SA 4.0. Unity is separately licensed. See
[third-party notices](THIRD_PARTY.md) and [the source manifest](data/sources.json).
Source rasters and derived Mars assets are not committed. The repository can
therefore remain small and maintainable while documenting how to reproduce data.
