using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Jezero
{
    // Coarse context remains visible. Only a bounded neighbourhood loads fine
    // geometry, colliders and full-resolution textures. Destinations preload.
    public sealed class TerrainStreamer : MonoBehaviour
    {
        public SiteAsset site;
        public Transform viewer;
        public float detailedRadius = 150;
        public int mode;
        public int LoadedTiles => detailed.Count;
        readonly Dictionary<string, GameObject> detailed = new();
        readonly Dictionary<string, TerrainTile> coarse = new();
        readonly HashSet<string> pending = new();
        Vector3 focus;
        bool pinFocus;
        int generation;
        float nextRefresh;
        bool needsCleanup;

        public void Initialize(SiteAsset asset, Transform cameraTransform)
        {
            site = asset;
            viewer = cameraTransform;
            foreach (var tile in site.tiles)
            {
                var go = Instantiate(tile.coarse, tile.position, Quaternion.identity, transform);
                coarse[tile.id] = go.GetComponent<TerrainTile>();
            }
            StartCoroutine(Cleanup());
        }
        void Update()
        {
            if (site == null || viewer == null || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .4f;
            if (!pinFocus) focus = viewer.position;
            Refresh();
        }
        float Distance(TileAsset tile)
        {
            float half = site.manifest.tileSize / 2;
            var centre = tile.position + new Vector3(half, 0, half);
            return Vector2.Distance(new Vector2(centre.x, centre.z), new Vector2(focus.x, focus.z));
        }
        void Refresh()
        {
            foreach (var tile in site.tiles)
            {
                float distance = Distance(tile);
                if (distance < detailedRadius && !detailed.ContainsKey(tile.id) && !pending.Contains(tile.id))
                    StartCoroutine(Load(tile, generation));
                else if (distance > detailedRadius + site.manifest.tileSize && detailed.TryGetValue(tile.id, out var go))
                {
                    coarse[tile.id].gameObject.SetActive(true);
                    Destroy(go);
                    detailed.Remove(tile.id);
                    needsCleanup = true;
                }
            }
        }
        IEnumerator Load(TileAsset tile, int requestGeneration)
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
            if (requestGeneration != generation || Distance(tile) > detailedRadius + site.manifest.tileSize)
            {
                needsCleanup = true;
                yield break;
            }
            var instance = Instantiate((GameObject)request.asset, tile.position, Quaternion.identity, transform);
            instance.GetComponent<TerrainTile>().SetMode(mode);
            detailed[tile.id] = instance;
            coarse[tile.id].gameObject.SetActive(false);
            Physics.SyncTransforms();
        }
        public IEnumerator PrepareDestination(Vector3 position)
        {
            generation++;
            focus = position;
            pinFocus = true;
            // Allow a previous batch to finish, then retry under the new generation.
            while (pending.Count > 0) yield return null;
            Refresh();
            while (pending.Count > 0) yield return null;
        }
        public bool HasCollisionAt(Vector3 point)
        {
            return Physics.Raycast(point + Vector3.up * 1000, Vector3.down, out _, 2000, 1 << 6);
        }
        public void ReleaseDestination() { pinFocus = false; }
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
