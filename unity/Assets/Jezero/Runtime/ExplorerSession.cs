using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.XR.CoreUtils;

namespace Jezero
{
    // Tabletop session: the visitor stands (or sits) at a turntable holding the
    // whole site at true relative scale. Thumbsticks rotate the model; zoom is
    // physical (lean in). Desktop mode orbits a camera around the table instead.
    public sealed class ExplorerSession : MonoBehaviour
    {
        public SiteAsset site;
        public Camera ViewCamera => view;
        public TabletopModel Table => table;
        public TerrainStreamer Terrain => terrain;
        public int CurrentMode => mode;
        public bool IsReady { get; private set; }
        public const float RotationSpeed = 90; // degrees per second at full thumbstick deflection
        public const float ResizeSeconds = 2; // seconds to double (or halve) the model at full deflection
        // Detail radius per metre of model width. Scaling it with the model keeps
        // the number of detailed tiles, and so the rendering cost, constant.
        float detailRadiusPerWidth = .35f / 1.2f;
        float startWidth;
        TerrainStreamer terrain;
        TabletopModel table;
        VisitorPanel panel;
        XROrigin origin;
        Camera view;
        TrackedPoseDriver headDriver;
        /// <summary>One controller's aim pose, select button and visible ray.</summary>
        sealed class Hand
        {
            public Transform pose;
            public LineRenderer ray;
            public InputAction position, rotation, tracked, select;
            public XRNode node;
        }
        Hand[] hands;
        bool desktopLabels;
        InputAction headPosition, headRotation, cycle, menu, rightStick, leftStick;
        readonly List<InputAction> actions = new();
        int mode;
        float orbitYaw, orbitPitch = 50, orbitDistance = 1.5f, fps, visitStarted;
        Vector3 orbitFocus;
        SurfaceGrid grid;
        bool operatorVisible, forceDesktop;
        // Placement waits until the headset is actually worn, and repeats after it
        // is put back on or the Quest re-centres, so a pose taken while it sat on
        // a desk never decides where the table goes.
        bool needsPlacement = true;
        float wornSince = -1, stillSince, heightAdjustment;
        Vector3 lastHeadPosition;
        XRInputSubsystem trackingInput;
        bool vr => !forceDesktop && XRSettings.isDeviceActive;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            // Do not bootstrap over Unity's default scene or the test runner.
            if (SceneManager.GetActiveScene().path != "Assets/Jezero/Scenes/Prototype.unity") return;
            if (FindFirstObjectByType<ExplorerSession>() == null)
                new GameObject("Jezero Session").AddComponent<ExplorerSession>();
        }
        void Start()
        {
            var arguments = Environment.GetCommandLineArgs();
            bool capture = Array.IndexOf(arguments, CaptureDirector.Argument) >= 0;
            forceDesktop = capture || Array.IndexOf(arguments, "-jezero-desktop") >= 0;
            if (forceDesktop && XRGeneralSettings.Instance != null && XRGeneralSettings.Instance.Manager != null)
            {
                XRGeneralSettings.Instance.Manager.StopSubsystems();
                XRGeneralSettings.Instance.Manager.DeinitializeLoader();
            }
            site = site != null ? site : Resources.Load<SiteAsset>("Jezero/Site");
            if (site == null)
            {
                Debug.LogError("No imported terrain. Run Jezero > Create prototype (import and configure).");
                enabled = false;
                return;
            }
            // This application owns its main view. An extra scene camera would
            // render a different image from the camera used for pointer rays.
            foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (camera.targetTexture == null) camera.enabled = false;
            foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                listener.enabled = false;
            // Stack traces on routine log lines cost milliseconds in the Editor.
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            grid = new SurfaceGrid(site);
            CreateRig();
            CreateEnvironment();
            table = new GameObject("Tabletop").AddComponent<TabletopModel>();
            table.Initialize(site.manifest);
            startWidth = table.modelWidth;
            var wallMaterial = new Material(site.pointerMaterial) { name = "Model walls" };
            wallMaterial.color = new Color(.23f, .17f, .14f);
            table.BuildWalls(grid, site.manifest, wallMaterial);
            if (!site.manifest.isCalibration) AddMarkers();
            terrain = table.SiteRoot.gameObject.AddComponent<TerrainStreamer>();
            terrain.Initialize(site, view.transform);
            panel = new GameObject("Field guide", typeof(RectTransform)).AddComponent<VisitorPanel>();
            panel.Initialize(this, site);
            panel.SetDesktopMode(!vr);
            ResetVisit();
            if (capture) gameObject.AddComponent<CaptureDirector>();
        }
        InputAction Action(string name, string binding, InputActionType type = InputActionType.Value)
        {
            var action = new InputAction(name, type, binding);
            action.Enable();
            actions.Add(action);
            return action;
        }
        void CreateRig()
        {
            var rig = new GameObject("XR Origin");
            rig.SetActive(false);
            origin = rig.AddComponent<XROrigin>();
            var offset = new GameObject("Camera Floor Offset");
            offset.transform.SetParent(rig.transform, false);
            origin.CameraFloorOffsetObject = offset;
            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(offset.transform, false);
            view = cameraObject.GetComponent<Camera>();
            // Leaning close to a miniature needs a short near plane.
            view.nearClipPlane = .005f;
            view.farClipPlane = 100;
            origin.Camera = view;
            origin.CameraYOffset = 1.6f;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            headPosition = Action("Head position", "<XRHMD>/centerEyePosition");
            headRotation = Action("Head rotation", "<XRHMD>/centerEyeRotation");
            headDriver = cameraObject.AddComponent<TrackedPoseDriver>();
            headDriver.positionInput = new InputActionProperty(headPosition);
            headDriver.rotationInput = new InputActionProperty(headRotation);
            headDriver.trackingStateInput = new InputActionProperty(Action("Head tracking state", "<XRHMD>/trackingState"));
            hands = new[] { CreateHand("Left", offset.transform), CreateHand("Right", offset.transform) };
            cycle = Action("Cycle view", "<XRController>{RightHand}/{PrimaryButton}", InputActionType.Button);
            menu = Action("Reposition panel", "<XRController>{RightHand}/{SecondaryButton}", InputActionType.Button);
            rightStick = Action("Rotate model", "<XRController>{RightHand}/{Primary2DAxis}");
            leftStick = Action("Resize model", "<XRController>{LeftHand}/{Primary2DAxis}");
            rig.SetActive(true);
        }
        Hand CreateHand(string side, Transform parent)
        {
            // The aim ("pointer") pose points straight ahead of the controller, as in
            // the Quest system menus; the grip ("device") pose points up the handle.
            string device = $"<XRController>{{{side}Hand}}";
            var hand = new Hand
            {
                position = Action($"{side} aim position", device + "/pointerPosition"),
                rotation = Action($"{side} aim rotation", device + "/pointerRotation"),
                tracked = Action($"{side} tracked", device + "/isTracked", InputActionType.Button),
                select = Action($"{side} select", device + "/{TriggerButton}", InputActionType.Button),
                pose = new GameObject($"{side} pointer").transform,
                node = side == "Left" ? XRNode.LeftHand : XRNode.RightHand,
            };
            hand.pose.SetParent(parent, false);
            hand.ray = new GameObject($"{side} pointer ray").AddComponent<LineRenderer>();
            hand.ray.startWidth = .005f;
            hand.ray.endWidth = .002f;
            hand.ray.material = new Material(site.pointerMaterial);
            hand.ray.positionCount = 0;
            return hand;
        }
        void CreateEnvironment()
        {
            RenderSettings.ambientLight = new Color(.52f, .48f, .43f);
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = site.manifest.isCalibration ? new Color(.13f, .20f, .26f) : new Color(.10f, .09f, .10f);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1;
            // Fixed in the room: rotating the model moves its shading, a useful relief cue.
            sun.transform.rotation = Quaternion.Euler(40, -35, 0);
            sun.shadows = LightShadows.None;
            RenderSettings.sun = sun;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = vr ? -1 : 72;
            // Comfort first. The Editor defaults to its "Ultra" quality level, whose
            // LOD bias of 2 draws every tile at twice the useful mesh detail; at 1 the
            // finest vertices are still only about two headset pixels apart.
            QualitySettings.lodBias = 1;
            QualitySettings.maximumLODLevel = 0;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                // 4x MSAA stops edge shimmer in the headset; HDR buys nothing for an
                // unlit-style scene with no post-processing and costs bandwidth.
                urp.msaaSampleCount = 4;
                urp.supportsHDR = false;
                urp.shadowDistance = 0;
            }
        }
        void Update()
        {
            if (view == null) return;
            headDriver.enabled = vr;
            panel.SetDesktopMode(!vr);
            if (vr)
            {
                UpdatePlacement();
                RotateFromStick(rightStick.ReadValue<Vector2>().x);
                Vector2 left = leftStick.ReadValue<Vector2>();
                // Up/down resizes; left/right lowers/raises the table (whichever axis dominates).
                if (Mathf.Abs(left.y) >= Mathf.Abs(left.x)) ResizeFromStick(left.y);
                else RaiseFromStick(left.x);
                PanelAction pointedAt = null;
                bool holdingTrigger = false;
                foreach (var hand in hands)
                {
                    holdingTrigger |= hand.select.IsPressed();
                    if (!hand.tracked.IsPressed()) { hand.ray.positionCount = 0; continue; }
                    hand.pose.localPosition = hand.position.ReadValue<Vector3>();
                    hand.pose.localRotation = hand.rotation.ReadValue<Quaternion>();
                    var target = UpdatePointer(hand, new Ray(hand.pose.position, hand.pose.forward));
                    if (hand.node == XRNode.RightHand) pointedAt = target;
                }
                if (cycle.WasPressedThisFrame())
                {
                    // A is "press" while the right ray is on a panel button (visitors
                    // naturally reach for it); otherwise it cycles the view.
                    if (pointedAt != null) Press(pointedAt, XRNode.RightHand);
                    else SetMode((mode + 1) % site.manifest.layers.Length);
                }
                if (menu.WasPressedThisFrame()) panel.PlaceBeside(view);
                // Place names show only while either trigger is held, keeping the model uncluttered.
                table.SetPinLabelsVisible(holdingTrigger);
            }
            else
            {
                UpdateDesktop();
                table.SetPinLabelsVisible(desktopLabels);
            }
            terrain.detailRadius = detailRadiusPerWidth * table.modelWidth;
            fps = Mathf.Lerp(fps, 1 / Mathf.Max(.001f, Time.unscaledDeltaTime), .02f);
            if (!IsReady && terrain.IsSettled)
            {
                IsReady = true;
                // Place the table again now it is about to appear: a pose read during
                // startup (tracking settling, frames dropping while loading) can be off.
                if (vr) needsPlacement = true;
                Debug.Log($"[Jezero] Tabletop ready ({(vr ? "XR" : "Desktop")}), scale 1:{1 / table.Scale:N0}, {terrain.LoadedTiles} detailed tiles loaded.");
            }
            // Keep the model hidden until every tile has loaded: loading drops frames,
            // and the headset's reprojection of dropped frames makes the model wobble.
            int visibleLayers = terrain.IsPreloading ? 1 << 5 : ~0;
            if (view.cullingMask != visibleLayers) view.cullingMask = visibleLayers;
            // Only rebuild the panel text when it changes: no per-frame garbage.
            int seconds = Mathf.FloorToInt(Time.unscaledTime - visitStarted);
            if (seconds != shownSeconds || terrain.LoadedTiles != shownTiles)
            {
                shownSeconds = seconds;
                shownTiles = terrain.LoadedTiles;
                panel.SetStatus(terrain.IsPreloading
                    ? $"LOADING MARS TERRAIN · {shownTiles}/{site.tiles.Length} tiles"
                    : $"{seconds / 60:00}:{seconds % 60:00} · {shownTiles}/{site.tiles.Length} detailed tiles");
            }
            RecordFrame();
        }
        void RotateFromStick(float x)
        {
            x = Mathf.Clamp(x, -1, 1);
            if (Mathf.Abs(x) < .15f) return;
            // Pushing right turns the near edge of the model to the right.
            float amount = Mathf.Sign(x) * Mathf.InverseLerp(.15f, 1, Mathf.Abs(x));
            table.Rotate(-amount * RotationSpeed * Time.unscaledDeltaTime);
        }
        // Frame-time log for tuning comfort: every 10 s, how many frames missed the
        // headset's refresh. Written to the Editor/Player log.
        readonly List<float> frameTimes = new(1024);
        float nextReport;
        int shownSeconds = -1, shownTiles = -1;
        readonly List<float> gpuTimes = new(1024);
        readonly FrameTiming[] timing = new FrameTiming[1];
        int lastCollections;
        void RecordFrame()
        {
            frameTimes.Add(Time.unscaledDeltaTime * 1000);
            // GPU time needs Player Settings > Frame Timing Stats (set by the importer).
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0) gpuTimes.Add((float)timing[0].gpuFrameTime);
            if (Time.unscaledTime < nextReport) return;
            nextReport = Time.unscaledTime + 10;
            if (frameTimes.Count < 30) { frameTimes.Clear(); gpuTimes.Clear(); return; }
            float refresh = 72;
            var display = XRGeneralSettings.Instance?.Manager?.activeLoader?.GetLoadedSubsystem<XRDisplaySubsystem>();
            if (vr && display != null && display.TryGetDisplayRefreshRate(out float rate) && rate > 1) refresh = rate;
            float budget = 1000 / refresh, sum = 0, worst = 0;
            int missed = 0;
            foreach (float ms in frameTimes)
            {
                sum += ms;
                worst = Mathf.Max(worst, ms);
                if (ms > budget * 1.5f) missed++;
            }
            frameTimes.Sort();
            string gpu = "n/a";
            if (gpuTimes.Count > 0)
            {
                gpuTimes.Sort();
                float gpuSum = 0;
                foreach (float ms in gpuTimes) gpuSum += ms;
                gpu = $"mean {gpuSum / gpuTimes.Count:F1} ms, 95th {gpuTimes[(int)(gpuTimes.Count * .95f)]:F1} ms";
            }
            int collections = GC.CollectionCount(0) - lastCollections;
            lastCollections += collections;
            Debug.Log($"[Jezero perf] {(vr ? "XR" : "Desktop")} {refresh:F0} Hz (budget {budget:F1} ms): {frameTimes.Count} frames, " +
                      $"mean {sum / frameTimes.Count:F1} ms, 95th {frameTimes[(int)(frameTimes.Count * .95f)]:F1} ms, worst {worst:F1} ms, " +
                      $"missed {missed} ({100f * missed / frameTimes.Count:F1}%), GPU {gpu}, GCs {collections}, detailed tiles {terrain.LoadedTiles}, width {table.modelWidth:F2} m");
            frameTimes.Clear();
            gpuTimes.Clear();
        }
        void UpdatePlacement()
        {
            // A worn headset drifts more than 5 mm within a few seconds, however
            // still the visitor stands; one resting on a desk does not.
            Vector3 head = view.transform.localPosition;
            if ((head - lastHeadPosition).sqrMagnitude > .005f * .005f)
            {
                lastHeadPosition = head;
                stillSince = Time.unscaledTime;
            }
            bool resting = Time.unscaledTime - stillSince > 4;
            bool worn = UnityEngine.XR.OpenXR.OpenXRUtility.IsSessionFocused && head.sqrMagnitude > .01f && !resting;
            if (!worn)
            {
                wornSince = -1;
                if (resting) needsPlacement = true;
                return;
            }
            if (wornSince < 0) wornSince = Time.unscaledTime;
            // Give the visitor a second to settle before reading their eye height.
            if (needsPlacement && Time.unscaledTime - wornSince > 1)
            {
                needsPlacement = false;
                Recentre();
            }
        }
        // Perseverance's landing site, "Octavia E. Butler Landing": 18.4447 N,
        // 77.4508 E (planetocentric, NASA/JPL), projected into this export's local
        // azimuthal-equidistant frame (config/site.json centre). The terrain there
        // is -2569.8 m, matching the published landing elevation.
        static readonly Vector2 PerseveranceLanding = new Vector2(61.9f, -1203.3f);
        // Named places, projected the same way (metres east, metres north). Rover
        // stops come from NASA's Perseverance waypoint list (M20_waypoints.json);
        // Belva's centre is from the IAU Gazetteer of Planetary Nomenclature.
        //   Séítah: Brac/Issole outcrops, sols 238-333 (18.4335 N, 77.4425 E)
        //   Máaz: crater-floor traverse, sol 386 (18.4608 N, 77.4631 E); the unit covers most of the floor
        //   Hogwallow Flats: delta-front stop, sols 449-501 (18.4587 N, 77.4060 E)
        //   Western fan: central fan top within the model, chosen from the DEM, off the rover route (18.515 N, 77.385 E)
        //   Belva crater: 18.48 N, 77.38 E, 0.9 km across
        static readonly (string name, Vector2 site, string detail, float stem)[] Places =
        {
            ("Séítah formation", new Vector2(-404.9f, -1867.1f), "Intrusive igneous rocks", 1.8f),
            ("Máaz formation", new Vector2(755.1f, -249.5f), "Basaltic lava flows", 1),
            ("Hogwallow Flats", new Vector2(-2459.9f, -373.7f), "Fine-grained lake sediments", 1),
            ("Jezero western fan", new Vector2(-3636.6f, 2964.4f), "River delta built into the ancient lake", 1),
            ("Belva crater", new Vector2(-3918.4f, 889.9f), "0.9 km impact crater in the fan", 1.9f),
        };
        /// <summary>Perseverance's drive while inside the model area (Resources/RoverTraverse.txt), as white dots.</summary>
        void AddRoverRoute()
        {
            var file = Resources.Load<TextAsset>("RoverTraverse");
            if (file == null) { Debug.LogWarning("[Jezero] RoverTraverse resource missing; no route drawn."); return; }
            var segments = new List<Vector2[]>();
            var points = new List<Vector2>();
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            // Blank lines separate stretches where the route left the model and came back.
            foreach (var raw in (file.text + "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("#")) continue;
                if (line.Length == 0)
                {
                    if (points.Count > 1) segments.Add(points.ToArray());
                    points.Clear();
                    continue;
                }
                var parts = line.Split(',');
                points.Add(new Vector2(float.Parse(parts[0], invariant), float.Parse(parts[1], invariant)));
            }
            var material = new Material(site.pointerMaterial) { color = new Color(.97f, .97f, .95f) };
            table.AddDottedRoute("Perseverance route", segments, grid, material);
        }
        void AddMarkers()
        {
            if (grid.TrySample(PerseveranceLanding.x, PerseveranceLanding.y, false, out float height))
                table.AddPin("Perseverance landing site", new Vector3(PerseveranceLanding.x, height, PerseveranceLanding.y), Color.white,
                             "Perseverance landing site", "18 February 2021");
            AddRoverRoute();
            var placeColour = new Color(.55f, .88f, 1f);
            foreach (var place in Places)
            {
                if (!grid.TrySample(place.site.x, place.site.y, false, out float y))
                {
                    Debug.LogWarning($"[Jezero] {place.name} is outside the terrain; pin skipped.");
                    continue;
                }
                table.AddPin(place.name, new Vector3(place.site.x, y, place.site.y), placeColour, place.name, place.detail, place.stem, onlyWhenRevealed: true);
            }
        }
        void RaiseFromStick(float x)
        {
            if (Mathf.Abs(x) < .3f) return;
            // 15 cm per second at full deflection: right raises, left lowers.
            float change = Mathf.Sign(x) * Mathf.InverseLerp(.3f, 1, Mathf.Abs(x)) * .15f * Time.unscaledDeltaTime;
            heightAdjustment = Mathf.Clamp(heightAdjustment + change, -.6f, .6f);
            table.SetTableHeight(table.tableHeight + change);
        }
        void ResizeFromStick(float y)
        {
            y = Mathf.Clamp(y, -1, 1);
            if (Mathf.Abs(y) < .15f) return;
            // Pushing forward grows the model; exponential so it feels even at every size.
            float amount = Mathf.Sign(y) * Mathf.InverseLerp(.15f, 1, Mathf.Abs(y));
            SetModelWidth(table.modelWidth * Mathf.Pow(2, amount * Time.unscaledDeltaTime / ResizeSeconds));
        }
        public void SetModelWidth(float width)
        {
            table.SetWidth(width);
            panel.SetScale(table.Scale);
        }
        /// <summary>When set (media capture), the desktop camera ignores mouse and keyboard.</summary>
        public bool ScriptedCamera { get; set; }
        public void SetDesktopLabels(bool visible) => desktopLabels = visible;
        /// <summary>Centre the desktop orbit on a site position (metres east, north of the site centre).</summary>
        public void SetDesktopFocusSite(Vector2 site)
        {
            Vector3 world = table.SiteToWorld(new Vector3(site.x, 0, site.y));
            Vector3 offset = table.transform.InverseTransformPoint(world) - table.transform.InverseTransformPoint(table.TopCentre);
            orbitFocus = new Vector3(offset.x, 0, offset.z);
            ClampFocus();
        }
        void UpdateDesktop()
        {
            if (ScriptedCamera)
            {
                foreach (var hand in hands) hand.ray.positionCount = 0;
                ApplyOrbit();
                return;
            }
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.digit1Key.wasPressedThisFrame) SetMode(0);
                if (keyboard.digit2Key.wasPressedThisFrame) SetMode(1);
                if (keyboard.digit3Key.wasPressedThisFrame) SetMode(2);
                if (keyboard.digit4Key.wasPressedThisFrame) SetMode(3);
                if (keyboard.cKey.wasPressedThisFrame) SetMode((mode + 1) % site.manifest.layers.Length);
                if (keyboard.rKey.wasPressedThisFrame) ResetVisit();
                if (keyboard.mKey.wasPressedThisFrame) panel.ToggleDesktopVisibility();
                if (keyboard.f1Key.wasPressedThisFrame) operatorVisible = !operatorVisible;
                if (keyboard.lKey.wasPressedThisFrame) desktopLabels = !desktopLabels;
                if (keyboard.f12Key.wasPressedThisFrame)
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.persistentDataPath, $"jezero-vr-{System.DateTime.Now:yyyyMMdd-HHmmss}.png"));
                // Keyboard stands in for the thumbstick.
                float stick = (keyboard.eKey.isPressed || keyboard.dKey.isPressed ? 1 : 0) - (keyboard.qKey.isPressed || keyboard.aKey.isPressed ? 1 : 0);
                RotateFromStick(stick);
                // W/S stand in for leaning closer or further away.
                float lean = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
                if (lean != 0) orbitDistance *= 1 - lean * .9f * Time.unscaledDeltaTime;
            }
            if (keyboard != null)
            {
                // Arrow keys pan across the model, faster when further away.
                Vector2 pan = new Vector2((keyboard.rightArrowKey.isPressed ? 1 : 0) - (keyboard.leftArrowKey.isPressed ? 1 : 0),
                                          (keyboard.upArrowKey.isPressed ? 1 : 0) - (keyboard.downArrowKey.isPressed ? 1 : 0));
                if (pan != Vector2.zero) Pan(pan * orbitDistance * Time.unscaledDeltaTime);
            }
            if (mouse != null && !panel.ContainsDesktopPointer(mouse.position.ReadValue()))
            {
                Vector2 delta = mouse.delta.ReadValue();
                bool panning = mouse.middleButton.isPressed || (keyboard != null && keyboard.shiftKey.isPressed && mouse.leftButton.isPressed);
                if (panning) Pan(-delta * orbitDistance * .0012f);
                else if (mouse.rightButton.isPressed || mouse.leftButton.isPressed)
                {
                    orbitYaw += delta.x * .2f;
                    orbitPitch = Mathf.Clamp(orbitPitch - delta.y * .2f, 5, 89);
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0) ZoomTowards(mouse.position.ReadValue(), Mathf.Pow(.9985f, scroll));
            }
            foreach (var hand in hands) hand.ray.positionCount = 0;
            ApplyOrbit();
        }
        // The orbit focus is kept in table space (offset from the top centre) so it
        // follows the table if it is recentred; it never leaves the model area.
        Vector3 FocusWorld => table.transform.TransformPoint(table.transform.InverseTransformPoint(table.TopCentre) + orbitFocus);
        void Pan(Vector2 screenDelta)
        {
            var yaw = Quaternion.Euler(0, orbitYaw, 0);
            orbitFocus += yaw * new Vector3(screenDelta.x, 0, screenDelta.y);
            ClampFocus();
        }
        void ZoomTowards(Vector2 screenPoint, float factor)
        {
            // Zoom about the point under the cursor, as in map viewers.
            var ray = view.ScreenPointToRay(screenPoint);
            var plane = new Plane(table.transform.up, FocusWorld);
            if (plane.Raycast(ray, out float enter))
            {
                Vector3 hit = table.transform.InverseTransformDirection(ray.GetPoint(enter) - FocusWorld);
                orbitFocus += new Vector3(hit.x, 0, hit.z) * (1 - factor);
                ClampFocus();
            }
            orbitDistance *= factor;
        }
        void ClampFocus()
        {
            float half = table.modelWidth / 2;
            orbitFocus = new Vector3(Mathf.Clamp(orbitFocus.x, -half, half), 0, Mathf.Clamp(orbitFocus.z, -half, half));
        }
        float SurfaceHeightAt(Vector3 world)
        {
            // Sample the measured surface so close-up views stay above the terrain.
            Vector3 site = table.WorldToSite(world);
            return grid.TrySample(site.x, site.z, false, out float height)
                ? table.SiteToWorld(new Vector3(site.x, height, site.z)).y : table.TopCentre.y;
        }
        void ApplyOrbit()
        {
            orbitDistance = Mathf.Clamp(orbitDistance, .008f, 4);
            var target = FocusWorld;
            target.y = SurfaceHeightAt(target);
            var rotation = table.transform.rotation * Quaternion.Euler(orbitPitch, orbitYaw, 0);
            var position = target - rotation * Vector3.forward * orbitDistance;
            position.y = Mathf.Max(position.y, SurfaceHeightAt(position) + .004f);
            view.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, table.transform.up));
        }
        /// <summary>Draw a hand's ray; returns the panel button it is on, if any (the trigger presses it).</summary>
        PanelAction UpdatePointer(Hand hand, Ray ray)
        {
            var line = hand.ray;
            line.positionCount = 2;
            line.SetPosition(0, ray.origin);
            if (Physics.Raycast(ray, out var ui, 4, 1 << 5))
            {
                // Bright and ending on the panel; the button under it lights up.
                line.SetPosition(1, ui.point);
                line.material.color = new Color(.2f, .95f, .85f);
                var button = ui.collider.GetComponent<PanelAction>();
                if (button != null)
                {
                    button.Highlight();
                    if (hand.select.WasPressedThisFrame()) Press(button, hand.node);
                }
                else if (hand.select.WasPressedThisFrame())
                    Debug.Log($"[Jezero] {hand.node} trigger on panel at {ui.collider.name}, not a button.");
                return button;
            }
            if (hand.select.WasPressedThisFrame()) Debug.Log($"[Jezero] {hand.node} trigger pressed, ray not on the panel.");
            line.SetPosition(1, ray.origin + ray.direction * 1.5f);
            line.material.color = new Color(.2f, .85f, .9f, .5f);
            return null;
        }
        static void Press(PanelAction button, XRNode node)
        {
            button.Invoke();
            InputDevices.GetDeviceAtXRNode(node).SendHapticImpulse(0, .4f, .05f);
        }
        public void SetMode(int value)
        {
            mode = Mathf.Clamp(value, 0, site.manifest.layers.Length - 1);
            terrain.SetMode(mode);
            panel.SetMode(mode);
        }
        /// <summary>Put the table at the play-area centre, at a height suited to the visitor's current eye level.</summary>
        public void Recentre()
        {
            if (vr) table.PlaceAtPlayAreaCentre(origin.transform, view.transform.position, heightAdjustment);
            else
            {
                table.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                table.SetTableHeight(.9f);
            }
            panel.PlaceBeside(view);
        }
        public void ResetVisit()
        {
            heightAdjustment = 0;
            SetMode(0);
            table.SetYaw(0);
            SetModelWidth(startWidth);
            visitStarted = Time.unscaledTime;
            Recentre();
            orbitFocus = Vector3.zero;
            SetDesktopOrbit(0, 50, 1.5f);
        }
        /// <summary>Desktop stand-in for walking around and leaning over the table.</summary>
        public void SetDesktopOrbit(float yaw, float pitch, float distance)
        {
            orbitYaw = yaw;
            orbitPitch = Mathf.Clamp(pitch, 5, 89);
            orbitDistance = distance;
            if (!vr) ApplyOrbit();
        }
        void OnGUI()
        {
            if (view == null || !operatorVisible) return;
            GUILayout.BeginArea(new Rect(Mathf.Max(12, Screen.width - 412), 64, 400, 240), GUI.skin.box);
            GUILayout.Label("Demonstrator controls · desktop only");
            GUILayout.Label($"{fps:F0} fps (indicative) · {terrain.LoadedTiles} fine tiles · {(vr ? "XR" : "Desktop")}");
            GUILayout.Label($"Detail radius {terrain.detailRadius:F2} m · scale 1:{1 / table.Scale:N0}");
            GUILayout.Label(site.manifest.warning);
            if (GUILayout.Button("Reset visitor")) ResetVisit();
            if (GUILayout.Button("Re-place table (play-area centre, height from headset)")) Recentre();
            if (GUILayout.Button("Lower terrain budget")) detailRadiusPerWidth = Mathf.Max(.1f, detailRadiusPerWidth * .7f);
            if (GUILayout.Button("Higher terrain budget")) detailRadiusPerWidth = Mathf.Min(2.5f, detailRadiusPerWidth / .7f);
            GUILayout.EndArea();
        }
        void OnEnable()
        {
            var loader = XRGeneralSettings.Instance != null && XRGeneralSettings.Instance.Manager != null ? XRGeneralSettings.Instance.Manager.activeLoader : null;
            trackingInput = loader != null ? loader.GetLoadedSubsystem<XRInputSubsystem>() : null;
            if (trackingInput != null) trackingInput.trackingOriginUpdated += OnTrackingOriginUpdated;
        }
        void OnDisable()
        {
            if (trackingInput != null) trackingInput.trackingOriginUpdated -= OnTrackingOriginUpdated;
        }
        // The Quest re-centred or the boundary changed: put the table back in the middle.
        void OnTrackingOriginUpdated(XRInputSubsystem _) => needsPlacement = true;
        void OnDestroy()
        {
            foreach (var action in actions) action.Dispose();
        }
    }
}
