# Jezero VR — Design Brief

**Project:** Interactive Mars Surface Exploration (Jezero Crater)  
**Document status:** Working design brief, v0.1  
**Intended audience:** Project contributors, academic demonstrators, and departmental IT  
**Primary use:** Public-facing university open day and future research demonstrations

> **Project goal:** Build an engaging, intuitive, scientifically grounded virtual-reality experience in which visitors can explore a real, metre-scale representation of the Martian surface at Jezero Crater and switch between complementary scientific views of the same landscape.

This document records agreed design decisions and identifies items that **must be verified during implementation**. It is not a promise that every candidate dataset covers the proposed area without gaps, nor a fixed visual design or development schedule.

## 1. Objectives and guiding principles

The visitor should feel as though they are standing and moving across Mars, rather than looking at a conventional 3D map. The experience is primarily for **public engagement and enjoyment**, with a simple science narrative: *different ways of observing Mars reveal different information about the same terrain*.

### Agreed principles

1. **True-scale, data-derived geometry.** Preserve horizontal and vertical scale at **1:1** (1 virtual metre = 1 physical metre). All terrain geometry must be derived from a real DEM; no invented relief or artificial vertical exaggeration in the principal exploration mode.
2. **Interchangeable scientific views.** Optical imagery, monochrome imagery, elevation, slope, and optional spectral/AI layers must refer to the **same underlying 3D terrain**.
3. **Use existing processed mosaics.** Prefer preassembled, co-registered cartographic products over generating HiRISE stereo DEMs or stitching individual observations from scratch.
4. **Quality over global coverage.** A convincing, freely explorable region at genuine spatial scale is better than a vast, low-detail planet.
5. **Novice-friendly VR.** Someone unfamiliar with VR should be able to understand the controls rapidly, explore comfortably, and reset easily.
6. **Offline operation where practical.** Pre-download data and package essential assets locally to avoid dependence on network service during the event.
7. **Reuse established VR patterns.** Use engine-supported XR interaction, LOD, culling, texture compression, and asset-loading methods rather than building a bespoke graphics engine.
8. **Build for future scientific overlays.** Support additional georeferenced layers, including model embeddings, without modifying the terrain geometry or rewriting navigation.

### Success criteria

- A visitor can put on a supported headset, see an immersive Martian landscape and look around at eye level.
- A visitor can **walk within the safe tracked area** and **teleport** to meaningful destinations in the scene.
- A visitor can switch at least between an optical view and a DEM-derived scientific view and recognise that the topography is unchanged.
- Geospatial transformations and rendered scale are validated against source metadata.
- The experience runs smoothly and comfortably on the selected deployment hardware, with no obvious cracks, gaps, incorrect registration, or major performance stalls along the intended visitor route.
- The demonstrator can restart/reset the experience for the next visitor quickly.

## 2. Geographic scope

### Preferred location

**Western Jezero Crater**, focused on the **Hawksbill Gap / western delta-front region**. It combines varied terrain, layered sedimentary exposures, escarpments, and the story of an ancient river delta explored by Perseverance.

### Proposed coverage

| Element | Proposal | Status |
| --- | --- | --- |
| Main explorable region | **Approximately 6 × 6 km (36 km²)** | Target; subject to valid data coverage and performance |
| Centre | Approx. **18.456° N, 77.407° E** | Provisional |
| Initial latitude range | Approx. **18.405–18.507° N** | Provisional; confirm latitude convention |
| Initial longitude range | Approx. **77.353–77.461° E** | Provisional; positive-east |
| Detailed focus | 1–2 km around selected escarpment/viewpoints | To select from raster QA and visual inspection |
| Background | Lower-resolution CTX terrain beyond HiRISE coverage | Conditional on alignment and need |
| Other locations | Kodiak Butte / upper delta / nearby viewpoints | Optional after checking coverage |

Published HiRISE Jezero mapping includes substantially more than 36 km² in aggregate (roughly 290 km² reported for a broader ~20 × 20 km mapping region), but **total mapped area does not guarantee a complete, clean 6 × 6 km square**. Do not finalise the boundary or promise uninterrupted free-roam coverage before inspecting the actual DEM and imagery NoData footprints.

**Selection rule:** Adjust, shift, or reshape the proposed bounds if doing so avoids gaps and includes better landforms. A smaller contiguous, high-quality region is preferable to a larger area with missing geometry.

## 3. Source datasets

### Core dataset stack

| Priority | Source/product | Indicative sampling | Intended use | Notes |
| --- | --- | --- | --- | --- |
| Required | USGS Mars 2020 Jezero **HiRISE DEM mosaic** | ~1 m/post | Primary surface geometry | Use actual vertical units/datum and valid-data mask |
| Required | USGS Mars 2020 Jezero **HiRISE orthomosaic** | ~0.25 m/pixel | High-detail monochrome imagery | Companion mission cartographic product; check pixel alignment |
| Required | FU Berlin **HiRISE–HRSC colour mosaic** | ~0.5 m/pixel | Principal visually natural-looking colour layer | Spatial detail from HiRISE; colour informed by lower-resolution HRSC; **not direct 50 cm true colour** |
| Recommended | USGS **CTX DEM and orthoimagery** | ~20 m/post DEM, ~5–6 m/pixel imagery | Distant surroundings / wider context | Avoid visible seams and datum inconsistencies |
| Optional | Published extended 2025 HiRISE terrain and imagery mosaic | ~1 m/post DEM | Expansion towards the western crater rim | Not needed for the primary Hawksbill Gap region; check seams/overlap |
| Optional | HiRISE IR/RED/BG colour observations | Observation-dependent | False-colour spectral mode | Narrower colour swaths; full proposed area may not be covered |
| Optional | CRISM mineral maps | Coarser than HiRISE | Mineral-composition view | Requires registration and clear explanation of resolution |
| Lower priority | CaSSIS imagery | ~4–5 m/pixel | Additional colour/spectral view | Not required to obtain highest-quality geometry |
| Future | Georeferenced embedding/PCA products | Model-dependent | AI research visualisation | Resolution and consistent PCA colour mapping need defining |

**Pixel/post spacing is not the same as true instrument resolution or absolute positional accuracy.** Document known uncertainties, interpolation, mosaicking artefacts, and acquisition differences.

### Primary download/reference pages

- [USGS Mars 2020 Jezero landing-site HiRISE products](https://astrogeology.usgs.gov/search/map/mars-2020-jezero-crater-landing-site-products)
- [USGS HiRISE Jezero DEM GeoTIFF](https://planetarymaps.usgs.gov/mosaic/mars2020_trn/HiRISE/JEZ_hirise_soc_006_DTM_MOLAtopography_DeltaGeoid_1m_Eqc_latTs0_lon0_blend40.tif)
- [USGS HiRISE Jezero 25 cm orthomosaic GeoTIFF](https://planetarymaps.usgs.gov/mosaic/mars2020_trn/HiRISE/JEZ_hirise_soc_006_orthoMosaic_25cm_Eqc_latTs0_lon0_first.tif)
- [FU Berlin Jezero 50 cm HiRISE–HRSC colour mosaic and metadata](https://refubium.fu-berlin.de/handle/fub188/45574)
- [USGS whole-crater CTX DEM mosaic](https://astrogeology.usgs.gov/search/map/mars_2020_science_investigation_ctx_dem_mosaic)
- [USGS extended HiRISE DTM mosaic](https://astrogeology.usgs.gov/search/map/mars-sample-return-terrain-relative-navigation-hirise-dtm-mosaic)
- [HiRISE observation ESP_073912_1985](https://hirise.lpl.arizona.edu/ESP_073912_1985) — example candidate for IRB colour near the proposed region; **coverage must be checked**
- [Published Jezero CRISM mineral-map data](https://data.mendeley.com/datasets/b39x2kfbj4/1)

**Important:** These are source candidates and reference links, not a completed asset manifest. Confirm URLs, available files, processing level, spatial extent, projection metadata, data quality, download size, permitted redistribution, and required attributions when files are acquired.

### Licence and provenance requirements

- Retain source citations, product IDs, download URLs, acquisition/publication details, licences, and processing steps.
- The FU Berlin colour mosaic is published under **CC BY-NC-SA 4.0**; review its obligations before redistribution or packaging in an app and include appropriate attribution. Verify all other products' terms individually.
- Distinguish **colourised / synthetic-natural optical appearance** from direct true-colour observations.
- Identify scientific false-colour layers accurately: elevation/slope colouring is not spectral imaging, and IRB channels should not be presented as confirmed mineral identifications.

## 4. Scientific visualisation modes

All modes must share the same terrain coordinates, topography and camera position. Switching modes **must not** change geometric scale.

### Minimum supported modes

1. **Optical colour:** Colourised HiRISE–HRSC imagery on the actual DEM, with consistent directional lighting and a Martian sky.
2. **HiRISE monochrome:** Highest-available-resolution orthorectified grayscale imagery, useful for fine surface texture.
3. **Elevation:** Height-driven colour palette with a clearly labelled legend and physical elevation units/reference datum.
4. **Slope:** DEM-derived slope shading or palette, with units and an explanatory legend.

### Optional modes

- **HiRISE IRB false colour:** Include if a sufficiently useful, geographically registered colour swath covers the intended viewpoint(s). It may be a **local overlay**, rather than a full-region mode.
- **CRISM mineral map:** Include if a ready-to-use, adequately registered product can be obtained. Show its actual coarser resolution and avoid overstating classification certainty.
- **CaSSIS:** Optional only if an aligned observation offers a distinct, worthwhile interpretive view.
- **AI / PCA embeddings:** Potential future mode, not required for the initial core VR implementation.

**Overlay behaviour:** Where an optional layer has incomplete coverage, clearly mark the extent or display a well-defined fallback. Do not silently stretch imagery beyond valid data or imply the entire scene has spectral coverage.

### Future AI/PCA integration

- The renderer should accept an additional georeferenced raster texture and corresponding metadata/legend.
- A possible visualisation maps PCA components 1–3 into RGB, using a **fixed PCA basis and consistent colour normalisation across all tiles**.
- A later interaction might compare locations by embedding similarity or show a legend/description.
- **Resolution warning:** Embeddings defined on ~5 km cells will not produce detailed variation within a ~6 km scene. A useful in-scene PCA map would require much finer spatial embeddings, or a separate overview-scale presentation.
- The colours represent model-derived variation, **not automatically geological classes**.

## 5. User experience and interaction

### Core visitor journey

1. The application opens at a compelling, safe, predefined eye-level view overlooking interesting terrain.
2. A brief, preferably visual tutorial explains **look**, **teleport**, **switch view**, and **reset**.
3. The visitor looks around, physically walks within the play-space, and teleports to a few interesting locations.
4. The visitor toggles between optical and scientific layers to see how different measurements describe the **same landscape**.
5. The demonstrator can restore the initial position/mode immediately for the next participant.

### Required controls

| Interaction | Expected behaviour |
| --- | --- |
| Head tracking | Natural six-degree-of-freedom viewpoint when supported |
| Physical movement | Real 1:1 walking only inside the headset's safe boundary |
| Teleportation | Point-and-teleport locomotion to validated, walkable terrain |
| Landmark navigation | Select 3–4 curated locations with an obvious return route |
| View switcher | Simple, controller-accessible floating menu/panel |
| Reset | Restore starting location, orientation, and default layer |
| Demonstrator controls | Simple means to supervise, reset, and optionally override graphics quality |

**Comfort defaults:** Prioritise teleportation over continuous smooth locomotion. Avoid forced acceleration, unexpected camera motion and automatic cinematic movement. Continuous joystick movement or flying can be experimental/optional, not the public-demo default.

**Public event considerations:** Seated mode or clearly supervised standing mode; guardian boundaries; reasonable session length; sanitisation and headset fit; headphone/audio strategy; and a spectator mirror to a laptop or external display where available.

## 6. Proposed technology stack

| Component | Preferred choice | Rationale |
| --- | --- | --- |
| Offline geospatial pipeline | **Python**, GDAL/Rasterio, NumPy, pyproj; QGIS for inspection | Repeatable conversion, reprojection, mosaics, masks and QA |
| Application engine | **Unity 6** with Universal Render Pipeline (URP) | Mature VR ecosystem and deployable desktop/headset builds |
| XR support | **OpenXR**, Unity **XR Interaction Toolkit** | Established tracked-camera and controller interaction patterns |
| Application logic | **C#** | Unity standard |
| Primary geometry | **Preprocessed, tiled DEM-derived meshes** | Explicit control over terrain fidelity, LOD, overlays and streaming |
| Alternative to benchmark | Unity **Terrain** system | Simpler heightmap import; evaluate against mesh tiling before fixing implementation |
| Deployment | Offline **standalone Quest build** or **Windows PC VR build** | Final target depends on headset model and PC GPU |

Use platform-supported URP/XR configurations and optimisations. Do not assume all Oculus/Meta headsets support the same runtime, controller mappings or performance features. In particular, older Rift/Rift S devices generally require a VR-capable PC, whereas suitable Quest headsets may run a standalone build.

### Hardware assumptions

- **Development:** Existing laptop (13th-gen Intel i7, 16 GB RAM) should be adequate for the Python preprocessing pipeline and basic scene development, subject to storage and Unity editor responsiveness.
- **Rendering:** Do **not** assume integrated laptop graphics are sufficient for PC-connected VR.
- **Preferred deployment:** Standalone Quest if the department has compatible headsets; otherwise PC VR with an appropriate consumer-grade discrete GPU supplied/checked with IT.
- **Headset model:** Unknown; must be confirmed before finalising build target and performance budgets.

## 7. Terrain processing, LOD and performance

### Pipeline outline

```text
Original USGS / FU Berlin GeoTIFF products
        |
        v
Inspect projection, datum, pixel spacing, alignment, masks, licence
        |
        v
Define valid-data intersection and final Jezero area of interest
        |
        v
Reproject/register datasets to one local metre-based coordinate frame
        |
        v
Crop; generate QA maps (hillshade, slope, masks, seams)
        |
        v
Build terrain tiles, multiple mesh LODs and collision meshes
        |
        v
Build texture tiles / atlases / mipmaps for each visualisation mode
        |
        v
Export Unity assets + geospatial provenance manifest
        |
        v
Benchmark on actual headset; tune quality profiles and streaming
```

### Geospatial accuracy

- Resolve the source latitude convention (**planetocentric vs planetographic**), positive-east longitude, Mars ellipsoid/sphere, map projection, map resolution, elevation units, and vertical reference (including any MOLA/geoid corrections).
- Use a local projected coordinate system in **metres**. Maintain a persistent transform from original Mars coordinates to Unity local coordinates.
- Preserve real horizontal distances, relief, and relative elevations. Subtracting a constant reference elevation for rendering precision is acceptable if documented; scaling elevations relative to horizontal dimensions is **not**.
- Align all visualisation textures against the same terrain positions. Check geometric offsets across product boundaries before export.
- Preserve NoData masks; never interpolate across large unsupported regions and present them as observed terrain.

### LOD and streaming design

**Chosen direction:** standard tiled mesh LOD, texture mipmaps/compression and controlled asset loading. The exact Unity implementation may use `LODGroup`, additive scene loading, Addressables, or another supported engine mechanism after benchmarking.

- **Candidate tile size:** ~512 × 512 m; benchmark alternatives such as 256 m tiles if they offer better memory/vertex budgets.
- **Candidate mesh sampling per tile:** 1 m near visitor (where supported), with 2 / 4 / 8 / 16 m versions for progressively distant tiles.
- **Texture strategy:** multiple resolutions or tiled 2K–4K textures with mipmaps and platform-appropriate compression. Keep different scientific modes in the same geographic tiling scheme.
- **Load strategy:** retain nearby detailed assets; draw progressively coarser terrain farther out; load/unload assets without visible hitches or missing transitions.
- **Seams:** Explicitly prevent cracks at tile boundaries or between mixed LODs (shared border vertices, skirts, stitching or appropriate engine support).
- **Collision:** Use correctly positioned collider geometry, independent of purely visual LOD transitions as needed.
- **Distant horizon:** Coarser CTX terrain beyond HiRISE, where justified by the user experience and data compatibility.

### Graphics quality profiles

Have **automatic platform-based initial presets** plus a hidden demonstrator override. Reuse established optimisation techniques rather than implementing a new dynamic terrain algorithm.

| Setting | Lower-power standalone headset | More capable headset / PC |
| --- | --- | --- |
| Near mesh spacing | Approx. 1–2 m | Target 1 m |
| Detailed LOD radius | Shorter | Longer |
| Mid/far mesh detail | Coarser sooner | Finer to longer distances |
| Texture memory | Smaller budget | Larger budget |
| Render scale | Adaptive if supported | Adaptive if supported |
| Foveated rendering | Enable where supported/appropriate | Platform-dependent |
| Scientific views | Same available views | Same available views |

These numbers are **initial hypotheses, not measured device capabilities**. Evaluate on actual hardware. Aim initially for a stable **72 fps** on a compatible standalone Quest if that is a supported target refresh rate; choose the actual refresh/performance target after identifying the headset. Smooth motion is more important than maximising distant mesh resolution.

**Rough source-data scale:** A 6 × 6 km region at 1 m DEM sampling is ~36 million height samples; a 50 cm 3-band image is ~144 million pixels. Full-resolution source data can remain on disk, but should **not** be kept as one giant live mesh or set of uncompressed VR textures. Preprocessing and streaming are essential.

## 8. Data quality and implementation-stage verification

These are deliberately unresolved checks to run once the actual files are downloaded.

### Geospatial and science QA

- [ ] Inspect all raster metadata (projection, coordinate reference, pixel spacing, extents, units, vertical datum, NoData values).
- [ ] Verify the actual intersection of valid 1 m DEM, HiRISE orthomosaic, and FU Berlin colour imagery around Hawksbill Gap.
- [ ] Choose and record a **final** geographical polygon / bounding box based on coverage and visual interest; 6 × 6 km remains the target, not a hard requirement.
- [ ] Produce hillshade, elevation, slope, seam and NoData QA plots.
- [ ] Check the presence and magnitude of stereo artefacts, unnatural steps, edge effects and holes.
- [ ] Check that CTX background and HiRISE foreground share compatible horizontal and vertical references; manage any height offset or seam deliberately.
- [ ] Validate scale and elevation against multiple known geospatial distances/landmarks.
- [ ] Inspect selected viewpoints from ~1.6–1.8 m above ground (not only overhead).
- [ ] Inspect actual IRB footprints and decide whether a useful false-colour overlay is available; verify no unsupported full-coverage assumptions.
- [ ] Record sources, licences, credit strings, versions and processing provenance.

### Graphics and interaction QA

- [ ] Confirm headset models, runtimes and controllers; test on **actual department hardware**.
- [ ] Compare Unity Terrain and tiled meshes if the complexity/performance tradeoff is material.
- [ ] Test memory use, load times, GPU frame time and sustained framerate on target hardware.
- [ ] Test mesh cracks, visible LOD popping, texture seams and high/low preset transitions.
- [ ] Test collision and teleport endpoints on steep slopes, terrain edges, holes and boundaries.
- [ ] Test optical/DEM/monochrome view swaps without camera jumps or coordinate drift.
- [ ] Test a full visitor session with VR novices, including tutorial, comfort, and reset.
- [ ] Verify offline use and a spectator view or cast route for the event.

## 9. Scope boundaries

### In scope for the core application

- One convincing, continuous Jezero exploration area, ideally ~6 × 6 km if source validity permits.
- True-scale HiRISE DEM terrain, optical colour and monochrome imagery.
- At least one DEM-derived view (elevation; slope strongly preferred).
- Easy teleportation, tracked head movement, curated viewpoints, simple layer switching and reset.
- Robust local deployment and performance optimisation for the chosen headset.
- Reproducible geospatial preprocessing and source metadata.

### Optional, if the relevant assets are ready

- HiRISE IRB false-colour view in areas with genuine coverage.
- CRISM / CaSSIS science layers.
- AI-derived embedding/PCA texture and explanatory interface.
- More extensive Jezero terrain, extra curated viewpoints, continuous free-flight.
- Rover models and photographic rover panoramas (not required and not worth delaying the core project).

### Explicitly not required

- Whole-planet exploration.
- Photogrammetric reconstruction of rover imagery.
- Generating new HiRISE or CaSSIS stereo DEMs.
- Procedurally fabricated centimetre-scale rock geometry presented as measured terrain.
- A locked-down visual theme or a fixed development timeline at this stage.

## 10. Main risks and mitigations

| Risk | Mitigation |
| --- | --- |
| Incomplete 6 km square in HiRISE/colour coverage | Check pixel-level valid-data intersection; resize or shift final area; fallback to smaller contiguous region |
| Weak ground-level detail despite 1 m DEM | Select viewpoints with strong real relief; use high-resolution optical texture without inventing geometry |
| Unclear colour accuracy | Label HiRISE–HRSC layer as colourised; maintain source attribution |
| Hardware unknown and inconsistent headset performance | Support standalone/PC VR paths; test early once devices identified; quality presets and overrides |
| Huge original raster files | Offline crop, mesh LOD, texture tiling, compression and streaming |
| Visible spatial offsets or tile seams | Geospatial QA, consistent coordinate transform, mesh border stitching and explicit seam testing |
| Visitor discomfort or confusing controls | Teleport-first interaction, short tutorial, fixed landmarks, supervision and one-action reset |
| Optional overlays delay core product | Build a generic texture-layer interface; treat IRB/CRISM/PCA content as independently addable |
| Dependency on public websites during the event | Package assets and executable locally; verify offline launch |

## 11. Open decisions (do not block initial data work)

1. **Exact headset inventory:** Quest model(s) versus Rift/Rift S, controller generations, and whether developer access is available.
2. **Deployment hardware:** Standalone headset versus PC-connected VR with a tested GPU.
3. **Final crop and landmark coordinates:** To be chosen from real raster overlap and ground-level screenshots.
4. **Terrain implementation detail:** Tiled mesh LOD versus Unity Terrain based on complexity and benchmarking.
5. **Final graphics quality thresholds:** Profile-specific budgets, frame rate, texture sizes, tile sizes and LOD distances.
6. **Optional layers actually available:** IRB swath, CRISM, CaSSIS, and useful fine-spatial-scale AI embeddings.
7. **Visual styling and final tutorial presentation:** Deferred until the terrain and interaction work reliably.

No development timeline is prescribed here; implementation can proceed iteratively.

## 12. Suggested repository organisation

This is a proposal, not a required layout:

```text
repo/
├── docs/
│   ├── JEZERO_VR_DESIGN_BRIEF.md    # this document
│   └── data_sources.md              # exact assets, licensing, provenance
├── scripts/
│   ├── inspect_rasters.py           # metadata, extents, NoData, hillshade QA
│   ├── build_terrain.py             # heightfield -> mesh tiles and LODs
│   └── build_layers.py              # aligned texture tiles for each view
├── config/
│   └── site.yaml                    # final area, CRS, scale, tile parameters
├── unity/                            # Unity project
├── tests/                            # geospatial/asset validation checks
└── .gitignore                       # exclude huge source GeoTIFFs/builds
```

Keep bulk GeoTIFFs, generated tiles, and headset builds out of Git unless using a deliberate artefact-storage solution. The repository should retain the **scripts, config, source manifest and reproduction steps** needed to regenerate them.

## 13. Related work and backup

- [FU Berlin Jezero Virtual Hiking Map](https://maps.planet.fu-berlin.de/jezero) — an existing immersive, map/panorama-oriented Jezero experience and **event-day backup**.
- [FU Berlin, LPSC 2023: Jezero Crater immersive VR experience](https://www.hou.usra.edu/meetings/lpsc2023/pdf/2620.pdf) — prior use of Unreal Engine and combined HRSC/CTX/HiRISE products with teleportation/free flight.
- [Nantes Université, EPSC 2026: Martian landforms in VR](https://doi.org/10.5194/epsc2026-445) — a Unity-based precedent with terrain tiling and PC-connected Quest.

These projects provide ideas and potential comparison points, but their source code, licensing, availability and reuse rights are **not assumed**.

---

**Design decision summary:** Target a visually striking, true-scale **~6 × 6 km western Jezero** scene using existing HiRISE DEM and mosaics; implement an intuitive Unity/OpenXR VR walkthrough with interchangeable optical, elevation and slope views; use standard tiled LOD, texture management and hardware-quality profiles; treat final data coverage, headset support, spectral views and AI embeddings as implementation-stage checks. The existing FU Berlin Jezero experience remains a backup.
