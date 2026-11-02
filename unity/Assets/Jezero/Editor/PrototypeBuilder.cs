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
        const string ResourceRoot = Generated + "/Resources/Jezero";
        const string ScenePath = "Assets/Jezero/Scenes/Prototype.unity";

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
            Progress("Importing terrain");
            Import(folder);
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
            for (int i = 0; i < manifest.tiles.Length; i++)
            {
                var tile = manifest.tiles[i];
                Progress($"Importing tile {i + 1}/{manifest.tiles.Length}: {tile.id}");
                string source = Path.Combine(folder, tile.id);
                string target = ResourceRoot + "/Tiles/" + tile.id;
                Directory.CreateDirectory(target);
                AssetDatabase.Refresh();
                var materials = new Material[modes.Length];
                var coarseMaterials = new Material[modes.Length];
                int textureWidth = 0;
                for (int m = 0; m < modes.Length; m++)
                {
                    string texturePath = target + "/" + modes[m] + ".png";
                    File.Copy(Path.Combine(source, modes[m] + ".png"), texturePath, true);
                    AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
                    var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
                    importer.textureType = TextureImporterType.Default;
                    importer.sRGBTexture = true; // PNGs contain display colours, not numeric scientific values.
                    importer.mipmapEnabled = true;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.isReadable = true;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.maxTextureSize = 4096;
                    importer.SaveAndReimport();
                    var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                    textureWidth = texture.width;
                    var coarseTexture = Downsample(texture, 33);
                    AssetDatabase.CreateAsset(coarseTexture, target + "/" + modes[m] + "_coarse.asset");
                    materials[m] = Material(texture, m, target + "/" + modes[m] + ".mat");
                    coarseMaterials[m] = Material(coarseTexture, m, target + "/" + modes[m] + "_coarse.mat");
                    importer.isReadable = false;
                    // Preserve palette values; optical compression is a later device benchmark.
                    importer.SaveAndReimport();
                }
                var detail = new GameObject(tile.id);
                var component = detail.AddComponent<TerrainTile>();
                component.modes = materials;
                var lods = new LOD[tile.lodSteps.Length];
                component.surfaces = new Renderer[lods.Length];
                for (int level = 0; level < lods.Length; level++)
                {
                    int step = tile.lodSteps[level];
                    Mesh mesh = ImportMesh(Path.Combine(source, $"lod_{step}.jmesh"), target + $"/lod_{step}.asset");
                    var go = MeshObject($"LOD {step} m", detail.transform, mesh, materials[0]);
                    component.surfaces[level] = go.GetComponent<Renderer>();
                    lods[level] = new LOD(level == lods.Length - 1 ? .00001f : .6f / Mathf.Pow(2.4f, level), new[] { component.surfaces[level] });
                }
                var group = detail.AddComponent<LODGroup>();
                group.SetLODs(lods);
                group.RecalculateBounds();
                group.fadeMode = LODFadeMode.None;
                var collider = new GameObject("Measured surface collider");
                collider.layer = 6;
                collider.transform.SetParent(detail.transform, false);
                collider.AddComponent<MeshCollider>().sharedMesh = ImportMesh(Path.Combine(source, "collision.jmesh"), target + "/collision.asset");
                string prefabPath = target + "/detail.prefab";
                PrefabUtility.SaveAsPrefabAsset(detail, prefabPath);
                UnityEngine.Object.DestroyImmediate(detail);
                string coarsePath = ResourceRoot + "/Coarse/" + tile.id + ".prefab";
                Directory.CreateDirectory(Path.GetDirectoryName(coarsePath));
                AssetDatabase.Refresh();
                var coarseMesh = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<Mesh>(target + $"/lod_{tile.lodSteps.Last()}.asset"));
                var uv = coarseMesh.uv;
                for (int vertex = 0; vertex < uv.Length; vertex++)
                    uv[vertex] = ((uv[vertex] * textureWidth - Vector2.one * .5f) / (textureWidth - 1) * 32 + Vector2.one * .5f) / 33;
                coarseMesh.uv = uv;
                AssetDatabase.CreateAsset(coarseMesh, target + "/context.asset");
                var coarse = MeshObject(tile.id + " context", null, coarseMesh, coarseMaterials[0]);
                var coarseComponent = coarse.AddComponent<TerrainTile>();
                coarseComponent.modes = coarseMaterials;
                coarseComponent.surfaces = new[] { coarse.GetComponent<Renderer>() };
                var prefab = PrefabUtility.SaveAsPrefabAsset(coarse, coarsePath);
                UnityEngine.Object.DestroyImmediate(coarse);
                site.tiles[i] = new TileAsset { id = tile.id, position = new Vector3(tile.x, 0, tile.z),
                    coarse = prefab, detailedResource = "Jezero/Tiles/" + tile.id + "/detail" };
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
            Debug.Log($"Imported {manifest.tiles.Length} tiles; calibration={manifest.isCalibration}");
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
        static TextAsset CopyBytes(string folder, string name)
        {
            string path = ResourceRoot + "/" + name;
            File.Copy(Path.Combine(folder, name), path, true);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<TextAsset>(path);
        }
        static Mesh ImportMesh(string source, string target)
        {
            var mesh = MeshCodec.Read(File.ReadAllBytes(source));
            mesh.name = Path.GetFileNameWithoutExtension(source);
            AssetDatabase.CreateAsset(mesh, target);
            return mesh;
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
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    small.SetPixel(x, y, texture.GetPixelBilinear((float)x / (size - 1), (float)y / (size - 1)));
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
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "org.jezerovr.prototype");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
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
                var openXR = OpenXRSettings.GetSettingsForBuildTargetGroup(target);
                if (openXR != null)
                {
                    var touch = openXR.GetFeature<OculusTouchControllerProfile>();
                    if (touch != null) touch.enabled = true;
                    var simple = openXR.GetFeature<KHRSimpleControllerProfile>();
                    if (simple != null) simple.enabled = true;
                    EditorUtility.SetDirty(openXR);
                }
                EditorUtility.SetDirty(general);
                EditorUtility.SetDirty(general.Manager);
            }
            EditorUtility.SetDirty(settings);
        }
        public static void BuildWindows()
        {
            Build(BuildTarget.StandaloneWindows64, "../builds/Windows/JezeroVR.exe");
        }
        public static void BuildAndroid()
        {
            Build(BuildTarget.Android, "../builds/Android/JezeroVR.apk");
        }
        static void Build(BuildTarget target, string location)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(location));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ScenePath },
                target = target, locationPathName = location, options = BuildOptions.Development });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Prototype build failed: " + report.summary.result);
        }
    }
}
