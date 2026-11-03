using UnityEngine;
using UnityEngine.UI;

namespace Jezero
{
    // A turntable presenting the whole site as a miniature. The hierarchy is:
    //   Tabletop (floor-level placement, fixed) -> Base column
    //     -> Turntable pivot (table-top height, yaws) -> Slab, labels
    //          -> Site (uniform scale, site metres; tiles are children)
    // The Site scale is uniform: horizontal and vertical relief stay true.
    public sealed class TabletopModel : MonoBehaviour
    {
        public float modelWidth = 1.2f;
        public float tableHeight = .9f;
        public Transform Pivot { get; private set; }
        public Transform SiteRoot { get; private set; }
        /// <summary>World metres per site metre (identical on every axis).</summary>
        public float Scale { get; private set; }
        public float Yaw { get; private set; }
        public Vector3 TopCentre => Pivot.position;
        Transform column;

        public void Initialize(SiteManifest manifest)
        {
            Scale = modelWidth / manifest.width;
            column = Primitive(PrimitiveType.Cylinder, "Base column", transform, new Color(.16f, .15f, .15f)).transform;
            Pivot = new GameObject("Turntable").transform;
            Pivot.SetParent(transform, false);
            var slab = Primitive(PrimitiveType.Cube, "Slab", Pivot, new Color(.10f, .10f, .11f)).transform;
            slab.localScale = new Vector3(modelWidth + .05f, .03f, modelWidth + .05f);
            slab.localPosition = new Vector3(0, -.016f, 0);
            SiteRoot = new GameObject("Site").transform;
            SiteRoot.SetParent(Pivot, false);
            SiteRoot.localScale = Vector3.one * Scale;
            // Lowest valid sample sits on the slab; translation does not alter relief.
            SiteRoot.localPosition = new Vector3(0, -(manifest.elevationMin - manifest.referenceElevation) * Scale, 0);
            EdgeLabel("North", "N", new Vector3(0, .001f, modelWidth / 2 + .013f), 22, new Color(1f, .69f, .32f));
            if (manifest.isCalibration)
                EdgeLabel("Calibration warning", "SYNTHETIC CALIBRATION SURFACE · NOT MARS", new Vector3(0, .001f, -modelWidth / 2 - .013f), 15, new Color(1f, .69f, .32f));
            SetTableHeight(tableHeight);
        }

        public void Rotate(float degrees) => SetYaw(Yaw + degrees);
        public void SetYaw(float degrees)
        {
            Yaw = Mathf.Repeat(degrees, 360);
            Pivot.localRotation = Quaternion.Euler(0, Yaw, 0);
        }
        public void SetTableHeight(float height)
        {
            tableHeight = Mathf.Clamp(height, .45f, 1.3f);
            Pivot.localPosition = new Vector3(0, tableHeight, 0);
            column.localScale = new Vector3(.35f, (tableHeight - .03f) / 2, .35f);
            column.localPosition = new Vector3(0, (tableHeight - .03f) / 2, 0);
        }
        /// <summary>Place the table in front of a viewer, its top a comfortable distance below the eyes.</summary>
        public void PlaceInFrontOf(Vector3 eye, Vector3 forward)
        {
            forward = Vector3.ProjectOnPlane(forward, Vector3.up);
            forward = forward.sqrMagnitude < .01f ? Vector3.forward : forward.normalized;
            Vector3 centre = eye + forward * (modelWidth / 2 + .45f);
            transform.SetPositionAndRotation(new Vector3(centre.x, 0, centre.z), Quaternion.LookRotation(forward, Vector3.up));
            SetTableHeight(eye.y - .55f);
        }
        /// <summary>Site coordinates (metres east, relative elevation, metres north) of a world point.</summary>
        public Vector3 WorldToSite(Vector3 world) => SiteRoot.InverseTransformPoint(world);
        public Vector3 SiteToWorld(Vector3 site) => SiteRoot.TransformPoint(site);

        GameObject Primitive(PrimitiveType type, string name, Transform parent, Color colour)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            // Static colliders on a rotating parent would only add physics cost.
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            var renderer = go.GetComponent<Renderer>();
            renderer.material.color = colour;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
        void EdgeLabel(string name, string text, Vector3 position, int size, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            go.transform.SetParent(Pivot, false);
            go.transform.localPosition = position;
            // Lie flat on the slab rim, text facing up with its top towards model north.
            go.transform.localRotation = Quaternion.Euler(90, 0, 0);
            go.transform.localScale = Vector3.one * .0004f;
            ((RectTransform)go.transform).sizeDelta = new Vector2(1600, 64);
            var label = go.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.text = text;
            label.fontSize = size * 2;
            label.color = colour;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
        }
    }
}
