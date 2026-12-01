# Building Jezero VR from source

This covers the full process: setting up the tools, making terrain (synthetic or
real), preparing the Unity project, and producing Windows and Quest builds.

## Requirements

- **Windows 10/11 x64.** The Unity launcher scripts are PowerShell; the Python
  pipeline also runs on Linux.
- **Python 3.12 x64**, e.g. via the Python Install Manager (`pymanager install 3.12`).
- **Unity Hub** with Editor **6000.3.27f2**, signed in with an active licence.
  For Quest standalone builds, also install Android Build Support with the SDK,
  NDK and OpenJDK modules.
- **Disk:** about 30 GB for the real site (20 GB of source rasters, a 4.6 GB
  export and about 5 GB of Unity imports). The synthetic terrain needs very little.
- **For VR:** a VR-capable GPU (an RTX 2060 SUPER is known to work) and a Quest 3
  with Meta Horizon Link, or another OpenXR runtime.

## 1. Python environment

From the repository folder in Windows PowerShell:

```powershell
py -3.12 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -e '.[test]'
.\.venv\Scripts\python.exe -m pytest -q
```

Rasterio's wheels bundle GDAL, so no separate GIS install is needed. On Linux,
use the same commands with `python3` and a Linux virtual environment.

## 2. Terrain

The Unity launcher imports `unity/Assets/Jezero/Import/jezero` if it exists,
otherwise `unity/Assets/Jezero/Import/calibration`. Its last line says which one
it used. Both folders are gitignored. Export commands refuse a non-empty output
folder, so stale data can't be mixed in. Use `validate` to check an existing
export.

### Synthetic test terrain (minutes)

A 256 m synthetic surface for testing scale, views, LODs and controls. It is
labelled in the app as calibration data, not Mars.

```powershell
.\.venv\Scripts\python.exe -m jezero.cli calibration --output unity/Assets/Jezero/Import/calibration
.\.venv\Scripts\python.exe -m jezero.cli validate unity/Assets/Jezero/Import/calibration
```

### Real Jezero terrain (about 20 GB download)

1. **Download** the three source products listed in `data/sources.json` into
   `data/raw/`:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Download-Sources.ps1
   ```

   Downloads resume from `.part` files. The FU Berlin repository may serve a
   bot-challenge page to scripts. If so, download the colour mosaic in a browser
   from its `reference_url` and save it in `data/raw/` under the listed filename.
   The colour file is checked against the publisher's MD5.

2. **Inspect** the rasters:

   ```powershell
   $rasters = @(Get-ChildItem .\data\raw -Filter *.tif | ForEach-Object { $_.FullName })
   .\.venv\Scripts\python.exe -m jezero.cli inspect @rasters
   ```

   `config/site.json` already records the verified metadata (planetocentric
   latitude, metres, vertical reference) and the crop. Change the centre or width
   there to export a different area.

3. **Export and validate.** This takes about 10 minutes and produces 484 tiles and
   about 5,300 checksummed files.

   ```powershell
   .\.venv\Scripts\python.exe -m jezero.cli prepare --output unity/Assets/Jezero/Import/jezero
   .\.venv\Scripts\python.exe -m jezero.cli validate unity/Assets/Jezero/Import/jezero
   ```

   `data/qa/candidate_coverage.png` shows the crop over the source coverage.

## 3. Prepare and open the Unity project

Close any Unity Editor using the project (Hub can stay open), then:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Open-Prototype.ps1 -RunTests -JobWorkerCount 8
```

The launcher copies the project to `%LOCALAPPDATA%\JezeroVR\Prototype\unity`,
resolves packages, imports the terrain, configures URP and OpenXR, runs the
EditMode tests and opens the Prototype scene. Edit code in this repository and
rerun the launcher to sync changes into that workspace.

- The first import of the real site takes 10–35 minutes, depending on the machine.
  Later runs detect an unchanged export and skip it (a few minutes).
- The scene is empty until you press **Play**: the session builds the table,
  camera and panel at runtime. Use the **Game** tab.
- If the wrong scene is open, choose **Jezero > Open prototype scene**.

You can also open `unity/` directly in Hub and run **Jezero > Create prototype
(import and configure)**. The launcher is more reliable for the large real-site
import.

## 4. Builds

**Windows (PC VR and desktop):**

```powershell
.\scripts\Open-Prototype.ps1 -PrepareOnly -BuildWindows -JobWorkerCount 8
```

Output: `%LOCALAPPDATA%\JezeroVR\Prototype\builds`. When distributing, leave out
the `*_BurstDebugInformation_DoNotShip` folder. The compiled scripts record the
workspace path, which includes your Windows user name. For a build you'll share,
use a neutral workspace such as `-WindowsWorkspace C:\JezeroVR`, then check with
`Select-String -Path <build>\JezeroVR_Data\Managed\Jezero.*.dll -Pattern $env:USERNAME`.

**Quest 3 standalone (APK):**

```powershell
.\scripts\Open-Prototype.ps1 -PrepareOnly -RunTests -BuildAndroid -DetailTiles 14 -JobWorkerCount 8
```

This uses a separate workspace, `%LOCALAPPDATA%\JezeroVR\Quest`, with ASTC
textures and Vulkan. `-DetailTiles N` keeps full detail only for the central
N × N tiles, to fit the headset's memory; the coarse overview still covers the
whole site. Install with `adb install -r JezeroVR.apk` (Developer Mode on).

The standalone build compiles and is supported, but it has **not been tested on a
headset**. `-DetailTiles 14` is a starting guess, not a measured budget. If the
frame rate is poor, lower it. The app logs frame timings as `[Jezero perf]` lines,
which you can read with `adb logcat -s Unity`.

## 5. Web viewer

`web/` is a static three.js page that shows the same terrain at reduced resolution:
16 m height posts and 4K or 2K imagery mosaics, about 17 MB in total. Build its
data from the real export and try it locally:

```powershell
.\.venv\Scripts\python.exe scripts/web/build_web_data.py unity/Assets/Jezero/Import/jezero web/data
.\.venv\Scripts\python.exe -m http.server 8000 --directory web   # then open http://localhost:8000
```

`web/data/` is gitignored because it is derived imagery. To publish, run
`scripts/web/Publish-WebViewer.ps1`. It commits `web/` plus the data to the
`gh-pages` branch and pushes it. In the repository's **Settings > Pages**, set the
source to `gh-pages` once.

URL options: `?view=elevation` (or `1`–`4`) opens a view, `?q=2k` forces the
smaller textures, and `?still` turns off the slow idle rotation.

## 6. README media

The hero GIF, the four-view still, the social preview and the showcase video are
rendered by the app itself. A Windows build started with
`-jezero-capture <shot.json> <folder>` flies the desktop camera through
keyframes and writes one frame per step at a fixed 30 fps. Each frame waits for
terrain detail to load, so the footage is smooth on any GPU.

```powershell
.\.venv\Scripts\python.exe -m pip install imageio-ffmpeg   # or put ffmpeg on PATH
.\.venv\Scripts\python.exe scripts/media/make_media.py --exe "$env:LOCALAPPDATA\JezeroVR\Prototype\builds\Windows\JezeroVR.exe" --work D:\jezero-media
```

The shots and captions are defined at the top of `scripts/media/make_media.py`.
Outputs go to `docs/media/`, apart from the video, which is written to the work
folder. It is too big for the repository: copy it to `builds/media/jezero-vr.mp4`
and run `Publish-WebViewer.ps1`, which serves it from GitHub Pages next to the web
viewer. Capturing everything takes roughly 15–30 minutes and a few GB.

## Launcher options

| Option | Effect |
| --- | --- |
| `-RunTests` | Run Unity EditMode tests after preparation |
| `-PrepareOnly` | Prepare (and test/build) without opening the Editor |
| `-BuildWindows` / `-BuildAndroid` | Make a player build (one per run) |
| `-DetailTiles N` | Full detail for the central N × N tiles only (0 = all) |
| `-ReimportTerrain` | Force a full terrain import even if the export is unchanged |
| `-JobWorkerCount N` | Unity import job workers (default 2; 8 is fine on a desktop GPU) |
| `-GraphicsApi d3d11\|d3d12\|default` | Editor graphics API (default `d3d11`) |
| `-WindowsWorkspace PATH` | Put the workspace, caches and builds elsewhere |
| `-EditorPath PATH` | Use a Unity.exe outside the default Hub location |
| `-ResumePreparation`, `-RebuildLibrary`, `-StartupTimeoutMinutes N` | Recovery options, see [TROUBLESHOOTING.md](TROUBLESHOOTING.md) |

## Tests

- **Python:** `.\.venv\Scripts\python.exe -m pytest -q`. This covers Mars
  coordinate handling, alignment, slope, LOD seams, export/validation and the
  downloader. CI runs it on Windows and Linux, along with calibration export and
  validation.
- **Unity:** `-RunTests` runs the EditMode and Play-mode checks: single camera,
  scale, table placement, rotation invariance, detail streaming and texture
  import settings. Results are written to
  `%LOCALAPPDATA%\JezeroVR\Prototype\logs\editmode-results.xml`.
