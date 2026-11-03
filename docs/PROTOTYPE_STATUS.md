# Prototype status — 3 November 2026

## First real Jezero terrain — 3 November 2026

All three sources are now in `data/raw`. The FU Berlin colour mosaic had to be
downloaded in a browser (the repository serves a bot-challenge page to scripts);
its MD5 matches the published `4636322ff7ec25fa20b4247c1161b405`. It is 3-band
uint8 RGB at 0.25 m on the same Mars 2000 sphere equirectangular projection.

Export (`config/site.json`, no colour substitution):
- 11.264 km square centred 18.465° N, 77.4497° E; 22 × 22 tiles of 512 m;
  2 m mesh posts, 1 m texture texels; true vertical scale.
- 100% valid overlap of DEM, HiRISE monochrome and colour. Elevation
  −2652.1 to −2346.3 m (≈306 m relief).
- About 10 minutes on the loan PC (with per-tile progress output); 4.6 GB,
  5,330 checksummed files; `jezero.cli validate` passes.
- Spot checks: colour and monochrome tiles register crater-for-crater; the
  western delta lobes and scarps are clear in `data/qa/candidate_coverage.png`.

Unity (agent workspace, RTX 2060 SUPER, 8 job workers): first import of the 484
tiles took ~35 minutes (peak Editor working set ~8 GB; 8.6 GB of generated
assets). **6/6 tests pass on the real terrain**; tabletop scale 1 : 9,387.

Faster importer (ImporterVersion 3): tile PNGs are copied first and imported in
one batch, with final BC7/mipmap/non-readable settings applied on first import by
`TileTexturePostprocessor` (previously each PNG was imported three times and
BC7-compressed twice, with an asset-database refresh per tile). Coarse textures
are downsampled from the exported PNG bytes, and meshes/materials/prefabs are
created in `StartAssetEditing` batches of one tile row. Collision meshes are no
longer imported (the tabletop uses none; the Python export still writes
`collision.jmesh`). Measured on the real site: texture batch ~1.5 min, tiles
~4 min, **full prepare + tests 11.1 min (was ~40)**; generated assets 5.3 GB
(was 8.6 GB). 6/6 tests pass, including a new check that tile textures are BC7,
mipmapped and non-readable.

Preparation now records an import stamp (importer version + export checksums)
in the workspace `Library`. Later launches skip the tile import when nothing
changed (prepare + tests: ~3 min). `-ReimportTerrain` forces a
full import; bump `ImporterVersion` in `PrototypeBuilder.cs` whenever import
settings change. The launcher's closing line now names the terrain actually used.

Still unverified: visual appearance in the Editor/headset, frame rate on the
real site, controller mappings on a Quest 3 (Meta Horizon Link is not yet
installed on the loan PC), and source registration review
(`acceptance.sourceRegistrationReviewed` remains false).

## Tabletop pivot on the loan machine — 2 November, evening

Direction changed (see IMPLEMENTATION_DECISIONS.md): tethered Quest 3, a rotatable
tabletop model at true vertical scale, physical lean-to-zoom, ~10 km target area.
On the loan PC (RTX 2060 SUPER, no WSL) the agent now runs Windows/Unity directly,
and the user's first launch passed all 5 Unity tests (including Play mode).

Runtime changes:
- `TabletopModel`: fixed base column, yawing turntable, and a uniformly scaled
  `Site` transform (1.2 m model width; lowest valid sample on the table top).
  North and calibration labels sit on the rotating slab rim.
- `TerrainStreamer` now lives on the `Site` transform. Detailed tiles load when
  the head is within `detailRadius` world metres of a tile, so leaning in is the
  zoom; LODGroups then select by screen size. Walking colliders are disabled.
- `ExplorerSession`: teleport, landing checks, snap turn and seated offset
  removed. Either thumbstick rotates the model (90°/s). A/B/trigger unchanged.
  Recentre places the table in front of the head at eye height − 0.55 m.
  Desktop mode orbits a camera around the table (mouse drag, scroll/W-S, Q/E).
- Importer: coarse overview textures raised from 33 px to up to 129 px per tile
  with texel-centre sampling; Meta Quest Touch Plus OpenXR profile enabled.
- Play-mode tests cover single camera, true vertical scale, table placement,
  rotation invariance, and detail loading/release with head distance. The agent ran
  preparation and tests in a separate workspace (%LOCALAPPDATA%\JezeroVR\AgentCheck):
  **6/6 EditMode tests passed** (calibration, desktop mode). Headset behaviour,
  visual appearance and controller mappings are not yet verified on a Quest 3.

Real data: the HiRISE DEM is downloaded. Metadata: Mars 2000 sphere
equirectangular, 1 m posts, 21.4 × 21.5 km extent, ~66% valid. A conservative
16 m-block scan finds a fully valid ~12.4 km square centred near 18.465° N,
77.450° E (relief ≈ 360 m). Imagery overlap is not yet checked; the vertical
datum and latitude convention still need confirming before `metadata_verified`.

## Earlier entries


## Migration to a loan Windows machine

The user is moving development to another Windows machine available until the
event and has confirmed that it does **not** have WSL. They explicitly requested
committing/publishing the source so they can clone it and regenerate assets.
The original machine remains this agent's workspace until further notice.
The current source includes Windows-only clone/setup instructions in
docs/MIGRATION.md and a Windows/Linux Python CI matrix. Generated calibration,
rasters, environments, Unity caches and the earlier optional transfer ZIP remain
gitignored; no file transfer is required for the new clone.

Use a Windows-local source folder and Windows PowerShell to launch the pinned
6000.3.27f2 Editor. The first run must use normal preparation, not
-ResumePreparation, because the new machine has no imported checkpoint. The
new clone must first install Python 3.12, run the suite, then generate and validate
the calibration export. All 31 Python tests passed locally before publication.
JSON input explicitly uses UTF-8 to preserve dataset/site names on Windows;
the raster-to-export test includes a Unicode site name. Windows and Linux CI
passed the initial 31 tests and calibration regeneration for the first prototype commit.
A subsequent interoperability review found platform-native checksum keys in
Windows-generated exports. Export now uses forward slashes on every platform,
with an additional regression check (32 tests total), so Unity's flat checksum
parser also verifies nested Windows-generated mesh/texture files. This follow-up
must pass CI before claiming the final Windows baseline is verified.
All recent Unity UI and startup-regression changes still need Windows compilation
and execution. This session's original .git directory is read-only, so the
GitHub connection publishes the commit without updating the old HEAD/index;
the new clone receives the remote commit normally.

## Recurring early startup stall — 14:25 UTC

The next resumed run accepted a Unity Personal entitlement, then stopped at
"Licensing Background thread has ended" at 14:25:51 UTC. It never printed the
command-line/project-loading marker or entered preparation, compilation or tests.
The five-minute launcher timeout stopped its batch Editor. A repeat host check
at 14:32 UTC timed out for both Win32_OperatingSystem and Win32_ComputerSystem.
These same checks had responded after the earlier Windows restart. The renewed
timeouts establish a recurring Windows management-query failure alongside the
Unity startup stall; they do not identify the responsible provider or prove the
precise Unity wait. The new UI/scene fixes have been copied into the Windows
project, but have not yet compiled or run.

The launcher incorrectly appended the old 14:06 "Prototype prepared" phase to
this attempt's waiting messages. It now archives preparation progress at the
start of a new attempt and displays a phase only after project loading and only
if its timestamp belongs to the current run. The progress JSON is not the import
checkpoint; archiving it preserves the imported terrain.

Check-UnityHost.ps1 -Detailed now adds three bounded, read-only probes: an intrinsic
WMI namespace query independent of CIMWin32, a service/provider-process/module
snapshot, and the last two hours of WMI activity events (up to 60). It writes
host-details.json separately from the two-probe host-status.json. Access-denied
or unavailable diagnostic details are reported without changing system settings.
The approach follows [Microsoft's WMI client troubleshooting guidance](https://learn.microsoft.com/en-us/windows/win32/wmisdk/troubleshooting-wmi-client-applications).
The user ran this collector successfully at 14:36 UTC. The two Win32 probes timed
out; all three additional probes responded. The WMI service is Running and
root/__NAMESPACE can be enumerated. Windows reports version 24H2, build
26100.8246. The report contains WMI activity events from other client processes,
including cancellations (0x80041032) and idle-task throttling for system queries.
Cancellation events alone do not identify a faulty client or prove repository
corruption; [Microsoft documents their meaning](https://learn.microsoft.com/en-us/troubleshoot/windows-client/system-management-components/wmi-activity-event-5858-logged-with-resultcode-0x80041032).
Provider module paths were unavailable for WmiPrvSE under the current account;
the report cannot identify the blocked provider DLL from those module lists.
Client IDs 7140, 8644 and 13992 are being resolved against process names while
the current Windows session is still active. The attempted Get-Process command
from WSL instead failed with `WSL Error: UtilAcceptVsock:273: accept4 failed 110`.
No client names were obtained, and no client has been blamed or stopped. This is
additional evidence of a host/interop problem, not a C# compilation failure.
The collector worked on Windows; the later module-unavailability message and
progress fixes have passed static checks but still need Windows verification.
The launcher now runs the bounded two-query host check before copying/launching
Unity and stops with the report if either query fails, rather than spending five
minutes in the already observed early-startup condition. This preflight has also
only been checked statically.

Capture the detailed report while the fault exists, before another restart.
A restart is a temporary recovery already observed on this machine, not an
established fix. After recovery the user can open the existing Windows-local
project directly in Hub and choose Jezero > Open prototype scene to review the
UI fix without another batch preparation. Repeated host failures need provider
investigation with the report, potentially by departmental IT. No Library rebuild,
licence reset, WMI repository reset or service restart has been performed.
Use Windows PowerShell directly for subsequent commands while diagnosing interop,
rather than invoking powershell.exe from WSL. Hub launches may use Unity's default
Editor log instead of the launcher's custom logs/editor.log.

## First Play mode report and desktop controls fix — pending verification

The user entered Play mode and saw an unreadable blue field-guide panel whose
buttons did not respond. The 14:13–14:14 editor.log repeatedly reports two audio
listeners. The play backup contains a Main Camera and AudioListener, while the
authored Prototype scene contains neither. This is consistent with the launcher
leaving the default scene open while the unconditional runtime bootstrap added
another camera; the visible camera could then disagree with mouse pointer rays.
The log also warns about setting LocomotionMediator.xrOrigin before Awake.

The launcher now uses an explicit Editor entry point to open the Prototype scene
instead of -openfile. Runtime boot is limited to that scene and the visitor
session disables pre-existing main-view cameras/listeners before creating its own.
The mediator finds the configured body transformer during Awake without the
premature property assignment. Desktop controls now use a scrollable screen
panel with larger text, native GUI buttons, and an M show/hide shortcut. The
world panel and its colliders are disabled in desktop mode so they cannot obscure
or intercept terrain clicks. The VR panel remains in world space.

A new Unity startup regression test opens the actual Prototype scene, adds an
extra camera/listener, enters Play mode and waits up to 45 seconds for a completed
initial arrival. It checks the single main view/listener, terrain under a 1.7 m
eye height, mode switching and desktop world-panel deactivation. The test launcher
forces desktop mode for automated tests and archives old XML before running.
These C#/PowerShell revisions and the new test have not yet run on Windows;
the four passing tests below describe the preceding version. They do not prove
that the reported interaction issue is fixed.

## First successful Windows preparation and Unity tests — 14:07 UTC

The user's Windows run completed resumed preparation with return code 0.
prepare-progress.json records "Prototype prepared" at 14:06:16 UTC, and
prepare.log confirms checkpoint validation, bootstrap-scene import and asset
saving. editmode-results.xml records **4 passed, 0 failed, 0 skipped** tests in
0.894 seconds at 14:07:10–11 UTC; tests.log confirms exit code 0. These cover the
imported site's four layers and supported viewpoints, surface-grid coordinates
and unsupported landing footprints, and rejection of two malformed mesh inputs.
The user reports that the launcher then opened the Editor without an error.

Both host probes responded at 13:55 UTC. The subsequent licence rejection
(return code 198) was followed by the successful run above. The earlier import
crashes and startup stalls are historical diagnostics, not the latest outcome.

This establishes a prepared calibration project with passing Unity EditMode
checks. It does not establish working interactive rendering, teleportation,
headset operation, sustained performance or a distributable application. The
scene is intentionally empty before Play; ExplorerSession constructs the camera,
terrain and interface at runtime. The current 256 m square, 16-tile landscape is
explicitly synthetic, not Jezero. No source Mars rasters have been downloaded.
Play-mode review is the next acceptance step. No executable or APK build exists.

## Early startup stall and host diagnostics — 2 November 2026, 12:24 UTC

The resumed run's prepare.log stopped at 12:13 UTC after the licensing background
thread finished and entitlement resolution succeeded. It did not reach the
command-line/project-loading markers, compile the updated C# or enter
ResumePreparation. There is no new crash report. This stall is earlier than the
previous NewScene assertion and cannot validate the scene workaround.

The user ran the bounded Check-UnityHost.ps1 diagnostic. Both
Win32_OperatingSystem and Win32_ComputerSystem queries returned a CIM timeout
(reported HRESULT 0x40004). The raw errors independently establish that these
basic Windows queries are not responding normally; they do not prove a causal
connection to the Unity stall. A Windows restart and repeat host check are the
next step before another resume attempt. If timeouts persist, the report provides
evidence for host/IT troubleshooting. No service, repository, licence or system
configuration was reset.

The launcher now stops its own batch Editor after five minutes of early startup
without a command-line marker. It archives logs by moving the old file before
launch, preventing stale content from satisfying that check. Updated host-report
output uses plain strings and compact child JSON rather than serialising attached
PowerShell provider metadata. Source lexical checks pass; Windows verification of
these revisions remains pending. Imported terrain and its checkpoint are retained.

## Stalled preparation investigated — 2 November 2026, midday

The one-time Library recovery ran at 10:47 UTC and the next preparation completed
all 16 terrain tiles. Its last successful import message appeared at 11:38 UTC;
tests.log and EditMode results were never created. At 11:58 UTC the log reported
`Assertion failed on expression: SUCCEEDED(hr)` with a stack at
EditorSceneManager.NewScene / PrototypeBuilder.CreatePrototype line 38.
A status sample at 12:04 UTC showed Unity PID 13796 (started at 10:47) and its
shader workers accumulating zero CPU time over five seconds. In combination with
the long gap and assertion, this run should be treated as stalled in preparation,
not a long-running test suite. The precise native assertion cause is unverified.

The first status checker stalled in a Windows WMI process query. Its replacement
uses Get-Process, successfully returned the sample above and saved status.json.
The checker is read-only with respect to Unity processes and lists all local
Unity/worker processes, including other projects if present.

The updated prototype builder uses a checked-in empty bootstrap scene, avoiding
NewScene/SaveScene during batch preparation. The runtime's existing bootstrap
creates ExplorerSession. The new -ResumePreparation launcher option validates
the imported checkpoint and export, then registers the bootstrap scene without
reimporting terrain. Named phase/tile progress is written to prepare-progress.json
and the launcher prints PID/log age every 30 seconds. These changes passed static
source checks; a Windows compile/run remains required. The running old process
will not receive source changes and must end before a resumed launch can use them.

## Retry after closing Unity — 2 November 2026

`Crash_2026-11-02_104139954` confirms that the launch used Direct3D 11 and
`-job-worker-count 2`. It again reports that URP's
`Textures/FilmGrain/Medium01.png` could not be read, then terminates before scene
preparation. The new dump records application-defined exception `0xE0000001`,
rather than the earlier `0xC0000005`; its text stack could not be symbolised.
There is no project-already-open error. Closing the app did not resolve the
observed import failure.

The launch reused cached package/assembly state, and no LibraryBackups directory
was present. A fresh-cache recovery was therefore not confirmed. The launcher now
probes the project's UnityLockfile before copying files or moving the Library.
Hub may stay open; a locked project is rejected with an explicit message.
It also performs one automatic, backed-up Library rebuild after a prior
unreadable-texture crash, recording the action in logs/import-cache-recovery.json
to avoid an automatic rebuild loop. A Windows run remains necessary to establish
whether a clean import resolves the fault. There is no evidence yet that the
image, graphics driver or installed Editor needs replacement.

## Native import crash investigated — 2 November 2026

The next user run (crash folder `Crash_2026-11-01_084225338`) passed package
resolution and built `Jezero.Runtime.dll`, `Jezero.Editor.dll`, and
`Jezero.Tests.dll`. The log has no C# compiler errors or new ENOSPC messages.
Before the prototype preparation method ran, Unity crashed while importing
textures. Its native stack ends in a Unity lambda, `ujob_execute_job`, `lane_guts`
and `worker_thread_routine`. The minidump exception stream confirms a write access
violation, code `0xC0000005`, matching signed exit code `-1073741819`.

The URP Medium01 film-grain PNG reported as unreadable shortly before the crash
and Shader Graph UnlitParticleTemplateThumbnail PNG named at the crash both pass
Pillow verification/full decoding. Each matches the SHA-256 of its corresponding
installed Unity package file. This does not establish which native operation
caused the fault, but there is no evidence that these files need replacement.
The log uses D3D12 on Intel Iris Xe; the recorded stack does not identify a GPU
driver as the faulting module.

The launcher now uses a conservative diagnostic profile (two job workers,
Direct3D 11) and offers `-RebuildLibrary`, which moves the old Library to a named
backup rather than deleting it. Logs are archived before replacement; native
failures report hexadecimal exit codes and include the operation preceding the
crash and native frames instead of only the loaded-DLL list. A Windows retry is
required to validate this mitigation. The agent still cannot launch Windows
executables from this session, so no Unity test pass or working scene is claimed.

Command-line references:
https://docs.unity.com/en-us/engine/6000.3/manual/unity-editor/command-line-arguments/editor

## First Windows launch — 1 November 2026

The user's launch successfully started Unity 6000.3.27f2, resolved its Personal
licence entitlement and reached package resolution. It exited before project
compilation with `com.unity.burst: TAR_ENTRY_ERROR: ENOSPC: no space left on device,
write`. The log also reported failure to create the default
`%LOCALAPPDATA%/Unity/Caches` directory. At inspection, the Windows
C: volume showed approximately 33 GiB free; WSL's filesystem showed approximately
850 GiB of virtual-filesystem capacity, not guaranteed physical free space on
the Windows drive (https://learn.microsoft.com/en-us/windows/wsl/disk-space).
This confirms an extraction/storage error but does not establish that C:
was physically full; the exact cache/temp failure or a per-user quota remains
unverified. The launcher now scopes cache/temp to its Windows workspace, prints
Windows user-available versus total free space, uses an explicit working directory,
and includes relevant log lines on failure. A Windows retry is required to verify
the change. The earlier session limitations below still apply to agent execution.

## Delivered

- Python CLI: source download/resume, local metadata inspection, guarded Mars
  reprojection/cropping, four registered view exports, LOD meshes, collision
  meshes, shared normals, scientific palettes and legends, landing support,
  provenance/hashes, export validation, and calibration generation.
- Unity 6000.3.27f2 project source with pinned URP/OpenXR/XR Interaction Toolkit
  dependencies and an Editor importer/scene builder.
- Visitor session source: tracked XR rig, toolkit teleportation provider,
  desktop mouse/keyboard preview, snap turning, world-space layer/viewpoint
  panel, reset, explicit seated adjustment, persistent calibration warning,
  credits, destination preloading, and demonstrator controls.
- Coarse context plus asynchronous detailed-tile loading, standard LODGroup,
  separate colliders, shader support for stereo rendering, and shared scientific
  ranges. Coarse and detailed texture UVs use their respective texel centres.
- Windows launch/test/build and source-download scripts, Python CI, code licence,
  data terms, and reproduction documentation.
- Local ignored 256 m calibration export: 16 tiles, five mesh LODs per tile and
  separate collision meshes. It intentionally includes a hole. It is not Jezero.

## Verification performed here

The Python suite contains **32 tests**, including:

- local Mars distances versus geodesic reference and rejection of Earth CRSs;
- pixel-centre alignment, north/south orientation and internal raster masks;
- known analytic slope and one-metre mesh scale;
- shared tile borders/normals and NoData preservation at every tested LOD;
- exclusion of visual skirts from collision geometry;
- conservative landing clearance/height variation and interpolatable viewpoints;
- binary round trips, invalid vertices, corrupt checksums and refused stale exports;
- portable checksum paths for nested assets generated on Windows or Linux;
- downloader ranges, interrupted responses, challenge pages and publisher checksum;
- complete GeoTIFF-to-export processing using small synthetic Mars-CRS test rasters,
  including refusal of insufficient overlap/unverified metadata.

The synthetic test rasters validate the processing path, not actual source
coverage, geolocation, datum, registration, science quality or headset behaviour.
The generated local calibration export also passes checksum/mesh validation.

## Blocked verification

1. **Direct Windows execution from the agent:** both `cmd.exe` and the actual
   installed Unity.exe fail before launching with
   `WSL ERROR: UtilBindVsockAnyPort: socket failed 1` in the current agent session.
   The user's Windows execution has now verified resumed preparation, the four
   EditMode tests and Editor launch. PlayMode, screenshots and executable/APK
   builds remain unverified; live checks still require Windows execution.
2. **Source acquisition:** Python download attempts and DNS checks for USGS,
   FU Berlin and Unity package hosts fail in this shell. No Mars rasters have
   downloaded. The Windows downloader is the prepared alternate execution route.
3. **Headset inventory:** controller mapping, tracking origin, seated adjustment,
   guardian interaction, comfort, actual refresh rate, GPU/memory budgets, and
   spectator/casting behaviour need the real device and runtime.

The Windows Unity installation itself exists and its second 6.3 install contains
Android Build Support, SDK, NDK and OpenJDK. The user's logs now show licence
entitlement resolution and package resolution succeeding. An Android build has
not been attempted.

## Next acceptance steps

1. In the open Editor, press Play and select the Game tab. Check calibration
   rendering, scale, layer toggles, menu readability, landing rejection, reset,
   tile transitions and long-viewpoint preparation. Preparation/tests already
   passed; another cache rebuild is not required for this check.
2. Acquire sources using `scripts/Download-Sources.ps1` (or the Python downloader
   after network access is available), inspect metadata, and verify config values.
3. Export and visually review the first real crop; inspect seams at eye level,
   select interesting landforms, and replace automatic safe-patch labels.
4. Test the actual headset, build, profile sustained sessions, tune memory and
   texture compression, and test the spectator route. Expand coverage only after
   these checks establish that the current region is convincing and comfortable.

## Deliberate prototype limitations

- This is an application-source prototype, not a verified event-ready executable.
- All five LODs and four full-resolution mode textures of a loaded detailed tile
  are resident together. Whole-site fine height/landing grids remain resident.
  Large 6 km exports and standalone memory budgets are not yet validated.
- Texture compression/foveation/platform-specific extensions are not tuned.
- Teleportation uses a toolkit provider; its custom pointer/panel mapping needs
  controller testing. Snap-turn/view buttons are conservative provisional mappings.
- Viewpoint candidates are selected by safe footprint, not geological interest.
- Device tracking loss/reconnect, background/suspend/resume, long-session resource
  cleanup, source registration and visitor comfort still need live validation.
- No CTX horizon, spectral layers, embeddings, audio narrative, or rover models.
