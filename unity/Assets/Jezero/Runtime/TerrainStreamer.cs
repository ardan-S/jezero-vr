using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Jezero
{
    // Lives on the tabletop's Site transform, so tiles are positioned in site
    // metres and inherit the model's uniform scale and rotation. Coarse context
    // stays visible everywhere. On the PC every detailed tile is loaded once at
    // startup and its LODGroup picks the detail, so moving around never loads or
    // unloads anything. On memory-limited platforms (and in batch tests) tiles
    // near the viewer's head stream in and out instead.
    public sealed class TerrainStreamer : MonoBehaviour
    {
        public SiteAsset site;
        public Transform viewer;
        /// <summary>Head-to-tile-edge distance, in world metres, inside which detailed tiles load.</summary>
        public float detailRadius = .35f;
        public int mode;
        /// <summary>Load every detailed tile once instead of streaming by distance.</summary>
        public bool preloadAll;
        public int LoadedTiles => detailed.Count;
        public bool IsSettled => started && pending.Count == 0 && (!preloadAll || preloaded);
        bool preloaded;
        /// <summary>True while the startup preload is still running (the model is hidden meanwhile).</summary>
        public bool IsPreloading => preloadAll && !preloaded;
        const int ConcurrentLoads = 6;
        float preloadStarted;
        int uploadSlice, uploadBuffer;
        readonly Dictionary<string, GameObject> detailed = new();
        readonly Dictionary<string, TerrainTile> coarse = new();
        readonly HashSet<string> pending = new();
        float nextRefresh;
        bool needsCleanup, started;

        public void Initialize(SiteAsset asset, Transform head)
        {
            site = asset;
            viewer = head;
            foreach (var tile in site.tiles)
            {
                var go = Instantiate(tile.coarse, transform, false);
                go.transform.localPosition = tile.position;
                coarse[tile.id] = go.GetComponent<TerrainTile>();
            }
            preloadAll = !Application.isMobilePlatform && !Application.isBatchMode;
            if (preloadAll)
            {
                preloadStarted = Time.realtimeSinceStartup;
                // Only the panel is drawn while preloading, so give GPU uploads a
                // larger slice of each frame, but keep main-thread integration modest
                // (Unity's default allows 10 ms a frame, most of the 13.9 ms budget).
                uploadSlice = QualitySettings.asyncUploadTimeSlice;
                uploadBuffer = QualitySettings.asyncUploadBufferSize;
                QualitySettings.asyncUploadTimeSlice = 5;
                QualitySettings.asyncUploadBufferSize = 128;
                Application.backgroundLoadingPriority = ThreadPriority.BelowNormal;
                StartCoroutine(Preload());
            }
            StartCoroutine(Cleanup());
        }
        IEnumerator Preload()
        {
            // The model is hidden while this runs, so load several tiles at once to
            // keep the hidden phase short.
            foreach (var tile in site.tiles)
            {
                if (string.IsNullOrEmpty(tile.detailedResource) || detailed.ContainsKey(tile.id)) continue;
                StartCoroutine(Load(tile));
                while (pending.Count >= ConcurrentLoads) yield return null;
            }
            while (pending.Count > 0) yield return null;
            QualitySettings.asyncUploadTimeSlice = uploadSlice;
            QualitySettings.asyncUploadBufferSize = uploadBuffer;
            preloaded = true;
            Debug.Log($"[Jezero] Preloaded {detailed.Count} detailed tiles in {Time.realtimeSinceStartup - preloadStarted:F0} s.");
        }
        void Update()
        {
            if (site == null || viewer == null || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .25f;
            Refresh();
            started = true;
        }
        float Distance(TileAsset tile)
        {
            // Distance from the head to the tile's horizontal footprint, in world metres.
            float size = site.manifest.tileSize;
            Vector3 head = transform.InverseTransformPoint(viewer.position);
            float dx = Mathf.Max(tile.position.x - head.x, 0, head.x - (tile.position.x + size));
            float dz = Mathf.Max(tile.position.z - head.z, 0, head.z - (tile.position.z + size));
            float dy = head.y - (site.manifest.elevationMax - site.manifest.referenceElevation);
            // Horizontal and vertical site metres map to different world lengths
            // when relief is exaggerated.
            Vector3 scale = transform.lossyScale;
            return new Vector3(dx * scale.x, Mathf.Max(dy, 0) * scale.y, dz * scale.z).magnitude;
        }
        void Refresh()
        {
            if (preloadAll) return;
            float release = detailRadius * 1.25f;
            foreach (var tile in site.tiles)
            {
                // Lighter (headset) imports keep only the overview for outer tiles.
                if (string.IsNullOrEmpty(tile.detailedResource)) continue;
                float distance = Distance(tile);
                if (distance < detailRadius && !detailed.ContainsKey(tile.id) && !pending.Contains(tile.id))
                    StartCoroutine(Load(tile));
                else if (distance > release && detailed.TryGetValue(tile.id, out var go))
                {
                    coarse[tile.id].gameObject.SetActive(true);
                    Destroy(go);
                    detailed.Remove(tile.id);
                    needsCleanup = true;
                }
            }
        }
        IEnumerator Load(TileAsset tile)
        {
            pending.Add(tile.id);
            var request = Resources.LoadAsync<GameObject>(tile.detailedResource);
            yield return request;
            pending.Remove(tile.id);
            if (request.asset == null)
            {
                Debug.LogError($"Missing detailed terrain asset: {tile.detailedResource}");
                yield break;
            }
            if (!preloadAll && Distance(tile) > detailRadius * 1.25f)
            {
                needsCleanup = true;
                yield break;
            }
            var instance = Instantiate((GameObject)request.asset, transform, false);
            instance.transform.localPosition = tile.position;
            // Walking colliders are not used on the tabletop; static colliders
            // under a rotating parent would only add physics cost.
            foreach (var collider in instance.GetComponentsInChildren<Collider>()) collider.enabled = false;
            instance.GetComponent<TerrainTile>().SetMode(mode);
            // No dithered cross-fade between detail levels: its moving dot pattern
            // shimmers in a headset. The levels share one height field, so the
            // switch itself is barely visible at the distances where it happens.
            detailed[tile.id] = instance;
            coarse[tile.id].gameObject.SetActive(false);
        }
        public void SetMode(int value)
        {
            mode = value;
            foreach (var tile in coarse.Values) tile.SetMode(value);
            foreach (var tile in detailed.Values) tile.GetComponent<TerrainTile>().SetMode(value);
            // Diagnostic: report any visible terrain piece that did not switch view,
            // e.g. a tile left over outside the bookkeeping or a renderer missing from
            // its tile's surface list. Runs only on a view change, so it costs nothing per frame.
            int stuck = 0;
            foreach (var renderer in GetComponentsInChildren<Renderer>())
            {
                var tile = renderer.GetComponentInParent<TerrainTile>();
                if (tile == null || tile.modes == null || value >= tile.modes.Length || renderer.sharedMaterial == tile.modes[value]) continue;
                bool tracked = detailed.ContainsValue(tile.gameObject) || coarse.ContainsValue(tile);
                if (stuck++ < 10)
                    Debug.LogWarning($"[Jezero] {tile.name}/{renderer.name} did not switch to view {value} (showing {renderer.sharedMaterial?.name}; tracked {tracked}).");
            }
            if (stuck > 0) Debug.LogWarning($"[Jezero] {stuck} terrain pieces did not switch view.");
        }
        IEnumerator Cleanup()
        {
            while (true)
            {
                yield return new WaitForSecondsRealtime(5);
                if (needsCleanup && pending.Count == 0)
                {
                    needsCleanup = false;
                    yield return Resources.UnloadUnusedAssets();
                }
            }
        }
    }
}
