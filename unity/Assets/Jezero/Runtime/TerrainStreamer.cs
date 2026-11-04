using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Jezero
{
    // Lives on the tabletop's Site transform, so tiles are positioned in site
    // metres and inherit the model's uniform scale and rotation. Coarse context
    // stays visible everywhere; tiles near the viewer's head (in world metres,
    // so physically leaning in is the zoom) load full-resolution detail.
    public sealed class TerrainStreamer : MonoBehaviour
    {
        public SiteAsset site;
        public Transform viewer;
        /// <summary>Head-to-tile-edge distance, in world metres, inside which detailed tiles load.</summary>
        public float detailRadius = .35f;
        public int mode;
        public int LoadedTiles => detailed.Count;
        public bool IsSettled => started && pending.Count == 0;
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
            StartCoroutine(Cleanup());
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
            return new Vector3(dx, Mathf.Max(dy, 0), dz).magnitude * transform.lossyScale.x;
        }
        void Refresh()
        {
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
            if (Distance(tile) > detailRadius * 1.25f)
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
            detailed[tile.id] = instance;
            coarse[tile.id].gameObject.SetActive(false);
        }
        public void SetMode(int value)
        {
            mode = value;
            foreach (var tile in coarse.Values) tile.SetMode(value);
            foreach (var tile in detailed.Values) tile.GetComponent<TerrainTile>().SetMode(value);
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
