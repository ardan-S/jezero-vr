using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Jezero.Tests
{
    public class SurfaceTests
    {
        [Test]
        public void MeshCodecRejectsTruncatedHeader()
        {
            Assert.Throws<InvalidDataException>(() => MeshCodec.Read(new byte[4]));
        }
        [Test]
        public void MeshCodecRejectsOutOfBoundsIndex()
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(0x534D5A4Au); writer.Write(1u); writer.Write(1u); writer.Write(3u);
            for (int i = 0; i < 8; i++) writer.Write(0f);
            writer.Write(0u); writer.Write(0u); writer.Write(1u);
            Assert.Throws<InvalidDataException>(() => MeshCodec.Read(stream.ToArray()));
        }
        [Test]
        public void SurfaceGridUsesEastNorthMetresAndRejectsUnsupportedFootprints()
        {
            var site = ScriptableObject.CreateInstance<SiteAsset>();
            site.manifest = new SiteManifest { schemaVersion = 1, gridSize = 2, spacing = 1, originX = -1, originZ = -1 };
            byte[] bytes = new byte[16];
            Buffer.BlockCopy(new float[] { 0, 2, 4, 6 }, 0, bytes, 0, 16);
            site.heights = Bytes(bytes);
            site.valid = Bytes(new byte[] { 1, 1, 1, 1 });
            site.landing = Bytes(new byte[] { 1, 1, 1, 0 });
            var grid = new SurfaceGrid(site);
            Assert.IsTrue(grid.TrySample(-.5f, -.5f, false, out float height));
            Assert.AreEqual(3, height);
            Assert.IsFalse(grid.TrySample(-.5f, -.5f, true, out _));
            Assert.IsFalse(grid.TrySample(0, 0, false, out _));
            UnityEngine.Object.DestroyImmediate(site.heights);
            UnityEngine.Object.DestroyImmediate(site.valid);
            UnityEngine.Object.DestroyImmediate(site.landing);
            UnityEngine.Object.DestroyImmediate(site);
        }
        static TextAsset Bytes(byte[] value)
        {
            // Preserve arbitrary bytes through an actual .bytes import.
            string path = "Assets/Jezero/Generated/test_" + Guid.NewGuid().ToString("N") + ".bytes";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, value);
            UnityEditor.AssetDatabase.ImportAsset(path, UnityEditor.ImportAssetOptions.ForceSynchronousImport);
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            var copy = UnityEngine.Object.Instantiate(asset);
            UnityEditor.AssetDatabase.DeleteAsset(path);
            return copy;
        }
        [Test]
        public void ImportedSiteHasFourLayersAndSafeViewpoints()
        {
            var site = Resources.Load<SiteAsset>("Jezero/Site");
            Assert.IsNotNull(site, "Run Jezero > Create prototype first");
            Assert.GreaterOrEqual(site.manifest.layers.Length, 4);
            var grid = new SurfaceGrid(site);
            foreach (var viewpoint in site.manifest.viewpoints)
            {
                Assert.IsTrue(grid.TrySample(viewpoint.x, viewpoint.z, true, out var height), viewpoint.name);
                Assert.AreEqual(viewpoint.y, height, .001f);
            }
            Assert.IsTrue(site.tiles.Any(tile => !string.IsNullOrEmpty(tile.detailedResource)), "No detailed tiles");
            foreach (var tile in site.tiles)
            {
                Assert.IsNotNull(tile.coarse, tile.id);
                Assert.IsNull(tile.coarse.GetComponent<Collider>());
                // A headset import may keep only the overview for outer tiles.
                if (string.IsNullOrEmpty(tile.detailedResource)) continue;
                var detail = Resources.Load<GameObject>(tile.detailedResource);
                Assert.IsNotNull(detail);
                Assert.IsNull(detail.GetComponentInChildren<Collider>(), "The tabletop needs no terrain colliders");
                Assert.AreEqual(site.manifest.layers.Length, detail.GetComponent<TerrainTile>().modes.Length);
            }
            // Import settings come from TileTexturePostprocessor on first import.
            var firstDetailed = site.tiles.First(tile => !string.IsNullOrEmpty(tile.detailedResource));
            var first = Resources.Load<GameObject>(firstDetailed.detailedResource).GetComponent<TerrainTile>();
            // BC7 on the PC; ASTC 4x4 (same 8 bits per pixel) in an Android workspace.
            var expected = UnityEditor.EditorUserBuildSettings.activeBuildTarget == UnityEditor.BuildTarget.Android
                ? TextureFormat.ASTC_4x4 : TextureFormat.BC7;
            foreach (var material in first.modes)
            {
                var texture = (Texture2D)material.GetTexture("_BaseMap");
                Assert.AreEqual(expected, texture.format, texture.name);
                Assert.Greater(texture.mipmapCount, 1, texture.name);
                Assert.IsFalse(texture.isReadable, texture.name);
            }
            var coarse = site.tiles[0].coarse.GetComponent<TerrainTile>().modes[0].GetTexture("_BaseMap");
            Assert.LessOrEqual(coarse.width, 129);
        }
    }
}
