using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using TacOps.AI;
using TacOps.Audio;
using TacOps.Combat;
using TacOps.Contracts;
using TacOps.Destruction;
using TacOps.Player;
using TacOps.UI;

namespace TacOps.Editor
{
    /// <summary>
    /// Phase 17 / V13 deterministic PC build optimizer, SR-7 peripheral Gaussian DOF asset binder,
    /// gentle minor-prop LODGroup configurator, and pure-C# top-down architectural minimap floorplan baker.
    ///
    /// Batchmode entrypoints (safe to invoke repeatedly, 100% idempotent):
    ///   -executeMethod TacOps.Editor.TacOpsBuildOptimizerV13.OptimizeAll
    ///   -executeMethod TacOps.Editor.TacOpsBuildOptimizerV13.EnsureScopeDofProfileAndShaderSafety
    ///   -executeMethod TacOps.Editor.TacOpsBuildOptimizerV13.OptimizePcTextures
    ///   -executeMethod TacOps.Editor.TacOpsBuildOptimizerV13.SetupPropLodGroups
    ///   -executeMethod TacOps.Editor.TacOpsBuildOptimizerV13.BakeMinimapFloorplans
    /// </summary>
    public static class TacOpsBuildOptimizerV13
    {
        public const string ScopeDofProfileAssetPath = "Assets/TacOps/Settings/TacOps_ScopeDofProfile.asset";
        private const string StandalonePlatformName = "Standalone";
        private const string TexturesRootFolder = "Assets/TacOps/Textures";
        private const string PrefabsRootFolder = "Assets/TacOps/Prefabs";
        private const string SpritesRootFolder = "Assets/TacOps/UI/Sprites";
        private const string GaussianDofShaderName = "Hidden/Universal Render Pipeline/GaussianDepthOfField";
        private const int FloorplanResolution = 512;

        private static readonly string[] TargetSceneNames =
        {
            TacOpsMapCatalog.BreachHouseSceneName,
            TacOpsMapCatalog.KillhouseSceneName,
            TacOpsMapCatalog.HarborDepotSceneName
        };

        private static readonly string[] SmallWeaponPropKeywords =
        {
            "m67", "frag", "grenade", "bullet", "shell", "casing", "brass", "cartridge", "pin", "spoon", "belt", "hardware", "detail_"
        };

        private static readonly string[] CrispWeaponReticleKeywords =
        {
            "reticle", "opticglass", "peqled", "tritium", "watchface", "detailmask"
        };

        private static readonly string[] CrispReadableSignKeywords =
        {
            "resupplyscreen", "controlpanel"
        };

        private static readonly string[] UrpPipelineAssetPaths =
        {
            "Assets/TacOps/Settings/TacOps_PC_RPAsset.asset",
            "Assets/TacOps/Settings/TacOps_PC_RPAsset_Low.asset",
            "Assets/TacOps/Settings/TacOps_PC_RPAsset_Ultra.asset",
            "Assets/TacOps/Settings/TacOps_WebGL_RPAsset.asset"
        };

        private static readonly string[] MinorEnvPropKeywords =
        {
            "crate", "drum", "barrel", "stripe", "sandbag", "brass", "ammo", "cardboard",
            "pallet", "spool", "boot", "glove", "pouch", "strap", "lamp", "light",
            "lens", "trash", "debris", "extinguisher", "propane", "cone", "cable", "pipe",
            "vent", "duct", "truss", "fence", "bottle", "box", "plank", "rubble", "wheel",
            "tire", "chair", "table", "desk", "shelf", "rack", "monitor", "screen", "sign",
            "bollard", "chain", "hook", "handle", "hinge", "bolt", "screw", "gauge", "panel_sm"
        };

        private static readonly string[] HeroEnvArchKeywords =
        {
            "wall", "floor", "asphalt", "concrete", "drywall", "brick", "plaster", "stucco",
            "roof", "ceiling", "ground", "road", "dock", "pier", "container", "truck",
            "forklift", "guardtower", "tower", "generator", "hesco", "gantry", "crane",
            "silo", "warehouse", "mountain", "skyline", "body", "torso", "armor", "helmet",
            "vest", "uniform", "heavy", "commander", "rifleman", "rusher", "flanker", "sniper", "breacher",
            "skin", "tacgear", "undersuit",
            "woodwall", "wood_wall", "corrugated", "metal_sheet", "steel_plate", "tarmac", "pavement"
        };

        private static readonly string[] LargeDecalKeywords =
        {
            "asphaltcrack", "lanestencil", "tiremarks", "lane_stencil", "tire_marks", "asphalt_crack"
        };

        private static readonly string[] LodExcludedNameKeywords =
        {
            "wall", "floor", "ceiling", "stair", "ramp", "cover", "container", "truck",
            "forklift", "barrier", "hesco", "tower", "crane", "skyline", "mountain", "roof",
            "pillar", "column", "window", "door", "frame", "stud", "cell_", "resupply",
            "supply", "armory", "spawn", "player", "enemy", "bot", "collider", "trigger",
            "generator", "warehouse", "silo", "bunker", "bridge", "catwalk", "walkway", "deck",
            "glass", "barrel", "propane", "extinguisher", "crate", "navmesh", "light", "camera"
        };

        private enum FloorplanCategory
        {
            ElevatedDeck = 0,
            CoverOrVehicle = 1,
            SolidWall = 2,
            SoftDestructibleWall = 3
        }

        private struct FloorplanFootprint
        {
            public FloorplanCategory Category;
            public Vector2 Center;
            public Vector2 AxisU; // unit right in XZ
            public Vector2 AxisV; // unit forward in XZ
            public float HalfU;
            public float HalfV;
        }

        private struct BakedFloorplanResult
        {
            public string SceneName;
            public string AssetPath;
            public Vector4 WorldBounds; // (minX, minZ, sizeX, sizeZ)
            public int FootprintCount;
        }

        [MenuItem("TacOps/Optimize/V13 Optimize All (DOF + PC Textures + LODs + Minimap Floorplans)")]
        public static void OptimizeAll()
        {
            string previousScenePath = CaptureCurrentScenePath();
            try
            {
                Debug.Log("[TacOpsBuildOptimizerV13] === Starting V13 OptimizeAll ===");
                EnsureScopeDofProfileAndShaderSafetyInternal();
                OptimizePcTexturesInternal();
                SetupPropLodGroupsInternal();
                BakeMinimapFloorplansInternal();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                Debug.Log("[TacOpsBuildOptimizerV13] === Completed V13 OptimizeAll successfully ===");
            }
            finally
            {
                RestorePreviousSceneIfInteractive(previousScenePath);
            }
        }

        [MenuItem("TacOps/Optimize/1. Ensure SR-7 Gaussian DOF Profile & Shader Safety")]
        public static void EnsureScopeDofProfileAndShaderSafety()
        {
            string previousScenePath = CaptureCurrentScenePath();
            try
            {
                EnsureScopeDofProfileAndShaderSafetyInternal();
                AssetDatabase.SaveAssets();
            }
            finally
            {
                RestorePreviousSceneIfInteractive(previousScenePath);
            }
        }

        [MenuItem("TacOps/Optimize/2. Optimize PC Standalone Textures (Smart Tier Budget)")]
        public static void OptimizeTextureImporters()
        {
            OptimizePcTexturesInternal();
            AssetDatabase.SaveAssets();
        }

        public static void OptimizePcTextures()
        {
            OptimizeTextureImporters();
        }

        [MenuItem("TacOps/Optimize/3. Setup Gentle Minor-Prop LODGroups")]
        public static void SetupPropLodGroups()
        {
            string previousScenePath = CaptureCurrentScenePath();
            try
            {
                SetupPropLodGroupsInternal();
                AssetDatabase.SaveAssets();
            }
            finally
            {
                RestorePreviousSceneIfInteractive(previousScenePath);
            }
        }

        [MenuItem("TacOps/Optimize/4. Bake Top-Down Minimap Floorplan PNGs")]
        public static void BakeMinimapFloorplans()
        {
            string previousScenePath = CaptureCurrentScenePath();
            try
            {
                BakeMinimapFloorplansInternal();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
            finally
            {
                RestorePreviousSceneIfInteractive(previousScenePath);
            }
        }

        // =========================================================================
        // 1. Saved SR-7 Peripheral Gaussian DOF VolumeProfile & Shader Strip Safety
        // =========================================================================

        private static void EnsureScopeDofProfileAndShaderSafetyInternal()
        {
            EnsureFolderExists("Assets/TacOps/Settings");

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ScopeDofProfileAssetPath);
            bool created = false;
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "TacOps_ScopeDofProfile";
                AssetDatabase.CreateAsset(profile, ScopeDofProfileAssetPath);
                created = true;
            }

            if (!profile.TryGet(out DepthOfField dof) || dof == null)
            {
                dof = ScriptableObject.CreateInstance<DepthOfField>();
                dof.name = "DepthOfField";
                dof.hideFlags = HideFlags.HideInHierarchy | HideFlags.HideInInspector;
                AssetDatabase.AddObjectToAsset(dof, profile);
                profile.components.Add(dof);
            }

            dof.active = true;
            dof.mode.overrideState = true;
            dof.mode.value = DepthOfFieldMode.Gaussian;
            dof.gaussianStart.overrideState = true;
            dof.gaussianStart.value = 1.6f;
            dof.gaussianEnd.overrideState = true;
            dof.gaussianEnd.value = 16.0f;
            dof.gaussianMaxRadius.overrideState = true;
            dof.gaussianMaxRadius.value = 1.25f;
            dof.highQualitySampling.overrideState = true;
            dof.highQualitySampling.value = false;

            EditorUtility.SetDirty(dof);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            bool addedShader = EnsureShaderInAlwaysIncluded(GaussianDofShaderName);
            int urpAssetsPatched = EnsureUrpLensFlareShaderSafety();

            int boundPrefabs = 0;
            int audioLimiterPrefabs = 0;
            if (AssetDatabase.IsValidFolder(PrefabsRootFolder))
            {
                string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabsRootFolder });
                for (int i = 0; i < prefabGuids.Length; i++)
                {
                    string prefabPath = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
                    GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    if (prefabAsset == null) continue;

                    TacOpsCameraRig rig = prefabAsset.GetComponentInChildren<TacOpsCameraRig>(true);
                    bool needsDof = rig != null && rig.ScopeDofProfileAsset != profile;

                    AudioListener[] assetListeners = prefabAsset.GetComponentsInChildren<AudioListener>(true);
                    bool needsLimiter = false;
                    for (int l = 0; l < assetListeners.Length; l++)
                    {
                        if (assetListeners[l] != null && assetListeners[l].GetComponent<TacOpsAudioLimiter>() == null)
                        {
                            needsLimiter = true;
                            break;
                        }
                    }

                    if (!needsDof && !needsLimiter) continue;

                    GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
                    try
                    {
                        bool prefabDirty = false;
                        if (needsDof)
                        {
                            TacOpsCameraRig editRig = root.GetComponentInChildren<TacOpsCameraRig>(true);
                            if (editRig != null && editRig.ScopeDofProfileAsset != profile)
                            {
                                editRig.SetScopeDofProfileAsset(profile);
                                EditorUtility.SetDirty(editRig);
                                boundPrefabs++;
                                prefabDirty = true;
                            }
                        }

                        if (needsLimiter)
                        {
                            AudioListener[] editListeners = root.GetComponentsInChildren<AudioListener>(true);
                            bool addedAny = false;
                            for (int l = 0; l < editListeners.Length; l++)
                            {
                                if (editListeners[l] != null && editListeners[l].GetComponent<TacOpsAudioLimiter>() == null)
                                {
                                    TacOpsAudioLimiter lim = editListeners[l].gameObject.AddComponent<TacOpsAudioLimiter>();
                                    EditorUtility.SetDirty(lim);
                                    EditorUtility.SetDirty(editListeners[l].gameObject);
                                    addedAny = true;
                                }
                            }
                            if (addedAny)
                            {
                                audioLimiterPrefabs++;
                                prefabDirty = true;
                            }
                        }

                        if (prefabDirty)
                        {
                            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                        }
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(root);
                    }
                }
            }

            int boundScenes = 0;
            int audioLimiterScenes = 0;
            for (int i = 0; i < TargetSceneNames.Length; i++)
            {
                string scenePath = GetSceneAssetPath(TargetSceneNames[i]);
                if (!File.Exists(GetAbsolutePath(scenePath))) continue;

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                bool modifiedDof = false;
                bool modifiedLimiter = false;
                GameObject[] roots = scene.GetRootGameObjects();
                for (int r = 0; r < roots.Length; r++)
                {
                    if (roots[r] == null) continue;

                    TacOpsCameraRig[] rigs = roots[r].GetComponentsInChildren<TacOpsCameraRig>(true);
                    for (int k = 0; k < rigs.Length; k++)
                    {
                        if (rigs[k] != null && rigs[k].ScopeDofProfileAsset != profile)
                        {
                            rigs[k].SetScopeDofProfileAsset(profile);
                            EditorUtility.SetDirty(rigs[k]);
                            modifiedDof = true;
                        }
                    }

                    AudioListener[] sceneListeners = roots[r].GetComponentsInChildren<AudioListener>(true);
                    for (int l = 0; l < sceneListeners.Length; l++)
                    {
                        if (sceneListeners[l] != null && sceneListeners[l].GetComponent<TacOpsAudioLimiter>() == null)
                        {
                            TacOpsAudioLimiter lim = sceneListeners[l].gameObject.AddComponent<TacOpsAudioLimiter>();
                            EditorUtility.SetDirty(lim);
                            EditorUtility.SetDirty(sceneListeners[l].gameObject);
                            modifiedLimiter = true;
                        }
                    }
                }

                if (modifiedDof || modifiedLimiter)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    if (modifiedDof) boundScenes++;
                    if (modifiedLimiter) audioLimiterScenes++;
                }
            }

            Debug.Log(
                $"[TacOpsBuildOptimizerV13] Scope DOF Profile '{ScopeDofProfileAssetPath}' & AudioLimiter Serialization " +
                $"(Created={created}, AlwaysIncludedShaderAdded={addedShader}, UrpLensFlareSafeAssets={urpAssetsPatched}, " +
                $"BoundDofScenes={boundScenes}, BoundDofPrefabs={boundPrefabs}, " +
                $"AudioLimiterPrefabs={audioLimiterPrefabs}, AudioLimiterScenes={audioLimiterScenes}).");
        }

        /// <summary>
        /// Prevents Unity 6000.6 URP ShaderPreprocessor from stripping LensFlareScreenSpace / LensFlareDataDriven
        /// post-process shaders that URP's PostProcess constructor unconditionally loads at runtime (fixes all 8
        /// stripped-shader errors in Player.log across Low/Balanced/Ultra with zero runtime GPU cost when inactive).
        /// </summary>
        private static int EnsureUrpLensFlareShaderSafety()
        {
            int patched = 0;
            for (int i = 0; i < UrpPipelineAssetPaths.Length; i++)
            {
                UniversalRenderPipelineAsset rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpPipelineAssetPaths[i]);
                if (rp == null) continue;

                SerializedObject so = new SerializedObject(rp);
                SerializedProperty dataDriven = so.FindProperty("m_SupportDataDrivenLensFlare");
                SerializedProperty screenSpace = so.FindProperty("m_SupportScreenSpaceLensFlare");
                bool dirty = false;
                if (dataDriven != null && !dataDriven.boolValue)
                {
                    dataDriven.boolValue = true;
                    dirty = true;
                }
                if (screenSpace != null && !screenSpace.boolValue)
                {
                    screenSpace.boolValue = true;
                    dirty = true;
                }
                if (dirty)
                {
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(rp);
                    patched++;
                }
            }
            return patched;
        }

        private static bool EnsureShaderInAlwaysIncluded(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogWarning($"[TacOpsBuildOptimizerV13] Shader '{shaderName}' not found via Shader.Find (saved VolumeProfile still retains Gaussian DOF reference).");
                return false;
            }

            UnityEngine.Object graphicsSettingsObj = GraphicsSettings.GetGraphicsSettings();
            if (graphicsSettingsObj == null)
            {
                return false;
            }

            SerializedObject so = new SerializedObject(graphicsSettingsObj);
            SerializedProperty listProp = so.FindProperty("m_AlwaysIncludedShaders");
            if (listProp == null || !listProp.isArray)
            {
                return false;
            }

            for (int i = 0; i < listProp.arraySize; i++)
            {
                SerializedProperty elem = listProp.GetArrayElementAtIndex(i);
                if (elem != null && elem.objectReferenceValue == shader)
                {
                    return false;
                }
            }

            int insertIdx = listProp.arraySize;
            listProp.InsertArrayElementAtIndex(insertIdx);
            listProp.GetArrayElementAtIndex(insertIdx).objectReferenceValue = shader;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(graphicsSettingsObj);
            return true;
        }

        // =========================================================================
        // 2. Smart PC Standalone Texture Max-Size & Hardware Compression Pass
        // =========================================================================

        private static void OptimizePcTexturesInternal()
        {
            if (!AssetDatabase.IsValidFolder(TexturesRootFolder))
            {
                Debug.LogWarning($"[TacOpsBuildOptimizerV13] Texture folder '{TexturesRootFolder}' not found; skipping.");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Texture", new[] { TexturesRootFolder });
            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int scanned = 0;
            int updated = 0;
            int hdrCubemaps2K = 0;
            int heroWeapon2K = 0;
            int heroWeaponMsAo1K = 0;
            int envArch1K = 0;
            int envMinor512 = 0;
            int envMsAo512 = 0;
            long estimatedBytes = 0L;

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (string.IsNullOrEmpty(assetPath)) continue;

                    string normalized = assetPath.Replace('\\', '/');
                    if (!seenPaths.Add(normalized))
                    {
                        continue;
                    }
                    if (normalized.IndexOf("/UI/", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }

                    TextureImporter importer = AssetImporter.GetAtPath(normalized) as TextureImporter;
                    if (importer == null) continue;

                    scanned++;
                    string lowerPath = normalized.ToLowerInvariant();
                    string fileName = Path.GetFileNameWithoutExtension(lowerPath);
                    bool isHdrOrCubemap = importer.textureShape == TextureImporterShape.TextureCube
                        || lowerPath.EndsWith(".hdr", StringComparison.Ordinal)
                        || lowerPath.EndsWith(".exr", StringComparison.Ordinal);
                    bool isWeaponTex = lowerPath.IndexOf("/textures/weapons/", StringComparison.Ordinal) >= 0;
                    bool isNormal = !isHdrOrCubemap && (importer.textureType == TextureImporterType.NormalMap
                        || fileName.EndsWith("_normal", StringComparison.Ordinal)
                        || fileName.Contains("_normal_")
                        || fileName.EndsWith("_nrm", StringComparison.Ordinal));
                    bool isMetallicSmooth = fileName.Contains("metallicsmoothness")
                        || fileName.Contains("metallic")
                        || fileName.EndsWith("_ms", StringComparison.Ordinal)
                        || fileName.EndsWith("_mask", StringComparison.Ordinal)
                        || fileName.Contains("maskmap");
                    bool isAoOrRough = fileName.EndsWith("_ao", StringComparison.Ordinal)
                        || fileName.Contains("_ao_")
                        || fileName.Contains("occlusion")
                        || fileName.Contains("roughness");
                    bool isDecal = fileName.StartsWith("decal_", StringComparison.Ordinal)
                        || fileName.Contains("_decal");
                    bool hasAlpha = !isHdrOrCubemap && (isMetallicSmooth || isDecal || importer.DoesSourceTextureHaveAlpha());

                    int desiredMaxSize;
                    TextureImporterFormat desiredFormat;
                    TextureImporterCompression desiredCompression;
                    int desiredQuality;
                    bool desiredCrunch;

                    if (isHdrOrCubemap)
                    {
                        // 1024px per face BC6H HDR cubemap: crisp 6.3MP skybox while cutting Sky_DaylightTactical from 32 MB -> 8 MB.
                        desiredMaxSize = 1024;
                        desiredFormat = TextureImporterFormat.BC6H;
                        desiredCompression = TextureImporterCompression.CompressedHQ;
                        desiredQuality = 75;
                        desiredCrunch = false;
                        hdrCubemaps2K++;
                    }
                    else if (isWeaponTex)
                    {
                        bool isReticleOrGlass = ContainsAnyKeyword(fileName, CrispWeaponReticleKeywords);
                        bool isSmallWeaponProp = ContainsAnyKeyword(fileName, SmallWeaponPropKeywords);
                        if (isReticleOrGlass)
                        {
                            // Tiny 128-512px glowing reticles, optic glass & watch face: zero-artifact BC7 without Crunch.
                            desiredMaxSize = 512;
                            desiredFormat = TextureImporterFormat.BC7;
                            desiredCompression = TextureImporterCompression.CompressedHQ;
                            desiredQuality = 75;
                            desiredCrunch = false;
                            heroWeapon2K++;
                        }
                        else if (isMetallicSmooth || isAoOrRough)
                        {
                            desiredMaxSize = 512;
                            desiredFormat = TextureImporterFormat.Automatic;
                            desiredCompression = TextureImporterCompression.Compressed;
                            desiredQuality = 75;
                            desiredCrunch = true;
                            heroWeaponMsAo1K++;
                        }
                        else if (isNormal)
                        {
                            desiredMaxSize = isSmallWeaponProp ? 512 : 1024;
                            desiredFormat = TextureImporterFormat.Automatic; // DXT5nm Crunched for NormalMap
                            desiredCompression = TextureImporterCompression.Compressed;
                            desiredQuality = 75;
                            desiredCrunch = true;
                            heroWeapon2K++;
                        }
                        else
                        {
                            // Hero 1st-person weapon & glove Albedo / Emission: sharp 2048px (1024px minor) with HQ Crunch.
                            desiredMaxSize = isSmallWeaponProp ? 1024 : 2048;
                            desiredFormat = TextureImporterFormat.Automatic;
                            desiredCompression = TextureImporterCompression.Compressed;
                            desiredQuality = 80;
                            desiredCrunch = true;
                            heroWeapon2K++;
                        }
                    }
                    else
                    {
                        if (isMetallicSmooth || isAoOrRough)
                        {
                            desiredMaxSize = 512;
                            desiredFormat = TextureImporterFormat.Automatic;
                            desiredCompression = TextureImporterCompression.Compressed;
                            desiredQuality = 75;
                            desiredCrunch = true;
                            envMsAo512++;
                        }
                        else if (isDecal)
                        {
                            bool isLargeDecal = ContainsAnyKeyword(fileName, LargeDecalKeywords);
                            desiredMaxSize = isLargeDecal ? 1024 : 512;
                            desiredFormat = TextureImporterFormat.Automatic;
                            desiredCompression = TextureImporterCompression.Compressed;
                            desiredQuality = 75;
                            desiredCrunch = true;
                            if (isLargeDecal) envArch1K++;
                            else envMinor512++;
                        }
                        else
                        {
                            bool isResupplyScreen = fileName.Contains("resupplyscreen");
                            bool isReadableSign = isResupplyScreen || ContainsAnyKeyword(fileName, CrispReadableSignKeywords);
                            bool isMinor = !isReadableSign && ContainsAnyKeyword(fileName, MinorEnvPropKeywords);
                            bool isHeroArch = isReadableSign || ContainsAnyKeyword(fileName, HeroEnvArchKeywords);

                            if (isResupplyScreen)
                            {
                                // Keep both T_ResupplyScreen_Albedo and T_ResupplyScreen_Emission razor-sharp at 1024 BC7 (no Crunch ringing on terminal text).
                                desiredMaxSize = 1024;
                                desiredFormat = TextureImporterFormat.BC7;
                                desiredCompression = TextureImporterCompression.CompressedHQ;
                                desiredQuality = 75;
                                desiredCrunch = false;
                                envArch1K++;
                            }
                            else
                            {
                                // Large walls/floors/containers/vehicles/enemy torso/signs stay crisp at 1024; minor clutter caps at 512.
                                bool keep1K = isHeroArch && !isMinor;
                                desiredMaxSize = keep1K ? 1024 : 512;
                                desiredFormat = TextureImporterFormat.Automatic;
                                desiredCompression = TextureImporterCompression.Compressed;
                                desiredQuality = isReadableSign ? 80 : 75;
                                desiredCrunch = true;
                                if (keep1K) envArch1K++;
                                else envMinor512++;
                            }
                        }
                    }

                    TextureImporterPlatformSettings current = importer.GetPlatformTextureSettings(StandalonePlatformName);
                    bool needsUpdate = !current.overridden
                        || current.maxTextureSize != desiredMaxSize
                        || current.format != desiredFormat
                        || current.crunchedCompression != desiredCrunch
                        || current.textureCompression != desiredCompression
                        || current.compressionQuality != desiredQuality;

                    if (isNormal && importer.textureType != TextureImporterType.NormalMap)
                    {
                        importer.textureType = TextureImporterType.NormalMap;
                        needsUpdate = true;
                    }

                    if (needsUpdate)
                    {
                        TextureImporterPlatformSettings next = new TextureImporterPlatformSettings
                        {
                            name = StandalonePlatformName,
                            overridden = true,
                            maxTextureSize = desiredMaxSize,
                            resizeAlgorithm = TextureResizeAlgorithm.Mitchell,
                            format = desiredFormat,
                            textureCompression = desiredCompression,
                            compressionQuality = desiredQuality,
                            crunchedCompression = desiredCrunch
                        };
                        importer.SetPlatformTextureSettings(next);
                        importer.SaveAndReimport();
                        updated++;
                    }

                    float bpp = desiredFormat == TextureImporterFormat.BC6H || desiredFormat == TextureImporterFormat.BC7
                        ? 1.0f
                        : (isNormal || hasAlpha ? 1.0f : 0.5f);
                    float crunchFactor = desiredCrunch ? 0.30f : 1.0f;
                    float mipFactor = importer.mipmapEnabled ? 1.333f : 1.0f;
                    float faceFactor = importer.textureShape == TextureImporterShape.TextureCube ? 6f : 1f;
                    estimatedBytes += (long)(desiredMaxSize * (long)desiredMaxSize * bpp * crunchFactor * mipFactor * faceFactor);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            float estMb = estimatedBytes / (1024f * 1024f);
            Debug.Log(
                $"[TacOpsBuildOptimizerV13] PC Texture Optimization complete: Scanned={scanned}, Updated={updated} | " +
                $"HdrCubemaps1K={hdrCubemaps2K}, WeaponsHero={heroWeapon2K}, WeaponsMsAo512={heroWeaponMsAo1K}, EnvArch1K={envArch1K}, EnvMinor512={envMinor512}, EnvMsAo512={envMsAo512} | " +
                $"EstDiskResS~{estMb:0.1} MB (Crunch q=75-80 ON for DXT, UI sprites untouched, WebGL overrides untouched).");
        }

        // =========================================================================
        // 3. Gentle Minor-Prop LODGroup Configuration
        // =========================================================================

        private static void SetupPropLodGroupsInternal()
        {
            int scenesUpdated = 0;
            int totalAdded = 0;

            for (int i = 0; i < TargetSceneNames.Length; i++)
            {
                string scenePath = GetSceneAssetPath(TargetSceneNames[i]);
                if (!File.Exists(GetAbsolutePath(scenePath))) continue;

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                int addedInScene = 0;
                GameObject[] roots = scene.GetRootGameObjects();

                for (int r = 0; r < roots.Length; r++)
                {
                    MeshRenderer[] renderers = roots[r].GetComponentsInChildren<MeshRenderer>(false);
                    for (int m = 0; m < renderers.Length; m++)
                    {
                        MeshRenderer mr = renderers[m];
                        if (mr == null || !mr.enabled) continue;
                        GameObject go = mr.gameObject;

                        if (!IsEligibleMinorLodProp(go, mr)) continue;

                        LODGroup lg = go.AddComponent<LODGroup>();
                        lg.fadeMode = LODFadeMode.None;
                        lg.animateCrossFading = false;
                        // Gentle 2.2% screen-height cull margin so tiny clutter drops cleanly only at long range
                        float cullThreshold = mr.bounds.size.magnitude < 0.75f ? 0.028f : 0.018f;
                        lg.SetLODs(new[] { new LOD(cullThreshold, new Renderer[] { mr }) });
                        lg.RecalculateBounds();
                        EditorUtility.SetDirty(go);
                        addedInScene++;
                    }
                }

                if (addedInScene > 0)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    scenesUpdated++;
                    totalAdded += addedInScene;
                }

                Debug.Log($"[TacOpsBuildOptimizerV13] LODGroup pass '{TargetSceneNames[i]}': added={addedInScene} gentle minor-prop LODs.");
            }

            Debug.Log($"[TacOpsBuildOptimizerV13] LODGroup pass complete: TotalAdded={totalAdded} across {scenesUpdated} modified scene(s).");
        }

        private static bool IsEligibleMinorLodProp(GameObject go, MeshRenderer mr)
        {
            int layer = go.layer;
            if (layer == TacOpsLayers.EnemyBody
                || layer == TacOpsLayers.EnemyHitbox
                || layer == TacOpsLayers.Player
                || layer == TacOpsLayers.Viewmodel
                || layer == TacOpsLayers.UI
                || layer == TacOpsLayers.Destructible
                || layer == TacOpsLayers.Projectile
                || layer == TacOpsLayers.Ragdoll
                || layer == TacOpsLayers.Debris
                || layer == TacOpsLayers.HeldProp)
            {
                return false;
            }

            if (go.GetComponentInParent<LODGroup>() != null) return false;
            if (go.GetComponentInChildren<LODGroup>() != null) return false;
            if (go.GetComponentInParent<TacOpsEnemyAI>() != null) return false;
            if (go.GetComponentInParent<TacOpsPlayerMotor>() != null) return false;
            if (go.GetComponentInParent<TacOpsDestructibleWall>() != null) return false;
            if (go.GetComponentInParent<TacOpsDestructibleDoor>() != null) return false;
            if (go.GetComponentInParent<TacOpsBreakableCrate>() != null) return false;
            if (go.GetComponentInParent<TacOpsBreakableGlass>() != null) return false;
            if (go.GetComponentInParent<TacOpsExplosiveBarrel>() != null) return false;
            if (go.GetComponentInParent<TacOpsResupplyStation>() != null) return false;
            if (go.GetComponentInParent<TacOpsPhysicsProp>() != null) return false;
            if (go.GetComponent<Rigidbody>() != null) return false;
            if (go.GetComponent<Light>() != null || go.GetComponent<Camera>() != null) return false;

            // Only single-renderer leaf decorative props to avoid grouping/splitting multi-part hero hierarchies
            if (go.transform.childCount > 0) return false;

            string lowerName = go.name.ToLowerInvariant();
            if (ContainsAnyKeyword(lowerName, LodExcludedNameKeywords)) return false;

            if (go.transform.parent != null)
            {
                string parentLower = go.transform.parent.name.ToLowerInvariant();
                if (parentLower.Contains("truck")
                    || parentLower.Contains("forklift")
                    || parentLower.Contains("container")
                    || parentLower.Contains("tower")
                    || parentLower.Contains("generator")
                    || parentLower.Contains("hesco")
                    || parentLower.Contains("skyline")
                    || parentLower.Contains("crane")
                    || parentLower.Contains("resupply")
                    || parentLower.Contains("armory"))
                {
                    return false;
                }
            }

            Vector3 size = mr.bounds.size;
            float diag = size.magnitude;
            if (diag < 0.10f || diag > 1.50f) return false;
            // Skip tall thin architectural posts or large flat trim strips
            if (size.y > 1.35f || size.x > 1.40f || size.z > 1.40f) return false;

            return true;
        }

        // =========================================================================
        // 4. Deterministic Pure-C# Top-Down Minimap Floorplan PNG Auto-Baker
        // =========================================================================

        private static void BakeMinimapFloorplansInternal()
        {
            EnsureFolderExists(SpritesRootFolder);

            List<BakedFloorplanResult> bakedResults = new List<BakedFloorplanResult>(TargetSceneNames.Length);
            List<string> importedPaths = new List<string>(TargetSceneNames.Length);

            for (int i = 0; i < TargetSceneNames.Length; i++)
            {
                string sceneName = TargetSceneNames[i];
                string scenePath = GetSceneAssetPath(sceneName);
                if (!File.Exists(GetAbsolutePath(scenePath)))
                {
                    Debug.Log($"[TacOpsBuildOptimizerV13] Minimap bake: skipping '{sceneName}' (scene not on disk yet).");
                    continue;
                }

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                BakedFloorplanResult result = BakeFloorplanForOpenScene(scene, sceneName);
                bakedResults.Add(result);
                importedPaths.Add(result.AssetPath);
            }

            if (bakedResults.Count == 0)
            {
                Debug.LogWarning("[TacOpsBuildOptimizerV13] No target scenes found for minimap floorplan bake.");
                return;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            for (int i = 0; i < importedPaths.Count; i++)
            {
                ConfigureFloorplanSpriteImporter(importedPaths[i]);
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Load baked Sprites and bind them onto every existing scene's TacOpsHudController
            Dictionary<string, Sprite> spritesByScene = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, Vector4> boundsByScene = new Dictionary<string, Vector4>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < bakedResults.Count; i++)
            {
                BakedFloorplanResult br = bakedResults[i];
                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(br.AssetPath);
                if (sp != null)
                {
                    spritesByScene[br.SceneName] = sp;
                    boundsByScene[br.SceneName] = br.WorldBounds;
                }
            }

            for (int i = 0; i < TargetSceneNames.Length; i++)
            {
                string sceneName = TargetSceneNames[i];
                string scenePath = GetSceneAssetPath(sceneName);
                if (!File.Exists(GetAbsolutePath(scenePath))) continue;

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                bool modified = false;
                GameObject[] roots = scene.GetRootGameObjects();
                for (int r = 0; r < roots.Length; r++)
                {
                    TacOpsHudController[] huds = roots[r].GetComponentsInChildren<TacOpsHudController>(true);
                    for (int h = 0; h < huds.Length; h++)
                    {
                        TacOpsHudController hud = huds[h];
                        if (hud == null) continue;

                        foreach (KeyValuePair<string, Sprite> kv in spritesByScene)
                        {
                            bool isThisScene = string.Equals(kv.Key, sceneName, StringComparison.OrdinalIgnoreCase);
                            hud.ConfigureMinimapFloorplan(kv.Value, boundsByScene[kv.Key], kv.Key, setAsActiveSceneDefault: isThisScene);
                        }
                        EditorUtility.SetDirty(hud);
                        modified = true;
                    }
                }

                if (modified)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
            }
        }

        private static BakedFloorplanResult BakeFloorplanForOpenScene(Scene scene, string sceneName)
        {
            float maxPlayableRadius = TacOpsMapCatalog.IsHarborDepot(sceneName)
                ? 64f
                : (TacOpsMapCatalog.IsBreachHouse(sceneName) ? 38f : 44f);

            List<FloorplanFootprint> footprints = new List<FloorplanFootprint>(256);
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minZ = float.MaxValue;
            float maxZ = float.MinValue;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int r = 0; r < roots.Length; r++)
            {
                MeshRenderer[] renderers = roots[r].GetComponentsInChildren<MeshRenderer>(false);
                for (int m = 0; m < renderers.Length; m++)
                {
                    MeshRenderer mr = renderers[m];
                    if (mr == null || !mr.enabled) continue;
                    GameObject go = mr.gameObject;

                    if (!TryClassifyFloorplanRenderer(go, mr, maxPlayableRadius, out FloorplanFootprint fp))
                    {
                        continue;
                    }

                    footprints.Add(fp);

                    // Compute tight rotated XZ extent for arena bounding square
                    float extX = Mathf.Abs(fp.AxisU.x) * fp.HalfU + Mathf.Abs(fp.AxisV.x) * fp.HalfV;
                    float extZ = Mathf.Abs(fp.AxisU.y) * fp.HalfU + Mathf.Abs(fp.AxisV.y) * fp.HalfV;
                    if (fp.Center.x - extX < minX) minX = fp.Center.x - extX;
                    if (fp.Center.x + extX > maxX) maxX = fp.Center.x + extX;
                    if (fp.Center.y - extZ < minZ) minZ = fp.Center.y - extZ;
                    if (fp.Center.y + extZ > maxZ) maxZ = fp.Center.y + extZ;
                }
            }

            // Fallback bounds if scene had sparse static meshes
            if (footprints.Count == 0 || minX >= maxX || minZ >= maxZ)
            {
                float fallbackHalf = TacOpsMapCatalog.IsHarborDepot(sceneName) ? 56f : 28f;
                minX = -fallbackHalf;
                maxX = fallbackHalf;
                minZ = -fallbackHalf;
                maxZ = fallbackHalf;
            }

            float pad = 3.0f;
            float spanX = (maxX - minX) + pad * 2f;
            float spanZ = (maxZ - minZ) + pad * 2f;
            float side = Mathf.Max(20f, Mathf.Max(spanX, spanZ));
            float cx = (minX + maxX) * 0.5f;
            float cz = (minZ + maxZ) * 0.5f;
            float originX = cx - side * 0.5f;
            float originZ = cz - side * 0.5f;
            Vector4 worldBounds = new Vector4(originX, originZ, side, side);

            // Paint back-to-front by architectural hierarchy (Elevated decks -> Cover/Vehicles -> Solid Walls -> Soft Walls)
            footprints.Sort((a, b) => a.Category.CompareTo(b.Category));

            Color[] pixels = new Color[FloorplanResolution * FloorplanResolution];
            float invSide = 1f / side;
            float metersPerPixel = side / FloorplanResolution;

            // Subtle fine tactical reference grid behind architecture
            int gridStepMeters = side > 80f ? 16 : 8;
            for (int y = 0; y < FloorplanResolution; y++)
            {
                float wz = originZ + ((y + 0.5f) / FloorplanResolution) * side;
                float gz = Mathf.Abs(wz - Mathf.Round(wz / gridStepMeters) * gridStepMeters);
                bool onGridZ = gz < metersPerPixel * 0.55f;
                int row = y * FloorplanResolution;
                for (int x = 0; x < FloorplanResolution; x++)
                {
                    float wx = originX + ((x + 0.5f) / FloorplanResolution) * side;
                    float gx = Mathf.Abs(wx - Mathf.Round(wx / gridStepMeters) * gridStepMeters);
                    if (onGridZ || gx < metersPerPixel * 0.55f)
                    {
                        pixels[row + x] = new Color(0.66f, 0.82f, 0.94f, 0.08f);
                    }
                }
            }

            for (int i = 0; i < footprints.Count; i++)
            {
                RasterizeFootprint(pixels, FloorplanResolution, originX, originZ, invSide, metersPerPixel, footprints[i]);
            }

            Texture2D tex = new Texture2D(FloorplanResolution, FloorplanResolution, TextureFormat.RGBA32, false)
            {
                name = $"UI_Minimap_{sceneName}",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            tex.SetPixels(pixels);
            tex.Apply(false, false);

            string assetPath = $"{SpritesRootFolder}/UI_Minimap_{sceneName}.png";
            string absPath = GetAbsolutePath(assetPath);
            byte[] png = tex.EncodeToPNG();
            File.WriteAllBytes(absPath, png);
            UnityEngine.Object.DestroyImmediate(tex);

            Debug.Log(
                $"[TacOpsBuildOptimizerV13] Baked minimap floorplan '{assetPath}' " +
                $"(Footprints={footprints.Count}, Bounds=min({originX:0.2}, {originZ:0.2}) size({side:0.2}x{side:0.2}m), {png.Length / 1024} KB).");

            return new BakedFloorplanResult
            {
                SceneName = sceneName,
                AssetPath = assetPath,
                WorldBounds = worldBounds,
                FootprintCount = footprints.Count
            };
        }

        private static bool TryClassifyFloorplanRenderer(
            GameObject go,
            MeshRenderer mr,
            float maxPlayableRadius,
            out FloorplanFootprint fp)
        {
            fp = default;

            int layer = go.layer;
            if (layer == TacOpsLayers.EnemyBody
                || layer == TacOpsLayers.EnemyHitbox
                || layer == TacOpsLayers.Player
                || layer == TacOpsLayers.Viewmodel
                || layer == TacOpsLayers.UI
                || layer == TacOpsLayers.Projectile
                || layer == TacOpsLayers.Ragdoll
                || layer == TacOpsLayers.Debris
                || layer == TacOpsLayers.HeldProp)
            {
                return false;
            }

            if (go.GetComponentInParent<TacOpsEnemyAI>() != null) return false;
            if (go.GetComponentInParent<TacOpsPlayerMotor>() != null) return false;

            // Exclude exterior skyline hierarchies (perimeter roads, watchtowers, foothills, outer yard containers)
            for (Transform cur = go.transform; cur != null; cur = cur.parent)
            {
                if (cur.name.IndexOf("skyline", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }
            }

            string lower = go.name.ToLowerInvariant();
            if (lower.Contains("skyline")
                || lower.Contains("mountain")
                || lower.Contains("gantry")
                || lower.Contains("decal")
                || lower.Contains("highbay")
                || lower.Contains("ceiling")
                || lower.Contains("truss")
                || lower.Contains("ventduct")
                || lower.Contains("vent_duct")
                || lower.Contains("light")
                || lower.Contains("lamp")
                || lower.Contains("floodlight")
                || lower.Contains("foliage")
                || lower.Contains("wire")
                || lower.Contains("cable_line")
                || lower.Contains("cloud")
                || lower.Contains("sky"))
            {
                return false;
            }

            Bounds wb = mr.bounds;
            Vector3 wSize = wb.size;
            Vector3 wCenter = wb.center;

            // Exclude distant exterior horizon meshes outside the playable arena radius
            if (Mathf.Abs(wCenter.x) > maxPlayableRadius || Mathf.Abs(wCenter.z) > maxPlayableRadius)
            {
                return false;
            }

            // Exclude huge ground/asphalt floor planes & high roof caps
            float maxHoriz = Mathf.Max(wSize.x, wSize.z);
            float minHoriz = Mathf.Min(wSize.x, wSize.z);
            if (maxHoriz < 0.36f) return false;
            if (wSize.y < 0.50f && maxHoriz > 14f && minHoriz > 10f) return false;
            if (lower.Contains("ground") || lower.Contains("terrain") || lower.Contains("asphalt_base") || lower.Contains("arenafloor"))
            {
                if (wSize.y < 0.65f && maxHoriz > 10f) return false;
            }
            if (wb.min.y > 6.8f) return false;
            if (lower.Contains("roof") && wb.min.y > 3.2f && maxHoriz > 4.5f && wSize.y < 1.0f) return false;

            bool isSoftWall = go.GetComponentInParent<TacOpsDestructibleWall>() != null;
            if (isSoftWall)
            {
                // Avoid overdrawing all 12 tiny stacked cells with noisy lines — capture R0/R1 cells cleanly
                if (lower.Contains("_r2") || lower.Contains("_r3") || lower.StartsWith("stud", StringComparison.Ordinal))
                {
                    return false;
                }
            }

            FloorplanCategory category;
            if (isSoftWall)
            {
                category = FloorplanCategory.SoftDestructibleWall;
            }
            else if (lower.Contains("stair")
                || lower.Contains("ramp")
                || lower.Contains("catwalk")
                || lower.Contains("walkway")
                || lower.Contains("balcony")
                || lower.Contains("mezzanine")
                || (wb.min.y >= 1.95f && wSize.y <= 0.85f && maxHoriz >= 1.8f && minHoriz >= 1.0f))
            {
                category = FloorplanCategory.ElevatedDeck;
            }
            else if (lower.Contains("wall")
                || lower.Contains("perimeter")
                || lower.Contains("building")
                || lower.Contains("partition")
                || lower.Contains("facade")
                || lower.Contains("bunker")
                || lower.Contains("pillar")
                || lower.Contains("column")
                || (wSize.y >= 2.0f && minHoriz <= 1.2f && maxHoriz >= 1.5f))
            {
                // Skip tiny overhead header beams above doorways so doorway gaps remain cleanly readable on radar!
                if (wb.min.y > 1.85f && wSize.y < 1.35f)
                {
                    return false;
                }
                category = FloorplanCategory.SolidWall;
            }
            else if (wb.max.y >= 0.58f && maxHoriz >= 0.75f && wb.min.y < 4.4f)
            {
                if (wb.min.y > 1.95f && wSize.y < 1.2f)
                {
                    return false;
                }
                category = FloorplanCategory.CoverOrVehicle;
            }
            else
            {
                return false;
            }

            // Compute accurate rotated 2D OBB on the XZ plane from MeshFilter local bounds when available
            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds lb = mf.sharedMesh.bounds;
                Transform tf = go.transform;
                Vector3 lossy = tf.lossyScale;
                Vector3 cWorld = tf.TransformPoint(lb.center);

                Vector3 r3 = tf.right * (lb.extents.x * Mathf.Abs(lossy.x));
                Vector3 f3 = tf.forward * (lb.extents.z * Mathf.Abs(lossy.z));
                Vector3 u3 = tf.up * (lb.extents.y * Mathf.Abs(lossy.y));

                // Pick the two local axes with largest planar XZ projection (handles rotated FBX/walls accurately)
                Vector2 a = new Vector2(r3.x, r3.z);
                Vector2 b = new Vector2(f3.x, f3.z);
                Vector2 c = new Vector2(u3.x, u3.z);

                Vector2 primary = a;
                Vector2 secondary = b;
                Vector2 extra = c;
                if (b.sqrMagnitude > primary.sqrMagnitude) { primary = b; secondary = a; }
                if (c.sqrMagnitude > primary.sqrMagnitude) { extra = secondary; secondary = primary; primary = c; }
                else if (c.sqrMagnitude > secondary.sqrMagnitude) { extra = secondary; secondary = c; }

                float lenP = primary.magnitude;
                if (lenP > 0.05f)
                {
                    Vector2 dirU = primary / lenP;
                    Vector2 dirV = new Vector2(-dirU.y, dirU.x);
                    float halfU = lenP + Mathf.Abs(Vector2.Dot(secondary, dirU)) + Mathf.Abs(Vector2.Dot(extra, dirU));
                    float halfV = Mathf.Abs(Vector2.Dot(secondary, dirV)) + Mathf.Abs(Vector2.Dot(extra, dirV));

                    fp = new FloorplanFootprint
                    {
                        Category = category,
                        Center = new Vector2(cWorld.x, cWorld.z),
                        AxisU = dirU,
                        AxisV = dirV,
                        HalfU = Mathf.Max(0.14f, halfU),
                        HalfV = Mathf.Max(0.14f, halfV)
                    };
                    return true;
                }
            }

            fp = new FloorplanFootprint
            {
                Category = category,
                Center = new Vector2(wCenter.x, wCenter.z),
                AxisU = Vector2.right,
                AxisV = Vector2.up,
                HalfU = Mathf.Max(0.14f, wSize.x * 0.5f),
                HalfV = Mathf.Max(0.14f, wSize.z * 0.5f)
            };
            return true;
        }

        private static void RasterizeFootprint(
            Color[] pixels,
            int res,
            float originX,
            float originZ,
            float invSide,
            float metersPerPixel,
            in FloorplanFootprint fp)
        {
            Color fillCol;
            Color edgeCol;
            float borderMeters;
            bool hatched = false;

            switch (fp.Category)
            {
                case FloorplanCategory.ElevatedDeck:
                    fillCol = new Color(0.68f, 0.85f, 0.97f, 0.24f);
                    edgeCol = new Color(0.86f, 0.95f, 1.00f, 0.62f);
                    borderMeters = metersPerPixel * 1.15f;
                    hatched = true;
                    break;
                case FloorplanCategory.CoverOrVehicle:
                    fillCol = new Color(0.64f, 0.80f, 0.93f, 0.36f);
                    edgeCol = new Color(0.90f, 0.96f, 1.00f, 0.78f);
                    borderMeters = metersPerPixel * 1.25f;
                    break;
                case FloorplanCategory.SoftDestructibleWall:
                    fillCol = new Color(0.98f, 0.79f, 0.39f, 0.58f);
                    edgeCol = new Color(1.00f, 0.88f, 0.56f, 0.92f);
                    borderMeters = metersPerPixel * 1.2f;
                    break;
                default: // SolidWall
                    fillCol = new Color(0.80f, 0.90f, 0.98f, 0.54f);
                    edgeCol = new Color(0.98f, 0.99f, 1.00f, 0.95f);
                    borderMeters = metersPerPixel * 1.55f;
                    break;
            }

            float halfU = Mathf.Max(fp.HalfU, metersPerPixel * 0.85f);
            float halfV = Mathf.Max(fp.HalfV, metersPerPixel * 0.85f);
            float extX = Mathf.Abs(fp.AxisU.x) * halfU + Mathf.Abs(fp.AxisV.x) * halfV + metersPerPixel;
            float extZ = Mathf.Abs(fp.AxisU.y) * halfU + Mathf.Abs(fp.AxisV.y) * halfV + metersPerPixel;

            int minPxX = Mathf.Clamp(Mathf.FloorToInt(((fp.Center.x - extX) - originX) * invSide * res), 0, res - 1);
            int maxPxX = Mathf.Clamp(Mathf.CeilToInt(((fp.Center.x + extX) - originX) * invSide * res), 0, res - 1);
            int minPxY = Mathf.Clamp(Mathf.FloorToInt(((fp.Center.y - extZ) - originZ) * invSide * res), 0, res - 1);
            int maxPxY = Mathf.Clamp(Mathf.CeilToInt(((fp.Center.y + extZ) - originZ) * invSide * res), 0, res - 1);

            float side = 1f / invSide;
            float aa = metersPerPixel * 0.65f;

            for (int py = minPxY; py <= maxPxY; py++)
            {
                float wz = originZ + ((py + 0.5f) / res) * side;
                float dz = wz - fp.Center.y;
                int row = py * res;

                for (int px = minPxX; px <= maxPxX; px++)
                {
                    float wx = originX + ((px + 0.5f) / res) * side;
                    float dx = wx - fp.Center.x;

                    float localU = Mathf.Abs(dx * fp.AxisU.x + dz * fp.AxisU.y);
                    float localV = Mathf.Abs(dx * fp.AxisV.x + dz * fp.AxisV.y);
                    float sd = Mathf.Max(localU - halfU, localV - halfV);
                    if (sd >= aa) continue;

                    float coverage = sd <= -aa ? 1f : Mathf.Clamp01(0.5f - sd / (2f * aa));
                    bool isBorder = sd >= -borderMeters;
                    Color src = isBorder ? edgeCol : fillCol;

                    if (hatched && !isBorder && ((px + py) % 6 == 0))
                    {
                        src.a = Mathf.Min(0.52f, src.a + 0.14f);
                    }

                    src.a *= coverage;
                    pixels[row + px] = AlphaBlendOver(pixels[row + px], src);
                }
            }
        }

        private static Color AlphaBlendOver(Color dst, Color src)
        {
            float outA = src.a + dst.a * (1f - src.a);
            if (outA <= 0.0001f) return Color.clear;
            float r = (src.r * src.a + dst.r * dst.a * (1f - src.a)) / outA;
            float g = (src.g * src.a + dst.g * dst.a * (1f - src.a)) / outA;
            float b = (src.b * src.a + dst.b * dst.a * (1f - src.a)) / outA;
            return new Color(r, g, b, outA);
        }

        private static void ConfigureFloorplanSpriteImporter(string assetPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; dirty = true; }
            if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; dirty = true; }
            if (Mathf.Abs(importer.spritePixelsPerUnit - 100f) > 0.01f) { importer.spritePixelsPerUnit = 100f; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
            if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (importer.maxTextureSize != FloorplanResolution) { importer.maxTextureSize = FloorplanResolution; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }

            TextureImporterSettings settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (settings.spriteMeshType != SpriteMeshType.FullRect)
            {
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                dirty = true;
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }

        // =========================================================================
        // Helpers
        // =========================================================================

        private static bool ContainsAnyKeyword(string lowerText, string[] keywords)
        {
            for (int i = 0; i < keywords.Length; i++)
            {
                if (lowerText.IndexOf(keywords[i], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static string GetSceneAssetPath(string sceneName)
        {
            return $"Assets/TacOps/Scenes/{sceneName}.unity";
        }

        private static string GetAbsolutePath(string assetRelativePath)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.Combine(projectRoot, assetRelativePath.Replace('/', Path.DirectorySeparatorChar));
        }

        private static void EnsureFolderExists(string assetFolderPath)
        {
            string normalized = assetFolderPath.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(normalized)) return;

            string[] parts = normalized.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        private static string CaptureCurrentScenePath()
        {
            if (Application.isBatchMode) return string.Empty;
            Scene active = SceneManager.GetActiveScene();
            return active.IsValid() ? active.path : string.Empty;
        }

        private static void RestorePreviousSceneIfInteractive(string previousScenePath)
        {
            if (Application.isBatchMode || string.IsNullOrEmpty(previousScenePath)) return;
            if (File.Exists(GetAbsolutePath(previousScenePath)))
            {
                EditorSceneManager.OpenScene(previousScenePath, OpenSceneMode.Single);
            }
        }
    }
}
