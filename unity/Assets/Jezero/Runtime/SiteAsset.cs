using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jezero
{
    [Serializable] public class LayerInfo { public string id, title, legend; }
    [Serializable] public class Viewpoint
    {
        public string name, description;
        public float x, y, z, yaw;
        public Vector3 Position => new Vector3(x, y, z);
    }
    [Serializable] public class TileInfo
    {
        public string id;
        public float x, z;
        public int[] lodSteps;
    }
    [Serializable] public class SiteManifest
    {
        public int schemaVersion, gridSize;
        public string name, warning, verticalReference, credits;
        public bool isCalibration;
        public float spacing, tileSize, width, originX, originZ, referenceElevation;
        public float elevationMin, elevationMax, maxTeleportSlope, landingClearance;
        public LayerInfo[] layers;
        public Viewpoint[] viewpoints;
        public TileInfo[] tiles;
    }
    [Serializable] public class TileAsset
    {
        public string id, detailedResource;
        public Vector3 position;
        public GameObject coarse;
    }
    public sealed class SiteAsset : ScriptableObject
    {
        public SiteManifest manifest;
        public TextAsset heights, valid, landing;
        public TextAsset provenance;
        public Material pointerMaterial, skybox;
        public TileAsset[] tiles;
        public Texture2D[] legends;
    }

    // Shared by the Editor importer and format tests. This never reads GeoTIFFs.
    public static class MeshCodec
    {
        public static Mesh Read(byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes));
            if (bytes.Length < 16 || reader.ReadUInt32() != 0x534D5A4A || reader.ReadUInt32() != 1)
                throw new InvalidDataException("Expected a JZMS v1 mesh");
            uint nv = reader.ReadUInt32(), ni = reader.ReadUInt32();
            if (nv > 2000000 || ni > 12000000 || ni % 3 != 0 || bytes.LongLength != 16L + 32L * nv + 4L * ni)
                throw new InvalidDataException("Mesh exceeds budget or has an invalid length");
            var vertices = new Vector3[(int)nv];
            var normals = new Vector3[(int)nv];
            var uv = new Vector2[(int)nv];
            for (int i = 0; i < nv; i++)
            {
                vertices[i] = new Vector3(Number(reader), Number(reader), Number(reader));
                normals[i] = new Vector3(Number(reader), Number(reader), Number(reader));
                uv[i] = new Vector2(Number(reader), Number(reader));
            }
            var indices = new int[(int)ni];
            for (int i = 0; i < ni; i++)
            {
                uint value = reader.ReadUInt32();
                if (value >= nv) throw new InvalidDataException("Index outside mesh vertex range");
                indices[i] = (int)value;
            }
            var mesh = new Mesh { indexFormat = nv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }
        static float Number(BinaryReader reader)
        {
            float value = reader.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException("Non-finite mesh component");
            return value;
        }
    }

    public sealed class SurfaceGrid
    {
        readonly SiteManifest site;
        readonly float[] height;
        readonly byte[] valid, landing;
        public SurfaceGrid(SiteAsset asset)
        {
            site = asset.manifest;
            int length = checked(site.gridSize * site.gridSize);
            if (site.schemaVersion != 1 || site.spacing <= 0 || asset.heights.bytes.Length != length * 4 ||
                asset.valid.bytes.Length != length || asset.landing.bytes.Length != length)
                throw new InvalidDataException("Invalid terrain grid schema/dimensions");
            height = new float[length];
            using var reader = new BinaryReader(new MemoryStream(asset.heights.bytes));
            for (int i = 0; i < length; i++) height[i] = reader.ReadSingle();
            valid = asset.valid.bytes;
            landing = asset.landing.bytes;
        }
        public bool TrySample(float x, float z, bool requireLanding, out float y)
        {
            y = 0;
            float c = (x - site.originX) / site.spacing, r = (z - site.originZ) / site.spacing;
            int col = Mathf.FloorToInt(c), row = Mathf.FloorToInt(r), n = site.gridSize;
            if (row < 0 || col < 0 || row >= n - 1 || col >= n - 1) return false;
            int a = row * n + col;
            // No per-call array: this runs thousands of times at startup and every desktop frame.
            if (!Usable(a, requireLanding) || !Usable(a + 1, requireLanding) || !Usable(a + n, requireLanding) || !Usable(a + n + 1, requireLanding))
                return false;
            y = Mathf.Lerp(Mathf.Lerp(height[a], height[a + 1], c - col),
                           Mathf.Lerp(height[a + n], height[a + n + 1], c - col), r - row);
            return !float.IsNaN(y) && !float.IsInfinity(y);
        }
        bool Usable(int index, bool requireLanding) => valid[index] != 0 && (!requireLanding || landing[index] != 0);
    }
}
