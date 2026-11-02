using System;
using UnityEngine;
using UnityEngine.UI;

namespace Jezero
{
    public sealed class PanelAction : MonoBehaviour
    {
        public Action action;
        public void Invoke() => action?.Invoke();
    }

    public sealed class VisitorPanel : MonoBehaviour
    {
        static readonly Color Ink = new Color(.035f, .055f, .075f, .97f);
        static readonly Color White = new Color(.91f, .94f, .95f);
        static readonly Color Amber = new Color(1f, .69f, .32f);
        Font font;
        Text subtitle, layerTitle, legend, status, credits;
        bool showingCredits;
        GameObject creditsOverlay;
        Text[] modeLabels;
        RawImage gradient;
        SiteAsset site;
        ExplorerSession session;
        Canvas canvas;
        bool desktopMode, desktopVisible = true;
        Vector2 desktopScroll;
        string desktopStatus = "Loading terrain";
        GUIStyle desktopHeading, desktopBody, desktopButton;
        static readonly string[] DesktopModes = { "1  Colour", "2  Monochrome", "3  Elevation", "4  Slope" };

        Rect DesktopBounds => new Rect(12, 12,
            Mathf.Min(360, Mathf.Max(240, Screen.width * .34f), Mathf.Max(1, Screen.width - 24)),
            Mathf.Max(1, Screen.height - 24));
        Rect DesktopHintBounds => new Rect(12, 12, Mathf.Min(480, Mathf.Max(1, Screen.width - 24)), 46);

        public void Initialize(ExplorerSession controller, SiteAsset asset)
        {
            site = asset;
            session = controller;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            gameObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 10;
            var rect = GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(960, 640);
            transform.localScale = Vector3.one * .0017f;
            gameObject.layer = 5;
            var background = gameObject.AddComponent<Image>();
            background.color = Ink;
            var blocker = gameObject.AddComponent<BoxCollider>();
            blocker.size = new Vector3(960, 640, 1);
            Label("JEZERO / FIELD EXPLORER", -425, 270, 850, 38, 29, Amber);
            subtitle = Label(asset.manifest.isCalibration ? "CALIBRATION LAB · SYNTHETIC SURFACE · NOT MARS" : "WESTERN JEZERO · DATA-DERIVED TERRAIN · 1:1 SCALE",
                             -425, 230, 850, 28, 17, asset.manifest.isCalibration ? Amber : White);
            Label("One landscape. Four ways to observe it.", -425, 181, 850, 30, 22, White);
            modeLabels = new Text[4];
            string[] labels = { "1  COLOUR", "2  MONO", "3  ELEVATION", "4  SLOPE" };
            for (int i = 0; i < 4; i++)
            {
                int index = i;
                modeLabels[i] = Button(labels[i], -318 + 212*i, 116, 196, 56, () => session.SetMode(index));
            }
            layerTitle = Label("", -425, 59, 850, 32, 22, Amber);
            legend = Label("", -425, 22, 850, 55, 17, White);
            var gradientObject = Element("Legend", transform, 0, -40, 850, 12);
            gradient = gradientObject.AddComponent<RawImage>();
            Label("EXPLORE A VIEWPOINT", -425, -88, 850, 26, 16, Amber);
            for (int i = 0; i < Mathf.Min(4, site.manifest.viewpoints.Length); i++)
            {
                int index = i;
                Button(site.manifest.viewpoints[i].name, -318 + 212*i, -135, 196, 48, () => session.GoToViewpoint(index));
            }
            Label("LOOK around · POINT + TRIGGER to teleport · A cycles views · B moves this panel\nDesktop: drag right mouse to look · click terrain to teleport · Q/E turn · R resets",
                  -425, -182, 850, 58, 16, White);
            Button("RESET VISIT", -318, -270, 196, 44, () => session.ResetVisit());
            Button("SEATED / STANDING", -70, -270, 270, 44, () => session.ToggleSeated());
            Button("CREDITS", 170, -270, 150, 44, () => ToggleCredits());
            status = Label("", 260, -247, 185, 55, 14, White);
            creditsOverlay = Element("Credits", transform, 0, -145, 880, 190);
            creditsOverlay.transform.localPosition += new Vector3(0, 0, -6);
            creditsOverlay.AddComponent<Image>().color = Ink;
            creditsOverlay.AddComponent<BoxCollider>().size = new Vector3(880, 190, 1);
            var creditText = Element("Credits text", creditsOverlay.transform, 0, 0, 850, 170);
            credits = creditText.AddComponent<Text>();
            credits.font = font;
            credits.fontSize = 18;
            credits.color = White;
            credits.text = site.manifest.credits;
            credits.raycastTarget = false;
            creditsOverlay.SetActive(false);
            SetMode(0);
        }

        public void PlaceInFront(Camera camera)
        {
            desktopVisible = true;
            Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
            transform.position = camera.transform.position + forward * 2.5f;
            transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }
        public void SetMode(int mode)
        {
            if (modeLabels == null) return;
            for (int i = 0; i < modeLabels.Length; i++) modeLabels[i].color = i == mode ? Amber : White;
            layerTitle.text = site.manifest.layers[mode].title;
            legend.text = site.manifest.layers[mode].legend;
            gradient.texture = site.legends != null && site.legends.Length > mode ? site.legends[mode] : null;
            gradient.enabled = mode >= 2 && gradient.texture != null;
        }
        public void SetStatus(string message)
        {
            desktopStatus = message;
            if (status != null) status.text = message;
        }
        public void SetDesktopMode(bool value)
        {
            if (desktopMode == value) return;
            desktopMode = value;
            canvas.enabled = !value;
            foreach (var collider in GetComponentsInChildren<Collider>(true)) collider.enabled = !value;
        }
        public void ToggleDesktopVisibility() => desktopVisible = !desktopVisible;
        public bool ContainsDesktopPointer(Vector2 position)
        {
            if (!desktopMode) return false;
            return (desktopVisible ? DesktopBounds : DesktopHintBounds).Contains(new Vector2(position.x, Screen.height - position.y));
        }
        void OnGUI()
        {
            if (!desktopMode || site == null) return;
            if (desktopHeading == null)
            {
                desktopHeading = new GUIStyle(GUI.skin.label) { fontSize = 21, wordWrap = true };
                desktopHeading.normal.textColor = Amber;
                desktopBody = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true };
                desktopBody.normal.textColor = White;
                desktopButton = new GUIStyle(GUI.skin.button) { fontSize = 17, wordWrap = true };
            }
            if (!desktopVisible)
            {
                string hint = site.manifest.isCalibration ? "M · Show guide | Calibration · NOT MARS" : "M · Show field guide";
                if (GUI.Button(DesktopHintBounds, hint, desktopButton)) desktopVisible = true;
                return;
            }
            Rect bounds = DesktopBounds;
            Color previous = GUI.color;
            GUI.color = Ink;
            GUI.DrawTexture(bounds, Texture2D.whiteTexture);
            GUI.color = previous;
            GUILayout.BeginArea(new Rect(bounds.x + 12, bounds.y + 12, bounds.width - 24, bounds.height - 24));
            desktopScroll = GUILayout.BeginScrollView(desktopScroll);
            GUILayout.Label("JEZERO / FIELD EXPLORER", desktopHeading);
            GUILayout.Label(site.manifest.isCalibration ? "SYNTHETIC CALIBRATION · NOT MARS" : "WESTERN JEZERO · 1:1 SCALE", desktopBody);
            GUILayout.Space(8);
            if (GUILayout.Button("Hide guide [M] — explore the landscape", desktopButton, GUILayout.MinHeight(42))) desktopVisible = false;
            GUILayout.Label("Drag right mouse to look. Click terrain to teleport. Q/E turn. R resets.", desktopBody);
            GUILayout.Space(8);
            GUILayout.Label("Scientific view", desktopHeading);
            int selected = GUILayout.SelectionGrid(session.CurrentMode, DesktopModes, 2, desktopButton, GUILayout.Height(88));
            if (selected != session.CurrentMode) session.SetMode(selected);
            var layer = site.manifest.layers[session.CurrentMode];
            GUILayout.Label(layer.title + "\n" + layer.legend, desktopBody);
            if (session.CurrentMode >= 2 && site.legends != null && site.legends.Length > session.CurrentMode && site.legends[session.CurrentMode] != null)
                GUI.DrawTexture(GUILayoutUtility.GetRect(1, 14, GUILayout.ExpandWidth(true)), site.legends[session.CurrentMode]);
            GUILayout.Space(8);
            GUILayout.Label("Explore a viewpoint", desktopHeading);
            for (int row = 0; row < Mathf.Min(4, site.manifest.viewpoints.Length); row += 2)
            {
                GUILayout.BeginHorizontal();
                for (int i = row; i < Mathf.Min(row + 2, site.manifest.viewpoints.Length); i++)
                    if (GUILayout.Button(site.manifest.viewpoints[i].name, desktopButton, GUILayout.MinHeight(42))) session.GoToViewpoint(i);
                GUILayout.EndHorizontal();
            }
            if (GUILayout.Button("Reset visit [R]", desktopButton, GUILayout.MinHeight(38))) session.ResetVisit();
            if (GUILayout.Button("Seated / standing", desktopButton, GUILayout.MinHeight(38))) session.ToggleSeated();
            if (GUILayout.Button(showingCredits ? "Hide credits" : "Credits", desktopButton, GUILayout.MinHeight(38))) ToggleCredits();
            if (showingCredits) GUILayout.Label(site.manifest.credits, desktopBody);
            GUILayout.Label(desktopStatus, desktopBody);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
        void ToggleCredits()
        {
            showingCredits = !showingCredits;
            creditsOverlay.SetActive(showingCredits);
            creditsOverlay.transform.SetAsLastSibling();
        }
        public static bool Click(Ray ray)
        {
            if (!Physics.Raycast(ray, out var hit, 8, 1 << 5)) return false;
            hit.collider.GetComponent<PanelAction>()?.Invoke();
            return true;
        }
        public static GameObject Element(string name, Transform parent, float x, float y, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(width, height);
            rect.localPosition = new Vector3(x, y, -2);
            return go;
        }
        Text Label(string value, float left, float top, float width, float height, int size, Color colour)
        {
            var go = Element("Text", transform, left + width/2, top - height/2, width, height);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.color = colour;
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }
        Text Button(string value, float x, float y, float width, float height, Action action)
        {
            var go = Element(value, transform, x, y, width, height);
            go.AddComponent<Image>().color = new Color(.12f, .17f, .20f);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(width, height, 1);
            go.AddComponent<PanelAction>().action = action;
            var label = Element("Label", go.transform, 0, 0, width - 8, height);
            var text = label.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = 17;
            text.color = White;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            return text;
        }
    }
}
