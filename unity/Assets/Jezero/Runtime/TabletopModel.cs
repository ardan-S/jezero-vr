using UnityEngine;
using UnityEngine.UI;

namespace Jezero
{
    // A turntable presenting the whole site as a miniature. The hierarchy is:
    //   Tabletop (floor-level placement, fixed) -> Base column
    //     -> Turntable pivot (table-top height, yaws) -> Slab, labels
    //          -> Site (site metres; tiles are children)
    // The Site scale is uniform horizontally; heights are multiplied by
    // VerticalExaggeration so relief reads at tabletop size.
    public sealed class TabletopModel : MonoBehaviour
    {
        /// <summary>Current model width in metres; visitors can resize it within <see cref="MinWidth"/>..<see cref="MaxWidth"/>.</summary>
        public float modelWidth = .525f;
        public const float MinWidth = .15f, MaxWidth = 1f;
        /// <summary>Table-top height limits, in metres above the tracking floor.</summary>
        public const float MinHeight = -1f, MaxHeight = 2.5f;
        /// <summary>Default table top below the visitor's eyes: about hip height for an adult.</summary>
        public const float DefaultDrop = .65f;
        const float ColumnLength = 1.6f;
        public float tableHeight = .9f;
        public Transform Pivot { get; private set; }
        public Transform SiteRoot { get; private set; }
        /// <summary>World metres per site metre (identical on every axis).</summary>
        public float Scale => baseScale * modelWidth / baseWidth;
        /// <summary>Heights are drawn this many times taller than true scale.</summary>
        public const float VerticalExaggeration = 3;
        /// <summary>World metres per site metre of elevation.</summary>
        public float VerticalScale => Scale * VerticalExaggeration;
        public float Yaw { get; private set; }
        public Vector3 TopCentre => Pivot.position;
        Transform column;
        readonly System.Collections.Generic.List<GameObject> pinLabels = new();
        bool pinLabelsVisible;
        /// <summary>Show or hide all pin text and the secondary pins. Hidden by default.</summary>
        public void SetPinLabelsVisible(bool visible)
        {
            if (visible == pinLabelsVisible) return;
            pinLabelsVisible = visible;
            foreach (var label in pinLabels) label.SetActive(visible);
        }
        float baseWidth, baseScale;
        static Material solidMaterial;

        public void Initialize(SiteManifest manifest)
        {
            // Geometry is built at the starting width; resizing scales the turntable uniformly.
            baseWidth = modelWidth;
            baseScale = modelWidth / manifest.width;
            column = Primitive(PrimitiveType.Cylinder, "Base column", transform, new Color(.16f, .15f, .15f)).transform;
            Pivot = new GameObject("Turntable").transform;
            Pivot.SetParent(transform, false);
            var slab = Primitive(PrimitiveType.Cube, "Slab", Pivot, new Color(.10f, .10f, .11f)).transform;
            slab.localScale = new Vector3(modelWidth + .05f, .03f, modelWidth + .05f);
            slab.localPosition = new Vector3(0, -.016f, 0);
            SiteRoot = new GameObject("Site").transform;
            SiteRoot.SetParent(Pivot, false);
            SiteRoot.localScale = new Vector3(baseScale, baseScale * VerticalExaggeration, baseScale);
            // Lowest valid sample sits on the slab; translation does not alter relief.
            SiteRoot.localPosition = new Vector3(0, -(manifest.elevationMin - manifest.referenceElevation) * baseScale * VerticalExaggeration, 0);
            var amber = new Color(1f, .69f, .32f);
            float rim = modelWidth / 2 + .013f;
            // All four read like a printed map: upright when seen from the south edge.
            EdgeLabel("North", "N", new Vector3(0, .001f, rim), 22, amber);
            EdgeLabel("East", "E", new Vector3(rim, .001f, 0), 22, amber);
            EdgeLabel("West", "W", new Vector3(-rim, .001f, 0), 22, amber);
            if (manifest.isCalibration)
                EdgeLabel("Calibration warning", "SYNTHETIC CALIBRATION SURFACE · NOT MARS", new Vector3(0, .001f, -rim), 15, amber);
            else
                EdgeLabel("South", "S", new Vector3(0, .001f, -rim), 22, amber);
            ScaleBar(manifest, amber, manifest.isCalibration ? 1 : -1);
            SetTableHeight(tableHeight);
        }

        /// <summary>Resize the whole model about the table-top centre; the vertical exaggeration is kept.</summary>
        public void SetWidth(float width)
        {
            modelWidth = Mathf.Clamp(width, MinWidth, MaxWidth);
            Pivot.localScale = Vector3.one * (modelWidth / baseWidth);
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
            tableHeight = Mathf.Clamp(height, MinHeight, MaxHeight);
            Pivot.localPosition = new Vector3(0, tableHeight, 0);
            float thickness = Mathf.Min(.35f, modelWidth * .4f);
            // The height follows the visitor's eyes, not the floor (Quest's floor
            // estimate can be well out), so the column simply runs down out of view.
            column.localScale = new Vector3(thickness, ColumnLength / 2, thickness);
            column.localPosition = new Vector3(0, tableHeight - .03f - ColumnLength / 2, 0);
        }
        /// <summary>
        /// Stand the table at the centre of the play area (the tracking-space origin,
        /// which on Quest is the middle of the boundary), its near edge facing the
        /// visitor. It is fixed to the room, so walking round it or leaving the
        /// boundary never moves it.
        /// </summary>
        public void PlaceAtPlayAreaCentre(Transform trackingSpace, Vector3 eye, float heightAdjustment)
        {
            Vector3 centre = trackingSpace.position;
            Vector3 towardsTable = Vector3.ProjectOnPlane(centre - eye, trackingSpace.up);
            // A visitor standing at the centre looks across the table instead.
            if (towardsTable.sqrMagnitude < .09f) towardsTable = Vector3.ProjectOnPlane(trackingSpace.forward, trackingSpace.up);
            transform.SetPositionAndRotation(centre, Quaternion.LookRotation(towardsTable.normalized, trackingSpace.up));
            // Relative to the eyes, so a wrong floor estimate cannot put it at chin
            // height; the left stick adds the visitor's own adjustment.
            SetTableHeight(eye.y - centre.y - DefaultDrop + heightAdjustment);
            Debug.Log($"[Jezero] Table placed at play-area centre: eye {eye.y - centre.y:F2} m above tracking floor, table top {tableHeight:F2} m (adjustment {heightAdjustment:+0.00;-0.00} m).");
        }
        /// <summary>
        /// A map pin standing on the surface at a site position (metres east, relative
        /// elevation, metres north). It lives on the turntable, so it rotates and
        /// resizes with the model but is not stretched by the vertical exaggeration.
        /// </summary>
        public Transform AddPin(string name, Vector3 site, Color colour, string label = null, string detail = null, float stemScale = 1, bool onlyWhenRevealed = false)
        {
            var pin = new GameObject(name).transform;
            pin.SetParent(Pivot, false);
            pin.position = SiteRoot.TransformPoint(site);
            // Sized for the default model; resizing scales it with everything else.
            // A taller stem lifts a label clear of a near neighbour's.
            float height = .025f * stemScale * baseWidth / .35f, head = .005f * baseWidth / .35f;
            var stem = Primitive(PrimitiveType.Cylinder, "Stem", pin, colour).transform;
            stem.localScale = new Vector3(head * .25f, height / 2, head * .25f);
            stem.localPosition = new Vector3(0, height / 2, 0);
            var top = Primitive(PrimitiveType.Sphere, "Head", pin, colour).transform;
            top.localScale = Vector3.one * head;
            top.localPosition = new Vector3(0, height, 0);
            if (!string.IsNullOrEmpty(label)) PinLabel(pin, height + head, label, detail, colour);
            if (onlyWhenRevealed)
            {
                // Hidden with the text; only shown while the visitor asks for place names.
                pinLabels.Add(pin.gameObject);
                pin.gameObject.SetActive(pinLabelsVisible);
            }
            return pin;
        }
        void PinLabel(Transform pin, float height, string label, string detail, Color colour)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Canvas));
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 10;
            go.transform.SetParent(pin, false);
            // About 7 mm cap height on the default 0.35 m model, readable from ~60 cm.
            float scale = .00018f * baseWidth / .35f;
            go.transform.localScale = Vector3.one * scale;
            ((RectTransform)go.transform).sizeDelta = new Vector2(900, 140);
            // Bottom edge just above the pin head.
            go.transform.localPosition = new Vector3(0, height + 70 * scale, 0);
            go.AddComponent<Billboard>();
            pinLabels.Add(go);
            go.SetActive(pinLabelsVisible);
            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
            text.transform.SetParent(go.transform, false);
            ((RectTransform)text.transform).sizeDelta = new Vector2(900, 140);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = detail == null ? label : $"{label}\n<size=34>{detail}</size>";
            text.supportRichText = true;
            text.fontSize = 48;
            text.color = colour;
            text.alignment = TextAnchor.LowerCenter;
            text.raycastTarget = false;
            // A dark outline keeps white text legible over bright terrain.
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, .85f);
            outline.effectDistance = new Vector2(2, -2);
        }
        /// <summary>
        /// A dotted route draped over the terrain: flat dots at even spacing along
        /// each polyline (site metres east, north). One mesh, so it costs a single draw.
        /// </summary>
        public void AddDottedRoute(string name, System.Collections.Generic.List<Vector2[]> segments, SurfaceGrid grid, Material material)
        {
            // About 2 mm dots, 4.8 mm apart, on the default model; they resize with it.
            float radius = .001f * baseWidth / .525f / baseScale, spacing = radius * 4.8f;
            const int Sides = 8;
            var vertices = new System.Collections.Generic.List<Vector3>();
            var triangles = new System.Collections.Generic.List<int>();
            foreach (var line in segments)
            {
                float carried = 0;
                for (int i = 1; i < line.Length; i++)
                {
                    Vector2 a = line[i - 1], b = line[i];
                    float length = Vector2.Distance(a, b);
                    for (float along = carried; along < length; along += spacing)
                        AddDot(Vector2.Lerp(a, b, along / length));
                    carried = Mathf.Repeat(carried - length, spacing);
                }
            }
            void AddDot(Vector2 centre)
            {
                // Sit on the highest ground under the dot, so slopes never hide it.
                float top = float.MinValue;
                for (int k = -1; k < Sides; k++)
                {
                    Vector2 p = k < 0 ? centre : centre + radius * new Vector2(Mathf.Cos(k * Mathf.PI * 2 / Sides), Mathf.Sin(k * Mathf.PI * 2 / Sides));
                    if (grid.TrySample(p.x, p.y, false, out float h)) top = Mathf.Max(top, h);
                }
                if (top == float.MinValue) return;
                top += 1.5f;
                int first = vertices.Count;
                vertices.Add(new Vector3(centre.x, top, centre.y));
                for (int k = 0; k < Sides; k++)
                {
                    float angle = k * Mathf.PI * 2 / Sides;
                    vertices.Add(new Vector3(centre.x + radius * Mathf.Cos(angle), top, centre.y + radius * Mathf.Sin(angle)));
                    // Clockwise seen from above, so the dot faces up.
                    triangles.AddRange(new[] { first, first + 1 + (k + 1) % Sides, first + 1 + k });
                }
            }
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var route = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            route.transform.SetParent(SiteRoot, false);
            route.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = route.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Debug.Log($"[Jezero] {name}: {vertices.Count / (Sides + 1)} dots.");
        }
        /// <summary>Close the model's sides from the terrain edge down to the slab, so it reads as a solid block.</summary>
        public void BuildWalls(SurfaceGrid grid, SiteManifest manifest, Material material)
        {
            const int Samples = 512;
            float floor = manifest.elevationMin - manifest.referenceElevation;
            // Just inside the edge, where the height grid is still defined.
            float inset = manifest.spacing * 1.01f, min = manifest.originX + inset, max = manifest.originX + manifest.width - inset;
            var corners = new[] { new Vector2(min, min), new Vector2(max, min), new Vector2(max, max), new Vector2(min, max) };
            var vertices = new System.Collections.Generic.List<Vector3>();
            var triangles = new System.Collections.Generic.List<int>();
            for (int side = 0; side < 4; side++)
            {
                Vector2 from = corners[side], to = corners[(side + 1) % 4];
                int first = vertices.Count;
                for (int i = 0; i <= Samples; i++)
                {
                    Vector2 p = Vector2.Lerp(from, to, i / (float)Samples);
                    float top = grid.TrySample(p.x, p.y, false, out float y) ? y : floor;
                    vertices.Add(new Vector3(p.x, floor, p.y));
                    vertices.Add(new Vector3(p.x, Mathf.Max(top, floor), p.y));
                }
                for (int i = 0; i < Samples; i++)
                {
                    int a = first + 2 * i;
                    // Corners run anticlockwise seen from above, so this faces outwards.
                    triangles.AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 });
                }
            }
            var mesh = new Mesh { name = "Model walls", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var walls = new GameObject("Model walls", typeof(MeshFilter), typeof(MeshRenderer));
            walls.transform.SetParent(SiteRoot, false);
            walls.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = walls.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        /// <summary>Site coordinates (metres east, relative elevation, metres north) of a world point.</summary>
        public Vector3 WorldToSite(Vector3 world) => SiteRoot.InverseTransformPoint(world);
        public Vector3 SiteToWorld(Vector3 site) => SiteRoot.TransformPoint(site);

        /// <summary>Turns a label to face the viewer, staying upright.</summary>
        sealed class Billboard : MonoBehaviour
        {
            void LateUpdate()
            {
                var camera = Camera.main;
                if (camera == null) return;
                Vector3 away = Vector3.ProjectOnPlane(transform.position - camera.transform.position, Vector3.up);
                if (away.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(away, Vector3.up);
            }
        }
        GameObject Primitive(PrimitiveType type, string name, Transform parent, Color colour)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            // Static colliders on a rotating parent would only add physics cost.
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            var renderer = go.GetComponent<Renderer>();
            // In a player, CreatePrimitive assigns the built-in Standard material,
            // which URP draws as pink. The builder saves a URP Lit material for builds.
            if (solidMaterial == null) solidMaterial = Resources.Load<Material>("Jezero/Solid");
            if (solidMaterial != null) renderer.sharedMaterial = solidMaterial;
            renderer.material.color = colour;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
        /// <summary>
        /// A map-style scale bar on the slab rim, in the south-west corner (north-west
        /// for the calibration surface, whose warning fills the south rim). It is built
        /// in turntable space, so resizing the model keeps it true automatically.
        /// </summary>
        void ScaleBar(SiteManifest manifest, Color colour, int side)
        {
            // A round distance near a fifth of the site: 1, 2 or 5 × 10^n metres.
            float target = manifest.width * .2f, step = Mathf.Pow(10, Mathf.Floor(Mathf.Log10(target)));
            float f = target / step, metres = (f < 1.5f ? 1 : f < 3.5f ? 2 : f < 7.5f ? 5 : 10) * step;
            float length = metres * baseScale, left = -modelWidth / 2, z = side * (modelWidth / 2 + .007f);
            const int Segments = 4;
            var bar = new GameObject("Scale bar").transform;
            bar.SetParent(Pivot, false);
            for (int i = 0; i < Segments; i++)
            {
                // Alternating segments, like a surveyor's bar, so quarters can be read off.
                var segment = Primitive(PrimitiveType.Cube, $"Segment {i}", bar, i % 2 == 0 ? colour : new Color(.92f, .92f, .9f)).transform;
                segment.localScale = new Vector3(length / Segments, .001f, .003f);
                segment.localPosition = new Vector3(left + length * (i + .5f) / Segments, 0, z);
            }
            string text = metres >= 1000 ? $"{metres / 1000:0.#} km" : $"{metres:0} m";
            EdgeLabel("Scale bar label", text, new Vector3(left + length / 2, .001f, side * (modelWidth / 2 + .018f)), 12, colour);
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
