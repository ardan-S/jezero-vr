# Licences and credits

Jezero VR combines original code with Mars data from several sources. Each part
keeps its own terms.

## What is licensed how

| Part | Licence |
| --- | --- |
| Source code in this repository (pipeline, Unity scripts and shaders, web viewer, scripts, tests) | [MIT](LICENSE), © 2026 Ardan Suphi |
| Documentation | MIT, as above |
| Anything showing the terrain: release builds, the web viewer's data, the README images, the video | [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/), because they include an adaptation of the FU Berlin colour mosaic. Credit the sources below. |
| Unity engine and packages inside the release builds | Unity's own terms (see below) |

In short: reuse the code for anything. You may share and adapt the builds, the
images and the viewer data for **non-commercial** purposes, provided you credit
the sources below and share your adaptations under the same licence.

Source rasters and terrain exports are not stored in this repository. The
pipeline downloads the originals from their publishers (`data/sources.json`).

## Data

**HiRISE digital elevation model and orthorectified image mosaic (USGS).**
The elevation, slope and monochrome views, and the terrain geometry, are derived
from the Mars 2020 Terrain Relative Navigation HiRISE DTM mosaic and orthomosaic,
published by the USGS Astrogeology Science Center from HiRISE images
(NASA/JPL/University of Arizona). The products were made for the Mars 2020
mission and are described in:

> Fergason, R. L., Hare, T. M., Mayer, D. P., Galuszka, D. M., Redding, B. L.,
> Smith, E. D., Shinaman, J. R., Cheng, Y. and Otero, R. E. (2020). *Mars 2020
> Terrain Relative Navigation Flight Product Generation: Digital Terrain Model
> and Orthorectified Image Mosaics.* 51st Lunar and Planetary Science
> Conference, abstract 2020.

The USGS catalogue entries ask users to cite the authors. As US government
products they are generally not subject to copyright. Credit:
NASA/JPL/University of Arizona/USGS.

**Colour mosaic (FU Berlin).** The colour view is derived from:

> Walter, S. (2024). *Orthorectified HiRISE image mosaic of Jezero Crater merged
> with HRSC color data.* Freie Universität Berlin.
> https://doi.org/10.17169/refubium-45286

Credit: ESA/NASA/DLR/JPL/USGS/FUB/S. Walter. Licensed
[CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/). It
combines HiRISE detail with HRSC colour, so it is not true colour at HiRISE
resolution. **Changes made:** cropped to an 11 × 11 km area, reprojected to a
local azimuthal equidistant frame, resampled, tiled and compressed. The web
viewer and README media also downsample it.

**Perseverance landing site, traverse and waypoints.** From NASA/JPL-Caltech's
public Mars 2020 rover location data (`M20_traverse.json`, `M20_waypoints.json`),
clipped to the model area up to sol 997. Credit: NASA/JPL-Caltech. NASA material
is generally not subject to copyright. Its use here does not imply NASA
endorsement.

**Place names.** Jezero and Belva are approved names from the
[IAU Gazetteer of Planetary Nomenclature](https://planetarynames.wr.usgs.gov/).
Séítah, Máaz, Hogwallow Flats and the "western fan" are informal names used by
the Mars 2020 team.

## Software

- **Unity engine and packages** are distributed in the release builds under the
  [Unity Terms of Service](https://unity.com/legal) and each package's licence.
  Package versions are listed in `unity/Packages/manifest.json`.
- **three.js** 0.160.0 (MIT) renders the web viewer. A copy is in `web/vendor/`, with its licence, so the viewer loads nothing from other sites.
- **Python dependencies** (NumPy, Rasterio/GDAL, pyproj/PROJ, Pillow, SciPy,
  Matplotlib, pytest) keep their own licences. They run only in the pipeline and
  are not bundled in the builds.

## Synthetic test terrain

The built-in calibration surface is generated mathematically by original code
(MIT) and contains no Mars data. The app labels it "not Mars". Keep that label
when you redistribute it.

## Acknowledgements

Jezero VR was developed for Imperial College London's RSM175 public event, with
the support of the Department of Earth Science and Engineering.
