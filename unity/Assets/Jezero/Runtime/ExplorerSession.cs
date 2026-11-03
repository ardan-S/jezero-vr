using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Management;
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
        TerrainStreamer terrain;
        TabletopModel table;
        VisitorPanel panel;
        XROrigin origin;
        Camera view;
        TrackedPoseDriver headDriver;
        Transform rightHand;
        LineRenderer rayLine;
        InputAction headPosition, headRotation, handPosition, handRotation, handTracked, trigger, cycle, menu, rightStick, leftStick;
        readonly List<InputAction> actions = new();
        int mode;
        float orbitYaw, orbitPitch = 50, orbitDistance = 1.5f, fps, visitStarted;
        Vector3 orbitFocus;
        SurfaceGrid grid;
        bool operatorVisible, forceDesktop, placedForXR;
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
            forceDesktop = Array.IndexOf(Environment.GetCommandLineArgs(), "-jezero-desktop") >= 0;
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
            grid = new SurfaceGrid(site);
            CreateRig();
            CreateEnvironment();
            table = new GameObject("Tabletop").AddComponent<TabletopModel>();
            table.Initialize(site.manifest);
            terrain = table.SiteRoot.gameObject.AddComponent<TerrainStreamer>();
            terrain.Initialize(site, view.transform);
            panel = new GameObject("Field guide", typeof(RectTransform)).AddComponent<VisitorPanel>();
            panel.Initialize(this, site);
            panel.SetDesktopMode(!vr);
            ResetVisit();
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
            handPosition = Action("Right hand position", "<XRController>{RightHand}/devicePosition");
            handRotation = Action("Right hand rotation", "<XRController>{RightHand}/deviceRotation");
            handTracked = Action("Right hand tracked", "<XRController>{RightHand}/isTracked", InputActionType.Button);
            trigger = Action("Select", "<XRController>{RightHand}/{TriggerButton}", InputActionType.Button);
            cycle = Action("Cycle view", "<XRController>{RightHand}/{PrimaryButton}", InputActionType.Button);
            menu = Action("Reposition panel", "<XRController>{RightHand}/{SecondaryButton}", InputActionType.Button);
            rightStick = Action("Rotate model (right)", "<XRController>{RightHand}/{Primary2DAxis}");
            leftStick = Action("Rotate model (left)", "<XRController>{LeftHand}/{Primary2DAxis}");
            rightHand = new GameObject("Right pointer").transform;
            rightHand.SetParent(offset.transform, false);
            rig.SetActive(true);
            var pointer = new GameObject("Pointer ray");
            rayLine = pointer.AddComponent<LineRenderer>();
            rayLine.startWidth = .006f;
            rayLine.endWidth = .003f;
            rayLine.material = new Material(site.pointerMaterial);
            rayLine.material.color = new Color(.2f, .85f, .9f);
            rayLine.positionCount = 0;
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
        }
        void Update()
        {
            if (view == null) return;
            headDriver.enabled = vr;
            panel.SetDesktopMode(!vr);
            if (vr)
            {
                // Tracking starts after Start; place the table once the head pose is real.
                if (!placedForXR && view.transform.localPosition.sqrMagnitude > .01f)
                {
                    placedForXR = true;
                    Recentre();
                }
                rightHand.localPosition = handPosition.ReadValue<Vector3>();
                rightHand.localRotation = handRotation.ReadValue<Quaternion>();
                RotateFromStick(rightStick.ReadValue<Vector2>().x + leftStick.ReadValue<Vector2>().x);
                if (cycle.WasPressedThisFrame()) SetMode((mode + 1) % site.manifest.layers.Length);
                if (menu.WasPressedThisFrame()) panel.PlaceBeside(view);
                if (handTracked.IsPressed()) UpdatePointer(new Ray(rightHand.position, rightHand.forward), trigger.WasReleasedThisFrame());
                else rayLine.positionCount = 0;
            }
            else UpdateDesktop();
            fps = Mathf.Lerp(fps, 1 / Mathf.Max(.001f, Time.unscaledDeltaTime), .02f);
            if (!IsReady && terrain.IsSettled)
            {
                IsReady = true;
                Debug.Log($"[Jezero] Tabletop ready ({(vr ? "XR" : "Desktop")}), scale 1:{1 / table.Scale:N0}, {terrain.LoadedTiles} detailed tiles loaded.");
            }
            int seconds = Mathf.FloorToInt(Time.unscaledTime - visitStarted);
            panel.SetStatus($"{seconds / 60:00}:{seconds % 60:00} · {terrain.LoadedTiles}/{site.tiles.Length} detailed tiles");
        }
        void RotateFromStick(float x)
        {
            x = Mathf.Clamp(x, -1, 1);
            if (Mathf.Abs(x) < .15f) return;
            // Pushing right turns the near edge of the model to the right.
            float amount = Mathf.Sign(x) * Mathf.InverseLerp(.15f, 1, Mathf.Abs(x));
            table.Rotate(-amount * RotationSpeed * Time.unscaledDeltaTime);
        }
        void UpdateDesktop()
        {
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
                if (keyboard.f12Key.wasPressedThisFrame)
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.persistentDataPath, "prototype.png"));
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
            rayLine.positionCount = 0;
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
        void UpdatePointer(Ray ray, bool activate)
        {
            if (Physics.Raycast(ray, out var ui, 4, 1 << 5))
            {
                rayLine.positionCount = 2;
                rayLine.SetPositions(new[] { ray.origin, ui.point });
                rayLine.material.color = new Color(.2f, .9f, .8f);
                if (activate) VisitorPanel.Click(ray);
                return;
            }
            rayLine.positionCount = 2;
            rayLine.SetPositions(new[] { ray.origin, ray.origin + ray.direction * .25f });
            rayLine.material.color = new Color(.2f, .85f, .9f, .5f);
        }
        public void SetMode(int value)
        {
            mode = Mathf.Clamp(value, 0, site.manifest.layers.Length - 1);
            terrain.SetMode(mode);
            panel.SetMode(mode);
        }
        /// <summary>Move the table in front of the visitor, at a height suited to their current eye level.</summary>
        public void Recentre()
        {
            if (vr) table.PlaceInFrontOf(view.transform.position, view.transform.forward);
            else
            {
                table.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                table.SetTableHeight(.9f);
            }
            panel.PlaceBeside(view);
        }
        public void ResetVisit()
        {
            SetMode(0);
            table.SetYaw(0);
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
            if (GUILayout.Button("Recentre table on headset")) Recentre();
            if (GUILayout.Button("Lower terrain budget")) terrain.detailRadius = Mathf.Max(.15f, terrain.detailRadius * .7f);
            if (GUILayout.Button("Higher terrain budget")) terrain.detailRadius = Mathf.Min(3, terrain.detailRadius / .7f);
            GUILayout.EndArea();
        }
        void OnDestroy()
        {
            foreach (var action in actions) action.Dispose();
        }
    }
}
