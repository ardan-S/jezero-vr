using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace Jezero.Editor
{
    public static class PrototypeBuilder
    {
        const string Generated = "Assets/Jezero/Generated";
        internal const string ResourceRoot = Generated + "/Resources/Jezero";
        const string ScenePath = "Assets/Jezero/Scenes/Prototype.unity";
        const int CoarseTextureSize = 129;

        [MenuItem("Jezero/Open prototype scene")]
        public static void OpenPrototype()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Debug.Log("[Jezero] Prototype scene opened. Press Play and select the Game tab.");
        }

        [MenuItem("Jezero/Create prototype (import and configure)")]
        public static void CreatePrototype()
        {
            Progress("Configuring project");
            ConfigureProject();
            string folder = ExportFolder();
            if (ImportIsCurrent(folder))
            {
                // A full real-site import takes ~40 minutes; reuse it when nothing changed.
                Progress("Terrain already imported for this export; skipping tile import");
            }
            else
            {
                Progress("Importing terrain");
                Import(folder);
            }
            PrepareBootstrapScene();
        }

        // Resume a completed import checkpoint after a stalled scene-creation
        // operation. This deliberately uses the already imported terrain assets.
        public static void ResumePreparation()
        {
            Progress("Validating imported terrain checkpoint");
            string folder = ExportFolder();
            ValidateChecksums(folder);
            var site = AssetDatabase.LoadAssetAtPath<SiteAsset>(ResourceRoot + "/Site.asset");
            if (site == null || site.provenance == null || site.provenance.text != File.ReadAllText(Path.Combine(folder, "manifest.json")))
                throw new InvalidOperationException("No matching completed terrain import exists; run normal preparation first.");
            _ = new SurfaceGrid(site);
            if (site.tiles == null || site.tiles.Length != site.manifest.tiles.Length ||
                site.tiles.Any(tile => tile.coarse == null || Resources.Load<GameObject>(tile.detailedResource) == null))
                throw new InvalidOperationException("The imported terrain checkpoint is incomplete; run normal preparation first.");
            PrepareBootstrapScene();
        }

        static string ExportFolder()
        {
            string[] args = Environment.GetCommandLineArgs();
            int argument = Array.IndexOf(args, "-terrainExport");
            string folder = argument >= 0 && argument + 1 < args.Length ? args[argument + 1] : null;
            if (folder == null)
            {
                string real = "Assets/Jezero/Import/jezero";
                string calibration = "Assets/Jezero/Import/calibration";
                folder = File.Exists(real + "/manifest.json") ? real : calibration;
            }
            return folder;
        }

        static void PrepareBootstrapScene()
        {
            // The checked-in empty scene boots ExplorerSession through its
            // RuntimeInitializeOnLoadMethod. Do not call NewScene/SaveScene in
            // batch preparation: NewScene asserted and stalled on the laptop.
            Progress("Importing bootstrap scene asset");
            AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceSynchronousImport);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                throw new IOException("Could not import prototype bootstrap scene: " + ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Progress("Saving project assets");
            AssetDatabase.SaveAssets();
            Progress("Prototype prepared");
            Debug.Log("Jezero prototype prepared. Open the Prototype scene and press Play.");
        }

        [Serializable] sealed class PreparationProgress { public string phase, updatedUtc; }
        static void Progress(string phase)
        {
            Debug.Log("[Jezero] " + phase);
            string logs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "logs"));
            Directory.CreateDirectory(logs);
            File.WriteAllText(Path.Combine(logs, "prepare-progress.json"), JsonUtility.ToJson(
                new PreparationProgress { phase = phase, updatedUtc = DateTime.UtcNow.ToString("o") }, true));
        }

        [MenuItem("Jezero/Import terrain export...")]
        public static void ImportFolder()
        {
            string folder = EditorUtility.OpenFolderPanel("Select an exported manifest folder", "", "");
            if (!string.IsNullOrEmpty(folder)) Import(folder);
        }

        public static void Import(string folder)
        {
            if (!File.Exists(Path.Combine(folder, "manifest.json")))
                throw new FileNotFoundException("Generate calibration assets or prepare real rasters first: " + folder);
            var manifest = JsonUtility.FromJson<SiteManifest>(File.ReadAllText(Path.Combine(folder, "manifest.json")));
            if (manifest.schemaVersion != 1 || manifest.layers.Length < 4 || manifest.viewpoints.Length == 0)
                throw new InvalidDataException("Unsupported/incomplete site manifest");
            string[] modes = manifest.layers.Select(layer => layer.id).ToArray();
            if (modes.Any(id => string.IsNullOrEmpty(id) || id.Any(ch => !char.IsLetterOrDigit(ch) && ch != '_')) || modes.Distinct().Count() != modes.Length)
                throw new InvalidDataException("Layer identifiers must be unique simple filenames");
            ValidateChecksums(folder);
            // Only this generated subtree is replaced; source and authored assets stay intact.
            if (AssetDatabase.IsValidFolder(ResourceRoot)) AssetDatabase.DeleteAsset(ResourceRoot);
            Directory.CreateDirectory(ResourceRoot);
            AssetDatabase.Refresh();
            var site = ScriptableObject.CreateInstance<SiteAsset>();
            site.manifest = manifest;
            site.heights = CopyBytes(folder, "heights.bytes");
            site.valid = CopyBytes(folder, "valid.bytes");
            site.landing = CopyBytes(folder, "landing.bytes");
            string provenancePath = ResourceRoot + "/SourceManifest.json";
            File.Copy(Path.Combine(folder, "manifest.json"), provenancePath, true);
            AssetDatabase.ImportAsset(provenancePath);
            site.provenance = AssetDatabase.LoadAssetAtPath<TextAsset>(provenancePath);
            site.pointerMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            site.pointerMaterial.color = new Color(.2f, .85f, .9f);
            AssetDatabase.CreateAsset(site.pointerMaterial, ResourceRoot + "/Pointer.mat");
            EnsureSolidMaterial();
            var skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null && !manifest.isCalibration)
            {
                site.skybox = new Material(skyShader);
                site.skybox.SetColor("_SkyTint", new Color(.64f, .45f, .34f));
                site.skybox.SetColor("_GroundColor", new Color(.35f, .25f, .20f));
                site.skybox.SetFloat("_AtmosphereThickness", .6f);
                AssetDatabase.CreateAsset(site.skybox, ResourceRoot + "/Sky.mat");
            }
            site.legends = new Texture2D[modes.Length];
            site.tiles = new TileAsset[manifest.tiles.Length];
            Directory.CreateDirectory(ResourceRoot + "/Coarse");

            // A headset profile can keep full detail for the central tiles only; the
            // coarse overview always covers the whole site.
            int window = DetailWindow();
            bool[] detailed = manifest.tiles.Select(tile => HasDetail(manifest, tile, window)).ToArray();
            Progress($"Detailed tiles: {detailed.Count(value => value)}/{manifest.tiles.Length}");

            // Phase 1: copy every detailed tile texture, then import them all in one
            // parallel batch. TileTexturePostprocessor applies the final settings on
            // first import, so each PNG is compressed exactly once.
            for (int i = 0; i < manifest.tiles.Length; i++)
            {
                var tile = manifest.tiles[i];
                if (i % 22 == 0) Progress($"Copying tile textures {i + 1}/{manifest.tiles.Length}");
                if (!detailed[i]) continue;
                string target = ResourceRoot + "/Tiles/" + tile.id;
                Directory.CreateDirectory(target);
                foreach (string mode in modes)
                    File.Copy(Path.Combine(folder, tile.id, mode + ".png"), target + "/" + mode + ".png", true);
            }
            Progress($"Importing {manifest.tiles.Length * modes.Length} tile textures in parallel");
            var importMode = EditorSettings.refreshImportMode;
            int workers = EditorUserSettings.desiredImportWorkerCount;
            try
            {
                EditorSettings.refreshImportMode = AssetDatabase.RefreshImportMode.OutOfProcessPerQueue;
                EditorUserSettings.desiredImportWorkerCount = Mathf.Clamp(SystemInfo.processorCount / 2, 1, 12);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
            finally
            {
                EditorSettings.refreshImportMode = importMode;
                EditorUserSettings.desiredImportWorkerCount = workers;
            }

            // Phase 2: meshes, materials and prefabs, batched one tile row at a time.
            const int Batch = 22;
            for (int first = 0; first < manifest.tiles.Length; first += Batch)
            {
                int end = Mathf.Min(first + Batch, manifest.tiles.Length);
                Progress($"Importing tile {end}/{manifest.tiles.Length}: {manifest.tiles[end - 1].id}");
                AssetDatabase.StartAssetEditing();
                try
                {
                    for (int i = first; i < end; i++) BuildTile(folder, manifest.tiles[i], modes, detailed[i]);
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }
            }
            for (int i = 0; i < manifest.tiles.Length; i++)
            {
                var tile = manifest.tiles[i];
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ResourceRoot + "/Coarse/" + tile.id + ".prefab");
                if (prefab == null) throw new IOException("Coarse tile prefab was not imported: " + tile.id);
                site.tiles[i] = new TileAsset { id = tile.id, position = new Vector3(tile.x, 0, tile.z),
                    coarse = prefab, detailedResource = detailed[i] ? "Jezero/Tiles/" + tile.id + "/detail" : "" };
            }
            // Exported exact palette ramps, shared by tiles and the visitor legend.
            for (int index = 2; index < modes.Length; index++)
            {
                string name = modes[index] + "_legend.png";
                string source = Path.Combine(folder, name);
                if (!File.Exists(source)) continue;
                string target = ResourceRoot + "/" + name;
                File.Copy(source, target, true);
                AssetDatabase.ImportAsset(target);
                site.legends[index] = AssetDatabase.LoadAssetAtPath<Texture2D>(target);
            }
            AssetDatabase.CreateAsset(site, ResourceRoot + "/Site.asset");
            AssetDatabase.SaveAssets();
            _ = new SurfaceGrid(site);
            // Written last, outside Assets, so only a complete import is ever reused.
            File.WriteAllText(StampPath, ImportStamp(folder));
            Debug.Log($"Imported {manifest.tiles.Length} tiles; calibration={manifest.isCalibration}");
        }

        // Bump when import settings change (mesh layout, texture size/compression,
        // prefab structure) so existing workspaces re-import automatically.
        const int ImporterVersion = 5;
        static string StampPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "JezeroTerrainImport.stamp"));
        static string ImportStamp(string folder)
        {
            using var digest = System.Security.Cryptography.SHA256.Create();
            byte[] hash = digest.ComputeHash(File.ReadAllBytes(Path.Combine(folder, "checksums.json")));
            return $"importer {ImporterVersion}\nexport {Path.GetFullPath(folder)}\nchecksums {BitConverter.ToString(hash).Replace("-", "")}\ndetail {DetailWindow()}";
        }

        /// <summary>Width, in tiles, of the central square given full detail (-detailTiles N); 0 means every tile.</summary>
        static int DetailWindow()
        {
            string[] args = Environment.GetCommandLineArgs();
            int argument = Array.IndexOf(args, "-detailTiles");
            if (argument < 0) return 0;
            if (argument + 1 >= args.Length || !int.TryParse(args[argument + 1], out int window) || window < 0)
                throw new ArgumentException("-detailTiles needs a non-negative tile count");
            return window;
        }
        static bool HasDetail(SiteManifest manifest, TileInfo tile, int window)
        {
            if (window <= 0) return true;
            int tiles = Mathf.RoundToInt(manifest.width / manifest.tileSize);
            int column = Mathf.RoundToInt((tile.x - manifest.originX) / manifest.tileSize);
            int row = Mathf.RoundToInt((tile.z - manifest.originZ) / manifest.tileSize);
            int first = (tiles - Mathf.Min(window, tiles)) / 2;
            return column >= first && column < first + window && row >= first && row < first + window;
        }

        /// <summary>True when the generated terrain already matches this export and importer version.</summary>
        static bool ImportIsCurrent(string folder)
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-forceTerrainImport") >= 0) return false;
            if (!File.Exists(StampPath) || File.ReadAllText(StampPath) != ImportStamp(folder)) return false;
            var site = AssetDatabase.LoadAssetAtPath<SiteAsset>(ResourceRoot + "/Site.asset");
            return site != null && site.tiles != null && site.tiles.Length == site.manifest.tiles.Length &&
                   site.tiles.All(tile => tile.coarse != null);
        }

        static void ValidateChecksums(string folder)
        {
            // JsonUtility cannot deserialize dictionaries. Parse the flat string map
            // using a strict key/value regex; hashes and exported paths have no escapes.
            string json = File.ReadAllText(Path.Combine(folder, "checksums.json"));
            var matches = System.Text.RegularExpressions.Regex.Matches(json, "\"([^\"\\\\]+)\"\\s*:\\s*\"([0-9a-f]{64})\"");
            if (matches.Count < 4) throw new InvalidDataException("Missing export checksums");
            using var digest = System.Security.Cryptography.SHA256.Create();
            string root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
            foreach (System.Text.RegularExpressions.Match match in matches)
            {
                string path = Path.GetFullPath(Path.Combine(folder, match.Groups[1].Value));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unsafe asset path");
                using var stream = File.OpenRead(path);
                string actual = BitConverter.ToString(digest.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                if (actual != match.Groups[2].Value) throw new InvalidDataException("Corrupt export: " + path);
            }
        }
        // Runs inside AssetDatabase.StartAssetEditing: create assets only, and do not
        // load anything created in the same batch by path.
        static void BuildTile(string folder, TileInfo tile, string[] modes, bool withDetail)
        {
            string source = Path.Combine(folder, tile.id);
            string target = ResourceRoot + "/Tiles/" + tile.id;
            Directory.CreateDirectory(target);
            var materials = new Material[modes.Length];
            var coarseMaterials = new Material[modes.Length];
            int textureWidth = 0;
            for (int m = 0; m < modes.Length; m++)
            {
                if (withDetail)
                {
                    var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(target + "/" + modes[m] + ".png");
                    if (texture == null) throw new IOException($"Tile texture was not imported: {target}/{modes[m]}.png");
                    materials[m] = Material(texture, m, target + "/" + modes[m] + ".mat");
                }
                // Downsample from the exported PNG itself: no readable copy of the
                // compressed texture, and UVs stay in the exported texel space.
                var png = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!png.LoadImage(File.ReadAllBytes(Path.Combine(source, modes[m] + ".png"))))
                    throw new InvalidDataException($"Unreadable tile texture: {source}/{modes[m]}.png");
                textureWidth = png.width;
                // The coarse context is the tabletop overview, so keep useful resolution.
                var coarseTexture = Downsample(png, Mathf.Min(png.width, CoarseTextureSize));
                UnityEngine.Object.DestroyImmediate(png);
                AssetDatabase.CreateAsset(coarseTexture, target + "/" + modes[m] + "_coarse.asset");
                coarseMaterials[m] = Material(coarseTexture, m, target + "/" + modes[m] + "_coarse.mat");
            }
            Mesh coarsest = withDetail ? BuildDetail(source, target, tile, materials)
                // Coarse-only tile: the context mesh is the only geometry needed.
                : MeshCodec.Read(File.ReadAllBytes(Path.Combine(source, $"lod_{tile.lodSteps[^1]}.jmesh")));
            var coarseMesh = UnityEngine.Object.Instantiate(coarsest);
            if (!withDetail) UnityEngine.Object.DestroyImmediate(coarsest);
            coarseMesh.name = "context";
            var uv = coarseMesh.uv;
            int coarseWidth = Mathf.Min(textureWidth, CoarseTextureSize);
            // Re-target texel-centre UVs from the full texture to the coarse one.
            for (int vertex = 0; vertex < uv.Length; vertex++)
                uv[vertex] = ((uv[vertex] * textureWidth - Vector2.one * .5f) / (textureWidth - 1) * (coarseWidth - 1) + Vector2.one * .5f) / coarseWidth;
            coarseMesh.uv = uv;
            AssetDatabase.CreateAsset(coarseMesh, target + "/context.asset");
            var coarse = MeshObject(tile.id + " context", null, coarseMesh, coarseMaterials[0]);
            var coarseComponent = coarse.AddComponent<TerrainTile>();
            coarseComponent.modes = coarseMaterials;
            coarseComponent.surfaces = new[] { coarse.GetComponent<Renderer>() };
            PrefabUtility.SaveAsPrefabAsset(coarse, ResourceRoot + "/Coarse/" + tile.id + ".prefab");
            UnityEngine.Object.DestroyImmediate(coarse);
        }
        /// <summary>Creates the LOD meshes and detail prefab; returns the coarsest LOD mesh.</summary>
        static Mesh BuildDetail(string source, string target, TileInfo tile, Material[] materials)
        {
            var detail = new GameObject(tile.id);
            var component = detail.AddComponent<TerrainTile>();
            component.modes = materials;
            // The finest level only switches in with an eye ~2 cm from a 2.4 cm tile,
            // yet it was ~78% of all mesh data: skip it. The others keep their thresholds.
            int first = FinestLevelsSkipped(tile.lodSteps.Length), last = tile.lodSteps.Length - 1;
            var lods = new LOD[tile.lodSteps.Length - first];
            component.surfaces = new Renderer[lods.Length];
            Mesh coarsest = null;
            for (int level = first; level <= last; level++)
            {
                int step = tile.lodSteps[level];
                // Not readable: no CPU copy is kept and the mesh can use async GPU
                // upload. The coarsest stays readable; the context mesh is copied from it.
                coarsest = ImportMesh(Path.Combine(source, $"lod_{step}.jmesh"), target + $"/lod_{step}.asset", level == last);
                var go = MeshObject($"LOD {step} m", detail.transform, coarsest, materials[0]);
                component.surfaces[level - first] = go.GetComponent<Renderer>();
                lods[level - first] = new LOD(LodThreshold(level, last), new[] { component.surfaces[level - first] });
            }
            var group = detail.AddComponent<LODGroup>();
            group.SetLODs(lods);
            group.RecalculateBounds();
            group.fadeMode = LODFadeMode.None;
            // No collision mesh: the tabletop has no walking or terrain raycasts, and
            // SurfaceGrid answers height queries from the exported grid.
            PrefabUtility.SaveAsPrefabAsset(detail, target + "/detail.prefab");
            UnityEngine.Object.DestroyImmediate(detail);
            return coarsest;
        }

        static TextAsset CopyBytes(string folder, string name)
        {
            string path = ResourceRoot + "/" + name;
            File.Copy(Path.Combine(folder, name), path, true);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<TextAsset>(path);
        }
        static int FinestLevelsSkipped(int levels) => levels > 2 ? 1 : 0;
        static float LodThreshold(int level, int last) => level == last ? .00001f : .6f / Mathf.Pow(2.4f, level);
        static Mesh ImportMesh(string source, string target, bool readable)
        {
            var mesh = MeshCodec.Read(File.ReadAllBytes(source));
            mesh.name = Path.GetFileNameWithoutExtension(source);
            AssetDatabase.CreateAsset(mesh, target);
            if (!readable) SetReadable(mesh, false);
            return mesh;
        }
        static void SetReadable(Mesh mesh, bool readable)
        {
            var serialized = new SerializedObject(mesh);
            var property = serialized.FindProperty("m_IsReadable");
            if (property.boolValue == readable) return;
            property.boolValue = readable;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mesh);
        }

        /// <summary>
        /// Bring an existing import up to importer 5 in minutes instead of a full
        /// re-import: drop each tile's unseen finest level (and delete its mesh) and
        /// make the remaining detailed meshes non-readable. Safe to run twice.
        /// </summary>
        [MenuItem("Jezero/Optimise imported tiles (faster loading)")]
        public static void OptimiseImportedTiles()
        {
            var site = AssetDatabase.LoadAssetAtPath<SiteAsset>(ResourceRoot + "/Site.asset");
            if (site == null) { Debug.LogError("[Jezero] No imported terrain to optimise."); return; }
            PlayerSettings.enableFrameTimingStats = true;
            int changed = 0, index = 0;
            long freed = 0;
            try
            {
                foreach (var tile in site.manifest.tiles)
                {
                    index++;
                    string folder = ResourceRoot + "/Tiles/" + tile.id, path = folder + "/detail.prefab";
                    if (!File.Exists(path)) continue;
                    if (EditorUtility.DisplayCancelableProgressBar("Optimising Jezero tiles", tile.id, index / (float)site.manifest.tiles.Length)) break;
                    int skip = FinestLevelsSkipped(tile.lodSteps.Length);
                    var root = PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        var group = root.GetComponent<LODGroup>();
                        var tileComponent = root.GetComponent<TerrainTile>();
                        var lods = group.GetLODs();
                        if (skip == 0 || lods.Length != tile.lodSteps.Length) continue; // already optimised
                        foreach (var renderer in lods[0].renderers) UnityEngine.Object.DestroyImmediate(renderer.gameObject);
                        var kept = lods.Skip(1).ToArray();
                        group.SetLODs(kept);
                        group.RecalculateBounds();
                        tileComponent.surfaces = tileComponent.surfaces.Skip(1).ToArray();
                        for (int i = 0; i < kept.Length - 1; i++)
                            foreach (var renderer in kept[i].renderers)
                                SetReadable(renderer.GetComponent<MeshFilter>().sharedMesh, false);
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                    }
                    finally { PrefabUtility.UnloadPrefabContents(root); }
                    string finest = folder + $"/lod_{tile.lodSteps[0]}.asset";
                    if (File.Exists(finest)) { freed += new FileInfo(finest).Length; AssetDatabase.DeleteAsset(finest); }
                    changed++;
                }
                AssetDatabase.SaveAssets();
            }
            finally { EditorUtility.ClearProgressBar(); }
            // The workspace now matches what importer 5 builds, so it is not re-imported.
            if (File.Exists(StampPath) && changed > 0)
                File.WriteAllText(StampPath, ImportStamp(ExportFolder()));
            Debug.Log($"[Jezero] Optimised {changed} tiles; freed {freed / 1e9:F1} GB of unseen 2 m meshes.");
        }
        static Material Material(Texture2D texture, int mode, string path)
        {
            var shader = Shader.Find("Jezero/ScientificTerrain");
            if (shader == null) throw new InvalidOperationException("Terrain shader was not imported");
            var material = new Material(shader);
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Scientific", mode >= 2 ? 1 : 0);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
        static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            if (parent != null) go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }
        static Texture2D Downsample(Texture2D texture, int size)
        {
            var small = new Texture2D(size, size, TextureFormat.RGBA32, true);
            // Sample at node positions: coarse texel i and source texel centres share the tile edges.
            float Source(int i, int width) => ((float)i / (size - 1) * (width - 1) + .5f) / width;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    small.SetPixel(x, y, texture.GetPixelBilinear(Source(x, texture.width), Source(y, texture.height)));
            small.wrapMode = TextureWrapMode.Clamp;
            small.Apply(true, true);
            return small;
        }
        static void ConfigureProject()
        {
            Directory.CreateDirectory("Assets/Jezero/Settings");
            AssetDatabase.Refresh();
            PlayerSettings.companyName = "Jezero VR Contributors";
            PlayerSettings.productName = "Jezero VR Prototype";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            // GPU times in the [Jezero perf] log lines.
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "org.jezerovr.prototype");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            // Quest: Vulkan only, ASTC textures (the Android equivalent of the PC's BC7).
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            var playerSettings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            playerSettings.FindProperty("activeInputHandler").intValue = 1;
            playerSettings.ApplyModifiedPropertiesWithoutUndo();
            string rendererPath = "Assets/Jezero/Settings/Renderer.asset";
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, rendererPath);
            }
            string pipelinePath = "Assets/Jezero/Settings/URP.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, pipelinePath);
            }
            pipeline.msaaSampleCount = 4;
            pipeline.supportsHDR = false;
            pipeline.renderScale = 1;
            pipeline.shadowDistance = 0;
            // Without this the settings above were never written to URP.asset.
            EditorUtility.SetDirty(pipeline);
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            ConfigureXR();
        }
        static void ConfigureXR()
        {
            const string path = "Assets/Jezero/Settings/XRSettings.asset";
            var settings = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(path);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(settings, path);
            }
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);
            foreach (var target in new[] { BuildTargetGroup.Standalone, BuildTargetGroup.Android })
            {
                var general = settings.SettingsForBuildTarget(target);
                if (general == null)
                {
                    general = ScriptableObject.CreateInstance<XRGeneralSettings>();
                    AssetDatabase.AddObjectToAsset(general, settings);
                    settings.SetSettingsForBuildTarget(target, general);
                }
                if (general.Manager == null)
                {
                    general.Manager = ScriptableObject.CreateInstance<XRManagerSettings>();
                    AssetDatabase.AddObjectToAsset(general.Manager, settings);
                }
                general.InitManagerOnStart = true;
                if (!XRPackageMetadataStore.AssignLoader(general.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", target))
                    throw new InvalidOperationException("Could not configure the OpenXR loader");
                // A fresh workspace has no feature instances for a platform until
                // they are refreshed (the Editor UI normally does this).
                UnityEditor.XR.OpenXR.Features.FeatureHelpers.RefreshFeatures(target);
                var openXR = OpenXRSettings.GetSettingsForBuildTargetGroup(target);
                if (openXR != null)
                {
                    var touch = openXR.GetFeature<OculusTouchControllerProfile>();
                    if (touch != null) touch.enabled = true;
                    // Quest 3 ships Touch Plus controllers; the Touch profile remains a fallback.
                    var touchPlus = openXR.GetFeature<MetaQuestTouchPlusControllerProfile>();
                    if (touchPlus != null) touchPlus.enabled = true;
                    var simple = openXR.GetFeature<KHRSimpleControllerProfile>();
                    if (simple != null) simple.enabled = true;
                    // Depth lets the runtime reproject (e.g. Link's ASW) a late frame
                    // with correct parallax instead of judder.
                    openXR.depthSubmissionMode = OpenXRSettings.DepthSubmissionMode.Depth24Bit;
                    if (target == BuildTargetGroup.Android)
                    {
                        // Standalone Quest: the Meta feature writes the VR launcher manifest
                        // entries; single-pass instanced draws both eyes in one pass.
                        var quest = openXR.GetFeature<UnityEngine.XR.OpenXR.Features.MetaQuestSupport.MetaQuestFeature>();
                        if (quest == null) throw new InvalidOperationException("The OpenXR Meta Quest feature is missing");
                        quest.enabled = true;
                        openXR.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
                    }
                    EditorUtility.SetDirty(openXR);
                }
                EditorUtility.SetDirty(general);
                EditorUtility.SetDirty(general.Manager);
            }
            EditorUtility.SetDirty(settings);
        }
        public static void BuildWindows()
        {
            // Release build: the event runs this, and development builds are slower.
            Build(BuildTarget.StandaloneWindows64, "../builds/Windows/JezeroVR.exe", BuildOptions.None);
        }
        public static void BuildAndroid()
        {
            // Release build: the headset build is also the frame-rate benchmark.
            Build(BuildTarget.Android, "../builds/Android/JezeroVR.apk", BuildOptions.None);
        }
        /// <summary>URP Lit material for the table's primitives. Players otherwise get the
        /// built-in Standard material, which URP renders pink.</summary>
        static void EnsureSolidMaterial()
        {
            const string path = ResourceRoot + "/Solid.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit shader not found");
            Directory.CreateDirectory(ResourceRoot);
            AssetDatabase.CreateAsset(new Material(shader) { name = "Solid" }, path);
            AssetDatabase.SaveAssets();
        }
        static void Build(BuildTarget target, string location, BuildOptions options = BuildOptions.Development)
        {
            EnsureSolidMaterial();
            Directory.CreateDirectory(Path.GetDirectoryName(location));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ScenePath },
                target = target, locationPathName = location, options = options });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Prototype build failed: " + report.summary.result);
        }
    }

    /// <summary>Final tile texture settings, applied on first import so each PNG is compressed once.</summary>
    public sealed class TileTexturePostprocessor : AssetPostprocessor
    {
        public override uint GetVersion() => 1;
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(PrototypeBuilder.ResourceRoot + "/Tiles/", StringComparison.Ordinal)) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true; // PNGs contain display colours, not numeric scientific values.
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.isReadable = false;
            // Tethered PC target: BC7 is near-lossless for imagery and palettes and 4x smaller.
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.maxTextureSize = 4096;
        }
    }
}