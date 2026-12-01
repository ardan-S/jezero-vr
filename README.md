# Jezero VR

[![Terrain pipeline tests](https://github.com/ardan-S/jezero-vr/actions/workflows/python.yml/badge.svg?branch=main)](https://github.com/ardan-S/jezero-vr/actions/workflows/python.yml)

**Jezero Crater, Mars, as a tabletop you can lean into.**

<p align="center">
  <img src="docs/media/hero.webp" alt="The Jezero tabletop: the camera leans in towards the river delta, steps through the colour, monochrome, elevation and slope views, then pulls back out." width="960">
</p>

<p align="center">
  <a href="https://ardan-s.github.io/jezero-vr/"><b>Open the web viewer</b></a> ·
  <a href="https://ardan-s.github.io/jezero-vr/jezero-vr.mp4"><b>Watch the video</b></a> ·
  <a href="../../releases"><b>Download</b></a>
</p>

Jezero VR puts an 11 × 11 km piece of Jezero Crater, where NASA's Perseverance
rover landed, on a virtual table in front of you. The terrain is built from real
HiRISE orbital data. Walk around the table, lean in and watch the detail sharpen,
spin the model, and switch between colour, monochrome, elevation and slope views
of the same surface.

It was developed for **Imperial College London's RSM175** public event on
27 November 2026, with the support of the Department of Earth Science and
Engineering. On the day it ran on a Meta Quest 3 tethered to a Windows PC.

![The same view of the model in each of the four views: colour, monochrome, elevation and slope.](docs/media/views.png)

## Try it

| If you have… | Do this |
| --- | --- |
| Nothing but a browser | Explore the model in the [web viewer](https://ardan-s.github.io/jezero-vr/), which works on phones too, or [watch the 80-second video](https://ardan-s.github.io/jezero-vr/jezero-vr.mp4). |
| A Windows PC | Download the Windows build from [Releases](../../releases). Without a headset it runs with mouse and keyboard. |
| A Quest 3 and a VR-capable PC | Download the same Windows build, connect the headset with Quest Link, start Link in the headset, *then* start Jezero VR. **This is the tested setup.** |
| A Quest 3 on its own | Sideload the standalone APK from [Releases](../../releases). It is supported but its performance is untested; see below. |

The PC build uses OpenXR. It was tested with a Quest 3 over a Link cable on an
NVIDIA RTX 2060 SUPER. Other OpenXR PC headsets may work but are untested.

The standalone Quest build shows full detail only near the centre of the site, so
it fits in the headset's memory; the overview still covers everything. It builds
and is supported, but it has never been tested on a headset. Expect lower detail
and possibly a lower frame rate than PC VR. Reports are welcome.

## What you're looking at

- **The site:** the western half of Jezero Crater, including the river delta
  (the "western fan") that made it Perseverance's landing site.
- **Perseverance:** a pin marks the Octavia E. Butler landing site, and white
  dots trace the rover's drive within the model up to sol 997.
- **Place names:** Séítah, Máaz, Hogwallow Flats, the western fan and Belva
  crater. Hold a trigger (or press **L** on desktop) to show them.
- **Four views on one surface:**

  | View | Source |
  | --- | --- |
  | Colour | HiRISE mosaic merged with HRSC colour (FU Berlin) |
  | Monochrome | HiRISE orthomosaic (USGS) |
  | Elevation | HiRISE digital elevation model (USGS), coloured by height |
  | Slope | Derived from the elevation model |

- **Scale:** the model starts about 52 cm across (roughly 1 : 21,000) and can be
  resized between 15 cm and 1 m. Heights are exaggerated **×3** so the crater's
  roughly 300 m of relief is readable. The panel always shows the current scale.

## Controls

**Quest 3 (Touch Plus controllers)**

| Action | Control |
| --- | --- |
| Zoom in | Lean in or step closer. Detail sharpens as you approach. |
| Rotate the model | Right thumbstick left/right |
| Make the model bigger/smaller | Left thumbstick up/down |
| Lower/raise the table | Left thumbstick left/right |
| Show place names | Hold either trigger |
| Switch view | **A** (when not pointing at the panel) |
| Press a panel button | Point the right controller at it, then **A** or the trigger |
| Bring the panel next to you | **B** |

**Desktop (mouse and keyboard)**

| Action | Control |
| --- | --- |
| Orbit around the table | Drag with the left or right mouse button |
| Zoom | Scroll (zooms towards the cursor), or **W**/**S** |
| Pan | Middle-drag, **Shift**+drag, or the arrow keys |
| Rotate the model | **Q**/**E** or **A**/**D** |
| Switch view | **1**–**4**, or **C** to cycle |
| Show place names | **L** |
| Show/hide the guide panel | **M** |
| Reset the view | **R** |
| Demonstrator panel (frame rate, scale, recentre) | **F1** |
| Screenshot (saved to `%USERPROFILE%\AppData\LocalLow\Ardan Suphi\Jezero VR`) | **F12** |

To force mouse-and-keyboard mode while a headset is connected, start the app with
`-jezero-desktop`.

## How it works

```mermaid
flowchart LR
    A["USGS HiRISE DEM<br/>and orthomosaic"] --> P
    B["FU Berlin<br/>colour mosaic"] --> P
    P["Python pipeline<br/>(src/jezero)"] -->|"tiles, LOD meshes,<br/>textures, checksums"| U["Unity importer"]
    U --> R["Tabletop runtime<br/>(URP + OpenXR)"]
```

- **Pipeline (Python):** reads the source GeoTIFFs in bounded windows and
  reprojects them into a local frame centred on the site, keeping true Mars
  distances (Earth projections are rejected). It derives slope from full-resolution
  data before simplifying, then exports 484 tiles of 512 m, each with six mesh LODs
  and a texture per view. A manifest records provenance and a SHA-256 hash for
  every file.
- **Import (Unity Editor):** turns the export into native meshes, compressed
  textures and prefabs. GDAL and GeoTIFF readers are not needed at runtime.
- **Runtime:** the whole site sits under one scaled transform, so it rotates and
  resizes as a unit. A coarse overview is always visible, and detailed tiles stream
  in near the viewer's head, so leaning in *is* the zoom. All four views share one
  mesh, so switching views never shifts the terrain.

The export format is specified in [docs/ASSET_FORMAT.md](docs/ASSET_FORMAT.md).

## Build from source

You don't need to build anything to try Jezero VR: the release builds already
include the terrain. Building the real site yourself means downloading about
**20 GB** of source rasters and needs about 30 GB of free disk space, plus a
first Unity import of 10–35 minutes. The synthetic test terrain below needs none
of that.

You need Windows, Python 3.12, and Unity **6000.3.27f2** (Unity 6.3 LTS) installed
through Unity Hub. Quick start with the built-in synthetic test terrain, which is
clearly labelled in the app as not Mars:

```powershell
py -3.12 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -e '.[test]'
.\.venv\Scripts\python.exe -m jezero.cli calibration --output unity/Assets/Jezero/Import/calibration
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Open-Prototype.ps1 -RunTests
```

The launcher prepares a Unity project, runs the tests and opens the Editor; then
press **Play**. To use the real Jezero data (a download of about 20 GB), make a
Windows or Quest build, or see every launcher option, read
[docs/BUILDING.md](docs/BUILDING.md). If something goes wrong, see
[docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md).

## Repository layout

| Path | Contents |
| --- | --- |
| `src/jezero/` | Terrain pipeline and `jezero` command-line tool |
| `tests/` | Python tests (run in CI on Windows and Linux) |
| `config/site.json` | The exported site: centre, size, resolution, vertical reference |
| `data/sources.json` | Source raster products and download locations |
| `unity/` | Unity project: runtime, Editor importer, shader, EditMode tests |
| `scripts/` | Windows launcher, downloader and diagnostics; `web/` and `media/` build the web viewer data and the README media |
| `web/` | The browser viewer (three.js), published to GitHub Pages |
| `docs/` | Building, troubleshooting, [running it at an event](docs/RUNNING_AN_EVENT.md), export format |
| `docs/archive/` | Original design brief and development log |

## Credits and licence

The code is [MIT licensed](LICENSE). Anything that shows the terrain (the release
builds, the web viewer, the images and the video) includes an adaptation of the
FU Berlin colour mosaic. It is therefore shared under
[CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/): you may use
and adapt it for non-commercial purposes, with credit, under the same licence.
Source rasters and terrain exports are not stored in this repository. Full
citations and notes are in [THIRD_PARTY.md](THIRD_PARTY.md).

- HiRISE elevation model and orthomosaic: USGS Astrogeology, from
  NASA/JPL/University of Arizona HiRISE images (Fergason et al., 2020)
- Colour mosaic: S. Walter (2024), FU Berlin,
  [doi:10.17169/refubium-45286](https://doi.org/10.17169/refubium-45286);
  ESA/NASA/DLR/JPL/USGS/FUB/S. Walter
- Perseverance landing site, traverse and waypoints: NASA/JPL-Caltech
- Place names: IAU Gazetteer of Planetary Nomenclature and the Mars 2020 team

To cite Jezero VR, use the "Cite this repository" button or
[CITATION.cff](CITATION.cff).

## Project status

Jezero VR is finished and not under active development. Issues and pull requests
are welcome on a best-effort basis; see [CONTRIBUTING.md](CONTRIBUTING.md). The
original design brief and development log are in [docs/archive](docs/archive/).
