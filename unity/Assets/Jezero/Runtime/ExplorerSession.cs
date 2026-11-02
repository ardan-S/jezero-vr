using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Jezero
{
    public sealed class ExplorerSession : MonoBehaviour
    {
        public SiteAsset site;
        public Camera ViewCamera => view;
        public int CurrentMode => mode;
        public bool IsReady { get; private set; }
        SurfaceGrid grid;
        TerrainStreamer terrain;
        VisitorPanel panel;
        XROrigin origin;
        Camera view;
        GameObject offset;
        TrackedPoseDriver headDriver;
        Transform rightHand;
        TeleportationProvider teleport;
        LineRenderer rayLine;
        Image fade;
        Text warning;
        InputAction headPosition, headRotation, handPosition, handRotation, handTracked, trigger, cycle, menu, axis;
        readonly List<InputAction> actions = new();
        readonly Vector3[] arcPoints = new Vector3[65];
        int mode;
        float pitch, nextTurn, visitStarted, fps, seatedOffset;
        bool travelling, seated, operatorVisible, forceDesktop;
        string message = "Loading terrain";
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
            grid = new SurfaceGrid(site);
            // This application owns its main view. An extra scene camera would
            // render a different image from the camera used for pointer rays.
            foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (camera.targetTexture == null) camera.enabled = false;
            foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                listener.enabled = false;
            CreateRig();
            CreateEnvironment();
            terrain = new GameObject("Terrain").AddComponent<TerrainStreamer>();
            terrain.detailedRadius = Application.platform == RuntimePlatform.Android ? 100 : 155;
            terrain.Initialize(site, view.transform);
            panel = new GameObject("Field guide", typeof(RectTransform)).AddComponent<VisitorPanel>();
            panel.Initialize(this, site);
            panel.SetDesktopMode(!vr);
            CreateOverlay();
            visitStarted = Time.unscaledTime;
            GoToViewpoint(0);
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
            offset = new GameObject("Camera Floor Offset");
            offset.transform.SetParent(rig.transform, false);
            origin.CameraFloorOffsetObject = offset;
            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(offset.transform, false);
            view = cameraObject.GetComponent<Camera>();
            view.nearClipPlane = .08f;
            view.farClipPlane = Mathf.Max(1500, site.manifest.width * 1.5f);
            origin.Camera = view;
            origin.CameraYOffset = 1.7f;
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
            trigger = Action("Teleport", "<XRController>{RightHand}/triggerPressed", InputActionType.Button);
            cycle = Action("Cycle view", "<XRController>{RightHand}/primaryButton", InputActionType.Button);
            menu = Action("Reposition panel", "<XRController>{RightHand}/secondaryButton", InputActionType.Button);
            axis = Action("Snap turn / viewpoint", "<XRController>{RightHand}/primary2DAxis");
            rightHand = new GameObject("Right teleport pointer").transform;
            rightHand.SetParent(offset.transform, false);
            rig.AddComponent<XRBodyTransformer>().xrOrigin = origin;
            // The mediator finds the configured transformer in Awake when the
            // rig activates; its xrOrigin setter cannot run before that point.
            rig.AddComponent<LocomotionMediator>();
            teleport = rig.AddComponent<TeleportationProvider>();
            rig.SetActive(true);
            if (!vr) view.transform.localPosition = Vector3.up * 1.7f;
            var pointer = new GameObject("Teleport arc");
            rayLine = pointer.AddComponent<LineRenderer>();
            rayLine.startWidth = .012f;
            rayLine.endWidth = .008f;
            rayLine.material = new Material(site.pointerMaterial);
            rayLine.material.color = new Color(.2f, .85f, .9f);
            rayLine.positionCount = 0;
        }
        void CreateEnvironment()
        {
            RenderSettings.ambientLight = new Color(.52f, .48f, .43f);
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = site.manifest.isCalibration ? new Color(.13f, .20f, .26f) : new Color(.48f, .32f, .23f);
            if (site.skybox != null)
            {
                RenderSettings.skybox = site.skybox;
                view.clearFlags = CameraClearFlags.Skybox;
            }
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1;
            sun.transform.rotation = Quaternion.Euler(40, -35, 0);
            sun.shadows = LightShadows.None;
            RenderSettings.sun = sun;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 72;
        }
        void CreateOverlay()
        {
            var go = new GameObject("Comfort and provenance", typeof(RectTransform), typeof(Canvas));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.transform.SetParent(view.transform, false);
            go.transform.localPosition = new Vector3(0, 0, .35f);
            go.transform.localScale = Vector3.one * .0008f;
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(1500, 1000);
            var black = VisitorPanel.Element("Fade", go.transform, 0, 0, 1600, 1200);
            fade = black.AddComponent<Image>();
            fade.color = Color.black;
            var label = VisitorPanel.Element("Status", go.transform, 0, 235, 620, 120);
            warning = label.AddComponent<Text>();
            warning.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            warning.fontSize = 17;
            warning.alignment = TextAnchor.MiddleCenter;
            warning.color = new Color(1, .78f, .42f);
            warning.raycastTarget = false;
        }
        void Update()
        {
            if (view == null) return;
            headDriver.enabled = vr;
            panel.SetDesktopMode(!vr);
            if (vr)
            {
                rightHand.localPosition = handPosition.ReadValue<Vector3>();
                rightHand.localRotation = handRotation.ReadValue<Quaternion>();
                Vector2 stick = axis.ReadValue<Vector2>();
                if (Time.unscaledTime > nextTurn && Mathf.Abs(stick.x) > .7f)
                {
                    SnapTurn(Mathf.Sign(stick.x) * 30);
                    nextTurn = Time.unscaledTime + .35f;
                }
                if (cycle.WasPressedThisFrame()) SetMode((mode + 1) % site.manifest.layers.Length);
                if (menu.WasPressedThisFrame()) panel.PlaceInFront(view);
                if (handTracked.IsPressed()) UpdatePointer(new Ray(rightHand.position, rightHand.forward), trigger.WasReleasedThisFrame());
                else rayLine.positionCount = 0;
            }
            else UpdateDesktop();
            fps = Mathf.Lerp(fps, 1 / Mathf.Max(.001f, Time.unscaledDeltaTime), .02f);
            bool onSafeGround = grid.TrySample(view.transform.position.x, view.transform.position.z, true, out _);
            warning.enabled = vr;
            warning.text = (site.manifest.isCalibration ? "CALIBRATION · SYNTHETIC TEST DATA · NOT MARS\n" : "") +
                           (!onSafeGround && !travelling ? "Outside the validated landing area. Return to a viewpoint.\n" : "");
            // This is an in-scene terrain cue; the headset guardian owns physical safety.
            int seconds = Mathf.FloorToInt(Time.unscaledTime - visitStarted);
            panel.SetStatus($"{seconds / 60:00}:{seconds % 60:00}  ·  {(seated ? "seated" : "standing")}\n{message}" +
                (!onSafeGround && !travelling ? "\nOutside the validated landing area. Return to a viewpoint." : ""));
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
                if (keyboard.qKey.wasPressedThisFrame) SnapTurn(-30);
                if (keyboard.eKey.wasPressedThisFrame) SnapTurn(30);
                if (keyboard.f1Key.wasPressedThisFrame) operatorVisible = !operatorVisible;
                if (keyboard.f12Key.wasPressedThisFrame)
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.persistentDataPath, "prototype.png"));
            }
            if (mouse == null) return;
            if (panel.ContainsDesktopPointer(mouse.position.ReadValue()))
            {
                rayLine.positionCount = 0;
                return;
            }
            if (mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue() * .08f;
                pitch = Mathf.Clamp(pitch - delta.y, -70, 70);
                origin.transform.Rotate(Vector3.up, delta.x, Space.World);
                view.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            }
            Ray ray = view.ScreenPointToRay(mouse.position.ReadValue());
            UpdatePointer(ray, mouse.leftButton.wasPressedThisFrame);
        }
        void UpdatePointer(Ray ray, bool activate)
        {
            if (travelling) { rayLine.positionCount = 0; return; }
            if (Physics.Raycast(ray, out var ui, 8, 1 << 5))
            {
                rayLine.positionCount = 2;
                rayLine.SetPositions(new[] { ray.origin, ui.point });
                if (activate) VisitorPanel.Click(ray);
                return;
            }
            arcPoints[0] = ray.origin;
            int pointCount = 1;
            Vector3 previous = ray.origin;
            Vector3 velocity = ray.direction * 18;
            bool found = false;
            Vector3 destination = default;
            for (int i = 1; i < 65; i++)
            {
                float t = i * .07f;
                Vector3 next = ray.origin + velocity * t + .5f * Physics.gravity * t * t;
                if (Physics.Linecast(previous, next, out var hit, 1 << 6))
                {
                    arcPoints[pointCount++] = hit.point;
                    found = grid.TrySample(hit.point.x, hit.point.z, true, out float height);
                    destination = new Vector3(hit.point.x, height, hit.point.z);
                    break;
                }
                arcPoints[pointCount++] = next;
                previous = next;
            }
            rayLine.positionCount = pointCount;
            for (int i = 0; i < pointCount; i++) rayLine.SetPosition(i, arcPoints[i]);
            rayLine.material.color = found ? new Color(.2f, .9f, .8f) : new Color(1, .4f, .25f);
            if (activate && found) StartCoroutine(Travel(destination, origin.transform.eulerAngles.y));
            else if (activate) message = "Choose flatter, supported terrain";
        }
        public void SetMode(int value)
        {
            mode = Mathf.Clamp(value, 0, site.manifest.layers.Length - 1);
            terrain.SetMode(mode);
            panel.SetMode(mode);
        }
        public void GoToViewpoint(int index)
        {
            if (travelling || index < 0 || index >= site.manifest.viewpoints.Length) return;
            var point = site.manifest.viewpoints[index];
            StartCoroutine(Travel(point.Position, point.yaw));
        }
        public void ResetVisit()
        {
            if (travelling) return;
            SetMode(0);
            visitStarted = Time.unscaledTime;
            GoToViewpoint(0);
        }
        public void ToggleSeated()
        {
            seated = !seated;
            if (vr)
            {
                // An explicit visitor action changes the origin offset; never rescale the world.
                float adjustment = seated ? Mathf.Max(0, 1.65f - origin.CameraInOriginSpaceHeight) : -seatedOffset;
                origin.transform.position += Vector3.up * adjustment;
                seatedOffset = seated ? adjustment : 0;
            }
            panel.PlaceInFront(view);
        }
        void SnapTurn(float degrees)
        {
            if (!travelling) origin.RotateAroundCameraUsingOriginUp(degrees);
        }
        IEnumerator Travel(Vector3 point, float yaw)
        {
            if (!grid.TrySample(point.x, point.z, true, out float height))
            { message = "Landing area is not validated"; yield break; }
            travelling = true;
            IsReady = false;
            message = "Preparing destination";
            yield return Fade(1);
            yield return terrain.PrepareDestination(point);
            if (!terrain.HasCollisionAt(point))
            {
                message = "Destination collider unavailable";
                terrain.ReleaseDestination();
                yield return Fade(0);
                travelling = false;
                yield break;
            }
            point.y = height;
            if (vr)
            {
                var request = new TeleportRequest { destinationPosition = point + Vector3.up * seatedOffset, destinationRotation = Quaternion.Euler(0, yaw, 0),
                    matchOrientation = MatchOrientation.TargetUpAndForward, requestTime = Time.time };
                if (!teleport.QueueTeleportRequest(request)) message = "Teleport request rejected";
                yield return null;
                yield return null;
            }
            else
            {
                pitch = 0;
                view.transform.localRotation = Quaternion.identity;
                origin.transform.rotation = Quaternion.Euler(0, yaw, 0);
                origin.MoveCameraToWorldLocation(point + Vector3.up * 1.7f);
            }
            terrain.ReleaseDestination();
            panel.PlaceInFront(view);
            message = "Ready to explore";
            yield return Fade(0);
            travelling = false;
            IsReady = true;
            Debug.Log($"[Jezero] Ready to explore ({(vr ? "XR" : "Desktop")}), {terrain.LoadedTiles} detailed tiles loaded.");
        }
        IEnumerator Fade(float target)
        {
            float start = fade.color.a;
            for (float t = 0; t < .12f; t += Time.unscaledDeltaTime)
            {
                fade.color = new Color(0, 0, 0, Mathf.Lerp(start, target, t / .12f));
                yield return null;
            }
            fade.color = new Color(0, 0, 0, target);
        }
        void OnGUI()
        {
            if (view == null || !operatorVisible) return;
            GUILayout.BeginArea(new Rect(Mathf.Max(12, Screen.width - 412), 64, 400, 240), GUI.skin.box);
            GUILayout.Label("Demonstrator controls · desktop only");
            GUILayout.Label($"{fps:F0} fps (indicative) · {terrain.LoadedTiles} fine tiles · {(vr ? "XR" : "Desktop")}");
            GUILayout.Label(site.manifest.warning);
            if (GUILayout.Button("Reset visitor")) ResetVisit();
            if (GUILayout.Button("Lower terrain budget")) terrain.detailedRadius = site.manifest.tileSize * 1.4f;
            if (GUILayout.Button("Higher terrain budget")) terrain.detailedRadius = site.manifest.tileSize * 2.2f;
            GUILayout.EndArea();
        }
        void OnDestroy()
        {
            foreach (var action in actions) action.Dispose();
        }
    }
}
