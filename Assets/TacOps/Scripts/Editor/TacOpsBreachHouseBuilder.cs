using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.AI.Navigation;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using TacOps.AI;
using TacOps.Audio;
using TacOps.Combat;
using TacOps.Contracts;
using TacOps.Destruction;
using TacOps.UI;
using TacOps.VFX;

namespace TacOps.Editor
{
    /// <summary>
    /// Idempotent Phase 10B Editor builder for the sprawling 72m x 72m Multi-Zone 2-Story Tactical Breach Complex
    /// <c>Assets/TacOps/Scenes/BreachHouse.unity</c> ("破坏工坊 / BREACH HOUSE").
    /// - Builds all 19 URP materials from <c>breachhouse_materials_manifest.json</c> (including crystal-clear
    ///   anti-glare <c>Mat_BH_Glass</c> with zero daylight washout).
    /// - Remaps all 17 modular BreachHouse FBXs and saves clean prefabs under <c>Assets/TacOps/Prefabs/BreachHouse/</c>.
    /// - Assembles 4 interconnected zones across 72m x 72m (X: -36..+36, Z: -36..+36):
    ///   Zone 1: Central Expanded 2-Story Breach Warehouse (30m x 24m) with Dual West &amp; East Steel Staircases,
    ///     1F Reception/Boiler/Cargo Hall/Corridors, 2F Panoramic Glass Executive Office, Wide North Catwalk,
    ///     Central Skybridge, Dual West &amp; East Overlook Balconies, and sunlit skylight trusses.
    ///   Zone 2: South Loading Courtyard &amp; Container Alley + Armory Station #1.
    ///   Zone 3: North Generator Yard, Outdoor Elevated Steel Catwalk &amp; Hazard Depot + Armory Station #2.
    ///   Zone 4: West &amp; East Flanking Breach Annexes + Armory Stations #3 &amp; #4.
    /// - Places 25 Soft Walls (15 Drywall + 10 Wood), 10 Kickable Doors, 14 Breakable Glass Panes,
    ///   12 Rocket Propane Tanks, 10 Smoke Fire Extinguishers, 10 Explosive Barrels, 18 Breakable Wood Crates,
    ///   10 Dynamic Desks/Shelves (6 Desks + 4 Shelves), 4 Armory Supply Stations, 20 FFA Spawn Nodes,
    ///   40 CoverPoints, continuous Layer-10 NavMesh (<c>BreachHouse_NavMesh.asset</c>), TacOpsArmoryShop,
    ///   TacOpsWorldDamagePopup, and all 30 Breach WAVs.
    /// - Sets <c>EditorBuildSettings.scenes</c> to <c>[BreachHouse.unity (0), Killhouse_Main.unity (1)]</c>.
    /// Menu: <c>TacOps/Build BreachHouse Scene</c>
    /// </summary>
    public static class TacOpsBreachHouseBuilder
    {
        public const string ScenePath = "Assets/TacOps/Scenes/BreachHouse.unity";
        public const string NavMeshAssetPath = "Assets/TacOps/Scenes/BreachHouse_NavMesh.asset";
        public const string MaterialsFolder = "Assets/TacOps/Materials/BreachHouse";
        public const string PrefabsFolder = "Assets/TacOps/Prefabs/BreachHouse";
        public const string ModelsFolder = "Assets/TacOps/Models/BreachHouse";
        public const string ManifestPath = "Assets/TacOps/Models/BreachHouse/breachhouse_materials_manifest.json";

        private const float SecondFloorY = 3.30f;
        private const float RoofTrussY = 6.60f;
        private const float WindowSillOffsetY = 0.90f;
        private const float CompoundHalfExtent = 36.0f;

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        private static readonly int BumpScaleId = Shader.PropertyToID("_BumpScale");
        private static readonly int MetallicGlossMapId = Shader.PropertyToID("_MetallicGlossMap");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int SmoothnessTextureChannelId = Shader.PropertyToID("_SmoothnessTextureChannel");
        private static readonly int OcclusionMapId = Shader.PropertyToID("_OcclusionMap");
        private static readonly int OcclusionStrengthId = Shader.PropertyToID("_OcclusionStrength");

        private sealed class BreachBuildStats
        {
            public int TexturesConfigured;
            public int MaterialsBuilt;
            public int ModelsRemapped;
            public int PrefabsBuilt;
            public int SoftWallsDrywall;
            public int SoftWallsWood;
            public int DestructibleDoors;
            public int BreakableGlass;
            public int PropaneTanks;
            public int FireExtinguishers;
            public int ExplosiveBarrels;
            public int WoodCrates;
            public int OfficeDesks;
            public int SteelShelves;
            public int ArmoryStations;
            public int EnemySpawns1F;
            public int EnemySpawns2F;
            public int CoverPointsPlaced;
            public int BreachAudioClipsBound;
            public int BreachAudioClipsNull;
            public bool ArmoryShopWired;
            public bool WorldDamagePopupWired;
            public bool NavMeshValid;
            public int NavPathsVerified;
            public int NavPathsTotal;
            public int AudioListeners;
            public int DefaultMaterials;
            public int PinkShaders;
            public int MissingScripts;
            public int HdHighBayLights;
            public int HdTrussesAndDucts;
            public int HdWeatheringDecals;
            public readonly List<string> Notes = new List<string>();
        }

        /// <summary>
        /// Ensures all shared modular BreachHouse destructible, physics-prop, and architecture prefabs
        /// exist under <see cref="PrefabsFolder"/> without rebuilding <c>BreachHouse.unity</c>.
        /// Used by <see cref="TacOpsHarborDepotBuilder"/> so it can run safely in any batchmode order.
        /// </summary>
        public static Dictionary<string, GameObject> EnsureSharedPrefabs()
        {
            (string key, string file)[] expected =
            {
                ("SoftWall_Drywall", "PF_BH_SoftWall_Drywall.prefab"),
                ("SoftWall_Wood",    "PF_BH_SoftWall_Wood.prefab"),
                ("DestructibleDoor", "PF_BH_DestructibleDoor.prefab"),
                ("BreakableGlass",   "PF_BH_BreakableGlass.prefab"),
                ("PropaneTank",      "PF_BH_PropaneTank.prefab"),
                ("FireExtinguisher", "PF_BH_FireExtinguisher.prefab"),
                ("WoodCrate",        "PF_BH_WoodCrate.prefab"),
                ("ExplosiveBarrel",  "PF_BH_ExplosiveBarrel.prefab"),
                ("OfficeDesk",       "PF_BH_OfficeDesk.prefab"),
                ("SteelShelf",       "PF_BH_SteelShelf.prefab"),
                ("Arch_Wall",        "PF_BH_Arch_ConcreteWall_3m.prefab"),
                ("Arch_DoorSlot",    "PF_BH_Arch_ConcreteWall_DoorSlot_3m.prefab"),
                ("Arch_WindowSlot",  "PF_BH_Arch_ConcreteWall_WindowSlot_3m.prefab"),
                ("Arch_Pillar",      "PF_BH_Arch_ConcretePillar.prefab"),
                ("Arch_FloorSlab",   "PF_BH_Arch_FloorSlab_6x6.prefab"),
                ("Arch_Railing",     "PF_BH_Arch_BalconyRailing_3m.prefab"),
                ("Arch_RoofTruss",   "PF_BH_Arch_RoofTruss_Skylight_6x6.prefab"),
                ("Arch_Staircase",   "PF_BH_Arch_Staircase_330.prefab")
            };

            var loaded = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            bool allPresent = true;
            for (int i = 0; i < expected.Length; i++)
            {
                GameObject pf = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsFolder}/{expected[i].file}");
                if (pf == null)
                {
                    allPresent = false;
                    break;
                }
                loaded[expected[i].key] = pf;
            }
            if (allPresent)
            {
                return loaded;
            }

            BreachBuildStats stats = new BreachBuildStats();
            EnsureFolder("Assets/TacOps/Materials");
            EnsureFolder(MaterialsFolder);
            EnsureFolder("Assets/TacOps/Prefabs");
            EnsureFolder(PrefabsFolder);

            Dictionary<string, object> manifest = LoadJsonObject(ManifestPath);
            ConfigureBreachHouseTextures(stats);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Dictionary<string, Material> bhMaterials = BuildBreachHouseMaterials(manifest, stats);
            AssetDatabase.SaveAssets();
            RemapBreachHouseModels(manifest, bhMaterials, stats);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Dictionary<string, GameObject> built = BuildBreachHousePrefabs(bhMaterials, stats);
            AssetDatabase.SaveAssets();
            return built;
        }

        [MenuItem("TacOps/Build BreachHouse Scene")]
        public static void BuildAll()
        {
            string report = BuildAllAndReturnReport();
            Debug.Log(report);
        }

        public static string BuildAllAndReturnReport()
        {
            BreachBuildStats stats = new BreachBuildStats();

            EnsureFolder("Assets/TacOps/Scenes");
            EnsureFolder("Assets/TacOps/Materials");
            EnsureFolder(MaterialsFolder);
            EnsureFolder("Assets/TacOps/Prefabs");
            EnsureFolder(PrefabsFolder);

            Dictionary<string, object> manifest = LoadJsonObject(ManifestPath);

            // 1. Configure BreachHouse Texture Importers (OpenGL Y+ Normal, linear MetallicSmoothness & AO, sRGB Albedo)
            ConfigureBreachHouseTextures(stats);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 2. Build all 19 URP PBR Materials (including anti-glare crystal-clear Mat_BH_Glass)
            Dictionary<string, Material> bhMaterials = BuildBreachHouseMaterials(manifest, stats);
            AssetDatabase.SaveAssets();

            // 3. Remap embedded FBX material slots across all 17 modular BreachHouse FBXs
            RemapBreachHouseModels(manifest, bhMaterials, stats);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 4. Build clean prefabs under Assets/TacOps/Prefabs/BreachHouse/
            Dictionary<string, GameObject> prefabs = BuildBreachHousePrefabs(bhMaterials, stats);
            AssetDatabase.SaveAssets();

            // 4b. Ensure shared Phase 17 HarborDepot materials, 4 container paint variants, decals & FBX remaps
            HarborDepotMaterialLibrary.EnsureMaterialsAndRemapModels(out _, out _, out _, out _, out _);

            // 5. Assemble the 2-Story Indoor/Outdoor BreachHouse.unity scene + Bake Continuous Layer-10 NavMesh
            AssembleBreachHouseScene(bhMaterials, prefabs, stats);

            // 6. Register all built scenes in canonical order [BreachHouse.unity, HarborDepot.unity, Killhouse_Main.unity]
            HarborDepotMaterialLibrary.RegisterAllBuildSettingsScenes(ScenePath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            return FormatReport(stats);
        }

        // =====================================================================
        // 1. Texture Importers & 19 URP PBR Materials
        // =====================================================================

        private static void ConfigureBreachHouseTextures(BreachBuildStats stats)
        {
            const string texRoot = "Assets/TacOps/Textures/BreachHouse";
            if (!AssetDatabase.IsValidFolder(texRoot)) return;

            string[] guids = AssetDatabase.FindAssets("t:Texture", new[] { texRoot });
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer == null) continue;

                    string fileName = Path.GetFileName(path);
                    bool dirty = false;

                    if (fileName.IndexOf("_Normal", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (importer.textureType != TextureImporterType.NormalMap) { importer.textureType = TextureImporterType.NormalMap; dirty = true; }
                        if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                        if (importer.maxTextureSize != 2048) { importer.maxTextureSize = 2048; dirty = true; }
                    }
                    else if (fileName.IndexOf("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fileName.IndexOf("_AO", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                        if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                        if (importer.alphaIsTransparency) { importer.alphaIsTransparency = false; dirty = true; }
                        if (importer.maxTextureSize != 2048) { importer.maxTextureSize = 2048; dirty = true; }
                    }
                    else
                    {
                        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                        if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
                        if (importer.maxTextureSize != 2048) { importer.maxTextureSize = 2048; dirty = true; }
                        bool isGlassAlbedo = fileName.IndexOf("Glass_Albedo", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isGlassAlbedo && !importer.alphaIsTransparency)
                        {
                            importer.alphaIsTransparency = true;
                            dirty = true;
                        }
                    }

                    if (dirty)
                    {
                        importer.SaveAndReimport();
                        stats.TexturesConfigured++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        private static Dictionary<string, Material> BuildBreachHouseMaterials(
            Dictionary<string, object> manifest,
            BreachBuildStats stats)
        {
            var result = new Dictionary<string, Material>(StringComparer.Ordinal);
            var matsDict = GetDict(manifest, "materials");
            if (matsDict == null)
            {
                throw new InvalidOperationException($"Missing 'materials' dictionary in {ManifestPath}");
            }

            foreach (var kvp in matsDict)
            {
                string matName = kvp.Key;
                var spec = kvp.Value as Dictionary<string, object>;
                if (spec == null) continue;

                string shaderName = GetString(spec, "shader", "Universal Render Pipeline/Lit");
                string surface = GetString(spec, "surface", "Opaque");
                bool doubleSided = GetBool(spec, "double_sided", false);
                bool antiGlareGlass = GetBool(spec, "anti_glare_glass", false) ||
                                      string.Equals(matName, "Mat_BH_Glass", StringComparison.Ordinal);
                bool isTransparent = string.Equals(surface, "Transparent", StringComparison.OrdinalIgnoreCase) || antiGlareGlass;

                string matPath = $"{MaterialsFolder}/{matName}.mat";
                Material mat = LoadOrCreateMaterial(matPath, shaderName);

                var textures = GetDict(spec, "textures");
                Texture2D albedo = LoadTex(GetString(textures, "albedo"));
                Texture2D normal = LoadTex(GetString(textures, "normal"));
                Texture2D metalSmooth = LoadTex(GetString(textures, "metallic_smoothness"));
                Texture2D ao = LoadTex(GetString(textures, "ao"));

                Color baseColor = spec.ContainsKey("base_color_rgba")
                    ? GetColor4(spec, "base_color_rgba", Color.white)
                    : ParseHex(GetString(spec, "base_color_hex", "#FFFFFF"), Color.white);
                float metallic = GetFloat(spec, "metallic", metalSmooth != null ? 1f : 0f);
                float smoothness = GetFloat(spec, "smoothness", metalSmooth != null ? 1f : 0.35f);
                float normalScale = GetFloat(spec, "normal_scale", 1f);
                float occStrength = GetFloat(spec, "occlusion_strength", 0.85f);

                if (antiGlareGlass)
                {
                    baseColor = new Color(baseColor.r, baseColor.g, baseColor.b, Mathf.Clamp(baseColor.a, 0.20f, 0.30f));
                    metallic = 0.0f;
                    smoothness = 0.05f;
                }
                else if (string.Equals(matName, "Mat_BH_Drywall", StringComparison.Ordinal))
                {
                    // High-contrast neutral daylight drywall so dark-uniformed bots pop cleanly indoors
                    baseColor = new Color(0.92f, 0.91f, 0.89f, 1f);
                    occStrength = 0.52f;
                }
                else if (string.Equals(matName, "Mat_BH_Concrete", StringComparison.Ordinal))
                {
                    // Brightened interior-readable architectural concrete (energy-conserving <= 1.0, reduced AO crush)
                    baseColor = new Color(1.00f, 1.00f, 1.00f, 1f);
                    smoothness = 0.58f;
                    occStrength = 0.48f;
                }
                else if (string.Equals(matName, "Mat_BH_DarkMetal", StringComparison.Ordinal))
                {
                    baseColor = new Color(1.00f, 1.00f, 1.00f, 1f);
                    occStrength = 0.44f;
                }
                else if (string.Equals(matName, "Mat_BH_StairGrating", StringComparison.Ordinal))
                {
                    baseColor = new Color(0.98f, 0.99f, 1.00f, 1f);
                    occStrength = 0.54f;
                }
                else if (string.Equals(matName, "Mat_BH_GalvSteel", StringComparison.Ordinal))
                {
                    baseColor = new Color(0.98f, 0.99f, 1.00f, 1f);
                    occStrength = 0.56f;
                }
                else if (string.Equals(matName, "Mat_BH_OfficeSteel", StringComparison.Ordinal))
                {
                    baseColor = new Color(1.00f, 1.00f, 1.00f, 1f);
                    occStrength = 0.48f;
                }

                baseColor = new Color(
                    Mathf.Min(baseColor.r, 1.0f),
                    Mathf.Min(baseColor.g, 1.0f),
                    Mathf.Min(baseColor.b, 1.0f),
                    baseColor.a);

                ConfigureUrpLit(
                    mat,
                    albedo,
                    normal,
                    antiGlareGlass ? null : metalSmooth,
                    antiGlareGlass ? null : ao,
                    baseColor,
                    metallic,
                    smoothness,
                    normalScale,
                    occStrength,
                    isTransparent,
                    doubleSided);

                if (antiGlareGlass)
                {
                    ApplyAntiGlareArchitecturalGlassOverrides(mat);
                }

                EditorUtility.SetDirty(mat);
                result[matName] = mat;
                stats.MaterialsBuilt++;
            }

            // Dedicated tiled ground floor concrete material (reuses Mat_BH_Concrete textures with balanced daylight reflectance)
            if (result.TryGetValue("Mat_BH_Concrete", out Material baseConcrete))
            {
                Material groundMat = LoadOrCreateMaterial($"{MaterialsFolder}/Mat_BH_YardConcrete.mat", "Universal Render Pipeline/Lit");
                ConfigureUrpLit(
                    groundMat,
                    baseConcrete.GetTexture(BaseMapId) as Texture2D,
                    baseConcrete.GetTexture(BumpMapId) as Texture2D,
                    baseConcrete.GetTexture(MetallicGlossMapId) as Texture2D,
                    baseConcrete.GetTexture(OcclusionMapId) as Texture2D,
                    new Color(0.94f, 0.95f, 0.97f, 1f),
                    1f,
                    0.68f,
                    1.02f,
                    0.72f,
                    isTransparent: false,
                    doubleSided: false);
                Vector2 yardTiling = new Vector2(36f, 36f);
                groundMat.SetTextureScale(BaseMapId, yardTiling);
                groundMat.SetTextureScale(BumpMapId, yardTiling);
                groundMat.SetTextureScale(MetallicGlossMapId, yardTiling);
                groundMat.SetTextureScale(OcclusionMapId, yardTiling);
                EditorUtility.SetDirty(groundMat);
                result["Mat_BH_YardConcrete"] = groundMat;
            }

            return result;
        }

        private static void ApplyAntiGlareArchitecturalGlassOverrides(Material mat)
        {
            if (mat == null) return;

            // Strictly disable specular highlights, environment/IBL reflections, SSR & PreserveSpecular so daylight windows never glare white!
            if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");

            if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
            mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");

            if (mat.HasProperty("_ScreenSpaceReflections")) mat.SetFloat("_ScreenSpaceReflections", 0f);
            mat.EnableKeyword("_SCREENSPACEREFLECTIONS_OFF");

            if (mat.HasProperty("_ScreenSpaceReflectionsContributeTransparent")) mat.SetFloat("_ScreenSpaceReflectionsContributeTransparent", 0f);
            mat.EnableKeyword("_SCREENSPACEREFLECTIONSCONTRIBUTETRANSPARENT_OFF");

            if (mat.HasProperty("_BlendModePreserveSpecular")) mat.SetFloat("_BlendModePreserveSpecular", 0f);
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f); // Double-sided

            if (mat.HasProperty("_ReceiveShadows")) mat.SetFloat("_ReceiveShadows", 0f);
            mat.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            mat.SetShaderPassEnabled("SHADOWCASTER", false);
            mat.SetShaderPassEnabled("DepthOnly", false);
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        private static void RemapBreachHouseModels(
            Dictionary<string, object> manifest,
            Dictionary<string, Material> materials,
            BreachBuildStats stats)
        {
            var assetsDict = GetDict(manifest, "assets");
            if (assetsDict == null) return;

            foreach (var kvp in assetsDict)
            {
                var spec = kvp.Value as Dictionary<string, object>;
                if (spec == null) continue;

                string fbxPath = GetString(spec, "fbx");
                var slots = GetList(spec, "materials");
                if (string.IsNullOrEmpty(fbxPath) || slots == null) continue;

                ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null)
                {
                    stats.Notes.Add($"WARN: Missing BreachHouse FBX at {fbxPath}");
                    continue;
                }

                bool changed = false;
                var existingMap = importer.GetExternalObjectMap();

                for (int i = 0; i < slots.Count; i++)
                {
                    string slotName = slots[i] as string;
                    if (string.IsNullOrEmpty(slotName) || !materials.TryGetValue(slotName, out Material mat) || mat == null)
                    {
                        continue;
                    }

                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), slotName);
                    if (!existingMap.TryGetValue(id, out UnityEngine.Object currentObj) || currentObj != mat)
                    {
                        importer.AddRemap(id, mat);
                        changed = true;
                    }
                }

                // Also catch any Blender .001 suffixed embedded material identifiers
                UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
                if (subAssets != null)
                {
                    for (int s = 0; s < subAssets.Length; s++)
                    {
                        Material embedded = subAssets[s] as Material;
                        if (embedded == null || string.IsNullOrEmpty(embedded.name)) continue;

                        Material target = ResolveMaterialByName(embedded.name, materials);
                        if (target != null)
                        {
                            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), embedded.name);
                            if (!existingMap.TryGetValue(id, out UnityEngine.Object cur) || cur != target)
                            {
                                importer.AddRemap(id, target);
                                changed = true;
                            }
                        }
                    }
                }

                if (changed)
                {
                    importer.SaveAndReimport();
                    stats.ModelsRemapped++;
                }
            }
        }

        // =====================================================================
        // 2. Modular Prefabs (Destructibles, Physics Props & Layer-10 Architecture)
        // =====================================================================

        private static Dictionary<string, GameObject> BuildBreachHousePrefabs(
            Dictionary<string, Material> bhMaterials,
            BreachBuildStats stats)
        {
            var prefabs = new Dictionary<string, GameObject>(StringComparer.Ordinal);

            // A. Soft Walls (Drywall & Wood)
            prefabs["SoftWall_Drywall"] = BuildSoftWallPrefab(
                $"{ModelsFolder}/Env_SoftWall_Drywall.fbx",
                $"{PrefabsFolder}/PF_BH_SoftWall_Drywall.prefab",
                SoftWallKind.Drywall,
                bhMaterials,
                stats);
            prefabs["SoftWall_Wood"] = BuildSoftWallPrefab(
                $"{ModelsFolder}/Env_SoftWall_Wood.fbx",
                $"{PrefabsFolder}/PF_BH_SoftWall_Wood.prefab",
                SoftWallKind.Wood,
                bhMaterials,
                stats);

            // B. Destructible Hinged Door
            prefabs["DestructibleDoor"] = BuildDestructibleDoorPrefab(
                $"{ModelsFolder}/Env_DestructibleDoor.fbx",
                $"{PrefabsFolder}/PF_BH_DestructibleDoor.prefab",
                bhMaterials,
                stats);

            // C. Breakable Glass
            prefabs["BreakableGlass"] = BuildBreakableGlassPrefab(
                $"{ModelsFolder}/Env_BreakableGlass.fbx",
                $"{PrefabsFolder}/PF_BH_BreakableGlass.prefab",
                bhMaterials,
                stats);

            // D. Interactive Physics Toys (Propane Tank, Fire Extinguisher, Wood Crate, Explosive Barrel, Desk, Steel Shelf)
            prefabs["PropaneTank"] = BuildPropaneTankPrefab(
                $"{ModelsFolder}/Prop_PropaneTank.fbx",
                $"{PrefabsFolder}/PF_BH_PropaneTank.prefab",
                bhMaterials,
                stats);
            prefabs["FireExtinguisher"] = BuildFireExtinguisherPrefab(
                $"{ModelsFolder}/Prop_FireExtinguisher.fbx",
                $"{PrefabsFolder}/PF_BH_FireExtinguisher.prefab",
                bhMaterials,
                stats);
            prefabs["WoodCrate"] = BuildWoodCratePrefab(
                $"{ModelsFolder}/Prop_WoodCrate.fbx",
                $"{PrefabsFolder}/PF_BH_WoodCrate.prefab",
                bhMaterials,
                stats);
            prefabs["ExplosiveBarrel"] = BuildBreachExplosiveBarrelPrefab(
                $"{PrefabsFolder}/PF_BH_ExplosiveBarrel.prefab",
                stats);
            prefabs["OfficeDesk"] = BuildDynamicPhysicsPropPrefab(
                $"{ModelsFolder}/Prop_OfficeDesk.fbx",
                $"{PrefabsFolder}/PF_BH_OfficeDesk.prefab",
                DynamicPropKind.OfficeDesk,
                massKg: 24f,
                colliderCenter: new Vector3(0f, 0.391f, 0f),
                colliderSize: new Vector3(1.60f, 0.782f, 0.80f),
                bhMaterials,
                stats);
            prefabs["SteelShelf"] = BuildDynamicPhysicsPropPrefab(
                $"{ModelsFolder}/Prop_SteelShelf.fbx",
                $"{PrefabsFolder}/PF_BH_SteelShelf.prefab",
                DynamicPropKind.SteelShelf,
                massKg: 32f,
                colliderCenter: new Vector3(0f, 0.998f, 0f),
                colliderSize: new Vector3(1.408f, 1.995f, 0.508f),
                bhMaterials,
                stats);

            // E. Static Indestructible Architecture (Layer 10 Environment)
            (string key, string fbxName, string prefabName)[] archSpecs =
            {
                ("Arch_Wall",       "Arch_ConcreteWall_3m.fbx",            "PF_BH_Arch_ConcreteWall_3m.prefab"),
                ("Arch_DoorSlot",   "Arch_ConcreteWall_DoorSlot_3m.fbx",   "PF_BH_Arch_ConcreteWall_DoorSlot_3m.prefab"),
                ("Arch_WindowSlot", "Arch_ConcreteWall_WindowSlot_3m.fbx", "PF_BH_Arch_ConcreteWall_WindowSlot_3m.prefab"),
                ("Arch_Pillar",     "Arch_ConcretePillar.fbx",             "PF_BH_Arch_ConcretePillar.prefab"),
                ("Arch_FloorSlab",  "Arch_FloorSlab_6x6.fbx",              "PF_BH_Arch_FloorSlab_6x6.prefab"),
                ("Arch_Railing",    "Arch_BalconyRailing_3m.fbx",          "PF_BH_Arch_BalconyRailing_3m.prefab"),
                ("Arch_RoofTruss",  "Arch_RoofTruss_Skylight_6x6.fbx",     "PF_BH_Arch_RoofTruss_Skylight_6x6.prefab")
            };

            for (int i = 0; i < archSpecs.Length; i++)
            {
                var spec = archSpecs[i];
                prefabs[spec.key] = BuildStaticArchPrefab(
                    $"{ModelsFolder}/{spec.fbxName}",
                    $"{PrefabsFolder}/{spec.prefabName}",
                    bhMaterials,
                    stats);
            }

            // F. Special 2-Story Staircase Prefab (smooth Stair_RampCollider on Layer 10, ZERO collider on Stair_Visual!)
            prefabs["Arch_Staircase"] = BuildStaircasePrefab(
                $"{ModelsFolder}/Arch_Staircase_330.fbx",
                $"{PrefabsFolder}/PF_BH_Arch_Staircase_330.prefab",
                bhMaterials,
                stats);

            return prefabs;
        }

        private static GameObject BuildSoftWallPrefab(
            string fbxPath,
            string prefabPath,
            SoftWallKind kind,
            Dictionary<string, Material> materials,
            BreachBuildStats stats)
        {
            GameObject src = LoadFbx(fbxPath);
            GameObject root = UnityEngine.Object.Instantiate(src);
            root.name = Path.GetFileNameWithoutExtension(prefabPath);

            ApplyMaterialsByName(root, materials);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Destructible);
            root.tag = TacOpsLayers.TagDestructible;

            // Attach ONE carving NavMeshObstacle on root (un-carved dynamically once >= 2 adjacent columns breach)
            NavMeshObstacle obstacle = root.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = new Vector3(0f, 1.48f, 0f);
            obstacle.size = new Vector3(2.86f, 2.92f, 0.24f);
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;
            obstacle.carvingMoveThreshold = 0.1f;
            obstacle.carvingTimeToStationary = 0.1f;

            TacOpsDestructibleWall wall = root.AddComponent<TacOpsDestructibleWall>();
            wall.ConfigureKind(kind);
            SerializedObject wallSo = new SerializedObject(wall);
            wallSo.FindProperty("wallKind").enumValueIndex = (int)kind;
            wallSo.FindProperty("autoDetectKindFromName").boolValue = false;
            wallSo.FindProperty("navObstacle").objectReferenceValue = obstacle;
            wallSo.ApplyModifiedPropertiesWithoutUndo();

            // Pre-author TacOpsDestructibleCell + snug BoxColliders on all 12 Cell_R*C* and Stud_0/1
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child == null || child == root.transform) continue;
                string n = child.name;

                if (n.IndexOf("Frame_Outer", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    child.gameObject.layer = TacOpsLayers.Environment;
                    child.gameObject.isStatic = false;
                    // Never put a blocking full-wall collider on Frame_Outer so breached openings stay 100% walk-through
                    foreach (Collider c in child.GetComponents<Collider>())
                    {
                        UnityEngine.Object.DestroyImmediate(c);
                    }
                    continue;
                }

                bool isStud = n.StartsWith("Stud", StringComparison.OrdinalIgnoreCase);
                bool isCell = n.StartsWith("Cell_R", StringComparison.OrdinalIgnoreCase);
                if (isStud || isCell)
                {
                    child.gameObject.layer = TacOpsLayers.Destructible;
                    child.gameObject.tag = TacOpsLayers.TagDestructible;
                    if (child.GetComponent<TacOpsDestructibleCell>() == null)
                    {
                        child.gameObject.AddComponent<TacOpsDestructibleCell>();
                    }
                    EnsureSnugBoxColliderFromMesh(child.gameObject, minThickness: 0.06f);
                }
            }

            return SaveAndDestroyPrefab(root, prefabPath, stats);
        }

        private static GameObject BuildDestructibleDoorPrefab(
            string fbxPath,
            string prefabPath,
            Dictionary<string, Material> materials,
            BreachBuildStats stats)
        {
            GameObject src = LoadFbx(fbxPath);
            GameObject root = UnityEngine.Object.Instantiate(src);
            root.name = Path.GetFileNameWithoutExtension(prefabPath);

            ApplyMaterialsByName(root, materials);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Destructible);
            root.tag = TacOpsLayers.TagDestructible;

            Transform doorFrame = null;
            Transform doorSlab = null;
            var splinters = new List<Transform>(6);

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == null || t == root.transform) continue;
                string n = t.name;

                if (n.Equals("Door_Frame", StringComparison.OrdinalIgnoreCase))
                {
                    doorFrame = t;
                    t.gameObject.layer = TacOpsLayers.Environment;
                    foreach (Collider c in t.GetComponents<Collider>()) UnityEngine.Object.DestroyImmediate(c);
                }
                else if (n.Equals("Door_Slab", StringComparison.OrdinalIgnoreCase))
                {
                    doorSlab = t;
                    t.gameObject.layer = TacOpsLayers.Destructible;
                    t.gameObject.tag = TacOpsLayers.TagDestructible;
                    EnsureSnugBoxColliderFromMesh(t.gameObject, minThickness: 0.08f);
                }
                else if (n.IndexOf("Splinter", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    splinters.Add(t);
                    t.gameObject.SetActive(false);
                }
            }

            NavMeshObstacle obstacle = root.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = new Vector3(0f, 1.15f, 0f);
            obstacle.size = new Vector3(1.26f, 2.30f, 0.20f);
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;
            obstacle.carvingMoveThreshold = 0.1f;
            obstacle.carvingTimeToStationary = 0.1f;

            TacOpsDestructibleDoor door = root.AddComponent<TacOpsDestructibleDoor>();
            SerializedObject doorSo = new SerializedObject(door);
            doorSo.FindProperty("doorFrame").objectReferenceValue = doorFrame;
            doorSo.FindProperty("doorSlab").objectReferenceValue = doorSlab;
            doorSo.FindProperty("navObstacle").objectReferenceValue = obstacle;
            SerializedProperty spProp = doorSo.FindProperty("splinterShards");
            spProp.arraySize = splinters.Count;
            for (int i = 0; i < splinters.Count; i++)
            {
                spProp.GetArrayElementAtIndex(i).objectReferenceValue = splinters[i];
            }
            doorSo.ApplyModifiedPropertiesWithoutUndo();

            return SaveAndDestroyPrefab(root, prefabPath, stats);
        }

        private static GameObject BuildBreakableGlassPrefab(
            string fbxPath,
            string prefabPath,
            Dictionary<string, Material> materials,
            BreachBuildStats stats)
        {
            GameObject src = LoadFbx(fbxPath);
            GameObject root = UnityEngine.Object.Instantiate(src);
            root.name = Path.GetFileNameWithoutExtension(prefabPath);

            ApplyMaterialsByName(root, materials);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Destructible);
            root.tag = TacOpsLayers.TagDestructible;

            Transform glassFrame = null;
            Transform glassPane = null;
            var shards = new List<Transform>(8);

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == null || t == root.transform) continue;
                string n = t.name;

                if (n.Equals("Glass_Frame", StringComparison.OrdinalIgnoreCase))
                {
                    glassFrame = t;
                    t.gameObject.layer = TacOpsLayers.Environment;
                    foreach (Collider c in t.GetComponents<Collider>()) UnityEngine.Object.DestroyImmediate(c);
                }
                else if (n.Equals("Glass_Pane_Intact", StringComparison.OrdinalIgnoreCase))
                {
                    glassPane = t;
                    t.gameObject.layer = TacOpsLayers.Destructible;
                    t.gameObject.tag = TacOpsLayers.TagDestructible;
                    EnsureSnugBoxColliderFromMesh(t.gameObject, minThickness: 0.06f);
                    ConfigureAntiGlareGlassRenderer(t.GetComponent<Renderer>());
                }
                else if (n.IndexOf("Glass_Shard", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    shards.Add(t);
                    ConfigureAntiGlareGlassRenderer(t.GetComponent<Renderer>());
                    t.gameObject.SetActive(false);
                }
            }

            TacOpsBreakableGlass glass = root.AddComponent<TacOpsBreakableGlass>();
            SerializedObject glassSo = new SerializedObject(glass);
            glassSo.FindProperty("windowFrame").objectReferenceValue = glassFrame;
            glassSo.FindProperty("glassPane").objectReferenceValue = glassPane;
            SerializedProperty shProp = glassSo.FindProperty("glassShards");
            shProp.arraySize = shards.Count;
            for (int i = 0; i < shards.Count; i++)
            {
                shProp.GetArrayElementAtIndex(i).objectReferenceValue = shards[i];
            }
            glassSo.ApplyModifiedPropertiesWithoutUndo();

            return SaveAndDestroyPrefab(root, prefabPath, stats);
        }

        private static GameObject BuildPropaneTankPrefab(
            string fbxPath,
            string prefabPath,
            Dictionary<string, Material> materials,
            BreachBuildStats stats)
        {
            GameObject src = LoadFbx(fbxPath);
            GameObject root = UnityEngine.Object.Instantiate(src);
            root.name = Path.GetFileNameWithoutExtension(prefabPath);

            ApplyMaterialsByName(root, materials);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Destructible);
            root.tag = TacOpsLayers.TagDestructible;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 12f;
            rb.linearDamping = 0.25f;
            rb.angularDamping = 0.45f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.useGravity = true;
            rb.isKinematic = false;

            CapsuleCollider cap = root.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, 0.36f, 0f);
            cap.radius = 0.155f;
            cap.height = 0.72f;

            Transform nozzle = FindDeepChild(root.transform, "NozzleSocket");
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);

            TacOpsPropaneTank tank = root.AddComponent<TacOpsPropaneTank>();
            SerializedObject so = new SerializedObject(tank);
            so.FindProperty("body").objectReferenceValue = rb;
            so.FindProperty("nozzleSocket").objectReferenceValue = nozzle;

            SerializedProperty rendProp = so.FindProperty("tankRenderers");
            rendProp.arraySize = renderers.Length;
            for (int i = 0; i < renderers.Length; i++)
            {
                rendProp.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            }

            SerializedProperty colProp = so.FindProperty("tankColliders");
            colProp.arraySize = 1;
            colProp.GetArrayElementAtIndex(0).objectReferenceValue = cap;
            so.ApplyModifiedPropertiesWithoutUndo();

            return SaveAndDestroyPrefab(root, prefabPath, stats);
        }

        private static GameObject BuildFireExtinguisherPrefab(
            string fbxPath,
            string prefabPath,
            Dictionary<string, Material> materials,
            BreachBuildStats stats)
        {
            GameObject src = LoadFbx(fbxPath);
            GameObject root = UnityEngine.Object.Instantiate(src);
            root.name = Path.GetFileNameWithoutExtension(prefabPath);

            ApplyMaterialsByName(root, materials);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Destructible);
            root.tag = TacOpsLayers.TagDestructible;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 7.0f;
            rb.linearDamping = 0.30f;
            rb.angularDamping = 0.50f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.useGravity = true;
            rb.isKinematic = false;

            CapsuleCollider cap = root.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, 0.306f, 0f);
            cap.radius = 0.095f;
            cap.height = 0.612f;

            Transform spraySocket = FindDeepChild(root.transform, "SpraySocket");
            TacOpsFireExtinguisher ext = root.AddComponent<TacOpsFireExtinguisher>();
            SerializedObject so = new SerializedObject(ext);
            so.FindProperty("body").objectReferenceValue = rb;
            so.FindProperty("spraySocket").objectReferenceValue = spraySocket;
            so.ApplyModifiedPropertiesWithoutUndo();

            return SaveAndDestroyPrefab(root, prefabPath, stats);
        }

        private static GameObject BuildWoodCratePrefab(
            string fbxPath,
            string prefabPath,
            Dictionary<string, Material> materials,
            BreachBuildStats stats)
        {
            GameObject src = LoadFbx(fbxPath);
            GameObject root = UnityEngine.Object.Instantiate(src);
            root.name = Path.GetFileNameWithoutExtension(prefabPath);

            ApplyMaterialsByName(root, materials);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Destructible);
            root.tag = TacOpsLayers.TagDestructible;

            Transform intactRoot = null;
            var planks = new List<Transform>(6);

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == null || t == root.transform) continue;
                string n = t.name;
                if (n.Equals("Crate_Intact", StringComparison.OrdinalIgnoreCase))
                {
                    intactRoot = t;
                }
                else if (n.IndexOf("Crate_Plank", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    planks.Add(t);
                    t.gameObject.SetActive(false);
                }
            }

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 14f;
            rb.linearDamping = 0.35f;
            rb.angularDamping = 0.55f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.useGravity = true;
            rb.isKinematic = false;

            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.378f, 0f);
            box.size = new Vector3(0.756f, 0.756f, 0.756f);

            TacOpsBreakableCrate crate = root.AddComponent<TacOpsBreakableCrate>();
            SerializedObject so = new SerializedObject(crate);
            so.FindProperty("body").objectReferenceValue = rb;
            so.FindProperty("intactMeshRoot").objectReferenceValue = intactRoot;
            SerializedProperty plProp = so.FindProperty("plankShards");
            plProp.arraySize = planks.Count;
            for (int i = 0; i < planks.Count; i++)
            {
                plProp.GetArrayElementAtIndex(i).objectReferenceValue = planks[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            return SaveAndDestroyPrefab(root, prefabPath, stats);
        }

        private static GameObject BuildBreachExplosiveBarrelPrefab(string prefabPath, BreachBuildStats stats)
        {
            GameObject src = LoadFbx("Assets/TacOps/Models/Arena/ExplosiveBarrel_Red.fbx");
            Material barrelMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacOps/Materials/Arena/M_ExplosiveBarrel.mat");

            GameObject root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
            root.tag = TacOpsLayers.TagDestructible;

            GameObject visual = UnityEngine.Object.Instantiate(src, root.transform);
            visual.name = "Visual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            if (barrelMat != null)
            {
                var matDict = new Dictionary<string, Material>(StringComparer.Ordinal) { ["M_ExplosiveBarrel"] = barrelMat };
                ApplyMaterialsByName(visual, matDict);
            }
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Destructible);

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 22f;
            rb.linearDamping = 0.40f;
            rb.angularDamping = 0.55f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.useGravity = true;
            rb.isKinematic = false;

            CapsuleCollider col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.46f, 0f);
            col.radius = 0.30f;
            col.height = 0.92f;

            NavMeshObstacle obstacle = root.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Capsule;
            obstacle.center = new Vector3(0f, 0.46f, 0f);
            obstacle.radius = 0.34f;
            obstacle.height = 0.96f;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;
            obstacle.carvingMoveThreshold = 0.1f;
            obstacle.carvingTimeToStationary = 0.25f;

            TacOpsExplosiveBarrel barrel = root.AddComponent<TacOpsExplosiveBarrel>();
            SerializedObject so = new SerializedObject(barrel);
            so.FindProperty("barrelBody").objectReferenceValue = rb;
            so.FindProperty("barrelCollider").objectReferenceValue = col;
            so.FindProperty("navObstacle").objectReferenceValue = obstacle;
            Renderer[] rends = visual.GetComponentsInChildren<Renderer>(true);
            SerializedProperty rendProp = so.FindProperty("barrelRenderers");
            rendProp.arraySize = rends.Length;
            for (int i = 0; i < rends.Length; i++)
            {
                rendProp.GetArrayElementAtIndex(i).objectReferenceValue = rends[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            return SaveAndDestroyPrefab(root, prefabPath, stats);
        }

        private static GameObject BuildDynamicPhysicsPropPrefab(
            string fbxPath,
            string prefabPath,
            DynamicPropKind propKind,
            float massKg,
            Vector3 colliderCenter,
            Vector3 colliderSize,
            Dictionary<string, Material> materials,
            BreachBuildStats stats)
        {
            GameObject src = LoadFbx(fbxPath);
            GameObject root = UnityEngine.Object.Instantiate(src);
            root.name = Path.GetFileNameWithoutExtension(prefabPath);

            ApplyMaterialsByName(root, materials);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Destructible);
            root.tag = TacOpsLayers.TagDestructible;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = massKg;
            rb.linearDamping = 0.65f;
            rb.angularDamping = 0.75f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.useGravity = true;
            rb.isKinematic = false;

            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = colliderCenter;
            box.size = colliderSize;

            NavMeshObstacle obstacle = root.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = colliderCenter;
            obstacle.size = colliderSize + new Vector3(0.06f, 0.04f, 0.06f);
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;
            obstacle.carvingMoveThreshold = 0.15f;
            obstacle.carvingTimeToStationary = 0.35f;

            TacOpsPhysicsProp prop = root.AddComponent<TacOpsPhysicsProp>();
            SerializedObject so = new SerializedObject(prop);
            so.FindProperty("propKind").enumValueIndex = (int)propKind;
            so.FindProperty("autoDetectKindFromName").boolValue = false;
            so.FindProperty("massKg").floatValue = massKg;
            so.FindProperty("allowGrab").boolValue = true;
            so.FindProperty("body").objectReferenceValue = rb;
            so.FindProperty("navObstacle").objectReferenceValue = obstacle;
            so.ApplyModifiedPropertiesWithoutUndo();

            return SaveAndDestroyPrefab(root, prefabPath, stats);
        }

        private static GameObject BuildStaticArchPrefab(
            string fbxPath,
            string prefabPath,
            Dictionary<string, Material> materials,
            BreachBuildStats stats)
        {
            GameObject src = LoadFbx(fbxPath);
            GameObject root = UnityEngine.Object.Instantiate(src);
            root.name = Path.GetFileNameWithoutExtension(prefabPath);

            ApplyMaterialsByName(root, materials);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Environment);

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.isStatic = true;
            }

            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                if (mf.GetComponent<Collider>() == null)
                {
                    MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = false;
                }
            }

            return SaveAndDestroyPrefab(root, prefabPath, stats);
        }

        private static GameObject BuildStaircasePrefab(
            string fbxPath,
            string prefabPath,
            Dictionary<string, Material> materials,
            BreachBuildStats stats)
        {
            GameObject src = LoadFbx(fbxPath);
            GameObject root = UnityEngine.Object.Instantiate(src);
            root.name = Path.GetFileNameWithoutExtension(prefabPath);

            ApplyMaterialsByName(root, materials);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Environment);

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.isStatic = true;
            }

            // Use smooth Stair_RampCollider on Layer 10 (renderer disabled) and NO collider on Stair_Visual!
            Transform rampTf = FindDeepChild(root.transform, "Stair_RampCollider");
            Transform visualTf = FindDeepChild(root.transform, "Stair_Visual");

            if (visualTf != null)
            {
                foreach (Collider c in visualTf.GetComponentsInChildren<Collider>(true))
                {
                    UnityEngine.Object.DestroyImmediate(c);
                }
            }

            if (rampTf != null)
            {
                rampTf.gameObject.layer = TacOpsLayers.Environment;
                rampTf.gameObject.isStatic = true;
                MeshRenderer rampMr = rampTf.GetComponent<MeshRenderer>();
                if (rampMr != null)
                {
                    rampMr.enabled = false;
                }
                MeshFilter rampMf = rampTf.GetComponent<MeshFilter>();
                if (rampMf != null && rampMf.sharedMesh != null)
                {
                    MeshCollider mc = rampTf.GetComponent<MeshCollider>();
                    if (mc == null) mc = rampTf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = rampMf.sharedMesh;
                    mc.convex = false;
                }
            }
            else
            {
                stats.Notes.Add("WARN: Arch_Staircase_330 missing Stair_RampCollider; falling back to box ramp.");
            }

            // Flush top landing transition bridge (Z=+2.40, Y_top=3.30) + bottom entry pad (Z=-2.40, Y_top=0.00)
            // so 0.14m NavMesh voxels & CharacterController never snag at the 1F/2F staircase seams!
            GameObject topBridge = new GameObject("Stair_TopSeamBridge");
            topBridge.layer = TacOpsLayers.Environment;
            topBridge.isStatic = true;
            topBridge.transform.SetParent(root.transform, false);
            topBridge.transform.localPosition = new Vector3(0f, 3.24f, 2.42f);
            BoxCollider topBox = topBridge.AddComponent<BoxCollider>();
            topBox.size = new Vector3(2.12f, 0.12f, 0.36f);

            // Side handrail containment colliders (left & right along the 34.51 deg climb from Z=-2.40..+2.40)
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject rail = new GameObject(side < 0 ? "Stair_RailCollider_L" : "Stair_RailCollider_R");
                rail.layer = TacOpsLayers.Environment;
                rail.isStatic = true;
                rail.transform.SetParent(root.transform, false);
                rail.transform.localPosition = new Vector3(side * 1.07f, 2.15f, 0f);
                rail.transform.localRotation = Quaternion.Euler(-34.51f, 0f, 0f);
                BoxCollider railBox = rail.AddComponent<BoxCollider>();
                railBox.size = new Vector3(0.08f, 1.02f, 5.82f);
            }

            return SaveAndDestroyPrefab(root, prefabPath, stats);
        }

        // =====================================================================
        // 3. 72m x 72m Multi-Zone 2-Story BreachHouse.unity Scene Assembly
        // =====================================================================

        private static void AssembleBreachHouseScene(
            Dictionary<string, Material> bhMaterials,
            Dictionary<string, GameObject> prefabs,
            BreachBuildStats stats)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Re-acquire fresh live AssetDatabase references immediately after NewScene()
            TacOpsUiAssetsSO uiAssets = AssetDatabase.LoadAssetAtPath<TacOpsUiAssetsSO>(TacOpsUiAssetsSO.DefaultAssetPath);
            if (uiAssets == null) uiAssets = TacOpsUiAssembler.EnsureUiAssetsSO();
            TacOpsAudioLibrarySO audioLibrary = AssetDatabase.LoadAssetAtPath<TacOpsAudioLibrarySO>(TacOpsSceneBuilder.AudioLibraryPath);
            Material skyboxMat = AssetDatabase.LoadAssetAtPath<Material>(TacOpsSceneBuilder.SkyboxMatPath);
            Material yardConcreteMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/Mat_BH_YardConcrete.mat");
            if (yardConcreteMat == null) yardConcreteMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/Mat_BH_Concrete.mat");
            Material decalBulletConcrete = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacOps/Materials/Arena/Decals/Decal_BulletConcrete.mat");
            Material decalBulletMetal = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacOps/Materials/Arena/Decals/Decal_BulletMetal.mat");
            Material decalScorch = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacOps/Materials/Arena/Decals/Decal_ScorchMark.mat");

            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Player/TacOps_Player.prefab");
            GameObject resupplyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Props/PF_ResupplyStation.prefab");

            // Load reusable Arena exterior tactical assets (Shipping Containers, Barriers, Sandbags, Catwalk, Floodlights)
            GameObject fbxContainer = LoadFbx("Assets/TacOps/Models/Arena/ShippingContainer_20ft.fbx");
            GameObject fbxPassThrough = LoadFbx("Assets/TacOps/Models/Arena/ShippingContainer_PassThrough.fbx");
            GameObject fbxJersey = LoadFbx("Assets/TacOps/Models/Arena/JerseyBarrier_Concrete.fbx");
            GameObject fbxSandbag = LoadFbx("Assets/TacOps/Models/Arena/SandbagWall_Curved.fbx");
            GameObject fbxMilCrates = LoadFbx("Assets/TacOps/Models/Arena/MilitaryCrate_Stack.fbx");
            GameObject fbxCatwalkPlat = LoadFbx("Assets/TacOps/Models/Arena/SteelCatwalk_Platform.fbx");
            GameObject fbxCatwalkStairs = LoadFbx("Assets/TacOps/Models/Arena/SteelCatwalk_Stairs.fbx");
            GameObject fbxFloodlight = LoadFbx("Assets/TacOps/Models/Arena/FloodlightTower.fbx");

            var arenaMats = LoadArenaMaterialLookup();
            bool hasHdKit = HarborDepotMaterialLibrary.HasManifest();
            Dictionary<string, Material> hdMats = hasHdKit
                ? HarborDepotMaterialLibrary.ReloadFreshMaterials()
                : new Dictionary<string, Material>(StringComparer.Ordinal);
            Dictionary<string, Material> hdDecalMats = hasHdKit
                ? HarborDepotMaterialLibrary.ReloadFreshDecalMaterials()
                : new Dictionary<string, Material>(StringComparer.Ordinal);

            if (playerPrefab == null || resupplyPrefab == null || audioLibrary == null || skyboxMat == null)
            {
                throw new InvalidOperationException("Prerequisite Killhouse assets missing! Run 'TacOps/Build Iron Killhouse Scene' first.");
            }

            // Reload fresh prefab handles
            var pf = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            foreach (string k in new List<string>(prefabs.Keys))
            {
                string path = AssetDatabase.GetAssetPath(prefabs[k]);
                pf[k] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }

            var enemyDataAssets = new Dictionary<EnemyRole, EnemyArchetypeSO>
            {
                [EnemyRole.Rifleman] = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_Rifleman.asset"),
                [EnemyRole.Rusher] = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_Rusher.asset"),
                [EnemyRole.HeavyGunner] = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_HeavyGunner.asset"),
                [EnemyRole.Commander] = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_Commander.asset")
            };
            var enemyPrefabs = new Dictionary<EnemyRole, GameObject>
            {
                [EnemyRole.Rifleman] = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Enemies/PF_Enemy_Rifleman.prefab"),
                [EnemyRole.Rusher] = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Enemies/PF_Enemy_Rusher.prefab"),
                [EnemyRole.HeavyGunner] = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Enemies/PF_Enemy_HeavyGunner.prefab"),
                [EnemyRole.Commander] = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Enemies/PF_Enemy_Commander.prefab")
            };

            // Root organizational containers
            GameObject archRoot = new GameObject("Architecture_Static_L10");
            archRoot.layer = TacOpsLayers.Environment;
            GameObject destructRoot = new GameObject("Destructibles_Breachables_L11");
            destructRoot.layer = TacOpsLayers.Destructible;
            GameObject propsRoot = new GameObject("Physics_Sandbox_Props_L11");
            propsRoot.layer = TacOpsLayers.Destructible;
            GameObject lightingRoot = new GameObject("Lighting_And_Atmosphere");
            GameObject tacticalRoot = new GameObject("Tactical_Navigation");
            GameObject managersRoot = new GameObject("TacOps_Managers");

            Transform perimeterGrp = CreateGroup(archRoot.transform, "Compound_Perimeter_72x72");
            Transform floor1ArchGrp = CreateGroup(archRoot.transform, "Zone1_Warehouse_1F_Structure");
            Transform floor2ArchGrp = CreateGroup(archRoot.transform, "Zone1_Warehouse_2F_And_Balconies");
            Transform roofGrp = CreateGroup(archRoot.transform, "Zone1_Roof_Skylight_Trusses");
            Transform pillarsGrp = CreateGroup(archRoot.transform, "Structural_Pillars");
            Transform southZoneGrp = CreateGroup(archRoot.transform, "Zone2_South_Courtyard_And_Alley");
            Transform northZoneGrp = CreateGroup(archRoot.transform, "Zone3_North_GeneratorYard_And_Catwalk");
            Transform annexesGrp = CreateGroup(archRoot.transform, "Zone4_West_And_East_Flanking_Annexes");

            Transform softWallsGrp = CreateGroup(destructRoot.transform, "SoftWalls_25");
            Transform doorsGrp = CreateGroup(destructRoot.transform, "KickableDoors_10");
            Transform glassGrp = CreateGroup(destructRoot.transform, "BreakableGlass_14");

            // -----------------------------------------------------------------
            // A. Ground Floor Slab (72.5m x 72.5m flush under +/-36m Compound Perimeter, top Y = 0.000m)
            // -----------------------------------------------------------------
            GameObject groundSlab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            groundSlab.name = "BreachHouse_GroundFloor_Slab_72x72";
            groundSlab.transform.SetParent(archRoot.transform, false);
            groundSlab.transform.position = new Vector3(0f, -0.5f, 0f);
            groundSlab.transform.localScale = new Vector3(72.5f, 1.0f, 72.5f); // X:-36.25..+36.25, Z:-36.25..+36.25, top Y=0.000
            groundSlab.layer = TacOpsLayers.Environment;
            groundSlab.isStatic = true;
            groundSlab.GetComponent<MeshRenderer>().sharedMaterial = yardConcreteMat;

            // Compound Outer Perimeter Walls (X = +/-36, Z = -36..+36 -> 72m x 72m compound) + Corner & Mid Pillars
            for (int i = 0; i < 24; i++)
            {
                float c = -34.5f + i * 3.0f;
                PlacePrefab(pf["Arch_Wall"], $"Perimeter_South_{i + 1:00}", perimeterGrp, new Vector3(c, 0f, -CompoundHalfExtent), 0f);
                PlacePrefab(pf["Arch_Wall"], $"Perimeter_North_{i + 1:00}", perimeterGrp, new Vector3(c, 0f, +CompoundHalfExtent), 180f);
                PlacePrefab(pf["Arch_Wall"], $"Perimeter_West_{i + 1:00}", perimeterGrp, new Vector3(-CompoundHalfExtent, 0f, c), 90f);
                PlacePrefab(pf["Arch_Wall"], $"Perimeter_East_{i + 1:00}", perimeterGrp, new Vector3(+CompoundHalfExtent, 0f, c), -90f);
            }
            float[] perimPillarCoords = { -36f, -24f, -12f, 0f, +12f, +24f, +36f };
            for (int i = 0; i < perimPillarCoords.Length; i++)
            {
                float p = perimPillarCoords[i];
                PlacePrefab(pf["Arch_Pillar"], $"Perimeter_Pillar_S_{i + 1:00}", perimeterGrp, new Vector3(p, 0f, -CompoundHalfExtent), 0f);
                PlacePrefab(pf["Arch_Pillar"], $"Perimeter_Pillar_N_{i + 1:00}", perimeterGrp, new Vector3(p, 0f, +CompoundHalfExtent), 0f);
                if (Mathf.Abs(p) < 35.5f)
                {
                    PlacePrefab(pf["Arch_Pillar"], $"Perimeter_Pillar_W_{i + 1:00}", perimeterGrp, new Vector3(-CompoundHalfExtent, 0f, p), 0f);
                    PlacePrefab(pf["Arch_Pillar"], $"Perimeter_Pillar_E_{i + 1:00}", perimeterGrp, new Vector3(+CompoundHalfExtent, 0f, p), 0f);
                }
            }

            // -----------------------------------------------------------------
            // B. ZONE 1 — CENTRAL EXPANDED 2-STORY BREACH WAREHOUSE (X: -15..+15, Z: -12..+12)
            //    1F: Reception Lobby, Boiler/Propane Room, Central Cargo Hall, West/East Corridors, Dual Staircases
            // -----------------------------------------------------------------
            // 1. 1F South Facade (Z = -12.0, yaw = 0) — 10 x 3m bays facing South Courtyard
            // X = -13.5 is OPEN 3m West Loading Portal straight to West Corridor & West Staircase
            PlaceWindowWithGlass(pf, floor1ArchGrp, glassGrp, "1F_South_RecepWindow_W", new Vector3(-10.5f, 0f, -12.0f), 0f, stats);
            PlaceDoorWithFrame(pf, floor1ArchGrp, doorsGrp, "1F_South_RecepDoor_W", new Vector3(-7.5f, 0f, -12.0f), 0f, stats);
            PlaceSoftWall(pf, softWallsGrp, "1F_South_Breach_Drywall_W", new Vector3(-4.5f, 0f, -12.0f), 0f, isWood: false, stats);
            PlacePrefab(pf["Arch_Wall"], "1F_South_CoreConcrete", floor1ArchGrp, new Vector3(-1.5f, 0f, -12.0f), 0f);
            PlaceDoorWithFrame(pf, floor1ArchGrp, doorsGrp, "1F_South_LobbyDoor_E", new Vector3(+1.5f, 0f, -12.0f), 0f, stats);
            PlaceWindowWithGlass(pf, floor1ArchGrp, glassGrp, "1F_South_CargoWindow_E", new Vector3(+4.5f, 0f, -12.0f), 0f, stats);
            PlaceSoftWall(pf, softWallsGrp, "1F_South_Breach_Wood_E", new Vector3(+7.5f, 0f, -12.0f), 0f, isWood: true, stats);
            PlacePrefab(pf["Arch_Wall"], "1F_South_EastConcrete", floor1ArchGrp, new Vector3(+10.5f, 0f, -12.0f), 0f);
            // X = +13.5 is OPEN 3m East Loading Portal straight to East Corridor & East Staircase

            // 2. 1F North Facade (Z = +12.0, yaw = 180) — Faces North Generator Yard
            PlacePrefab(pf["Arch_Wall"], "1F_North_WestStairBack", floor1ArchGrp, new Vector3(-13.5f, 0f, +12.0f), 180f);
            // X = -10.5 is OPEN 3m North-West Boiler Garage Portal
            PlaceSoftWall(pf, softWallsGrp, "1F_North_BoilerBreach_Drywall", new Vector3(-7.5f, 0f, +12.0f), 180f, isWood: false, stats);
            PlacePrefab(pf["Arch_Wall"], "1F_North_BoilerConcrete", floor1ArchGrp, new Vector3(-4.5f, 0f, +12.0f), 180f);
            PlaceDoorWithFrame(pf, floor1ArchGrp, doorsGrp, "1F_North_CenterDoor", new Vector3(-1.5f, 0f, +12.0f), 180f, stats);
            PlaceSoftWall(pf, softWallsGrp, "1F_North_CargoBreach_Wood", new Vector3(+1.5f, 0f, +12.0f), 180f, isWood: true, stats);
            PlaceWindowWithGlass(pf, floor1ArchGrp, glassGrp, "1F_North_CargoWindow", new Vector3(+4.5f, 0f, +12.0f), 180f, stats);
            PlacePrefab(pf["Arch_Wall"], "1F_North_CargoConcrete", floor1ArchGrp, new Vector3(+7.5f, 0f, +12.0f), 180f);
            // X = +10.5 is OPEN 3m North-East Cargo Portal
            PlacePrefab(pf["Arch_Wall"], "1F_North_EastStairBack", floor1ArchGrp, new Vector3(+13.5f, 0f, +12.0f), 180f);

            // 3. 1F West Exterior Wall (X = -15.0, yaw = 90) — Faces West Flanking Breach Annex
            PlacePrefab(pf["Arch_Wall"], "1F_West_Wall_01", floor1ArchGrp, new Vector3(-15.0f, 0f, -10.5f), 90f);
            PlaceSoftWall(pf, softWallsGrp, "1F_West_RecepFlank_Drywall", new Vector3(-15.0f, 0f, -7.5f), 90f, isWood: false, stats);
            // Z = -4.5 is OPEN 3m West Corridor Portal
            PlaceWindowWithGlass(pf, floor1ArchGrp, glassGrp, "1F_West_CorridorWindow", new Vector3(-15.0f, 0f, -1.5f), 90f, stats);
            PlacePrefab(pf["Arch_Wall"], "1F_West_StairWall_01", floor1ArchGrp, new Vector3(-15.0f, 0f, +1.5f), 90f);
            PlacePrefab(pf["Arch_Wall"], "1F_West_StairWall_02", floor1ArchGrp, new Vector3(-15.0f, 0f, +4.5f), 90f);
            PlaceSoftWall(pf, softWallsGrp, "1F_West_BoilerFlank_Wood", new Vector3(-15.0f, 0f, +7.5f), 90f, isWood: true, stats);
            PlacePrefab(pf["Arch_Wall"], "1F_West_Wall_08", floor1ArchGrp, new Vector3(-15.0f, 0f, +10.5f), 90f);

            // 4. 1F East Exterior Wall (X = +15.0, yaw = -90) — Faces East Cargo Bay Annex
            PlacePrefab(pf["Arch_Wall"], "1F_East_Wall_01", floor1ArchGrp, new Vector3(+15.0f, 0f, -10.5f), -90f);
            PlaceSoftWall(pf, softWallsGrp, "1F_East_CargoFlank_Wood", new Vector3(+15.0f, 0f, -7.5f), -90f, isWood: true, stats);
            // Z = -4.5 is OPEN 3m East Corridor Portal
            PlaceWindowWithGlass(pf, floor1ArchGrp, glassGrp, "1F_East_CorridorWindow", new Vector3(+15.0f, 0f, -1.5f), -90f, stats);
            PlacePrefab(pf["Arch_Wall"], "1F_East_StairWall_01", floor1ArchGrp, new Vector3(+15.0f, 0f, +1.5f), -90f);
            PlacePrefab(pf["Arch_Wall"], "1F_East_StairWall_02", floor1ArchGrp, new Vector3(+15.0f, 0f, +4.5f), -90f);
            PlaceSoftWall(pf, softWallsGrp, "1F_East_CargoNorthFlank_Drywall", new Vector3(+15.0f, 0f, +7.5f), -90f, isWood: false, stats);
            PlacePrefab(pf["Arch_Wall"], "1F_East_Wall_08", floor1ArchGrp, new Vector3(+15.0f, 0f, +10.5f), -90f);

            // 5. 1F Mid E-W Partition (Z = +3.0, yaw = 0) — Separates Reception/Cargo South from Boiler/Cargo North
            // X = -13.5 (West Stair) & -10.5 (West Corridor) remain wide OPEN!
            PlaceSoftWall(pf, softWallsGrp, "1F_Mid_BoilerLobby_Wood", new Vector3(-7.5f, 0f, +3.0f), 0f, isWood: true, stats);
            PlaceDoorWithFrame(pf, floor1ArchGrp, doorsGrp, "1F_Mid_BoilerLobbyDoor", new Vector3(-4.5f, 0f, +3.0f), 0f, stats);
            // X = -1.5 is OPEN 3m Central Spine Archway
            PlaceSoftWall(pf, softWallsGrp, "1F_Mid_CargoDiv_Drywall", new Vector3(+1.5f, 0f, +3.0f), 0f, isWood: false, stats);
            PlaceSoftWall(pf, softWallsGrp, "1F_Mid_CargoDiv_Wood", new Vector3(+4.5f, 0f, +3.0f), 0f, isWood: true, stats);
            // X = +7.5 (Cargo Hall Passage), +10.5 (East Corridor), +13.5 (East Stair) remain wide OPEN!

            // 6. 1F Central N-S Spine (X = -3.0, yaw = 90) — Divides Reception/Boiler West from Central Cargo Hall East
            PlaceWindowWithGlass(pf, floor1ArchGrp, glassGrp, "1F_Spine_LobbyGlass_S", new Vector3(-3.0f, 0f, -10.5f), 90f, stats);
            PlaceSoftWall(pf, softWallsGrp, "1F_Spine_LobbyCargo_Drywall", new Vector3(-3.0f, 0f, -7.5f), 90f, isWood: false, stats);
            // Z = -4.5 is OPEN 3m Reception <-> Cargo Hall Portal
            PlaceWindowWithGlass(pf, floor1ArchGrp, glassGrp, "1F_Spine_LobbyGlass_N", new Vector3(-3.0f, 0f, -1.5f), 90f, stats);
            // Z = +1.5 is OPEN 3m Central Crossroads
            PlaceSoftWall(pf, softWallsGrp, "1F_Spine_BoilerCargo_Drywall", new Vector3(-3.0f, 0f, +4.5f), 90f, isWood: false, stats);
            PlaceDoorWithFrame(pf, floor1ArchGrp, doorsGrp, "1F_Spine_BoilerCargoDoor", new Vector3(-3.0f, 0f, +7.5f), 90f, stats);
            PlaceSoftWall(pf, softWallsGrp, "1F_Spine_BoilerCargo_Wood", new Vector3(-3.0f, 0f, +10.5f), 90f, isWood: true, stats);

            // -----------------------------------------------------------------
            // C. DUAL INDUSTRIAL STEEL STAIRCASES (West & East ends, Y=0.00 -> Y=3.30m, zero bottleneck!)
            // -----------------------------------------------------------------
            PlacePrefab(pf["Arch_Staircase"], "Arch_Staircase_West_1F_To_2F", floor1ArchGrp, new Vector3(-13.5f, 0f, +3.60f), 0f);
            PlacePrefab(pf["Arch_Staircase"], "Arch_Staircase_East_1F_To_2F", floor1ArchGrp, new Vector3(+13.5f, 0f, +3.60f), 0f);

            // -----------------------------------------------------------------
            // D. 2F FLOOR SLABS (Y = 3.30m walkable surface — leaves Dual 12m x 6m Sunlit Stairwell Atriums OPEN!)
            // -----------------------------------------------------------------
            Vector3[] floor2Slabs =
            {
                // Wide 30m x 6m North Catwalk receiving BOTH West & East Staircases (Z = +6..+12)
                new Vector3(-12f, SecondFloorY, +9f),
                new Vector3( -6f, SecondFloorY, +9f),
                new Vector3(  0f, SecondFloorY, +9f),
                new Vector3( +6f, SecondFloorY, +9f),
                new Vector3(+12f, SecondFloorY, +9f),
                // Central Skybridge linking North Catwalk <-> 2F Panoramic Executive Office (X = -3..+3, Z = 0..+6)
                new Vector3(  0f, SecondFloorY, +3f),
                // 2F Mid-South Wing: West Balcony (-12) + Executive Office (-6, 0, +6) + East Balcony (+12)
                new Vector3(-12f, SecondFloorY, -3f),
                new Vector3( -6f, SecondFloorY, -3f),
                new Vector3(  0f, SecondFloorY, -3f),
                new Vector3( +6f, SecondFloorY, -3f),
                new Vector3(+12f, SecondFloorY, -3f),
                // 2F South Front Wing: West Balcony (-12) + Executive Office (-6, 0, +6) + East Balcony (+12)
                new Vector3(-12f, SecondFloorY, -9f),
                new Vector3( -6f, SecondFloorY, -9f),
                new Vector3(  0f, SecondFloorY, -9f),
                new Vector3( +6f, SecondFloorY, -9f),
                new Vector3(+12f, SecondFloorY, -9f)
            };
            for (int i = 0; i < floor2Slabs.Length; i++)
            {
                PlacePrefab(pf["Arch_FloorSlab"], $"2F_FloorSlab_{i + 1:00}", floor2ArchGrp, floor2Slabs[i], 0f);
            }

            // -----------------------------------------------------------------
            // E. 2F EXECUTIVE GLASS OFFICE, WIDE NORTH CATWALK, CENTRAL SKYBRIDGE & DUAL OVERLOOK BALCONIES
            // -----------------------------------------------------------------
            // 1. 2F North Catwalk Overlook Edge (Z = +6.0) — Railings overlooking West & East Double-Height Atriums!
            // X = -13.5 (West Stair top) & X = +13.5 (East Stair top) stay wide OPEN!
            PlacePrefab(pf["Arch_Railing"], "2F_NorthCatwalk_WestRail_01", floor2ArchGrp, new Vector3(-10.5f, SecondFloorY, +6.0f), 0f);
            PlacePrefab(pf["Arch_Railing"], "2F_NorthCatwalk_WestRail_02", floor2ArchGrp, new Vector3( -7.5f, SecondFloorY, +6.0f), 0f);
            PlacePrefab(pf["Arch_Railing"], "2F_NorthCatwalk_WestRail_03", floor2ArchGrp, new Vector3( -4.5f, SecondFloorY, +6.0f), 0f);
            // X = -1.5 & +1.5 connect seamlessly onto Central Skybridge!
            PlacePrefab(pf["Arch_Railing"], "2F_NorthCatwalk_EastRail_01", floor2ArchGrp, new Vector3( +4.5f, SecondFloorY, +6.0f), 0f);
            PlacePrefab(pf["Arch_Railing"], "2F_NorthCatwalk_EastRail_02", floor2ArchGrp, new Vector3( +7.5f, SecondFloorY, +6.0f), 0f);
            PlacePrefab(pf["Arch_Railing"], "2F_NorthCatwalk_EastRail_03", floor2ArchGrp, new Vector3(+10.5f, SecondFloorY, +6.0f), 0f);

            // 2. Central Skybridge Side Railings (X = -3.0 & +3.0, Z = +1.5 & +4.5 — kick enemies down to 1F Atriums!)
            PlacePrefab(pf["Arch_Railing"], "2F_Skybridge_WestRail_01", floor2ArchGrp, new Vector3(-3.0f, SecondFloorY, +1.5f), 90f);
            PlacePrefab(pf["Arch_Railing"], "2F_Skybridge_WestRail_02", floor2ArchGrp, new Vector3(-3.0f, SecondFloorY, +4.5f), 90f);
            PlacePrefab(pf["Arch_Railing"], "2F_Skybridge_EastRail_01", floor2ArchGrp, new Vector3(+3.0f, SecondFloorY, +1.5f), -90f);
            PlacePrefab(pf["Arch_Railing"], "2F_Skybridge_EastRail_02", floor2ArchGrp, new Vector3(+3.0f, SecondFloorY, +4.5f), -90f);

            // 3. 2F Executive Office North Edge (Z = 0.0) & Balcony Atrium Overlooks
            PlacePrefab(pf["Arch_Railing"], "2F_WestBalcony_AtriumRail_01", floor2ArchGrp, new Vector3(-13.5f, SecondFloorY, 0.0f), 180f);
            PlacePrefab(pf["Arch_Railing"], "2F_WestBalcony_AtriumRail_02", floor2ArchGrp, new Vector3(-10.5f, SecondFloorY, 0.0f), 180f);
            PlaceWindowWithGlass(pf, floor2ArchGrp, glassGrp, "2F_Office_NorthAtriumGlass_W", new Vector3(-7.5f, SecondFloorY, 0.0f), 0f, stats);
            PlaceSoftWall(pf, softWallsGrp, "2F_Office_NorthBreach_Drywall_W", new Vector3(-4.5f, SecondFloorY, 0.0f), 0f, isWood: false, stats);
            PlaceDoorWithFrame(pf, floor2ArchGrp, doorsGrp, "2F_Office_SkybridgeDoor", new Vector3(-1.5f, SecondFloorY, 0.0f), 0f, stats);
            // X = +1.5 is OPEN 3m Skybridge -> Office Archway
            PlaceSoftWall(pf, softWallsGrp, "2F_Office_NorthBreach_Drywall_E", new Vector3(+4.5f, SecondFloorY, 0.0f), 0f, isWood: false, stats);
            PlaceWindowWithGlass(pf, floor2ArchGrp, glassGrp, "2F_Office_NorthAtriumGlass_E", new Vector3(+7.5f, SecondFloorY, 0.0f), 0f, stats);
            PlacePrefab(pf["Arch_Railing"], "2F_EastBalcony_AtriumRail_01", floor2ArchGrp, new Vector3(+10.5f, SecondFloorY, 0.0f), 180f);
            PlacePrefab(pf["Arch_Railing"], "2F_EastBalcony_AtriumRail_02", floor2ArchGrp, new Vector3(+13.5f, SecondFloorY, 0.0f), 180f);

            // 4. 2F South Facade (Z = -12.0) — Panoramic Glass Executive Office + Dual South Overlook Balconies
            PlacePrefab(pf["Arch_Railing"], "2F_WestBalcony_SouthRail_01", floor2ArchGrp, new Vector3(-13.5f, SecondFloorY, -12.0f), 0f);
            PlacePrefab(pf["Arch_Railing"], "2F_WestBalcony_SouthRail_02", floor2ArchGrp, new Vector3(-10.5f, SecondFloorY, -12.0f), 0f);
            PlaceWindowWithGlass(pf, floor2ArchGrp, glassGrp, "2F_Office_SouthGlass_W", new Vector3(-7.5f, SecondFloorY, -12.0f), 0f, stats);
            PlacePrefab(pf["Arch_Wall"], "2F_Office_SouthConcrete_W", floor2ArchGrp, new Vector3(-4.5f, SecondFloorY, -12.0f), 0f);
            PlaceWindowWithGlass(pf, floor2ArchGrp, glassGrp, "2F_Office_SouthGlass_C", new Vector3(-1.5f, SecondFloorY, -12.0f), 0f, stats);
            PlaceSoftWall(pf, softWallsGrp, "2F_Office_SouthBreach_Drywall", new Vector3(+1.5f, SecondFloorY, -12.0f), 0f, isWood: false, stats);
            PlacePrefab(pf["Arch_Wall"], "2F_Office_SouthConcrete_E", floor2ArchGrp, new Vector3(+4.5f, SecondFloorY, -12.0f), 0f);
            PlaceWindowWithGlass(pf, floor2ArchGrp, glassGrp, "2F_Office_SouthGlass_E", new Vector3(+7.5f, SecondFloorY, -12.0f), 0f, stats);
            PlacePrefab(pf["Arch_Railing"], "2F_EastBalcony_SouthRail_01", floor2ArchGrp, new Vector3(+10.5f, SecondFloorY, -12.0f), 0f);
            PlacePrefab(pf["Arch_Railing"], "2F_EastBalcony_SouthRail_02", floor2ArchGrp, new Vector3(+13.5f, SecondFloorY, -12.0f), 0f);

            // 5. 2F Executive Office <-> West & East Overlook Balcony Dividers (X = -9.0 & +9.0)
            PlaceSoftWall(pf, softWallsGrp, "2F_Office_WestBalcony_Drywall", new Vector3(-9.0f, SecondFloorY, -10.5f), 90f, isWood: false, stats);
            // Z = -7.5 is OPEN 3m West Balcony Walkway
            PlaceDoorWithFrame(pf, floor2ArchGrp, doorsGrp, "2F_Office_WestBalconyDoor", new Vector3(-9.0f, SecondFloorY, -4.5f), 90f, stats);
            PlacePrefab(pf["Arch_Wall"], "2F_Office_WestBalconySolid", floor2ArchGrp, new Vector3(-9.0f, SecondFloorY, -1.5f), 90f);

            PlaceSoftWall(pf, softWallsGrp, "2F_Office_EastBalcony_Wood", new Vector3(+9.0f, SecondFloorY, -10.5f), -90f, isWood: true, stats);
            // Z = -7.5 is OPEN 3m East Balcony Walkway
            PlaceDoorWithFrame(pf, floor2ArchGrp, doorsGrp, "2F_Office_EastBalconyDoor", new Vector3(+9.0f, SecondFloorY, -4.5f), -90f, stats);
            PlacePrefab(pf["Arch_Wall"], "2F_Office_EastBalconySolid", floor2ArchGrp, new Vector3(+9.0f, SecondFloorY, -1.5f), -90f);

            // 6. 2F Outer Perimeter Walls & Dual West/East Balcony Railings
            for (int i = 0; i < 10; i++)
            {
                float nx = -13.5f + i * 3.0f;
                PlacePrefab(pf["Arch_Wall"], $"2F_North_Wall_{i + 1:00}", floor2ArchGrp, new Vector3(nx, SecondFloorY, +12.0f), 180f);
            }
            float[] balconyZs = { -10.5f, -7.5f, -4.5f, -1.5f };
            for (int i = 0; i < balconyZs.Length; i++)
            {
                PlacePrefab(pf["Arch_Railing"], $"2F_WestBalcony_OuterRail_{i + 1:00}", floor2ArchGrp, new Vector3(-15.0f, SecondFloorY, balconyZs[i]), 90f);
                PlacePrefab(pf["Arch_Railing"], $"2F_EastBalcony_OuterRail_{i + 1:00}", floor2ArchGrp, new Vector3(+15.0f, SecondFloorY, balconyZs[i]), -90f);
            }
            float[] stairWrapZs = { +1.5f, +4.5f, +7.5f, +10.5f };
            for (int i = 0; i < stairWrapZs.Length; i++)
            {
                PlacePrefab(pf["Arch_Wall"], $"2F_West_StairEnclosure_{i + 1:00}", floor2ArchGrp, new Vector3(-15.0f, SecondFloorY, stairWrapZs[i]), 90f);
                PlacePrefab(pf["Arch_Wall"], $"2F_East_StairEnclosure_{i + 1:00}", floor2ArchGrp, new Vector3(+15.0f, SecondFloorY, stairWrapZs[i]), -90f);
            }

            // 7. Zone 1 Structural Pillars & 20 Open Warren Skylight Roof Trusses (Y = 6.60m)
            Vector2[] warehousePillars =
            {
                new Vector2(-15f, -12f), new Vector2(-9f, -12f), new Vector2(-3f, -12f), new Vector2(+3f, -12f), new Vector2(+9f, -12f), new Vector2(+15f, -12f),
                new Vector2(-15f,   0f), new Vector2(-9f,   0f), new Vector2(-3f,   0f), new Vector2(+3f,   0f), new Vector2(+9f,   0f), new Vector2(+15f,   0f),
                new Vector2(-15f,  +6f), new Vector2(-3f,  +6f), new Vector2(+3f,  +6f), new Vector2(+15f,  +6f),
                new Vector2(-15f, +12f), new Vector2(-9f, +12f), new Vector2(-3f, +12f), new Vector2(+3f, +12f), new Vector2(+9f, +12f), new Vector2(+15f, +12f)
            };
            for (int i = 0; i < warehousePillars.Length; i++)
            {
                Vector2 p = warehousePillars[i];
                GameObject p1 = PlacePrefab(pf["Arch_Pillar"], $"Pillar_1F_{i + 1:00}", pillarsGrp, new Vector3(p.x, 0f, p.y), 0f);
                // Trim 1F pillar height 1% (3.267m) so top cap embeds cleanly inside the 0.30m 2F slab without poking through Y=3.300m
                p1.transform.localScale = new Vector3(1f, 0.99f, 1f);
                PlacePrefab(pf["Arch_Pillar"], $"Pillar_2F_{i + 1:00}", pillarsGrp, new Vector3(p.x, SecondFloorY, p.y), 0f);
            }

            float[] trussXs = { -12f, -6f, 0f, +6f, +12f };
            float[] trussZs = { -9f, -3f, +3f, +9f };
            int trussIdx = 0;
            for (int xi = 0; xi < trussXs.Length; xi++)
            {
                for (int zi = 0; zi < trussZs.Length; zi++)
                {
                    trussIdx++;
                    PlacePrefab(pf["Arch_RoofTruss"], $"RoofTruss_Skylight_{trussIdx:00}", roofGrp, new Vector3(trussXs[xi], RoofTrussY, trussZs[zi]), 0f);
                }
            }

            // -----------------------------------------------------------------
            // F. ZONE 2 — SOUTH LOADING COURTYARD & CONTAINER ALLEY (Z: -36..-12)
            // -----------------------------------------------------------------
            PlaceArenaStaticProp(fbxPassThrough, "South_Container_CenterPassThrough", southZoneGrp, new Vector3(-5.2f, 0f, -18.2f), 14f, arenaMats);
            if (hasHdKit)
            {
                HarborDepotMaterialLibrary.PlaceHdContainer("South_Container_MidEast_Olive", southZoneGrp, new Vector3(+9.6f, 0f, -18.8f), -18f, HarborContainerVariant.Olive, hdMats);
                HarborDepotMaterialLibrary.PlaceHdContainer("South_Container_WestAlley_Oxide", southZoneGrp, new Vector3(-17.8f, 0f, -21.8f), 16f, HarborContainerVariant.OxideRed, hdMats);
                HarborDepotMaterialLibrary.PlaceHdContainer("South_Container_SW_Navy", southZoneGrp, new Vector3(-23.5f, 0f, -29.8f), 74f, HarborContainerVariant.Navy, hdMats);
                HarborDepotMaterialLibrary.PlaceHdContainer("South_Container_SE_Tan", southZoneGrp, new Vector3(+22.5f, 0f, -28.6f), -68f, HarborContainerVariant.Tan, hdMats);
            }
            else
            {
                GameObject southContEast = PlaceArenaStaticProp(fbxContainer, "South_Container_MidEast_Olive", southZoneGrp, new Vector3(+9.6f, 0f, -18.8f), -18f, arenaMats);
                _ = southContEast;
                GameObject southContWest = PlaceArenaStaticProp(fbxContainer, "South_Container_WestAlley_Rust", southZoneGrp, new Vector3(-17.8f, 0f, -21.8f), 16f, arenaMats);
                SwapMaterialByName(southContWest, "M_OliveSteel", arenaMats["M_RustSteel"]);
                GameObject southContSW = PlaceArenaStaticProp(fbxContainer, "South_Container_SW_Olive", southZoneGrp, new Vector3(-23.5f, 0f, -29.8f), 74f, arenaMats);
                _ = southContSW;
                GameObject southContSE = PlaceArenaStaticProp(fbxContainer, "South_Container_SE_Rust", southZoneGrp, new Vector3(+22.5f, 0f, -28.6f), -68f, arenaMats);
                SwapMaterialByName(southContSE, "M_OliveSteel", arenaMats["M_RustSteel"]);
            }

            // South Courtyard Jersey Barriers, Sandbags & Crate Stacks
            PlaceArenaStaticProp(fbxJersey, "South_Barrier_FrontW", southZoneGrp, new Vector3(-3.8f, 0f, -23.0f), 12f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "South_Barrier_FrontE", southZoneGrp, new Vector3(+4.2f, 0f, -23.0f), -12f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "South_Barrier_CenterGate", southZoneGrp, new Vector3(+1.8f, 0f, -15.4f), 6f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "South_Barrier_SW", southZoneGrp, new Vector3(-14.0f, 0f, -29.5f), 22f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "South_Barrier_SE", southZoneGrp, new Vector3(+14.0f, 0f, -29.5f), -22f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "South_Barrier_FarEast", southZoneGrp, new Vector3(+28.2f, 0f, -17.5f), 84f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "South_Sandbag_West", southZoneGrp, new Vector3(-11.2f, 0f, -15.6f), 155f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "South_Sandbag_East", southZoneGrp, new Vector3(+17.2f, 0f, -22.2f), -145f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "South_MilCrates_SW", southZoneGrp, new Vector3(-29.5f, 0f, -22.5f), 26f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "South_MilCrates_SE", southZoneGrp, new Vector3(+29.2f, 0f, -24.5f), -18f, arenaMats);
            PlaceArenaStaticProp(fbxFloodlight, "South_Floodlight_SW", southZoneGrp, new Vector3(-31.8f, 0f, -32.2f), 42f, arenaMats);
            PlaceArenaStaticProp(fbxFloodlight, "South_Floodlight_SE", southZoneGrp, new Vector3(+31.8f, 0f, -32.2f), -42f, arenaMats);

            // -----------------------------------------------------------------
            // G. ZONE 3 — NORTH GENERATOR YARD & OUTDOOR ELEVATED CATWALK (Z: +12..+36)
            // -----------------------------------------------------------------
            // Outdoor 3.20m Elevated Steel Catwalk (3 connected 4m platforms + dual snapped stairs + NavMeshLinks)
            float northCatwalkZ = 26.5f;
            float[] northCatwalkXs = { -4.0f, 0.0f, +4.0f };
            for (int i = 0; i < northCatwalkXs.Length; i++)
            {
                GameObject plat = PlaceArenaStaticProp(fbxCatwalkPlat, $"North_SteelCatwalk_Platform_{i + 1}", northZoneGrp, new Vector3(northCatwalkXs[i], 0f, northCatwalkZ), 0f, arenaMats);
                DisableChildByName(plat, "Guardrail_East");
                DisableChildByName(plat, "Guardrail_West");
            }
            GameObject northStairW = PlaceArenaStaticProp(fbxCatwalkStairs, "North_SteelCatwalk_Stairs_West", northZoneGrp, new Vector3(-8.20f, 0f, northCatwalkZ), -90f, arenaMats, addMeshColliders: false);
            AddSmoothCatwalkStairRampCollider(northStairW);
            GameObject northStairE = PlaceArenaStaticProp(fbxCatwalkStairs, "North_SteelCatwalk_Stairs_East", northZoneGrp, new Vector3(+8.20f, 0f, northCatwalkZ), 90f, arenaMats, addMeshColliders: false);
            AddSmoothCatwalkStairRampCollider(northStairE);

            CreateCatwalkNavMeshLink("NorthCatwalk_NavMeshLink_West", tacticalRoot.transform, new Vector3(-10.8f, 0f, northCatwalkZ), new Vector3(-5.2f, 3.20f, northCatwalkZ));
            CreateCatwalkNavMeshLink("NorthCatwalk_NavMeshLink_East", tacticalRoot.transform, new Vector3(+10.8f, 0f, northCatwalkZ), new Vector3(+5.2f, 3.20f, northCatwalkZ));

            // North Yard Shipping Containers (upgraded to arc-length-UV HD_CargoContainer_Weathered variants), Barriers, Sandbags & Hazard Depot Lanes
            if (hasHdKit)
            {
                HarborDepotMaterialLibrary.PlaceHdContainer("North_Container_West_Oxide", northZoneGrp, new Vector3(-19.0f, 0f, +21.5f), -22f, HarborContainerVariant.OxideRed, hdMats);
                HarborDepotMaterialLibrary.PlaceHdContainer("North_Container_East_Olive", northZoneGrp, new Vector3(+19.0f, 0f, +21.5f), +22f, HarborContainerVariant.Olive, hdMats);
                PlaceArenaStaticProp(fbxPassThrough, "North_Container_NW_PassThrough", northZoneGrp, new Vector3(-22.5f, 0f, +30.5f), 0f, arenaMats);
                HarborDepotMaterialLibrary.PlaceHdContainer("North_Container_NE_Navy", northZoneGrp, new Vector3(+23.5f, 0f, +30.2f), 8f, HarborContainerVariant.Navy, hdMats);
            }
            else
            {
                GameObject northContW = PlaceArenaStaticProp(fbxContainer, "North_Container_West_Rust", northZoneGrp, new Vector3(-19.0f, 0f, +21.5f), -22f, arenaMats);
                SwapMaterialByName(northContW, "M_OliveSteel", arenaMats["M_RustSteel"]);
                PlaceArenaStaticProp(fbxContainer, "North_Container_East_Olive", northZoneGrp, new Vector3(+19.0f, 0f, +21.5f), +22f, arenaMats);
                PlaceArenaStaticProp(fbxPassThrough, "North_Container_NW_PassThrough", northZoneGrp, new Vector3(-22.5f, 0f, +30.5f), 0f, arenaMats);
                GameObject northContNE = PlaceArenaStaticProp(fbxContainer, "North_Container_NE_Rust", northZoneGrp, new Vector3(+23.5f, 0f, +30.2f), 8f, arenaMats);
                SwapMaterialByName(northContNE, "M_OliveSteel", arenaMats["M_RustSteel"]);
            }

            PlaceArenaStaticProp(fbxJersey, "North_Barrier_CenterW", northZoneGrp, new Vector3(-5.8f, 0f, +17.5f), -10f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "North_Barrier_CenterE", northZoneGrp, new Vector3(+5.8f, 0f, +17.5f), +10f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "North_Barrier_MidFlankW", northZoneGrp, new Vector3(-15.2f, 0f, +15.4f), 68f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "North_Barrier_MidFlankE", northZoneGrp, new Vector3(+15.2f, 0f, +15.4f), -68f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "North_Sandbag_HazardDepot", northZoneGrp, new Vector3(0.0f, 0f, +20.2f), 0f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "North_MilCrates_NW", northZoneGrp, new Vector3(-29.5f, 0f, +16.0f), -22f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "North_MilCrates_NE", northZoneGrp, new Vector3(+29.5f, 0f, +16.0f), 22f, arenaMats);
            PlaceArenaStaticProp(fbxFloodlight, "North_Floodlight_NW", northZoneGrp, new Vector3(-31.8f, 0f, +32.2f), 138f, arenaMats);
            PlaceArenaStaticProp(fbxFloodlight, "North_Floodlight_NE", northZoneGrp, new Vector3(+31.8f, 0f, +32.2f), -138f, arenaMats);

            // -----------------------------------------------------------------
            // H. ZONE 4 — WEST & EAST FLANKING BREACH ANNEXES (X: -30..-21 & +21..+30, Z: -6..+6)
            // -----------------------------------------------------------------
            // 1. West Flanking Breach Annex (X: -30..-21, Z: -6..+6, single-story destructible outpost)
            PlaceSoftWall(pf, softWallsGrp, "WestAnnex_East_Drywall", new Vector3(-21.0f, 0f, -4.5f), -90f, isWood: false, stats);
            PlaceDoorWithFrame(pf, annexesGrp, doorsGrp, "WestAnnex_EastDoor", new Vector3(-21.0f, 0f, -1.5f), -90f, stats);
            PlaceWindowWithGlass(pf, annexesGrp, glassGrp, "WestAnnex_EastGlass", new Vector3(-21.0f, 0f, +1.5f), -90f, stats);
            // Z = +4.5 on X = -21.0 is OPEN 3m East Entry Portal

            PlacePrefab(pf["Arch_Wall"], "WestAnnex_West_Wall_S", annexesGrp, new Vector3(-30.0f, 0f, -4.5f), 90f);
            PlaceSoftWall(pf, softWallsGrp, "WestAnnex_West_Wood", new Vector3(-30.0f, 0f, -1.5f), 90f, isWood: true, stats);
            // Z = +1.5 on X = -30.0 is OPEN 3m West Perimeter Portal
            PlacePrefab(pf["Arch_Wall"], "WestAnnex_West_Wall_N", annexesGrp, new Vector3(-30.0f, 0f, +4.5f), 90f);

            PlacePrefab(pf["Arch_Wall"], "WestAnnex_South_Wall_W", annexesGrp, new Vector3(-28.5f, 0f, -6.0f), 0f);
            PlaceSoftWall(pf, softWallsGrp, "WestAnnex_South_Drywall", new Vector3(-25.5f, 0f, -6.0f), 0f, isWood: false, stats);
            // X = -22.5 on Z = -6.0 is OPEN 3m South Access Portal

            PlacePrefab(pf["Arch_Wall"], "WestAnnex_North_Wall_W", annexesGrp, new Vector3(-28.5f, 0f, +6.0f), 180f);
            PlacePrefab(pf["Arch_Wall"], "WestAnnex_North_Wall_C", annexesGrp, new Vector3(-25.5f, 0f, +6.0f), 180f);
            PlacePrefab(pf["Arch_Wall"], "WestAnnex_North_Wall_E", annexesGrp, new Vector3(-22.5f, 0f, +6.0f), 180f);

            PlacePrefab(pf["Arch_Pillar"], "WestAnnex_Pillar_SW", pillarsGrp, new Vector3(-30f, 0f, -6f), 0f);
            PlacePrefab(pf["Arch_Pillar"], "WestAnnex_Pillar_SE", pillarsGrp, new Vector3(-21f, 0f, -6f), 0f);
            PlacePrefab(pf["Arch_Pillar"], "WestAnnex_Pillar_NW", pillarsGrp, new Vector3(-30f, 0f, +6f), 0f);
            PlacePrefab(pf["Arch_Pillar"], "WestAnnex_Pillar_NE", pillarsGrp, new Vector3(-21f, 0f, +6f), 0f);

            // 2. East Cargo Bay Breach Annex (X: +21..+30, Z: -6..+6, single-story destructible outpost)
            // Z = -4.5 on X = +21.0 is OPEN 3m West Entry Portal
            PlaceWindowWithGlass(pf, annexesGrp, glassGrp, "EastAnnex_WestGlass", new Vector3(+21.0f, 0f, -1.5f), 90f, stats);
            PlaceDoorWithFrame(pf, annexesGrp, doorsGrp, "EastAnnex_WestDoor", new Vector3(+21.0f, 0f, +1.5f), 90f, stats);
            PlaceSoftWall(pf, softWallsGrp, "EastAnnex_West_Drywall", new Vector3(+21.0f, 0f, +4.5f), 90f, isWood: false, stats);

            PlacePrefab(pf["Arch_Wall"], "EastAnnex_East_Wall_S", annexesGrp, new Vector3(+30.0f, 0f, -4.5f), -90f);
            // Z = -1.5 on X = +30.0 is OPEN 3m East Perimeter Portal
            PlaceSoftWall(pf, softWallsGrp, "EastAnnex_East_Wood", new Vector3(+30.0f, 0f, +1.5f), -90f, isWood: true, stats);
            PlacePrefab(pf["Arch_Wall"], "EastAnnex_East_Wall_N", annexesGrp, new Vector3(+30.0f, 0f, +4.5f), -90f);

            PlacePrefab(pf["Arch_Wall"], "EastAnnex_South_Wall_W", annexesGrp, new Vector3(+22.5f, 0f, -6.0f), 0f);
            PlacePrefab(pf["Arch_Wall"], "EastAnnex_South_Wall_C", annexesGrp, new Vector3(+25.5f, 0f, -6.0f), 0f);
            PlacePrefab(pf["Arch_Wall"], "EastAnnex_South_Wall_E", annexesGrp, new Vector3(+28.5f, 0f, -6.0f), 0f);

            // X = +22.5 on Z = +6.0 is OPEN 3m North Access Portal
            PlaceSoftWall(pf, softWallsGrp, "EastAnnex_North_Drywall", new Vector3(+25.5f, 0f, +6.0f), 180f, isWood: false, stats);
            PlacePrefab(pf["Arch_Wall"], "EastAnnex_North_Wall_E", annexesGrp, new Vector3(+28.5f, 0f, +6.0f), 180f);

            PlacePrefab(pf["Arch_Pillar"], "EastAnnex_Pillar_SW", pillarsGrp, new Vector3(+21f, 0f, -6f), 0f);
            PlacePrefab(pf["Arch_Pillar"], "EastAnnex_Pillar_SE", pillarsGrp, new Vector3(+30f, 0f, -6f), 0f);
            PlacePrefab(pf["Arch_Pillar"], "EastAnnex_Pillar_NW", pillarsGrp, new Vector3(+21f, 0f, +6f), 0f);
            PlacePrefab(pf["Arch_Pillar"], "EastAnnex_Pillar_NE", pillarsGrp, new Vector3(+30f, 0f, +6f), 0f);

            // West & East Street Micro-Cover (connecting all 4 Zones smoothly!)
            PlaceArenaStaticProp(fbxJersey, "WestStreet_Barrier_S", annexesGrp, new Vector3(-18.0f, 0f, -8.8f), 12f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "WestStreet_Barrier_N", annexesGrp, new Vector3(-18.0f, 0f, +8.8f), -12f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "WestOuter_Sandbag", annexesGrp, new Vector3(-33.2f, 0f, -9.5f), 0f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "EastStreet_Barrier_S", annexesGrp, new Vector3(+18.0f, 0f, -8.8f), -12f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "EastStreet_Barrier_N", annexesGrp, new Vector3(+18.0f, 0f, +8.8f), 12f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "EastOuter_Sandbag", annexesGrp, new Vector3(+33.2f, 0f, +9.5f), 180f, arenaMats);

            // -----------------------------------------------------------------
            // I. 4 WIDELY SEPARATED ARMORY SUPPLY STATIONS (South, North, West Annex, East Annex)
            // -----------------------------------------------------------------
            Transform armoryGrp = CreateGroup(propsRoot.transform, "ArmorySupplyStations_04");
            (string name, Vector3 pos, float yaw)[] armorySpecs =
            {
                ("PF_ResupplyStation_SouthYard",  new Vector3( -8.8f, 0f, -23.5f),   55f),
                ("PF_ResupplyStation_NorthYard",  new Vector3(+11.8f, 0f, +29.8f),  195f),
                ("PF_ResupplyStation_WestAnnex",  new Vector3(-28.0f, 0f,  +4.2f),  135f),
                ("PF_ResupplyStation_EastAnnex",  new Vector3(+28.0f, 0f,  -4.2f),  -45f)
            };
            Transform[] armoryStations = new Transform[armorySpecs.Length];
            for (int i = 0; i < armorySpecs.Length; i++)
            {
                GameObject st = (GameObject)PrefabUtility.InstantiatePrefab(resupplyPrefab, armoryGrp);
                st.name = armorySpecs[i].name;
                st.transform.position = armorySpecs[i].pos;
                st.transform.rotation = Quaternion.Euler(0f, armorySpecs[i].yaw, 0f);
                armoryStations[i] = st.transform;
                stats.ArmoryStations++;
            }

            // -----------------------------------------------------------------
            // J. INTERACTIVE PHYSICS SANDBOX TOYS (12 Propane, 10 Extinguishers, 10 Barrels, 18 Crates, 6 Desks, 4 Shelves)
            // -----------------------------------------------------------------
            Transform propaneGrp = CreateGroup(propsRoot.transform, "PropaneTanks_12");
            Vector3[] propanePositions =
            {
                new Vector3( -2.8f, 0.02f, -20.8f),             // South Courtyard West (immediately visible on spawn!)
                new Vector3( +3.6f, 0.02f, -20.5f),             // South Courtyard East (immediately visible on spawn!)
                new Vector3(-13.2f, 0.02f, -24.5f),             // South Container Alley West
                new Vector3( -3.5f, 0.02f, +19.2f),             // North Hazard Depot W
                new Vector3( +3.2f, 0.02f, +19.4f),             // North Hazard Depot E
                new Vector3( +0.2f, 0.02f, +22.4f),             // North Hazard Depot Center
                new Vector3( -9.5f, 0.02f,  +6.5f),             // 1F Boiler Room SW
                new Vector3( -6.2f, 0.02f,  +9.2f),             // 1F Boiler Room NE
                new Vector3(-24.2f, 0.02f,  -2.2f),             // West Flanking Annex
                new Vector3(+24.2f, 0.02f,  +2.2f),             // East Cargo Bay Annex
                new Vector3( -5.0f, SecondFloorY + 0.02f, -5.5f), // 2F Panoramic Glass Office
                new Vector3(+11.8f, SecondFloorY + 0.02f, -5.8f)  // 2F East Overlook Balcony (toss down!)
            };
            for (int i = 0; i < propanePositions.Length; i++)
            {
                PlacePrefab(pf["PropaneTank"], $"PF_BH_PropaneTank_{i + 1:00}", propaneGrp, propanePositions[i], i * 31f);
                stats.PropaneTanks++;
            }

            Transform extGrp = CreateGroup(propsRoot.transform, "FireExtinguishers_10");
            Vector3[] extPositions =
            {
                new Vector3(-11.2f, 0.02f,  -9.2f),              // 1F Reception SW
                new Vector3( -4.2f, 0.02f,  -1.8f),              // 1F Reception NE
                new Vector3( +8.2f, 0.02f,  -1.2f),              // 1F Central Cargo Hall
                new Vector3( -6.5f, SecondFloorY + 0.02f, +8.6f), // 2F North Catwalk W
                new Vector3( +6.5f, SecondFloorY + 0.02f, +8.6f), // 2F North Catwalk E
                new Vector3(-27.2f, 0.02f,  -3.6f),              // West Annex SW
                new Vector3(-22.8f, 0.02f,  +2.8f),              // West Annex NE
                new Vector3(+22.8f, 0.02f,  -3.2f),              // East Annex SW
                new Vector3(+27.2f, 0.02f,  +3.4f),              // East Annex NE
                new Vector3( +7.8f, 0.02f, -15.2f)               // South Courtyard East Wall
            };
            for (int i = 0; i < extPositions.Length; i++)
            {
                PlacePrefab(pf["FireExtinguisher"], $"PF_BH_FireExtinguisher_{i + 1:00}", extGrp, extPositions[i], i * 37f);
                stats.FireExtinguishers++;
            }

            Transform barrelGrp = CreateGroup(propsRoot.transform, "ExplosiveBarrels_10");
            Vector3[] barrelPositions =
            {
                new Vector3(-10.8f, 0.02f, -19.8f), // South Courtyard West Alley
                new Vector3( +5.6f, 0.02f, -16.6f), // South Courtyard East Approach
                new Vector3(+16.2f, 0.02f, -25.8f), // South-East Container Flank
                new Vector3( -1.8f, 0.02f, +18.0f), // North Hazard Depot Chain A
                new Vector3( +1.6f, 0.02f, +18.2f), // North Hazard Depot Chain B
                new Vector3(-13.5f, 0.02f, +24.8f), // North-West Yard Approach
                new Vector3( -8.2f, 0.02f,  +8.4f), // 1F Boiler Room Hazard A
                new Vector3( +3.2f, 0.02f,  +7.8f), // 1F Cargo Hall North
                new Vector3(-18.2f, 0.02f,  -2.2f), // West Street Breach Barrel
                new Vector3(+18.2f, 0.02f,  +2.2f)  // East Street Breach Barrel
            };
            for (int i = 0; i < barrelPositions.Length; i++)
            {
                PlacePrefab(pf["ExplosiveBarrel"], $"PF_BH_ExplosiveBarrel_{i + 1:00}", barrelGrp, barrelPositions[i], i * 43f);
                stats.ExplosiveBarrels++;
            }

            Transform crateGrp = CreateGroup(propsRoot.transform, "WoodCrates_18");
            (Vector3 pos, float yaw)[] crateSpecs =
            {
                // 5 South Courtyard
                (new Vector3( -6.2f, 0.02f, -26.8f),  12f),
                (new Vector3( -5.2f, 0.02f, -26.6f), -18f),
                (new Vector3( +6.8f, 0.02f, -26.4f),  22f),
                (new Vector3(+13.4f, 0.02f, -15.6f),  -9f),
                (new Vector3(-21.2f, 0.02f, -16.8f),  16f),
                // 4 North Generator Yard
                (new Vector3( -9.2f, 0.02f, +15.2f),   8f),
                (new Vector3( +9.2f, 0.02f, +15.2f), -14f),
                (new Vector3(-14.6f, 0.02f, +29.5f),  24f),
                (new Vector3(+16.2f, 0.02f, +26.5f), -20f),
                // 4 Central 1F Cargo Hall & Lobby
                (new Vector3( +1.2f, 0.02f,  -8.4f),  10f),
                (new Vector3( +2.2f, 0.02f,  -8.2f), -16f),
                (new Vector3( +6.8f, 0.02f,  +6.4f),  14f),
                (new Vector3( +7.8f, 0.02f,  +6.6f), -22f),
                // 2 West Annex
                (new Vector3(-23.2f, 0.02f,  -3.8f),  18f),
                (new Vector3(-28.2f, 0.02f,  -2.0f), -12f),
                // 3 East Cargo Bay Annex
                (new Vector3(+23.4f, 0.02f,  +3.8f),  15f),
                (new Vector3(+24.4f, 0.02f,  +3.6f), -18f),
                (new Vector3(+27.8f, 0.02f,  +1.2f),  26f)
            };
            for (int i = 0; i < crateSpecs.Length; i++)
            {
                PlacePrefab(pf["WoodCrate"], $"PF_BH_WoodCrate_{i + 1:00}", crateGrp, crateSpecs[i].pos, crateSpecs[i].yaw);
                stats.WoodCrates++;
            }

            Transform deskGrp = CreateGroup(propsRoot.transform, "OfficeDesks_06");
            (Vector3 pos, float yaw)[] deskSpecs =
            {
                // 2 Central 1F Reception Lobby
                (new Vector3(-10.2f, 0.02f, -6.2f),   0f),
                (new Vector3( -6.8f, 0.02f, -2.5f),  18f),
                // 2 Central 2F Panoramic Glass Executive Office
                (new Vector3( -4.2f, SecondFloorY + 0.02f, -8.4f),  10f),
                (new Vector3( +4.2f, SecondFloorY + 0.02f, -8.4f), -12f),
                // 2 West Flanking Breach Annex
                (new Vector3(-25.8f, 0.02f, -1.2f),  90f),
                (new Vector3(-24.8f, 0.02f, +3.6f),   0f)
            };
            for (int i = 0; i < deskSpecs.Length; i++)
            {
                PlacePrefab(pf["OfficeDesk"], $"PF_BH_OfficeDesk_{i + 1:00}", deskGrp, deskSpecs[i].pos, deskSpecs[i].yaw);
                stats.OfficeDesks++;
            }

            Transform shelfGrp = CreateGroup(propsRoot.transform, "SteelShelves_04");
            (Vector3 pos, float yaw)[] shelfSpecs =
            {
                // 2 Central 1F Cargo Hall
                (new Vector3( +2.0f, 0.02f, +10.2f),  0f),
                (new Vector3( +6.5f, 0.02f, -10.2f),  0f),
                // 2 East Cargo Bay Annex
                (new Vector3(+25.8f, 0.02f,  -4.5f),  0f),
                (new Vector3(+28.4f, 0.02f,  +4.2f), 90f)
            };
            for (int i = 0; i < shelfSpecs.Length; i++)
            {
                PlacePrefab(pf["SteelShelf"], $"PF_BH_SteelShelf_{i + 1:00}", shelfGrp, shelfSpecs[i].pos, shelfSpecs[i].yaw);
                stats.SteelShelves++;
            }

            // -----------------------------------------------------------------
            // J2. Phase 17 Industrial Realism Upgrade: Overhead Trusses, HVAC Ducts, High-Bay LED Lights,
            //     Storytelling Props (Truck, Forklifts, Vaultable Hesco Barriers, Generators),
            //     Weathering Decals & Exterior Horizon Skyline Ring (Zero Empty Void!)
            // -----------------------------------------------------------------
            if (hasHdKit)
            {
                AddBreachHouseIndustrialPolish(archRoot.transform, southZoneGrp, northZoneGrp, floor1ArchGrp, hdMats, hdDecalMats, stats);
            }

            // -----------------------------------------------------------------
            // K. Golden-Afternoon Daylight Sky, Sun, Crisp Interior Fill Lights, ReflectionProbes & LightProbes
            // -----------------------------------------------------------------
            ConfigureBreachHouseLighting(lightingRoot.transform, skyboxMat);

            // -----------------------------------------------------------------
            // L. Player Spawn (0, 0.1, -25.5 facing North), Player Prefab & Title Orbit Camera
            // -----------------------------------------------------------------
            GameObject playerSpawnGo = new GameObject("PlayerSpawnPoint");
            playerSpawnGo.transform.SetParent(tacticalRoot.transform, false);
            playerSpawnGo.transform.position = new Vector3(0f, 0.10f, -25.5f);
            playerSpawnGo.transform.rotation = Quaternion.identity; // Facing +Z North straight at 2-story Breach Complex!

            GameObject playerInstance = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerInstance.name = "TacOps_Player";
            playerInstance.transform.SetPositionAndRotation(playerSpawnGo.transform.position, playerSpawnGo.transform.rotation);

            Camera mainCamera = FindDeepChild(playerInstance.transform, "MainCamera").GetComponent<Camera>();
            Camera viewmodelCamera = FindDeepChild(playerInstance.transform, "ViewmodelCamera").GetComponent<Camera>();
            Camera uiCamera = FindDeepChild(playerInstance.transform, "UICamera").GetComponent<Camera>();
            Transform cameraEffectsHolder = FindDeepChild(playerInstance.transform, "CameraEffectsHolder");
            CinemachineBrain mainCameraBrain = mainCamera.GetComponent<CinemachineBrain>();

            UniversalAdditionalCameraData mainUacd = mainCamera.GetUniversalAdditionalCameraData();
            mainCamera.farClipPlane = HarborDepotMaterialLibrary.DefaultCameraFarClip;
            mainUacd.renderPostProcessing = true;
            mainUacd.cameraStack.Clear();
            mainUacd.cameraStack.Add(viewmodelCamera);
            mainUacd.cameraStack.Add(uiCamera);

            if (mainCamera.GetComponent<TacOps.Audio.TacOpsAudioLimiter>() == null)
            {
                mainCamera.gameObject.AddComponent<TacOps.Audio.TacOpsAudioLimiter>();
            }

            // Title Orbit Camera gliding over the entire 72m x 72m 2-Story Breach Complex + coastal skyline
            GameObject orbitCenterGo = new GameObject("OrbitCenterPoint");
            orbitCenterGo.transform.SetParent(tacticalRoot.transform, false);
            orbitCenterGo.transform.position = new Vector3(0f, 3.2f, 0.0f);

            GameObject orbitCamGo = new GameObject("TitleOrbitCam");
            orbitCamGo.transform.SetParent(tacticalRoot.transform, false);
            float startRad = -118f * Mathf.Deg2Rad;
            orbitCamGo.transform.position = orbitCenterGo.transform.position + new Vector3(Mathf.Cos(startRad) * 34.5f, 15.5f, Mathf.Sin(startRad) * 34.5f);
            orbitCamGo.transform.LookAt(orbitCenterGo.transform.position + Vector3.up * 0.4f, Vector3.up);
            CinemachineCamera titleOrbitCam = orbitCamGo.AddComponent<CinemachineCamera>();
            LensSettings orbitLens = titleOrbitCam.Lens;
            orbitLens.FieldOfView = 58f;
            orbitLens.NearClipPlane = 0.1f;
            orbitLens.FarClipPlane = HarborDepotMaterialLibrary.DefaultCameraFarClip;
            titleOrbitCam.Lens = orbitLens;
            titleOrbitCam.Priority = 20;

            // -----------------------------------------------------------------
            // M. 40 Tactical CoverPoints (1F & 2F across all 4 Zones) + 20 FFA Spawn Nodes
            // -----------------------------------------------------------------
            List<TacOpsCoverPoint> coverPoints = PlaceBreachHouseCoverPoints(tacticalRoot.transform, stats);
            CreateBreachHouseEnemySpawns(tacticalRoot.transform, out Transform[] primarySpawns, out Transform[] flankSpawns, stats);

            // -----------------------------------------------------------------
            // N. Full UI + WorldDamagePopup + Core Managers (DebrisPool, Audio, VFX, Squad, Wave, ArmoryShop, GameLoop)
            // -----------------------------------------------------------------
            TacOpsUiAssembler.BuildResult uiResult = TacOpsUiAssembler.BuildCompleteUi(uiAssets, uiCamera, parent: null, ensureEventSystem: true);
            TacOpsWorldDamagePopup damagePopup = uiResult.HudCanvas != null
                ? uiResult.HudCanvas.GetComponent<TacOpsWorldDamagePopup>()
                : null;
            if (damagePopup == null && uiResult.HudCanvas != null)
            {
                damagePopup = uiResult.HudCanvas.gameObject.AddComponent<TacOpsWorldDamagePopup>();
                damagePopup.Configure(uiResult.HudCanvas, uiAssets);
            }
            stats.WorldDamagePopupWired = damagePopup != null;

            // Pre-warmed Layer-15 60-Shard Debris Pool
            GameObject debrisPoolGo = new GameObject("TacOps_DebrisPool");
            debrisPoolGo.transform.SetParent(managersRoot.transform, false);
            debrisPoolGo.AddComponent<TacOpsDebrisPool>();

            // Audio Manager (base library + ALL 30 Breach WAVs bound!)
            GameObject audioGo = new GameObject("TacOps_AudioManager");
            audioGo.transform.SetParent(managersRoot.transform, false);
            TacOpsAudioManager audioMgr = audioGo.AddComponent<TacOpsAudioManager>();
            SerializedObject audioSo = new SerializedObject(audioMgr);
            audioSo.FindProperty("library").objectReferenceValue = audioLibrary;
            audioSo.ApplyModifiedPropertiesWithoutUndo();
            stats.BreachAudioClipsBound = TacOpsSceneBuilder.BindBreachAudioClips(audioMgr, out stats.BreachAudioClipsNull);

            // VFX Manager
            GameObject vfxGo = new GameObject("TacOps_VfxManager");
            vfxGo.transform.SetParent(managersRoot.transform, false);
            TacOpsVfxManager vfxMgr = vfxGo.AddComponent<TacOpsVfxManager>();
            vfxMgr.SetDecalMaterials(decalBulletConcrete, decalBulletMetal, decalScorch);
            SerializedObject vfxSo = new SerializedObject(vfxMgr);
            SerializedProperty tracerProp = vfxSo.FindProperty("tracerSpeed");
            if (tracerProp != null) tracerProp.floatValue = 560f;
            vfxSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(vfxMgr);

            // Squad Coordinator (40 CoverPoints)
            GameObject squadGo = new GameObject("TacOps_SquadCoordinator");
            squadGo.transform.SetParent(managersRoot.transform, false);
            TacOpsSquadCoordinator squadCoord = squadGo.AddComponent<TacOpsSquadCoordinator>();
            SerializedObject squadSo = new SerializedObject(squadCoord);
            squadSo.FindProperty("playerTransform").objectReferenceValue = playerInstance.transform;
            SerializedProperty cpProp = squadSo.FindProperty("coverPoints");
            cpProp.arraySize = coverPoints.Count;
            for (int i = 0; i < coverPoints.Count; i++)
            {
                cpProp.GetArrayElementAtIndex(i).objectReferenceValue = coverPoints[i];
            }
            squadSo.ApplyModifiedPropertiesWithoutUndo();

            // Runtime Enemy Container
            GameObject enemyContainerGo = new GameObject("Enemies_Runtime");
            enemyContainerGo.transform.SetParent(managersRoot.transform, false);

            // Wave Director (20 Widely Distributed FFA Spawn Nodes)
            GameObject waveGo = new GameObject("TacOps_WaveDirector");
            waveGo.transform.SetParent(managersRoot.transform, false);
            TacOpsWaveDirector waveDirector = waveGo.AddComponent<TacOpsWaveDirector>();
            waveDirector.ConfigureWiring(
                enemyDataAssets[EnemyRole.Rifleman],
                enemyDataAssets[EnemyRole.Rusher],
                enemyDataAssets[EnemyRole.HeavyGunner],
                enemyDataAssets[EnemyRole.Commander],
                primarySpawns,
                flankSpawns,
                squadCoord,
                playerInstance.transform);

            SerializedObject waveSo = new SerializedObject(waveDirector);
            waveSo.FindProperty("fallbackRiflemanPrefab").objectReferenceValue = enemyPrefabs[EnemyRole.Rifleman];
            waveSo.FindProperty("fallbackRusherPrefab").objectReferenceValue = enemyPrefabs[EnemyRole.Rusher];
            waveSo.FindProperty("fallbackHeavyPrefab").objectReferenceValue = enemyPrefabs[EnemyRole.HeavyGunner];
            waveSo.FindProperty("fallbackCommanderPrefab").objectReferenceValue = enemyPrefabs[EnemyRole.Commander];
            waveSo.FindProperty("enemyContainer").objectReferenceValue = enemyContainerGo.transform;
            waveSo.ApplyModifiedPropertiesWithoutUndo();

            // Game Loop + Interactive Armory Shop
            GameObject loopGo = new GameObject("TacOps_GameLoop");
            loopGo.transform.SetParent(managersRoot.transform, false);
            TacOpsArmoryShop armoryShop = loopGo.AddComponent<TacOpsArmoryShop>();
            stats.ArmoryShopWired = armoryShop != null;
            TacOpsGameLoop gameLoop = loopGo.AddComponent<TacOpsGameLoop>();
            InputActionAsset inputActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(TacOpsSceneBuilder.InputActionsPath);
            gameLoop.ConfigureWiring(
                waveDirector,
                squadCoord,
                playerInstance.transform,
                playerSpawnGo.transform,
                mainCamera,
                viewmodelCamera,
                cameraEffectsHolder,
                mainCameraBrain,
                titleOrbitCam,
                orbitCenterGo.transform,
                inputActions);
            SerializedObject loopSo = new SerializedObject(gameLoop);
            loopSo.FindProperty("orbitRadius").floatValue = 34.5f;
            loopSo.FindProperty("orbitHeight").floatValue = 15.5f;
            loopSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(gameLoop);

            // -----------------------------------------------------------------
            // O. Bake & Verify Continuous Layer-10-ONLY NavMesh (72x72m + Dual Staircases + 2F + North Catwalk!)
            // -----------------------------------------------------------------
            TacOpsStairGeometry.FitScene();
            BakeAndVerifyContinuousNavMesh(tacticalRoot.transform, playerSpawnGo.transform, primarySpawns, flankSpawns, armoryStations, coverPoints, stats);

            // -----------------------------------------------------------------
            // P. Scene Integrity Audit & Save
            // -----------------------------------------------------------------
            AuditSceneIntegrity(scene, stats);

            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            if (!saved)
            {
                throw new InvalidOperationException($"Failed to save scene at {ScenePath}");
            }
        }

        private static Dictionary<string, Material> LoadArenaMaterialLookup()
        {
            string[] names =
            {
                "M_WeatheredConcrete",
                "M_OliveSteel",
                "M_RustSteel",
                "M_DarkGunmetal",
                "M_SteelGrating",
                "M_SandbagBurlap",
                "M_CratePolymer",
                "M_WoodPlanks",
                "M_HazardStripe",
                "M_FloodlightLens",
                "M_WarningBeacon"
            };
            var dict = new Dictionary<string, Material>(StringComparer.Ordinal);
            for (int i = 0; i < names.Length; i++)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/TacOps/Materials/Arena/{names[i]}.mat");
                if (m != null)
                {
                    dict[names[i]] = m;
                }
            }
            return dict;
        }

        private static GameObject PlaceArenaStaticProp(
            GameObject fbx,
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            Dictionary<string, Material> arenaMats,
            bool addMeshColliders = true)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(fbx, parent);
            go.name = name;
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            go.transform.localScale = Vector3.one;

            ApplyMaterialsByName(go, arenaMats);
            TacOpsLayers.SetLayerRecursively(go, TacOpsLayers.Environment);

            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.isStatic = true;
            }

            if (addMeshColliders)
            {
                foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh != null && mf.GetComponent<Collider>() == null)
                    {
                        MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        mc.convex = false;
                    }
                }
            }

            return go;
        }

        private static void SwapMaterialByName(GameObject root, string oldMaterialName, Material newMaterial)
        {
            if (root == null || newMaterial == null) return;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] shared = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null) continue;
                    string clean = shared[i].name.Replace(" (Instance)", string.Empty);
                    if (string.Equals(clean, oldMaterialName, StringComparison.Ordinal))
                    {
                        shared[i] = newMaterial;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = shared;
            }
        }

        private static void DisableChildByName(GameObject root, string childName)
        {
            Transform found = FindDeepChild(root.transform, childName);
            if (found != null) found.gameObject.SetActive(false);
        }

        private static void AddSmoothCatwalkStairRampCollider(GameObject stairsRoot)
        {
            GameObject ramp = new GameObject("Stairs_WalkableRampCollider");
            ramp.layer = TacOpsLayers.Environment;
            ramp.isStatic = true;
            ramp.transform.SetParent(stairsRoot.transform, false);
            ramp.transform.localPosition = new Vector3(0f, 1.50f, 0f);
            ramp.transform.localRotation = Quaternion.Euler(36.027f, 0f, 0f);
            BoxCollider box = ramp.AddComponent<BoxCollider>();
            box.size = new Vector3(1.52f, 0.22f, 5.46f);

            GameObject topLip = new GameObject("Stairs_TopLandingLip");
            topLip.layer = TacOpsLayers.Environment;
            topLip.isStatic = true;
            topLip.transform.SetParent(stairsRoot.transform, false);
            topLip.transform.localPosition = new Vector3(0f, 3.10f, -2.18f);
            BoxCollider lipBox = topLip.AddComponent<BoxCollider>();
            lipBox.size = new Vector3(1.56f, 0.20f, 0.45f);

            for (int side = -1; side <= 1; side += 2)
            {
                GameObject rail = new GameObject(side < 0 ? "Stairs_SideRail_L" : "Stairs_SideRail_R");
                rail.layer = TacOpsLayers.Environment;
                rail.isStatic = true;
                rail.transform.SetParent(stairsRoot.transform, false);
                rail.transform.localPosition = new Vector3(side * 0.80f, 2.05f, 0f);
                rail.transform.localRotation = Quaternion.Euler(36.027f, 0f, 0f);
                BoxCollider railBox = rail.AddComponent<BoxCollider>();
                railBox.size = new Vector3(0.08f, 1.05f, 5.40f);
            }
        }

        private static void CreateCatwalkNavMeshLink(string name, Transform parent, Vector3 startWorld, Vector3 endWorld)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = Vector3.zero;
            NavMeshLink link = go.AddComponent<NavMeshLink>();
            link.agentTypeID = 0;
            link.startPoint = startWorld;
            link.endPoint = endWorld;
            link.width = 1.45f;
            link.bidirectional = true;
            link.autoUpdate = false;
        }

        private static void PlaceSoftWall(
            Dictionary<string, GameObject> pf,
            Transform parent,
            string name,
            Vector3 pos,
            float yaw,
            bool isWood,
            BreachBuildStats stats)
        {
            PlacePrefab(pf[isWood ? "SoftWall_Wood" : "SoftWall_Drywall"], name, parent, pos, yaw);
            if (isWood) stats.SoftWallsWood++;
            else stats.SoftWallsDrywall++;
        }

        private static void PlaceDoorWithFrame(
            Dictionary<string, GameObject> pf,
            Transform archParent,
            Transform doorParent,
            string baseName,
            Vector3 pos,
            float yaw,
            BreachBuildStats stats)
        {
            PlacePrefab(pf["Arch_DoorSlot"], $"{baseName}_WallSlot", archParent, pos, yaw);
            PlacePrefab(pf["DestructibleDoor"], $"{baseName}_Door", doorParent, pos, yaw);
            stats.DestructibleDoors++;
        }

        private static void PlaceWindowWithGlass(
            Dictionary<string, GameObject> pf,
            Transform archParent,
            Transform glassParent,
            string baseName,
            Vector3 pos,
            float yaw,
            BreachBuildStats stats)
        {
            PlacePrefab(pf["Arch_WindowSlot"], $"{baseName}_WallSlot", archParent, pos, yaw);
            PlacePrefab(pf["BreakableGlass"], $"{baseName}_Glass", glassParent, pos + new Vector3(0f, WindowSillOffsetY, 0f), yaw);
            stats.BreakableGlass++;
        }

        private static GameObject PlacePrefab(GameObject prefab, string name, Transform parent, Vector3 pos, float yawDeg)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            go.transform.localScale = Vector3.one;
            return go;
        }

        // =====================================================================
        // 3b. Phase 17 Industrial Fixtures, Storytelling Props, Decals & Skyline
        // =====================================================================

        private static void AddBreachHouseIndustrialPolish(
            Transform archRoot,
            Transform southZoneGrp,
            Transform northZoneGrp,
            Transform floor1ArchGrp,
            Dictionary<string, Material> hdMats,
            Dictionary<string, Material> hdDecalMats,
            BreachBuildStats stats)
        {
            GameObject decorRoot = new GameObject("Overhead_Fixtures_And_Decals_L0");
            decorRoot.layer = TacOpsLayers.Default;
            Transform fixtureGrp = CreateGroup(decorRoot.transform, "Warehouse_Trusses_Ducts_HighBayLights");
            Transform decalGrp = CreateGroup(decorRoot.transform, "Yard_And_Floor_Weathering_Decals");

            // 1. Overhead open-web steel trusses (3 x 8m = 24m clear span inside 30m warehouse) & HVAC ducts
            float[] spanXs = { -8f, 0f, +8f };
            float[] trussZs = { -9f, -3f, +3f, +9f };
            for (int zi = 0; zi < trussZs.Length; zi++)
            {
                for (int xi = 0; xi < spanXs.Length; xi++)
                {
                    HarborDepotMaterialLibrary.PlaceHdCeilingTruss(
                        $"BH_CeilingTruss_Z{zi + 1}_X{xi + 1}",
                        fixtureGrp,
                        new Vector3(spanXs[xi], RoofTrussY - 0.78f, trussZs[zi]),
                        0f,
                        hdMats,
                        castShadows: false);
                    stats.HdTrussesAndDucts++;
                }
            }
            float[] ductZs = { -6.0f, +6.0f };
            for (int zi = 0; zi < ductZs.Length; zi++)
            {
                for (int xi = 0; xi < spanXs.Length; xi++)
                {
                    HarborDepotMaterialLibrary.PlaceHdVentDuct(
                        $"BH_VentDuct_{zi + 1}_X{xi + 1}",
                        fixtureGrp,
                        new Vector3(spanXs[xi], RoofTrussY - 0.85f, ductZs[zi]),
                        0f,
                        hdMats);
                    stats.HdTrussesAndDucts++;
                }
            }

            // 2. Physical HD_HighBayLight fixtures seated directly above EVERY 1F & 2F practical interior bounce light!
            (string name, float x, float ceilingY, float z)[] lampCoords =
            {
                // 1F slab-covered rooms (ceiling underside Y = 3.00m)
                ("BH_Lamp_1F_Reception",     -8.5f, SecondFloorY - 0.28f, -5.5f),
                ("BH_Lamp_1F_BoilerRoom",    -8.5f, SecondFloorY - 0.28f, +7.5f),
                ("BH_Lamp_1F_CargoHall_S",   +5.5f, SecondFloorY - 0.28f, -5.5f),
                ("BH_Lamp_1F_CargoHall_N",   +5.5f, SecondFloorY - 0.28f, +7.5f),
                ("BH_Lamp_1F_Crossroads",    -1.5f, SecondFloorY - 0.28f, -1.5f),
                ("BH_Lamp_1F_WestCorridor", -13.2f, SecondFloorY - 0.28f, -7.0f),
                ("BH_Lamp_1F_EastCorridor", +13.2f, SecondFloorY - 0.28f, -7.0f),
                // Double-height stairwell atriums (hung beneath Y = 5.84m roof trusses)
                ("BH_Lamp_Atrium_West",     -12.2f, RoofTrussY - 0.74f,   +3.4f),
                ("BH_Lamp_Atrium_East",     +12.2f, RoofTrussY - 0.74f,   +3.4f),
                // 2F Executive Office, Skybridge & North Catwalk
                ("BH_Lamp_2F_Office_W",      -5.0f, RoofTrussY - 0.74f,   -6.0f),
                ("BH_Lamp_2F_Office_E",      +5.0f, RoofTrussY - 0.74f,   -6.0f),
                ("BH_Lamp_2F_Skybridge",      0.0f, RoofTrussY - 0.74f,   +3.0f),
                ("BH_Lamp_2F_Catwalk_W",     -7.5f, RoofTrussY - 0.74f,   +9.0f),
                ("BH_Lamp_2F_Catwalk_E",     +7.5f, RoofTrussY - 0.74f,   +9.0f)
            };
            for (int i = 0; i < lampCoords.Length; i++)
            {
                var l = lampCoords[i];
                HarborDepotMaterialLibrary.PlaceHdHighBayLight(
                    l.name, fixtureGrp, null, l.x, l.ceilingY, l.z, 0f, hdMats, addPracticalLight: false);
                stats.HdHighBayLights++;
            }

            // 3. Tactical storytelling & interior CQB cover (all clear of 20 spawns, 40 cover points, 4 armories & stair tops!)
            HarborDepotMaterialLibrary.PlaceHdTacticalTruck("BH_TacticalTruck_SouthWestYard", southZoneGrp, new Vector3(-27.2f, 0f, -14.2f), 86f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdForklift("BH_Forklift_SouthApron", southZoneGrp, new Vector3(+12.6f, 0f, -24.2f), -42f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdForklift("BH_Forklift_1F_CargoHall", floor1ArchGrp, new Vector3(+9.6f, 0f, -6.2f), 165f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("BH_Hesco_SouthVault", southZoneGrp, new Vector3(-0.2f, 0f, -31.8f), 0f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("BH_Hesco_NorthVault", northZoneGrp, new Vector3(+12.2f, 0f, +21.2f), -16f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdGeneratorUnit("BH_Generator_EastYard", southZoneGrp, new Vector3(+28.8f, 0f, -11.5f), -90f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdGeneratorUnit("BH_Generator_NorthWest", northZoneGrp, new Vector3(-31.8f, 0f, +11.4f), +90f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("BH_CableSpool_NorthEast", northZoneGrp, new Vector3(+31.2f, 0f, +11.2f), 24f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("BH_CableSpool_NorthMidW", northZoneGrp, new Vector3(-11.4f, 0f, +20.4f), -30f, hdMats);

            // Stage 3 Interior Enrichment: 1F Reception/Boiler/Cargo CQB cover + 2F Skybridge/Office/Catwalk tactical cover
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("BH_1F_Hesco_Reception", floor1ArchGrp, new Vector3(-7.8f, 0f, -5.2f), 14f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("BH_1F_CableSpool_Boiler", floor1ArchGrp, new Vector3(-10.2f, 0f, +8.4f), 32f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdGeneratorUnit("BH_1F_Generator_Boiler", floor1ArchGrp, new Vector3(-6.2f, 0f, +9.6f), 0f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("BH_1F_Hesco_CargoN", floor1ArchGrp, new Vector3(+6.8f, 0f, +6.2f), -18f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("BH_1F_CableSpool_CargoMid", floor1ArchGrp, new Vector3(+3.2f, 0f, +1.8f), -24f, hdMats);

            // Offset compact spool cover to West rail of the 6m Skybridge so the East lane (X=-0.5..+2.8) stays wide open for 2F NavMesh!
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("BH_2F_CableSpool_Skybridge", floor1ArchGrp, new Vector3(-1.85f, SecondFloorY, +3.0f), 12f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("BH_2F_CableSpool_OfficeW", floor1ArchGrp, new Vector3(-7.4f, SecondFloorY, -7.8f), 18f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("BH_2F_Hesco_OfficeMid", floor1ArchGrp, new Vector3(+1.0f, SecondFloorY, -7.4f), 90f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("BH_2F_CableSpool_CatW", floor1ArchGrp, new Vector3(-6.8f, SecondFloorY, +9.8f), -15f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("BH_2F_CableSpool_CatE", floor1ArchGrp, new Vector3(+6.8f, SecondFloorY, +9.8f), 25f, hdMats);

            // Stage 3 Zone Orientation Color-Coded Wall Trim Bands (Layer 0, zero collider — instant indoor spatial orientation!)
            Material zoneAmberMat = HarborDepotMaterialLibrary.GetMatOrFallback(hdMats, "Mat_HD_HazardStripe");
            Material zoneCyanMat = HarborDepotMaterialLibrary.GetMatOrFallback(hdMats, "Mat_HD_Container_Navy");
            Material zoneRedMat = HarborDepotMaterialLibrary.GetMatOrFallback(hdMats, "Mat_HD_Container_OxideRed");
            if (zoneAmberMat != null)
            {
                // Zone A: 1F West Reception / Stairwell Amber Stripe
                HarborDepotMaterialLibrary.CreateVisualBox("BH_ZoneBand_1F_WestA", fixtureGrp, new Vector3(-14.78f, 2.55f, -3.5f), Quaternion.identity, new Vector3(0.06f, 0.24f, 14.0f), zoneAmberMat, castShadows: false);
                HarborDepotMaterialLibrary.CreateVisualBox("BH_ZoneBand_2F_Skybridge", fixtureGrp, new Vector3(0.0f, SecondFloorY + 0.14f, +0.2f), Quaternion.identity, new Vector3(5.8f, 0.16f, 0.08f), zoneAmberMat, castShadows: false);
            }
            if (zoneCyanMat != null)
            {
                // Zone B: 1F East Cargo Hall Steel-Blue Trim Band
                HarborDepotMaterialLibrary.CreateVisualBox("BH_ZoneBand_1F_EastB", fixtureGrp, new Vector3(+14.78f, 2.55f, -3.5f), Quaternion.identity, new Vector3(0.06f, 0.24f, 14.0f), zoneCyanMat, castShadows: false);
            }
            if (zoneRedMat != null)
            {
                // Zone C: 1F North Boiler / Loading Oxide-Red Trim Band
                HarborDepotMaterialLibrary.CreateVisualBox("BH_ZoneBand_1F_NorthC", fixtureGrp, new Vector3(0.0f, 2.55f, +11.78f), Quaternion.identity, new Vector3(24.0f, 0.24f, 0.06f), zoneRedMat, castShadows: false);
            }

            // 4. 24 Crisp URP Ground Weathering Decals across the 72m yard & warehouse floor
            hdDecalMats.TryGetValue("Decal_AsphaltCrack_01", out Material crackMat);
            hdDecalMats.TryGetValue("Decal_OilStain_01", out Material oilMat);
            hdDecalMats.TryGetValue("Decal_LaneStencil_01", out Material stencilMat);
            hdDecalMats.TryGetValue("Decal_TireMarks_01", out Material tireMat);

            (string name, Vector3 pos, float yaw, float w, float h, Material mat, float fade)[] decals =
            {
                // 4 BAY 07 Stencils
                ("BH_Decal_Stencil_SouthSpawn", new Vector3(  0.0f, 0f, -21.8f),   0f, 5.2f, 5.2f, stencilMat, 0.84f),
                ("BH_Decal_Stencil_NorthYard",  new Vector3(  0.0f, 0f, +15.2f), 180f, 5.0f, 5.0f, stencilMat, 0.82f),
                ("BH_Decal_Stencil_WestDock",   new Vector3(-18.0f, 0f,  -4.5f), -90f, 4.2f, 4.2f, stencilMat, 0.80f),
                ("BH_Decal_Stencil_EastDock",   new Vector3(+18.0f, 0f,  -4.5f), +90f, 4.2f, 4.2f, stencilMat, 0.80f),
                // 6 Tire Marks
                ("BH_Decal_Tire_SW_Truck",      new Vector3(-21.2f, 0f, -14.2f),  84f, 2.5f, 7.6f, tireMat,    0.70f),
                ("BH_Decal_Tire_SouthCenter",   new Vector3( -0.5f, 0f, -27.2f),  12f, 2.5f, 8.2f, tireMat,    0.66f),
                ("BH_Decal_Tire_SouthEast",     new Vector3(+10.8f, 0f, -26.5f), -32f, 2.2f, 6.8f, tireMat,    0.64f),
                ("BH_Decal_Tire_NorthWest",     new Vector3(-12.5f, 0f, +26.8f), +22f, 2.5f, 7.6f, tireMat,    0.66f),
                ("BH_Decal_Tire_NorthEast",     new Vector3(+14.8f, 0f, +24.2f), -18f, 2.5f, 7.6f, tireMat,    0.66f),
                ("BH_Decal_Tire_1F_Cargo",      new Vector3( +9.6f, 0f,  -1.2f), -12f, 1.9f, 5.8f, tireMat,    0.60f),
                // 7 Oil Stains beneath truck, forklifts & generators
                ("BH_Decal_Oil_Truck",          new Vector3(-27.2f, 0f, -14.2f),  18f, 3.2f, 2.6f, oilMat,     0.80f),
                ("BH_Decal_Oil_ForkliftS",      new Vector3(+12.6f, 0f, -24.2f), -28f, 2.5f, 2.2f, oilMat,     0.76f),
                ("BH_Decal_Oil_Forklift1F",     new Vector3( +9.6f, 0f,  -6.2f),  44f, 2.4f, 2.1f, oilMat,     0.74f),
                ("BH_Decal_Oil_GenE",           new Vector3(+28.8f, 0f, -11.5f),  90f, 2.8f, 2.4f, oilMat,     0.80f),
                ("BH_Decal_Oil_GenNW",          new Vector3(-31.6f, 0f, +11.4f),  10f, 2.8f, 2.4f, oilMat,     0.80f),
                ("BH_Decal_Oil_Boiler1F",       new Vector3( -7.8f, 0f,  +8.2f), 125f, 2.6f, 2.2f, oilMat,     0.72f),
                ("BH_Decal_Oil_NorthDepot",     new Vector3( +0.5f, 0f, +22.5f), -62f, 2.6f, 2.3f, oilMat,     0.72f),
                // 7 Asphalt & Concrete Cracks
                ("BH_Decal_Crack_SouthW",       new Vector3(-11.5f, 0f, -26.2f),  24f, 4.6f, 4.6f, crackMat,   0.70f),
                ("BH_Decal_Crack_SouthE",       new Vector3(+18.5f, 0f, -16.5f), 112f, 4.4f, 4.4f, crackMat,   0.68f),
                ("BH_Decal_Crack_NorthW",       new Vector3(-24.2f, 0f, +17.5f),  66f, 4.6f, 4.6f, crackMat,   0.70f),
                ("BH_Decal_Crack_NorthE",       new Vector3(+24.2f, 0f, +18.5f), -42f, 4.6f, 4.6f, crackMat,   0.70f),
                ("BH_Decal_Crack_WestStreet",   new Vector3(-18.0f, 0f,  +3.2f),  95f, 4.0f, 4.0f, crackMat,   0.66f),
                ("BH_Decal_Crack_EastStreet",   new Vector3(+18.0f, 0f,  +5.2f), -78f, 4.0f, 4.0f, crackMat,   0.66f),
                ("BH_Decal_Crack_1F_Center",    new Vector3( +3.2f, 0f,  -2.5f),  38f, 4.2f, 4.2f, crackMat,   0.58f)
            };
            for (int i = 0; i < decals.Length; i++)
            {
                var d = decals[i];
                HarborDepotMaterialLibrary.PlaceWeatheringDecal(d.name, decalGrp, d.pos, d.yaw, d.w, d.h, d.mat, d.fade, 80f);
                stats.HdWeatheringDecals++;
            }

            // 5. Exterior Horizon Skyline Ring outside BreachHouse's +/-36m perimeter wall (Layer 0, zero NavMesh cost!)
            (string name, Vector3 pos, float yaw)[] cranes =
            {
                ("BH_Skyline_Crane_NW",  new Vector3(-38f, 0f, +70f),  +6f),
                ("BH_Skyline_Crane_Mid", new Vector3( +2f, 0f, +76f),  -2f),
                ("BH_Skyline_Crane_NE",  new Vector3(+44f, 0f, +72f), -10f)
            };
            (string name, Vector3 pos, float yaw)[] warehouses =
            {
                ("BH_Skyline_Warehouse_WestS",  new Vector3(-82f, 0f, -26f),  90f),
                ("BH_Skyline_Warehouse_WestN",  new Vector3(-84f, 0f, +26f),  90f),
                ("BH_Skyline_Warehouse_EastS",  new Vector3(+82f, 0f, -20f), -90f),
                ("BH_Skyline_Warehouse_SouthW", new Vector3(-34f, 0f, -82f),   0f),
                ("BH_Skyline_Warehouse_SouthE", new Vector3(+38f, 0f, -80f),  +4f)
            };
            (string name, Vector3 pos, float yaw)[] silos =
            {
                ("BH_Skyline_Silo_NW",   new Vector3(-74f, 0f, +52f),  18f),
                ("BH_Skyline_Silo_NE",   new Vector3(+76f, 0f, +48f), -24f),
                ("BH_Skyline_Silo_SE",   new Vector3(+82f, 0f, -64f), -35f)
            };
            _ = archRoot;
            HarborDepotMaterialLibrary.PlaceExteriorSkylineRing(
                decorRoot.transform, hdMats, includeHarborWater: true, cranes, warehouses, silos, apronY: -0.26f, compoundHalfX: 36f, compoundHalfZ: 36f);
        }

        // =====================================================================
        // 4. Golden-Afternoon Daylight Sky, Sun, Crisp Interior Fill Lights & Baked Probes (72m x 72m)
        // =====================================================================

        private static void ConfigureBreachHouseLighting(Transform lightingRoot, Material skyboxMat)
        {
            RenderSettings.skybox = skyboxMat;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = TacOpsLightingOverhaulV14.AmbientIntensity;
            RenderSettings.subtractiveShadowColor = ParseHex(TacOpsLightingOverhaulV14.SubtractiveShadowHex, new Color(0.353f, 0.439f, 0.565f, 1f));
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = TacOpsLightingOverhaulV14.ReflectionIntensity;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = ParseHex(TacOpsLightingOverhaulV14.HorizonFogHex, new Color(0.753f, 0.796f, 0.878f, 1f));
            RenderSettings.fogDensity = TacOpsLightingOverhaulV14.HorizonFogDensity;

            // Physical Mixed Directional Key Sun aligned 0.0 deg to Sky_DaylightTactical.hdr (47.74 pitch, 40.32 yaw)
            // Opposite-angle shadowless DirectionalFillLight_SkyBounce intentionally removed; real GPU GI + sky SH fill shade.
            GameObject sunGo = new GameObject("DirectionalKeyLight_DaySun");
            sunGo.transform.SetParent(lightingRoot, false);
            sunGo.transform.position = new Vector3(0f, 32f, 0f);
            sunGo.transform.rotation = Quaternion.Euler(TacOpsLightingOverhaulV14.SunPitchDeg, TacOpsLightingOverhaulV14.SunYawDeg, 0f);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.lightmapBakeType = LightmapBakeType.Mixed;
            sun.color = ParseHex(TacOpsLightingOverhaulV14.SunColorHex, new Color(1.0f, 0.933f, 0.831f, 1f));
            sun.intensity = TacOpsLightingOverhaulV14.SunIntensity;
            sun.bounceIntensity = TacOpsLightingOverhaulV14.SunBounceIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = TacOpsLightingOverhaulV14.SunShadowStrength;
            sun.shadowBias = TacOpsLightingOverhaulV14.SunShadowBias;
            sun.shadowNormalBias = TacOpsLightingOverhaulV14.SunShadowNormalBias;
            RenderSettings.sun = sun;

            // Physical Mixed interior practical high-bay pools (richer warm-vs-cool contrast per zone!)
            Color coolIndustrial = ParseHex("#CFE5FF", new Color(0.812f, 0.898f, 1.000f, 1f));
            Color warmNeutral = ParseHex("#FFE4B8", new Color(1.000f, 0.894f, 0.722f, 1f));
            Color skylightShaft = ParseHex("#EEF5FF", new Color(0.933f, 0.961f, 1.000f, 1f));

            // Zone 1 — 1F Warehouse Interiors, Corridors, Crossroads & Dual Stairwells (lifted tactical fill for crisp indoor bot figure-ground contrast!)
            CreateBouncePointLight("Bounce_1F_Reception", lightingRoot, new Vector3(-8.5f, 2.25f, -5.5f), warmNeutral, 21.5f, 14.0f, castSoftShadows: true);
            CreateBouncePointLight("Bounce_1F_BoilerRoom", lightingRoot, new Vector3(-8.5f, 2.25f, +7.5f), warmNeutral, 16.5f, 13.5f);
            CreateBouncePointLight("Bounce_1F_CargoHall_S", lightingRoot, new Vector3(+5.5f, 2.25f, -5.5f), coolIndustrial, 21.5f, 14.0f, castSoftShadows: true);
            CreateBouncePointLight("Bounce_1F_CargoHall_N", lightingRoot, new Vector3(+5.5f, 2.25f, +7.5f), warmNeutral, 20.5f, 14.0f, castSoftShadows: true);
            CreateBouncePointLight("Bounce_1F_CentralCrossroads", lightingRoot, new Vector3(-1.5f, 2.25f, -1.5f), coolIndustrial, 16.5f, 14.0f);
            CreateBouncePointLight("Bounce_1F_WestCorridor", lightingRoot, new Vector3(-13.2f, 2.25f, -7.0f), warmNeutral, 15.0f, 13.8f);
            CreateBouncePointLight("Bounce_1F_EastCorridor", lightingRoot, new Vector3(+13.2f, 2.25f, -7.0f), coolIndustrial, 15.0f, 13.8f);
            CreateBouncePointLight("Bounce_1F_WestAtriumStair", lightingRoot, new Vector3(-12.2f, 3.60f, +3.4f), skylightShaft, 16.0f, 14.5f);
            CreateBouncePointLight("Bounce_1F_EastAtriumStair", lightingRoot, new Vector3(+12.2f, 3.60f, +3.4f), skylightShaft, 16.0f, 14.5f);
            // Additional low-glare 1F tactical fill pools eliminating dark-on-dark silhouette pockets
            CreateBouncePointLight("Bounce_1F_WestReceptionFill", lightingRoot, new Vector3(-12.5f, 2.25f, -2.0f), skylightShaft, 14.5f, 13.0f);
            CreateBouncePointLight("Bounce_1F_NorthWestBoilerFill", lightingRoot, new Vector3(-12.2f, 2.25f, +8.8f), coolIndustrial, 14.5f, 13.0f);
            CreateBouncePointLight("Bounce_1F_EastCargoMidFill", lightingRoot, new Vector3(+10.5f, 2.25f, +1.5f), warmNeutral, 15.0f, 13.5f);
            CreateBouncePointLight("Bounce_1F_SouthLobbyFill", lightingRoot, new Vector3(-1.5f, 2.25f, -8.8f), skylightShaft, 15.0f, 13.2f);

            // Zone 1 — 2F Executive Office, Skybridge & North Catwalk (open skylight trusses + crisp Mixed practicals)
            CreateBouncePointLight("Bounce_2F_Office_W", lightingRoot, new Vector3(-5.0f, 5.55f, -6.0f), coolIndustrial, 14.0f, 14.0f);
            CreateBouncePointLight("Bounce_2F_Office_E", lightingRoot, new Vector3(+5.0f, 5.55f, -6.0f), warmNeutral, 14.0f, 14.0f);
            CreateBouncePointLight("Bounce_2F_Skybridge", lightingRoot, new Vector3(0.0f, 5.55f, +3.0f), skylightShaft, 14.0f, 14.0f);
            CreateBouncePointLight("Bounce_2F_Catwalk_W", lightingRoot, new Vector3(-7.5f, 5.55f, +9.0f), coolIndustrial, 14.0f, 14.0f);
            CreateBouncePointLight("Bounce_2F_Catwalk_E", lightingRoot, new Vector3(+7.5f, 5.55f, +9.0f), warmNeutral, 14.0f, 14.0f);

            // Zone 2/3/4 — Pass-Through Tunnels, North Catwalk Shade & Flanking Annexes
            CreateBouncePointLight("Bounce_South_Tunnel", lightingRoot, new Vector3(-5.2f, 1.95f, -18.2f), warmNeutral, 16.0f, 12.5f);
            CreateBouncePointLight("Bounce_North_Tunnel", lightingRoot, new Vector3(-22.5f, 1.95f, +30.5f), warmNeutral, 16.0f, 12.5f);
            CreateBouncePointLight("Bounce_North_UnderCatwalk", lightingRoot, new Vector3(0.0f, 2.35f, +26.5f), coolIndustrial, 14.5f, 13.5f);
            CreateBouncePointLight("Bounce_North_UnderCatwalk_W", lightingRoot, new Vector3(-6.5f, 2.35f, +26.5f), warmNeutral, 14.5f, 13.5f);
            CreateBouncePointLight("Bounce_North_UnderCatwalk_E", lightingRoot, new Vector3(+6.5f, 2.35f, +26.5f), warmNeutral, 14.5f, 13.5f);
            CreateBouncePointLight("Bounce_Zone4_WestAnnex_S", lightingRoot, new Vector3(-25.5f, 2.45f, -2.5f), warmNeutral, 14.5f, 13.5f);
            CreateBouncePointLight("Bounce_Zone4_WestAnnex_N", lightingRoot, new Vector3(-25.5f, 2.45f, +2.8f), coolIndustrial, 14.5f, 13.5f);
            CreateBouncePointLight("Bounce_Zone4_EastAnnex_S", lightingRoot, new Vector3(+25.5f, 2.45f, -2.5f), coolIndustrial, 14.5f, 13.5f);
            CreateBouncePointLight("Bounce_Zone4_EastAnnex_N", lightingRoot, new Vector3(+25.5f, 2.45f, +2.8f), warmNeutral, 14.5f, 13.5f);

            // Shared Daylight ACES Volume Profile
            VolumeProfile profile = TacOpsSceneBuilder.ConfigureDaylightVolumeProfile();
            GameObject volGo = new GameObject("GlobalPostProcessVolume");
            volGo.layer = TacOpsLayers.Default;
            volGo.transform.SetParent(lightingRoot, false);
            Volume volume = volGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.weight = 1f;
            volume.sharedProfile = profile;

            DynamicGI.UpdateEnvironment();

            // 4 Baked HDR Box-Projected ReflectionProbes covering South Yard, North Yard, Central 1F & Central 2F
            (string name, Vector3 pos, Vector3 size)[] probeSpecs =
            {
                ("ReflectionProbe_BH_SouthYard", new Vector3(0f, 3.2f, -24.0f), new Vector3(72f, 14.0f, 26f)),
                ("ReflectionProbe_BH_NorthYard", new Vector3(0f, 3.2f, +24.0f), new Vector3(72f, 14.0f, 26f)),
                ("ReflectionProbe_BH_1F",        new Vector3(0f, 1.7f,   0.0f), new Vector3(31f,  3.5f, 25f)),
                ("ReflectionProbe_BH_2F",        new Vector3(0f, 5.0f,   0.0f), new Vector3(31f,  3.8f, 25f))
            };
            for (int i = 0; i < probeSpecs.Length; i++)
            {
                var p = probeSpecs[i];
                GameObject pGo = new GameObject(p.name);
                pGo.transform.SetParent(lightingRoot, false);
                pGo.transform.position = p.pos;
                ReflectionProbe rp = pGo.AddComponent<ReflectionProbe>();
                rp.mode = ReflectionProbeMode.Baked;
                rp.boxProjection = true;
                rp.size = p.size;
                rp.resolution = 256;
                rp.hdr = true;
                rp.intensity = TacOpsLightingOverhaulV14.ReflectionIntensity;
                rp.farClipPlane = HarborDepotMaterialLibrary.DefaultCameraFarClip;
                rp.cullingMask = TacOpsLayers.WorldGeometryMask;

                string exrPath = $"Assets/TacOps/Scenes/{p.name}.exr";
                if (Lightmapping.BakeReflectionProbe(rp, exrPath))
                {
                    AssetDatabase.ImportAsset(exrPath, ImportAssetOptions.ForceSynchronousImport);
                    Texture bakedCube = AssetDatabase.LoadAssetAtPath<Texture>(exrPath);
                    if (bakedCube != null)
                    {
                        rp.mode = ReflectionProbeMode.Custom;
                        rp.customBakedTexture = bakedCube;
                    }
                }
            }

            // LightProbeGroup spanning the entire 72m x 72m Compound (1F ground, eye level, 2F floor & upper skylight)
            GameObject lpGo = new GameObject("BreachHouse_LightProbeGroup");
            lpGo.transform.SetParent(lightingRoot, false);
            LightProbeGroup lpg = lpGo.AddComponent<LightProbeGroup>();
            var probes = new List<Vector3>(360);
            float[] ys = { 0.70f, 2.25f, 4.10f, 5.65f };
            for (int yi = 0; yi < ys.Length; yi++)
            {
                for (float x = -30f; x <= 30f; x += 10.0f)
                {
                    for (float z = -30f; z <= 30f; z += 10.0f)
                    {
                        if (yi >= 2 && (Mathf.Abs(x) > 16f && z < 16f)) continue;
                        probes.Add(new Vector3(x, ys[yi], z));
                    }
                }
            }
            lpg.probePositions = probes.ToArray();
        }

        private static void CreateBouncePointLight(string name, Transform parent, Vector3 pos, Color color, float intensity, float range, bool castSoftShadows = false)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.lightmapBakeType = LightmapBakeType.Baked;
            l.color = color;
            l.intensity = intensity;
            l.bounceIntensity = 2.05f;
            l.range = range;
            if (castSoftShadows)
            {
                l.shadows = LightShadows.Soft;
                l.shadowStrength = 0.68f;
                SerializedObject lso = new SerializedObject(l);
                SerializedProperty srProp = lso.FindProperty("m_ShadowRadius");
                if (srProp != null)
                {
                    srProp.floatValue = 0.40f;
                    lso.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            else
            {
                l.shadows = LightShadows.None;
            }
        }

        // =====================================================================
        // 5. 40 Tactical CoverPoints (All 4 Zones, 1F & 2F) & 20 FFA Spawn Nodes
        // =====================================================================

        private static List<TacOpsCoverPoint> PlaceBreachHouseCoverPoints(Transform parent, BreachBuildStats stats)
        {
            Transform group = CreateGroup(parent, "CoverPoints_40");
            var list = new List<TacOpsCoverPoint>(40);

            (string name, Vector3 pos, Vector3 facing, CoverType type, bool flank)[] nodes =
            {
                // Zone 2: South Loading Courtyard & Container Alley (8)
                ("CP_South_BarrierFrontW",    new Vector3( -3.8f, 0f, -21.8f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   false),
                ("CP_South_BarrierFrontE",    new Vector3( +4.2f, 0f, -21.8f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   false),
                ("CP_South_BarrierCenter",    new Vector3( +1.8f, 0f, -14.2f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_South_SandbagW",         new Vector3(-11.2f, 0f, -14.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_South_SandbagE",         new Vector3(+17.2f, 0f, -21.0f), new Vector3(-0.6f,0f,+0.8f),CoverType.Crouch,  true),
                ("CP_South_BarrierSW",        new Vector3(-14.0f, 0f, -28.2f), new Vector3( 0.4f,0f,+0.9f),CoverType.Crouch,  true),
                ("CP_South_BarrierSE",        new Vector3(+14.0f, 0f, -28.2f), new Vector3(-0.4f,0f,+0.9f),CoverType.Crouch,  true),
                ("CP_South_ContainerAlleyE",  new Vector3(+13.5f, 0f, -18.5f), new Vector3(-1f, 0f,  0f), CoverType.Standing, true),

                // Zone 3: North Generator Yard & Elevated Catwalk (8)
                ("CP_North_BarrierCenterW",   new Vector3( -5.8f, 0f, +18.7f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_North_BarrierCenterE",   new Vector3( +5.8f, 0f, +18.7f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_North_SandbagDepot",     new Vector3(  0.0f, 0f, +21.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_North_FlankBarrierW",    new Vector3(-16.4f, 0f, +15.4f), new Vector3(+1f, 0f, -0.3f),CoverType.Crouch,  true),
                ("CP_North_FlankBarrierE",    new Vector3(+16.4f, 0f, +15.4f), new Vector3(-1f, 0f, -0.3f),CoverType.Crouch,  true),
                ("CP_North_CatwalkDeck_W",    new Vector3( -3.6f, 3.20f, +26.5f), new Vector3(0f, 0f, -1f), CoverType.Crouch, true),
                ("CP_North_CatwalkDeck_C",    new Vector3(  0.0f, 3.20f, +26.5f), new Vector3(0f, 0f, -1f), CoverType.Crouch, true),
                ("CP_North_CatwalkDeck_E",    new Vector3( +3.6f, 3.20f, +26.5f), new Vector3(0f, 0f, -1f), CoverType.Crouch, true),

                // Zone 4: West Flanking Breach Annex & West Street (6)
                ("CP_WestStreet_BarrierS",    new Vector3(-18.0f, 0f,  -7.6f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_WestStreet_BarrierN",    new Vector3(-18.0f, 0f,  +7.6f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   true),
                ("CP_WestOuter_Sandbag",      new Vector3(-33.2f, 0f,  -8.2f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   true),
                ("CP_WestAnnex_EastDoor",     new Vector3(-22.6f, 0f,  +1.4f), new Vector3(+1f, 0f,  0f), CoverType.Crouch,   true),
                ("CP_WestAnnex_DeskCover",    new Vector3(-27.2f, 0f,  -1.2f), new Vector3(+1f, 0f,  0f), CoverType.Crouch,   true),
                ("CP_WestAnnex_SouthCorner",  new Vector3(-24.2f, 0f,  -4.4f), new Vector3( 0f, 0f, -1f), CoverType.Standing, true),

                // Zone 4: East Cargo Bay Annex & East Street (6)
                ("CP_EastStreet_BarrierS",    new Vector3(+18.0f, 0f,  -7.6f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_EastStreet_BarrierN",    new Vector3(+18.0f, 0f,  +7.6f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   true),
                ("CP_EastOuter_Sandbag",      new Vector3(+33.2f, 0f,  +8.2f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_EastAnnex_WestGlass",    new Vector3(+22.6f, 0f,  -1.4f), new Vector3(-1f, 0f,  0f), CoverType.Crouch,   true),
                ("CP_EastAnnex_ShelfCover",   new Vector3(+25.8f, 0f,  -3.2f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   true),
                ("CP_EastAnnex_NorthCorner",  new Vector3(+24.2f, 0f,  +4.4f), new Vector3( 0f, 0f, +1f), CoverType.Standing, true),

                // Zone 1: Central 1F Breach Warehouse (6)
                ("CP_1F_ReceptionWindow",     new Vector3(-10.2f, 0f, -10.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_1F_ReceptionDesk",       new Vector3( -7.2f, 0f,  -4.5f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_1F_BoilerRoom",          new Vector3( -7.8f, 0f,  +6.2f), new Vector3(+0.5f,0f,-0.8f),CoverType.Standing,false),
                ("CP_1F_CentralCrossroads",   new Vector3( -1.2f, 0f,  +1.5f), new Vector3( 0f, 0f, -1f), CoverType.Standing, false),
                ("CP_1F_CargoHall_S",         new Vector3( +4.6f, 0f, -10.2f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_1F_CargoHall_N",         new Vector3( +6.8f, 0f,  +8.5f), new Vector3(-0.5f,0f,-0.8f),CoverType.Standing,false),

                // Zone 1: Central 2F Office, Catwalk & Dual Overlook Balconies (6)
                ("CP_2F_OfficeSouth_W",       new Vector3( -7.2f, SecondFloorY, -10.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch, true),
                ("CP_2F_OfficeSouth_E",       new Vector3( +7.2f, SecondFloorY, -10.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch, true),
                ("CP_2F_WestBalcony",         new Vector3(-12.2f, SecondFloorY,  -6.5f), new Vector3(-1f, 0f,  0f), CoverType.Crouch, true),
                ("CP_2F_EastBalcony",         new Vector3(+12.2f, SecondFloorY,  -6.5f), new Vector3(+1f, 0f,  0f), CoverType.Crouch, true),
                ("CP_2F_Catwalk_W",           new Vector3( -7.5f, SecondFloorY,  +7.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch, true),
                ("CP_2F_Catwalk_E",           new Vector3( +7.5f, SecondFloorY,  +7.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch, true)
            };

            for (int i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                GameObject go = new GameObject(n.name);
                go.tag = TacOpsLayers.TagCoverPoint;
                go.transform.SetParent(group, false);
                go.transform.position = n.pos;
                go.transform.rotation = Quaternion.LookRotation(n.facing.normalized, Vector3.up);

                TacOpsCoverPoint cp = go.AddComponent<TacOpsCoverPoint>();
                cp.Configure(n.type, n.flank, peekLeft: true, peekRight: true, peekTop: n.type == CoverType.Crouch);
                list.Add(cp);
                stats.CoverPointsPlaced++;
            }

            return list;
        }

        private static void CreateBreachHouseEnemySpawns(
            Transform parent,
            out Transform[] primarySpawns,
            out Transform[] flankSpawns,
            BreachBuildStats stats)
        {
            Transform group = CreateGroup(parent, "FFA_Spawns_20");

            // 14 Ground / 1F Widely Distributed FFA Spawn Nodes (South Courtyard, North Yard, West/East Annexes, 1F Rooms)
            (string name, Vector3 pos, float yaw)[] spawns1F =
            {
                // Zone 2 — South Courtyard (3)
                ("Spawn_South_SW",       new Vector3(-28.5f, 0f, -30.5f),  45f),
                ("Spawn_South_MidE",     new Vector3(+10.0f, 0f, -32.2f),   0f),
                ("Spawn_South_SE",       new Vector3(+29.0f, 0f, -29.8f), -45f),
                // Zone 3 — North Generator Yard (3)
                ("Spawn_North_NW",       new Vector3(-29.5f, 0f, +23.5f), 135f),
                ("Spawn_North_MidW",     new Vector3(-11.5f, 0f, +32.0f), 180f),
                ("Spawn_North_NE",       new Vector3(+29.5f, 0f, +23.5f),-135f),
                // Zone 4 — West Annex & Street (3)
                ("Spawn_West_OuterLane", new Vector3(-33.0f, 0f,  -1.5f),  90f),
                ("Spawn_West_AnnexInt",  new Vector3(-25.5f, 0f,  +1.5f),  90f),
                ("Spawn_West_StreetS",   new Vector3(-18.0f, 0f, -12.5f),  30f),
                // Zone 4 — East Annex & Street (3)
                ("Spawn_East_OuterLane", new Vector3(+33.0f, 0f,  +1.5f), -90f),
                ("Spawn_East_AnnexInt",  new Vector3(+25.5f, 0f,  -1.0f), -90f),
                ("Spawn_East_StreetN",   new Vector3(+18.0f, 0f, +12.5f),-150f),
                // Zone 1 — Central 1F Warehouse (2)
                ("Spawn_1F_BoilerRoom",  new Vector3( -7.5f, 0f,  +7.8f), 160f),
                ("Spawn_1F_CargoHall",   new Vector3( +5.0f, 0f,  -6.0f), 180f)
            };
            primarySpawns = new Transform[spawns1F.Length];
            for (int i = 0; i < spawns1F.Length; i++)
            {
                GameObject go = new GameObject(spawns1F[i].name);
                go.transform.SetParent(group, false);
                go.transform.position = spawns1F[i].pos;
                go.transform.rotation = Quaternion.Euler(0f, spawns1F[i].yaw, 0f);
                primarySpawns[i] = go.transform;
                stats.EnemySpawns1F++;
            }

            // 6 Elevated 2F & North Catwalk FFA Spawn Nodes
            (string name, Vector3 pos, float yaw)[] spawns2F =
            {
                ("Spawn_2F_Catwalk_W",    new Vector3(-10.5f, SecondFloorY, +9.2f), 180f),
                ("Spawn_2F_Catwalk_E",    new Vector3(+10.5f, SecondFloorY, +9.2f), 180f),
                ("Spawn_2F_Office_W",     new Vector3( -5.5f, SecondFloorY, -5.5f), 180f),
                ("Spawn_2F_Office_E",     new Vector3( +5.5f, SecondFloorY, -5.5f), 180f),
                ("Spawn_2F_WestBalcony",  new Vector3(-12.0f, SecondFloorY, -6.0f),  90f),
                ("Spawn_North_Catwalk",   new Vector3(  0.0f, 3.20f,       +26.5f), 180f)
            };
            flankSpawns = new Transform[spawns2F.Length];
            for (int i = 0; i < spawns2F.Length; i++)
            {
                GameObject go = new GameObject(spawns2F[i].name);
                go.transform.SetParent(group, false);
                go.transform.position = spawns2F[i].pos;
                go.transform.rotation = Quaternion.Euler(0f, spawns2F[i].yaw, 0f);
                flankSpawns[i] = go.transform;
                stats.EnemySpawns2F++;
            }
        }

        // =====================================================================
        // 6. Continuous Layer-10-ONLY NavMesh Baking & Full 72m x 72m PathComplete Audit
        // =====================================================================

        private static void BakeAndVerifyContinuousNavMesh(
            Transform tacticalRoot,
            Transform playerSpawn,
            Transform[] primarySpawns,
            Transform[] flankSpawns,
            Transform[] armoryStations,
            List<TacOpsCoverPoint> coverPoints,
            BreachBuildStats stats)
        {
            // Configure Humanoid (agentTypeID 0) NavMesh slope=42 deg (> 34.51 deg dual staircases!), radius=0.42m, height=1.85m, climb=0.45m
            UnityEngine.Object[] navSettingsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/NavMeshAreas.asset");
            if (navSettingsAssets != null && navSettingsAssets.Length > 0 && navSettingsAssets[0] != null)
            {
                SerializedObject navSo = new SerializedObject(navSettingsAssets[0]);
                SerializedProperty settingsArr = navSo.FindProperty("m_Settings");
                if (settingsArr != null && settingsArr.arraySize > 0)
                {
                    SerializedProperty humanoid = settingsArr.GetArrayElementAtIndex(0);
                    humanoid.FindPropertyRelative("agentRadius").floatValue = 0.42f;
                    humanoid.FindPropertyRelative("agentHeight").floatValue = 1.85f;
                    humanoid.FindPropertyRelative("agentClimb").floatValue = 0.45f;
                    humanoid.FindPropertyRelative("agentSlope").floatValue = 42f;
                    navSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // Strictly bake from Layer 10 (EnvironmentMask) ONLY so continuous NavMesh underlies every SoftWall & Door!
            GameObject navGo = new GameObject("BreachHouse_NavMeshSurface");
            navGo.transform.SetParent(tacticalRoot, false);

            NavMeshSurface surface = navGo.AddComponent<NavMeshSurface>();
            surface.agentTypeID = 0;
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = TacOpsLayers.NavigationMask;
            surface.ignoreNavMeshAgent = true;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.16f;
            surface.overrideTileSize = true;
            surface.tileSize = 128;

            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath) != null)
            {
                AssetDatabase.DeleteAsset(NavMeshAssetPath);
            }

            surface.BuildNavMesh();

            if (surface.navMeshData == null)
            {
                throw new InvalidOperationException("BreachHouse NavMeshSurface.BuildNavMesh() produced null navMeshData!");
            }

            NavMeshData bakedCopy = UnityEngine.Object.Instantiate(surface.navMeshData);
            bakedCopy.name = "BreachHouse_NavMesh";
            AssetDatabase.CreateAsset(bakedCopy, NavMeshAssetPath);
            AssetDatabase.SaveAssets();

            surface.RemoveData();
            surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath);
            surface.AddData();
            EditorUtility.SetDirty(surface);

            // Force outdoor North Catwalk NavMeshLinks to register for immediate verification
            NavMeshLink[] links = UnityEngine.Object.FindObjectsByType<NavMeshLink>();
            for (int i = 0; i < links.Length; i++)
            {
                links[i].UpdateLink();
            }

            stats.NavMeshValid = surface.navMeshData != null;

            // Snap CoverPoints gently onto exact baked NavMesh
            for (int i = 0; i < coverPoints.Count; i++)
            {
                TacOpsCoverPoint cp = coverPoints[i];
                if (NavMesh.SamplePosition(cp.transform.position, out NavMeshHit cpHit, 2.0f, NavMesh.AllAreas))
                {
                    cp.transform.position = cpHit.position;
                }
                else
                {
                    stats.Notes.Add($"WARN: CoverPoint {cp.name} at {cp.transform.position} could not sample NavMesh!");
                }
            }

            // Verify PathComplete across PlayerSpawn <-> Landmarks (Dual Staircases, 2F Office/Balconies, Annexes, North Catwalk)
            // <-> ALL 4 Armory Stations <-> ALL 20 FFA Spawns!
            Vector3 yardPos = playerSpawn.position;
            if (NavMesh.SamplePosition(yardPos, out NavMeshHit playerHit, 2.0f, NavMesh.AllAreas))
            {
                yardPos = playerHit.position;
            }

            (string label, Vector3 target)[] landmarkProbes =
            {
                ("1F_Reception",        new Vector3( -8.5f, 0f, -5.5f)),
                ("1F_BoilerRoom",       new Vector3( -8.0f, 0f, +7.5f)),
                ("1F_CargoHall",        new Vector3( +5.0f, 0f, -5.0f)),
                ("WestStair_Top2F",     new Vector3(-13.5f, SecondFloorY, +8.0f)),
                ("EastStair_Top2F",     new Vector3(+13.5f, SecondFloorY, +8.0f)),
                ("2F_CentralSkybridge", new Vector3(  0.0f, SecondFloorY, +3.0f)),
                ("2F_ExecutiveOffice",  new Vector3(  0.0f, SecondFloorY, -6.0f)),
                ("2F_WestBalcony",      new Vector3(-12.0f, SecondFloorY, -6.0f)),
                ("2F_EastBalcony",      new Vector3(+12.0f, SecondFloorY, -6.0f)),
                ("Zone3_NorthCatwalk",  new Vector3(  0.0f, 3.20f,       +26.5f)),
                ("Zone4_WestAnnex",     new Vector3(-25.5f, 0f,  0.0f)),
                ("Zone4_EastAnnex",     new Vector3(+25.5f, 0f,  0.0f))
            };

            for (int i = 0; i < landmarkProbes.Length; i++)
            {
                VerifySingleNavPath(yardPos, landmarkProbes[i].target, $"PlayerSpawn->{landmarkProbes[i].label}", stats);
            }

            // Verify ALL 4 Armory Supply Stations are reachable from PlayerSpawn
            for (int i = 0; i < armoryStations.Length; i++)
            {
                Transform st = armoryStations[i];
                Vector3 approachPos = st.position + st.forward * 1.35f;
                VerifySingleNavPath(yardPos, approachPos, $"PlayerSpawn->{st.name}", stats);
            }

            // Verify ALL 20 FFA Spawns are reachable <-> PlayerSpawn
            var allSpawns = new List<Transform>(primarySpawns.Length + flankSpawns.Length);
            allSpawns.AddRange(primarySpawns);
            allSpawns.AddRange(flankSpawns);

            for (int i = 0; i < allSpawns.Count; i++)
            {
                Transform sp = allSpawns[i];
                if (NavMesh.SamplePosition(sp.position, out NavMeshHit spHit, 2.0f, NavMesh.AllAreas))
                {
                    sp.position = spHit.position;
                }
                VerifySingleNavPath(sp.position, yardPos, $"{sp.name}->PlayerSpawn", stats);
            }
        }

        private static void VerifySingleNavPath(Vector3 fromPos, Vector3 toPos, string label, BreachBuildStats stats)
        {
            stats.NavPathsTotal++;
            Vector3 a = fromPos;
            Vector3 b = toPos;
            if (NavMesh.SamplePosition(a, out NavMeshHit ha, 2.0f, NavMesh.AllAreas)) a = ha.position;
            if (NavMesh.SamplePosition(b, out NavMeshHit hb, 2.0f, NavMesh.AllAreas)) b = hb.position;

            NavMeshPath path = new NavMeshPath();
            bool ok = NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path);
            if (ok && path.status == NavMeshPathStatus.PathComplete)
            {
                stats.NavPathsVerified++;
            }
            else
            {
                stats.Notes.Add($"FAIL: NavMesh path {label} ({a} -> {b}) ok={ok}, status={path.status}");
            }
        }

        // =====================================================================
        // 7. Scene Integrity Self-Audit & Helpers
        // =====================================================================

        private static void AuditSceneIntegrity(Scene scene, BreachBuildStats stats)
        {
            stats.AudioListeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include).Length;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int rIdx = 0; rIdx < roots.Length; rIdx++)
            {
                foreach (Transform t in roots[rIdx].GetComponentsInChildren<Transform>(true))
                {
                    Component[] comps = t.GetComponents<Component>();
                    for (int c = 0; c < comps.Length; c++)
                    {
                        if (comps[c] == null)
                        {
                            stats.MissingScripts++;
                            stats.Notes.Add($"FAIL: Missing script on {t.name}");
                        }
                    }

                    Renderer r = t.GetComponent<Renderer>();
                    if (r != null && r.enabled)
                    {
                        Material[] mats = r.sharedMaterials;
                        for (int mIdx = 0; mIdx < mats.Length; mIdx++)
                        {
                            Material m = mats[mIdx];
                            if (m == null ||
                                m.name.IndexOf("Default-Material", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                m.name.IndexOf("Lit (Instance)", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                stats.DefaultMaterials++;
                                stats.Notes.Add($"FAIL: Default/Null material '{(m != null ? m.name : "NULL")}' on {t.name}");
                                continue;
                            }
                            if (m.shader == null ||
                                m.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                m.shader.name == "Standard")
                            {
                                stats.PinkShaders++;
                                stats.Notes.Add($"FAIL: Invalid/Pink shader '{m.shader?.name}' on {t.name} ({m.name})");
                            }
                        }
                    }
                }
            }
        }

        private static void ConfigureAntiGlareGlassRenderer(Renderer r)
        {
            if (r == null) return;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static void EnsureSnugBoxColliderFromMesh(GameObject go, float minThickness)
        {
            if (go == null) return;
            foreach (Collider existing in go.GetComponents<Collider>())
            {
                UnityEngine.Object.DestroyImmediate(existing);
            }

            BoxCollider box = go.AddComponent<BoxCollider>();
            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds b = mf.sharedMesh.bounds;
                box.center = b.center;
                box.size = new Vector3(
                    Mathf.Max(minThickness, b.size.x),
                    Mathf.Max(minThickness, b.size.y),
                    Mathf.Max(minThickness, b.size.z));
            }
        }

        private static GameObject SaveAndDestroyPrefab(GameObject instance, string prefabPath, BreachBuildStats stats)
        {
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            UnityEngine.Object.DestroyImmediate(instance);
            AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceSynchronousImport);
            saved = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            stats.PrefabsBuilt++;
            return saved;
        }

        private static void ConfigureUrpLit(
            Material mat,
            Texture2D baseMap,
            Texture2D normalMap,
            Texture2D metallicGlossMap,
            Texture2D occlusionMap,
            Color baseColor,
            float metallic,
            float smoothness,
            float bumpScale,
            float occlusionStrength,
            bool isTransparent,
            bool doubleSided)
        {
            mat.SetColor(BaseColorId, baseColor);
            mat.SetTexture(BaseMapId, baseMap);
            mat.SetTextureScale(BaseMapId, Vector2.one);

            if (normalMap != null)
            {
                mat.SetTexture(BumpMapId, normalMap);
                mat.SetTextureScale(BumpMapId, Vector2.one);
                mat.SetFloat(BumpScaleId, bumpScale);
                mat.EnableKeyword("_NORMALMAP");
            }
            else
            {
                mat.SetTexture(BumpMapId, null);
                mat.DisableKeyword("_NORMALMAP");
            }

            if (metallicGlossMap != null)
            {
                mat.SetTexture(MetallicGlossMapId, metallicGlossMap);
                mat.SetTextureScale(MetallicGlossMapId, Vector2.one);
                mat.SetFloat(MetallicId, metallic);
                mat.SetFloat(SmoothnessId, smoothness);
                mat.SetFloat(SmoothnessTextureChannelId, 0f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else
            {
                mat.SetTexture(MetallicGlossMapId, null);
                mat.SetFloat(MetallicId, metallic);
                mat.SetFloat(SmoothnessId, smoothness);
                mat.DisableKeyword("_METALLICSPECGLOSSMAP");
            }

            if (occlusionMap != null)
            {
                mat.SetTexture(OcclusionMapId, occlusionMap);
                mat.SetTextureScale(OcclusionMapId, Vector2.one);
                mat.SetFloat(OcclusionStrengthId, occlusionStrength);
                mat.EnableKeyword("_OCCLUSIONMAP");
            }
            else
            {
                mat.SetTexture(OcclusionMapId, null);
                mat.DisableKeyword("_OCCLUSIONMAP");
            }

            if (isTransparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetFloat("_AlphaClip", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.Zero);
                mat.SetFloat("_ZWrite", 1f);
                mat.SetFloat("_AlphaClip", 0f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = -1;
            }

            mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            mat.enableInstancing = true;
        }

        private static Material LoadOrCreateMaterial(string assetPath, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException($"Shader not found: {shaderName}");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static void ApplyMaterialsByName(GameObject root, Dictionary<string, Material> materials)
        {
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] shared = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null) continue;
                    Material replacement = ResolveMaterialByName(shared[i].name, materials);
                    if (replacement != null && shared[i] != replacement)
                    {
                        shared[i] = replacement;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = shared;
            }
        }

        private static Material ResolveMaterialByName(string rawName, Dictionary<string, Material> materials)
        {
            if (string.IsNullOrEmpty(rawName) || materials == null) return null;
            string clean = rawName.Replace(" (Instance)", string.Empty);
            if (materials.TryGetValue(clean, out Material mat) && mat != null) return mat;

            int dotIdx = clean.LastIndexOf('.');
            if (dotIdx > 0 && dotIdx == clean.Length - 4 &&
                char.IsDigit(clean[dotIdx + 1]) && char.IsDigit(clean[dotIdx + 2]) && char.IsDigit(clean[dotIdx + 3]))
            {
                if (materials.TryGetValue(clean.Substring(0, dotIdx), out Material baseMat) && baseMat != null)
                {
                    return baseMat;
                }
            }
            return null;
        }

        private static GameObject LoadFbx(string path)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) throw new InvalidOperationException($"Missing required FBX asset: {path}");
            return go;
        }

        private static Texture2D LoadTex(string path)
        {
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Transform CreateGroup(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            if (parent != null) go.layer = parent.gameObject.layer;
            return go.transform;
        }

        private static Transform FindDeepChild(Transform root, string exactName)
        {
            if (root == null) return null;
            if (root.name == exactName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeepChild(root.GetChild(i), exactName);
                if (found != null) return found;
            }
            return null;
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        private static Color ParseHex(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color c)) return c;
            return fallback;
        }

        private static string FormatReport(BreachBuildStats s)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TacOpsBreachHouseBuilder: BreachHouse.unity (72x72m Multi-Zone 2-Story Breach Complex) Complete ===");
            sb.AppendLine($"Assets: TexturesConfigured={s.TexturesConfigured}, MaterialsBuilt={s.MaterialsBuilt}/19, ModelsRemapped={s.ModelsRemapped}, PrefabsBuilt={s.PrefabsBuilt}");
            sb.AppendLine($"Destructibles: SoftWalls={s.SoftWallsDrywall + s.SoftWallsWood} (Drywall={s.SoftWallsDrywall}, Wood={s.SoftWallsWood}), Doors={s.DestructibleDoors}, Glass={s.BreakableGlass}");
            sb.AppendLine($"PhysicsToys: PropaneTanks={s.PropaneTanks}, FireExtinguishers={s.FireExtinguishers}, ExplosiveBarrels={s.ExplosiveBarrels}, WoodCrates={s.WoodCrates}, OfficeDesks={s.OfficeDesks}, SteelShelves={s.SteelShelves}");
            sb.AppendLine($"Phase10B: ArmoryStations={s.ArmoryStations}/4, ArmoryShopWired={s.ArmoryShopWired}, WorldDamagePopupWired={s.WorldDamagePopupWired}");
            sb.AppendLine($"Phase17Polish: HighBayLights={s.HdHighBayLights}, TrussesAndDucts={s.HdTrussesAndDucts}, WeatheringDecals={s.HdWeatheringDecals}");
            sb.AppendLine($"Tactical: EnemySpawns={s.EnemySpawns1F + s.EnemySpawns2F} (1F={s.EnemySpawns1F}, 2F/Elevated={s.EnemySpawns2F}), CoverPoints={s.CoverPointsPlaced}, BreachAudioClips={s.BreachAudioClipsBound}/30 (Null={s.BreachAudioClipsNull})");
            sb.AppendLine($"NavMesh: Valid={s.NavMeshValid}, PathComplete={s.NavPathsVerified}/{s.NavPathsTotal}");
            sb.AppendLine($"Audit: AudioListeners={s.AudioListeners}, DefaultMaterials={s.DefaultMaterials}, PinkShaders={s.PinkShaders}, MissingScripts={s.MissingScripts}");
            if (s.Notes.Count > 0)
            {
                sb.AppendLine("Notes:");
                foreach (string n in s.Notes) sb.AppendLine("  - " + n);
            }
            return sb.ToString();
        }

        // =====================================================================
        // Lightweight Self-Contained JSON Parser
        // =====================================================================

        private static Dictionary<string, object> LoadJsonObject(string assetPath)
        {
            string fullPath = Path.GetFullPath(assetPath);
            if (!File.Exists(fullPath)) throw new FileNotFoundException($"Missing manifest: {assetPath}", fullPath);
            string raw = File.ReadAllText(fullPath, Encoding.UTF8);
            return MiniJson.Parse(raw) as Dictionary<string, object>
                ?? throw new InvalidOperationException($"Manifest root is not a JSON object: {assetPath}");
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key) =>
            (d != null && d.TryGetValue(key, out object v)) ? v as Dictionary<string, object> : null;

        private static List<object> GetList(Dictionary<string, object> d, string key) =>
            (d != null && d.TryGetValue(key, out object v)) ? v as List<object> : null;

        private static string GetString(Dictionary<string, object> d, string key, string fallback = null) =>
            (d != null && d.TryGetValue(key, out object v) && v != null) ? (v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture)) : fallback;

        private static bool GetBool(Dictionary<string, object> d, string key, bool fallback = false) =>
            (d != null && d.TryGetValue(key, out object v) && v is bool b) ? b : fallback;

        private static float GetFloat(Dictionary<string, object> d, string key, float fallback = 0f)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            if (v is double dbl) return (float)dbl;
            if (v is long l) return l;
            return fallback;
        }

        private static Color GetColor4(Dictionary<string, object> d, string key, Color fallback)
        {
            var arr = GetList(d, key);
            if (arr == null || arr.Count < 3) return fallback;
            float r = Convert.ToSingle(arr[0], CultureInfo.InvariantCulture);
            float g = Convert.ToSingle(arr[1], CultureInfo.InvariantCulture);
            float b = Convert.ToSingle(arr[2], CultureInfo.InvariantCulture);
            float a = arr.Count >= 4 ? Convert.ToSingle(arr[3], CultureInfo.InvariantCulture) : 1f;
            return new Color(r, g, b, a);
        }

        private sealed class MiniJson
        {
            private readonly string _src;
            private int _pos;
            private MiniJson(string src) { _src = src; }
            public static object Parse(string json) => new MiniJson(json).ParseValue();

            private void SkipWs() { while (_pos < _src.Length && char.IsWhiteSpace(_src[_pos])) _pos++; }

            private object ParseValue()
            {
                SkipWs();
                if (_pos >= _src.Length) return null;
                char c = _src[_pos];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't') { _pos += 4; return true; }
                if (c == 'f') { _pos += 5; return false; }
                if (c == 'n') { _pos += 4; return null; }
                return ParseNumber();
            }

            private Dictionary<string, object> ParseObject()
            {
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                _pos++;
                while (true)
                {
                    SkipWs();
                    if (_pos >= _src.Length || _src[_pos] == '}') { _pos++; break; }
                    string key = ParseString();
                    SkipWs();
                    if (_pos < _src.Length && _src[_pos] == ':') _pos++;
                    dict[key] = ParseValue();
                    SkipWs();
                    if (_pos < _src.Length && _src[_pos] == ',') _pos++;
                }
                return dict;
            }

            private List<object> ParseArray()
            {
                var list = new List<object>();
                _pos++;
                while (true)
                {
                    SkipWs();
                    if (_pos >= _src.Length || _src[_pos] == ']') { _pos++; break; }
                    list.Add(ParseValue());
                    SkipWs();
                    if (_pos < _src.Length && _src[_pos] == ',') _pos++;
                }
                return list;
            }

            private string ParseString()
            {
                var sb = new StringBuilder();
                _pos++;
                while (_pos < _src.Length)
                {
                    char c = _src[_pos++];
                    if (c == '"') break;
                    if (c == '\\' && _pos < _src.Length)
                    {
                        char esc = _src[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 <= _src.Length)
                                {
                                    string hex = _src.Substring(_pos, 4);
                                    _pos += 4;
                                    sb.Append((char)Convert.ToInt32(hex, 16));
                                }
                                break;
                            default: sb.Append(esc); break;
                        }
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }

            private object ParseNumber()
            {
                int start = _pos;
                bool isFloat = false;
                while (_pos < _src.Length)
                {
                    char c = _src[_pos];
                    if (c == '.' || c == 'e' || c == 'E') isFloat = true;
                    if (char.IsDigit(c) || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E') _pos++;
                    else break;
                }
                string token = _src.Substring(start, _pos - start);
                if (isFloat) return double.Parse(token, CultureInfo.InvariantCulture);
                if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l)) return l;
                return double.Parse(token, CultureInfo.InvariantCulture);
            }
        }
    }
}
