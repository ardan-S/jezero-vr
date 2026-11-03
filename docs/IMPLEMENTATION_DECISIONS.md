# Implementation decisions and pending dependencies

## Direction change — 2 November 2026 (supersedes conflicting items below)

The user set a new presentation and hardware direction. Where it conflicts with
the design brief (§1 "standing on Mars", §5 walking/teleport journey, §6
standalone deployment), this section wins. Data provenance, registration and
"same geometry for every view" requirements are unchanged.

- **Headset:** Meta Quest 3 with Touch Plus controllers.
- **Deployment:** tethered PC VR (Quest Link / Air Link to a Windows PC), not a
  standalone Android build. The Android path is retained but deprioritised.
- **Development machine:** a loan Windows PC with an NVIDIA RTX 2060 SUPER (8 GB).
  The agent runs directly on Windows here (no WSL), and USGS sources are reachable.
- **Presentation:** a **tabletop model** viewed from a satellite-style overview.
  The whole site is visible as a miniature on a virtual table, not explored at
  1:1 eye level. **Vertical scale is true (1×); data stays unchanged.** An
  explicitly labelled exaggeration option may be considered later, not now.
- **Area:** aim for roughly **10 × 10 km**, the largest area that keeps
  HiRISE-level resolution, guided by the actual DEM/imagery coverage. Jezero was
  chosen for its HiRISE DEM coverage and USGS mosaics.
- **Table:** start with a ~1.2 m model at ~0.9 m height; tune in the headset.
- **Geometry:** meshes, not Unity Terrain, so the model can rotate as a whole.
- **Rotation:** the thumbstick yaws the model about its vertical centre axis.
- **Zoom:** physical — the visitor leans or walks closer to see detail. No
  scripted zoom; detail/LOD must follow head distance in model space.
- **Labels:** popup labels/text when the visitor is close to a feature. Wanted,
  but explicitly end-of-development work.
- Consequently teleportation, landing grids, eye-height/seated adjustment and
  per-tile collision for walking are no longer core features.

## Original direction

Recorded from the user's direction on 31 October 2026. The design brief remains
the scientific and functional specification.

## Agreed direction

- Begin with the reproducible geospatial pipeline and a small real-data scene;
  grow coverage after verifying registration, appearance, and performance.
- Use Python in WSL and the Unity Editor on Windows.
  Update: the loan machine has no WSL. Use a native Windows Python environment
  there and regenerate ignored exports from the Git clone. Unity remains on
  Windows, with the original Linux pipeline retained as an alternative.
- Store source rasters within this project under `data/raw/`, excluded from Git.
- Use a conservative rendering profile. The likely PC is consumer-level; exact
  GPU capability is unknown and must be measured before promising PC VR.
- Headset/controller inventory is pending. Early device access and installation
  of development builds will be possible. Device-specific tuning and acceptance
  wait for that inventory; portable data processing and application work can start.
- Plan for roughly 10–20 minute visitor sessions, seated and standing support,
  teleport-first controls, easy reset, and a spectator display where practical.
- The event is approximately one month away. Prioritise an early working demo;
  the user will direct when to stop expanding coverage.
- Colour, monochrome, elevation, and slope form the core scope. Optional spectral
  and AI content must not delay it.
- Aim for a public, maintainable source repository. Recommend MIT for original
  code, with third-party data and dependencies retaining their own terms. No
  project-wide asset licence was chosen at planning time. Original implementation
  code is now MIT licensed; third-party terms remain separate.

## Unity installation recommendation

Install Unity Hub on Windows and the latest patched **Unity 6.3 LTS** release
available in Hub. Record and pin the exact Editor version when creating the
project. Unity lists 6.3 LTS support through December 2027:
https://unity.com/releases/unity-6/support

Include Android Build Support, Android SDK & NDK Tools, and OpenJDK to preserve
the standalone Quest route. Start with Universal 3D (URP) and compatible stable
OpenXR/XR Interaction Toolkit packages:
https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/android/getting-started/sdksetup/install-dependencies

For an eligible student's personal development machine, investigate the free
Unity Student plan. Departmental machines may use a different institutional
licence; the Student plan is intended for individual students' personal computers:
https://unity.com/products/unity-student

## Dependencies to resolve as work progresses

1. Source download connectivity: WSL download requests currently fail DNS
   resolution. A Windows download procedure is in `data/README.md`; it has not
   been executed or tested in Windows.
2. Unity 6000.3.27f2 on the original Windows machine completed preparation and
   four EditMode tests. Subsequent UI fixes and a new Play mode startup check
   remain unverified because Windows system queries and WSL interop failed again.
   The user is installing Unity on a loan Windows machine. The agent remains on
   the original machine until instructed otherwise; see PROTOTYPE_STATUS.md.
3. Actual headset, controllers, GPU, and runtime: needed for target selection,
   controller validation, quality budgets, and performance acceptance.
4. Raster valid-data intersection, coordinate/vertical references, and visual
   quality: needed to approve the final crop and visitor viewpoints.
5. Spectator route: prefer the PC mirror for a PC build; verify a suitable
   casting/display arrangement, including offline requirements, for standalone.
6. Release packaging: the FU Berlin colour asset is CC BY-NC-SA 4.0. Original
   code can have a separate open-source licence, but the data cannot be
   relicensed as MIT. Unity itself remains separately licensed.

These dependencies do not require waiting to start the pipeline and project
foundation. Final VR readiness requires the actual engine and device checks.
