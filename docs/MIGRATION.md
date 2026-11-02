# Set up a fresh Windows clone

The loan machine does not have WSL. Use Windows Unity and Windows Python;
no file transfer from the original machine is required. Generated terrain,
rasters, Python environments and Unity caches remain gitignored and are rebuilt
locally. Development remains on the original machine until the user confirms
that the new checkout is the active workspace.

## Install software

- Git for Windows, with access to the private `ardan-S/VR-Mars` repository.
- Windows x64 Python **3.12**, matching the CI configuration. With the official
  Python Install Manager installed, `pymanager install 3.12` installs that runtime;
  then `py -3.12 --version` should report Python 3.12.x. An existing compatible
  Python 3.12 installation also works.
- Unity Hub and the pinned Windows x64 Editor **6000.3.27f2**. Include Android
  Build Support, Android SDK & NDK Tools and OpenJDK to preserve the standalone
  headset option. Windows Build Support (IL2CPP) can also be installed if offered;
  the current initial Windows build uses the default backend.
- Sign into Hub and confirm an active licence in Settings > Licenses on this
  machine. Activate through Hub rather than copying old licence files.

Record the CPU, RAM, GPU model/dedicated VRAM, SSD free space and installation
permissions before choosing final quality settings. Around 100 GB of free SSD
space is useful planning headroom for Unity, the approximately 20 GB source
rasters and later exports; it is not a measured minimum or a final coverage budget.
The previous machine's recurring Windows management-query failure has not been
traced to a specific component. A stronger GPU is not proof that this separate
host issue is resolved.

## Clone the project

Open **Windows PowerShell directly**, rather than invoking it from Linux.
For example, choose a local SSD source folder:

```powershell
New-Item -ItemType Directory -Force C:\Projects | Out-Null
git clone https://github.com/ardan-S/VR-Mars.git C:\Projects\VR-Mars
Set-Location C:\Projects\VR-Mars
```

The repository is private, so authenticate as an account with access if Git asks.
Git for Windows can use its credential manager/browser sign-in; no SSH key
transfer from the original machine is required for this HTTPS clone.
If the folder already contains a checkout, use that checkout and `git pull`
instead of cloning into a nonempty directory.

## Create the Python environment and regenerate terrain

Run these commands one at a time from `C:\Projects\VR-Mars`. Stop and inspect the
output if any command fails; do not continue to Unity without a valid export.

```powershell
py -3.12 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -e '.[test]'
.\.venv\Scripts\python.exe -m pytest -q
.\.venv\Scripts\python.exe -m jezero.cli calibration --output unity/Assets/Jezero/Import/calibration
.\.venv\Scripts\python.exe -m jezero.cli validate unity/Assets/Jezero/Import/calibration
```

Calling the environment's Python directly avoids activation-script requirements.
Rasterio publishes pip wheels containing GDAL, so start with the isolated pip
installation above rather than copying system GIS libraries or an old venv.

The calibration output is a 256 m square synthetic surface with 16 tiles, 96
meshes and 166 checksummed files. It contains no Mars observations and is labelled
accordingly in the application. Its generation/validation commands are also in
CI on Linux and Windows. The output directory must be empty when generating;
when repeating setup with an existing export, use `validate` instead of rerunning
`calibration` into that directory. A failed partial export should be kept for
inspection or moved aside before regenerating into a fresh directory.

The Linux suite was run locally. Check the current GitHub Actions results before
assuming native Windows processing is verified. The workflow runs Python tests
and calibration generation/validation on both operating systems. It does not run
Unity or validate the actual Mars datasets.

## Prepare and open Unity

Leave Hub open and close any Unity Editor using the prototype workspace. Run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Open-Prototype.ps1 -RunTests
```

On a fresh machine, **omit `-ResumePreparation`** because there is no imported
checkpoint yet. No `-RebuildLibrary` is necessary either. If the Editor is outside
its normal Hub installation folder, add `-EditorPath` with the full path to its
`Editor\Unity.exe` file.

The launcher checks two basic Windows system queries before starting Unity. It
then copies authored assets/settings/packages into the separate Windows-local
working project at `%LOCALAPPDATA%\JezeroVR\Prototype\unity`, imports the terrain,
runs tests and explicitly opens the Prototype scene. Keep editing source in the
Git checkout; rerunning the launcher synchronises those changes to its workspace.
The first import regenerates caches and needs internet for Unity packages.

Fresh logs and test results are under:

```text
%LOCALAPPDATA%\JezeroVR\Prototype\logs
```

Review `prepare.log`, `tests.log` and `editmode-results.xml`. The older version
passed four unit tests on the original machine. This version adds a Play mode
startup regression check. The current Unity changes still need compilation and
execution on Windows; passing Python CI does not establish Unity success.

In the opened Editor, choose **Jezero > Open prototype scene** if needed, press
**Play**, then select **Game**. Expected behaviour:

- A labelled synthetic landscape and a readable desktop guide at the left.
- **M** or Hide guide shows/hides the guide.
- Hold right mouse and drag outside the guide to look around.
- Click supported terrain to teleport; **Q/E** turn; **1–4** switch views;
  **R** resets the visit.

If a bounded host query times out, the launcher stops before starting Unity and
saves `host-status.json`. Preserve it rather than repeatedly importing terrain.
If Unity itself stalls, the launcher reports its PID/log age and limits early
startup to five minutes. A prior run's preparation phase cannot describe a new
attempt. Do not assume the old host fault is present on the loan machine without
checking the new logs.

## Download real Mars data later

First establish that the calibration scene works. No real Mars rasters have yet
been downloaded on the original machine, so there are none to transfer. From the
new checkout, download them using:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Download-Sources.ps1
```

They land in the ignored `data/raw/` directory. In PowerShell, expand TIFF paths
explicitly for Python metadata inspection:

```powershell
$rasters = @(Get-ChildItem -LiteralPath .\data\raw -Filter *.tif | ForEach-Object { $_.FullName })
.\.venv\Scripts\python.exe -m jezero.cli inspect @rasters
```

Metadata, valid overlap, vertical references, registration and the final crop
still need review; `config/site.json` deliberately sets `metadata_verified` to
false. Once those checks are complete, prepare and validate a real export through
the same Python environment. The main README describes that process. Unity needs
the exported assets, not Python or WSL at runtime.

## Optional WSL route for other development machines

WSL is not needed on the current loan machine. If a future development machine
already has a distribution and Python 3.11 or newer, the existing Linux pipeline
can also be used. For a checkout at `C:\Projects\VR-Mars`:

```bash
cd /mnt/c/Projects/VR-Mars
python3 -m venv ~/.venvs/jezero-vr
source ~/.venvs/jezero-vr/bin/activate
python -m pip install -e '.[test]'
python -m pytest -q
python -m jezero.cli calibration --output unity/Assets/Jezero/Import/calibration
```

Use a separate Linux venv, not the Windows `.venv`. Keep the Unity Editor and
launcher on Windows. No old distro, Unity Library, package cache or Windows
profile needs to be migrated.

## Preserve the project after the loan

Keep authoring changes on one machine after the move. Preserve source through
Git, and separately back up ignored source rasters and terrain exports before
returning the loan machine. The brief and `docs/PROTOTYPE_STATUS.md` preserve the
requirements, known failures and unverified Unity changes for continuing work.
The original machine's local Git metadata is read-only in the current agent
session; publishing through the GitHub connection does not update that old
checkout's local HEAD/index. The new clone receives the published commit normally.

## Primary setup references

- [Git for Windows](https://gitforwindows.org/)
- [Python on Windows and the install manager](https://docs.python.org/3/using/windows.html)
- [Unity Editor archive](https://unity.com/releases/editor/archive)
- [Unity Hub licence activation](https://docs.unity.com/en-us/hub/manage-license)
- [Rasterio installation and binary wheels](https://rasterio.readthedocs.io/en/stable/installation.html)
