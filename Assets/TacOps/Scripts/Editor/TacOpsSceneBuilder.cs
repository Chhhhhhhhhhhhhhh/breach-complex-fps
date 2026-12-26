using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using TMPro;
using Unity.AI.Navigation;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.Animations;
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
using TacOps.Player;
using TacOps.UI;
using TacOps.VFX;
using TacOps.Weapons;

namespace TacOps.Editor
{
    /// <summary>
    /// Idempotent Phase 5 daylight scene, material, data, prefab, lighting, CJK glyph, and NavMesh builder
    /// for OPERATION: IRON KILLHOUSE (Assets/TacOps/Scenes/Killhouse_Main.unity).
    /// Menu: TacOps/Build Iron Killhouse Scene
    /// </summary>
    public static class TacOpsSceneBuilder
    {
        public const string ScenePath = "Assets/TacOps/Scenes/Killhouse_Main.unity";
        public const string BreachHouseScenePath = "Assets/TacOps/Scenes/BreachHouse.unity";
        public const string NavMeshAssetPath = "Assets/TacOps/Scenes/Killhouse_Main_NavMesh.asset";
        public const string InputActionsPath = "Assets/TacOps/Input/TacOpsControls.inputactions";
        public const string VolumeProfilePath = "Assets/TacOps/Settings/TacOps_VolumeProfile.asset";
        public const string PcRendererAssetPath = "Assets/TacOps/Settings/TacOps_PC_Renderer.asset";
        public const string AudioLibraryPath = "Assets/TacOps/Audio/TacOpsAudioLibrary.asset";
        public const string SkyboxHdriPath = "Assets/TacOps/Textures/Arena/Sky_DaylightTactical.hdr";
        public const string SkyboxMatPath = "Assets/TacOps/Materials/Arena/M_Sky_DaylightTactical.mat";
        public const string CjkFallbackFontPath = "Assets/TacOps/UI/Fonts/TacOps_CJK_Fallback SDF.asset";
        public const string LaserToggleSfxPath = "Assets/TacOps/Audio/Weapons/SFX_LaserToggle.wav";
        public const string BreachAudioFolder = "Assets/TacOps/Audio/SFX/Breach";

        private const string WeaponManifestPath = "Assets/TacOps/Models/Weapons/weapon_materials_manifest.json";
        private const string ViewmodelV4ManifestPath = "Assets/TacOps/Models/Weapons/viewmodel_v4_materials_manifest.json";
        private const string ViewmodelM870ManifestPath = "Assets/TacOps/Models/Weapons/viewmodel_m870_manifest.json";
        private const string ArenaManifestPath = "Assets/TacOps/Models/Arena/arena_materials_manifest.json";
        private const string EnemyManifestPath = "Assets/TacOps/Models/Enemies/enemy_materials_manifest.json";
        private const string AudioManifestPath = "Assets/TacOps/Audio/audio_manifest.json";

        // Uniform 53-bone v3 Armature schema (shared across Rifleman, Rusher, HeavyGunner, Commander)
        private static readonly string[] MandatoryEnemyBoneNames =
        {
            "Root", "Hips", "Spine", "Chest", "UpperChest", "Neck", "Head",
            "Shoulder_L", "UpperArm_L", "Forearm_L", "Hand_L",
            "Thumb_01_L", "Thumb_02_L", "Thumb_03_L",
            "Index_01_L", "Index_02_L", "Index_03_L",
            "Middle_01_L", "Middle_02_L", "Middle_03_L",
            "Ring_01_L", "Ring_02_L", "Ring_03_L",
            "Pinky_01_L", "Pinky_02_L", "Pinky_03_L",
            "Shoulder_R", "UpperArm_R", "Forearm_R", "Hand_R",
            "Thumb_01_R", "Thumb_02_R", "Thumb_03_R",
            "Index_01_R", "Index_02_R", "Index_03_R",
            "Middle_01_R", "Middle_02_R", "Middle_03_R",
            "Ring_01_R", "Ring_02_R", "Ring_03_R",
            "Pinky_01_R", "Pinky_02_R", "Pinky_03_R",
            "Thigh_L", "Shin_L", "Foot_L", "Toe_L",
            "Thigh_R", "Shin_R", "Foot_R", "Toe_R"
        };

        private static readonly string[] MandatoryEnemySocketNames =
        {
            "VisorGlintSocket", "WeaponMount_R", "LeftHandGripSocket", "MuzzleSocket"
        };

        private static readonly string[] MandatoryFpsArmsNodeNames =
        {
            "LeftWrist", "LeftPalm",
            "LeftThumbBase", "LeftThumbTip",
            "LeftIndexBase", "LeftIndexTip",
            "LeftFingersBase", "LeftFingersTip",
            "RightWrist", "RightPalm",
            "RightThumb", "RightIndex", "RightFingers"
        };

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
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int DetailMaskId = Shader.PropertyToID("_DetailMask");
        private static readonly int DetailAlbedoMapId = Shader.PropertyToID("_DetailAlbedoMap");
        private static readonly int DetailNormalMapId = Shader.PropertyToID("_DetailNormalMap");
        private static readonly int DetailAlbedoMapScaleId = Shader.PropertyToID("_DetailAlbedoMapScale");
        private static readonly int DetailNormalMapScaleId = Shader.PropertyToID("_DetailNormalMapScale");
        private static readonly int ClearCoatId = Shader.PropertyToID("_ClearCoat");
        private static readonly int ClearCoatMaskId = Shader.PropertyToID("_ClearCoatMask");
        private static readonly int ClearCoatSmoothnessId = Shader.PropertyToID("_ClearCoatSmoothness");

        private struct UrpDetailClearCoatSettings
        {
            public Texture2D DetailAlbedoMap;
            public Texture2D DetailNormalMap;
            public Texture2D DetailMask;
            public Vector2 DetailTiling;
            public float DetailAlbedoScale;
            public float DetailNormalScale;
            public bool ClearCoatEnabled;
            public float ClearCoatMask;
            public float ClearCoatSmoothness;

            public bool HasDetailMaps => DetailAlbedoMap != null || DetailNormalMap != null;

            public static UrpDetailClearCoatSettings Default => new UrpDetailClearCoatSettings
            {
                DetailTiling = Vector2.one,
                DetailAlbedoScale = 1f,
                DetailNormalScale = 1f,
                ClearCoatEnabled = false,
                ClearCoatMask = 0f,
                ClearCoatSmoothness = 0f
            };
        }

        private sealed class BuildStats
        {
            public int TextureImportersUpdated;
            public int AudioImportersUpdated;
            public int UiSpritesVerified;
            public int MaterialsCreatedOrUpdated;
            public int DetailMapMaterialsConfigured;
            public int ClearCoatMaterialsConfigured;
            public int ModelsRemapped;
            public int DataAssetsCreated;
            public int PrefabsCreated;
            public int CoverPointsPlaced;
            public int EnemySpawnsPlaced;
            public int ExplosiveBarrelsPlaced;
            public int FloodlightTowersPlaced;
            public int NavMeshPathsVerified;
            public int NavMeshPathsTotal;
            public int AudioListenerCount;
            public int DefaultMaterialViolations;
            public int PinkShaderViolations;
            public int MissingScriptViolations;
            public bool NavMeshValid;
            public bool LaserToggleSfxWired;
            public bool TacticalLaserWired;
            public int EnemyBonesVerified;
            public int EnemySocketsVerified;
            public int EnemyHitboxesAttached;
            public int SkinnedEnemyRenderers;
            public int EnemyMeshColliders;
            public int EnemyPrefabDefaultMaterials;
            public int EnemyPrefabPinkShaders;
            public int AnimatorStatesWithNullMotion;
            public int AnimatorClipsBound;
            public int StaleEnemyMaterialsDeleted;
            public int FpsArmsNodesVerified;
            public int FpsArmsTotalTransforms;
            public int ViewmodelAnimControllersBuilt;
            public int ViewmodelUnifiedRigsAssembled;
            public int ViewmodelSkinnedRenderers;
            public bool RendererSsaoPolished;
            public float ViewmodelCameraFarClip;
            public int CjkGlyphsChecked;
            public int CjkGlyphsMissing;
            public int BreachAudioClipsBound;
            public int BreachAudioClipsNull;
            public bool M870Wired;
            public bool PhysicsGrabAndKickWired;
            public bool PlayerHealthWired;
            public int WeaponViewmodelsWired;
            public bool ArmoryShopWired;
            public bool WorldDamagePopupWired;
            public int ResupplyStationsPlaced;
            public readonly List<string> Notes = new List<string>();
        }

        [MenuItem("TacOps/Build Iron Killhouse Scene")]
        public static void BuildAll()
        {
            string report = BuildAllAndReturnReport();
            Debug.Log(report);
        }

        public static string BuildAllAndReturnReport()
        {
            BuildStats stats = new BuildStats();

            EnsureFolders();

            // Parse all material & audio manifests up front (including Phase 7B v4 & Phase 9B M870 viewmodel manifests)
            Dictionary<string, object> weaponManifest = LoadJsonObject(WeaponManifestPath);
            Dictionary<string, object> viewmodelV4Manifest = LoadOptionalJsonObject(ViewmodelV4ManifestPath);
            Dictionary<string, object> viewmodelM870Manifest = LoadOptionalJsonObject(ViewmodelM870ManifestPath);
            Dictionary<string, object> arenaManifest = LoadJsonObject(ArenaManifestPath);
            Dictionary<string, object> enemyManifest = LoadJsonObject(EnemyManifestPath);
            Dictionary<string, object> audioManifest = LoadJsonObject(AudioManifestPath);

            // 1. Importers (Textures incl. Detail Normal/Albedo/Mask, HDRI Cubemap, Audio WAVs + 30 Breach WAVs, UI Sprite 9-slices) & URP SSAO Polish
            ConfigureTextureImporters(stats);
            ConfigureAudioImporters(audioManifest, stats);
            VerifyUiSpriteImporters(stats);
            ApplyRendererSsaoPolish(stats);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 2. URP PBR Materials (Weapons + Viewmodel V4 + M870 ClearCoat, Arena + Decals + Skybox, Enemies + Commander Elite)
            Dictionary<string, Material> weaponMaterials = BuildWeaponMaterials(weaponManifest, viewmodelV4Manifest, viewmodelM870Manifest, stats);
            Dictionary<string, Material> arenaMaterials = BuildArenaMaterials(arenaManifest, stats, out Dictionary<string, Material> decalMaterials, out Material skyboxMat);
            Dictionary<string, Material> enemyMaterials = BuildEnemyMaterials(enemyManifest, stats);
            AssetDatabase.SaveAssets();

            // Remap embedded FBX material identifiers so zero legacy/Default materials remain
            RemapModelMaterials(weaponManifest, "assets", "fbx_path", "material_slots", weaponMaterials, stats);
            RemapViewmodelV4Rigs(viewmodelV4Manifest, viewmodelM870Manifest, weaponMaterials, stats);
            RemapModelMaterials(arenaManifest, "assets", "fbx", "materials", arenaMaterials, stats);
            RemapEnemyModelMaterials(enemyManifest, enemyMaterials, stats);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 3. Audio, UI ScriptableObjects & Simplified Chinese TMP Fallback Glyph Pre-Bake
            TacOpsAudioLibrarySO audioLibrary = BuildAudioLibraryAsset(audioManifest, stats);
            TacOpsUiAssetsSO uiAssets = TacOpsUiAssembler.EnsureUiAssetsSO();
            if (uiAssets == null || !uiAssets.IsComplete())
            {
                throw new InvalidOperationException("TacOpsUiAssetsSO failed completeness check after EnsureUiAssetsSO().");
            }
            stats.DataAssetsCreated++;
            VerifyAndPrebakeCjkFallbackGlyphs(uiAssets, stats);

            // 4. Build Unified Viewmodel AnimatorControllers BEFORE assembling Weapon Viewmodel Prefabs + WeaponDataSOs
            TacOpsViewmodelAnimControllerBuilder.BuildAll();
            Dictionary<string, GameObject> weaponPrefabs = BuildWeaponPrefabs(weaponMaterials, stats);
            AssetDatabase.SaveAssets();
            Dictionary<WeaponId, WeaponDataSO> weaponDataAssets = BuildWeaponDataAssets(weaponPrefabs, stats);

            // 5. Enemy Archetype Prefabs + EnemyArchetypeSOs
            Dictionary<EnemyRole, EnemyArchetypeSO> enemyDataAssets = BuildEnemyDataAssets(stats);
            Dictionary<EnemyRole, GameObject> enemyPrefabs = BuildEnemyPrefabs(enemyManifest, enemyMaterials, enemyDataAssets, stats);
            foreach (KeyValuePair<EnemyRole, EnemyArchetypeSO> kvp in enemyDataAssets)
            {
                kvp.Value.Prefab = enemyPrefabs[kvp.Key];
                EditorUtility.SetDirty(kvp.Value);
            }

            // 6. Interactive Combat Props Prefabs (Explosive Barrel & Resupply Station)
            GameObject barrelPrefab = BuildExplosiveBarrelPrefab(arenaMaterials, stats);
            GameObject resupplyPrefab = BuildResupplyStationPrefab(arenaMaterials, stats);

            // 7. Player Prefab (3-Camera URP Stack + Weapon Rig + CharacterController)
            GameObject playerPrefab = BuildPlayerPrefab(weaponPrefabs, weaponDataAssets, stats);
            AssetDatabase.SaveAssets();

            // 7b. Ensure Phase 17 HarborDepot shared kit materials & FBX remaps when present (subtle skyline + vault props)
            HarborDepotMaterialLibrary.EnsureMaterialsAndRemapModels(out _, out _, out _, out _, out _);

            // 8. Assemble Killhouse_Main.unity Scene (52m x 44m 3-Lane Iron Killhouse + Lighting + UI + Managers + NavMesh)
            BuildKillhouseScene(
                arenaMaterials,
                decalMaterials,
                skyboxMat,
                audioLibrary,
                uiAssets,
                playerPrefab,
                barrelPrefab,
                resupplyPrefab,
                enemyDataAssets,
                enemyPrefabs,
                stats);

            // 9. Update EditorBuildSettings.asset in canonical order [BreachHouse.unity, HarborDepot.unity, Killhouse_Main.unity]
            HarborDepotMaterialLibrary.RegisterAllBuildSettingsScenes(ScenePath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            return FormatReport(stats);
        }

        // =====================================================================
        // Folder Bootstrap
        // =====================================================================

        private static void EnsureFolders()
        {
            string[] folders =
            {
                "Assets/TacOps/Scenes",
                "Assets/TacOps/Animations",
                "Assets/TacOps/Materials",
                "Assets/TacOps/Materials/Weapons",
                "Assets/TacOps/Materials/Arena",
                "Assets/TacOps/Materials/Arena/Decals",
                "Assets/TacOps/Materials/Enemies",
                "Assets/TacOps/Data",
                "Assets/TacOps/Data/Weapons",
                "Assets/TacOps/Data/Enemies",
                "Assets/TacOps/Prefabs",
                "Assets/TacOps/Prefabs/Weapons",
                "Assets/TacOps/Prefabs/Enemies",
                "Assets/TacOps/Prefabs/Props",
                "Assets/TacOps/Prefabs/Player"
            };

            foreach (string folder in folders)
            {
                EnsureFolder(folder);
            }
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

        // =====================================================================
        // 1. Importers (Textures, HDRI Cubemap, Audio WAVs, UI Sprites)
        // =====================================================================

        private static void ConfigureTextureImporters(BuildStats stats)
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture", new[] { "Assets/TacOps/Textures" });
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string guid in guids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer == null) continue;

                    bool dirty = false;
                    string fileName = Path.GetFileName(path);

                    bool isHarborKitTex = path.IndexOf("/HarborDepot/", StringComparison.OrdinalIgnoreCase) >= 0;
                    int targetMaxSize = isHarborKitTex ? 1024 : 2048;

                    if (path.EndsWith(".hdr", StringComparison.OrdinalIgnoreCase))
                    {
                        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                        if (importer.textureShape != TextureImporterShape.TextureCube) { importer.textureShape = TextureImporterShape.TextureCube; dirty = true; }
                        if (importer.generateCubemap != TextureImporterGenerateCubemap.AutoCubemap) { importer.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap; dirty = true; }
                        if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                        if (importer.maxTextureSize != 2048) { importer.maxTextureSize = 2048; dirty = true; }
                        if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }
                    }
                    else if (IsNormalMapFileName(fileName))
                    {
                        if (importer.textureType != TextureImporterType.NormalMap) { importer.textureType = TextureImporterType.NormalMap; dirty = true; }
                        if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                        if (importer.maxTextureSize != targetMaxSize) { importer.maxTextureSize = targetMaxSize; dirty = true; }
                        if (IsTileableDetailFileName(fileName) && importer.wrapMode != TextureWrapMode.Repeat)
                        {
                            importer.wrapMode = TextureWrapMode.Repeat;
                            dirty = true;
                        }
                    }
                    else if (IsLinearDataTextureFileName(fileName))
                    {
                        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                        if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                        if (importer.alphaIsTransparency) { importer.alphaIsTransparency = false; dirty = true; }
                        if (importer.maxTextureSize != targetMaxSize) { importer.maxTextureSize = targetMaxSize; dirty = true; }
                        if (IsTileableDetailFileName(fileName) && importer.wrapMode != TextureWrapMode.Repeat)
                        {
                            importer.wrapMode = TextureWrapMode.Repeat;
                            dirty = true;
                        }
                    }
                    else
                    {
                        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                        if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
                        if (importer.maxTextureSize != targetMaxSize) { importer.maxTextureSize = targetMaxSize; dirty = true; }

                        bool isAlphaOverlay = path.IndexOf("/Decals/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                              fileName.StartsWith("Decal_", StringComparison.OrdinalIgnoreCase) ||
                                              fileName.IndexOf("Reticle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                              fileName.IndexOf("OpticGlass", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isAlphaOverlay)
                        {
                            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
                            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
                        }
                    }

                    if (dirty)
                    {
                        importer.SaveAndReimport();
                        stats.TextureImportersUpdated++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        private static bool IsNormalMapFileName(string fileName)
        {
            return fileName.IndexOf("_Normal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fileName.IndexOf("DetailNormal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fileName.IndexOf("NormalMap", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsTileableDetailFileName(string fileName)
        {
            return fileName.IndexOf("_Detail", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   fileName.IndexOf("Mask", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static bool IsLinearDataTextureFileName(string fileName)
        {
            // MetallicGloss/Smoothness, AO/Occlusion, DetailMask, ClearCoatMask, and URP Detail Albedo (neutral 0.5 linearGrey!)
            return fileName.IndexOf("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fileName.IndexOf("_MetallicGloss", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fileName.IndexOf("_AO", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fileName.IndexOf("_Occlusion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fileName.IndexOf("_Roughness", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fileName.IndexOf("DetailMask", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fileName.IndexOf("Detail_Mask", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fileName.IndexOf("_Mask", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   (fileName.IndexOf("Detail", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    fileName.IndexOf("Albedo", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>
        /// Idempotently polishes TacOps_PC_Renderer.asset's ScreenSpaceAmbientOcclusion feature via SerializedObject
        /// (Samples = High, Intensity = 0.56, DirectLightingStrength = 0.07, Radius = 0.38, Falloff = 80)
        /// for balanced architectural grounding alongside baked GI crevice AO and contact shadows.
        /// </summary>
        private static void ApplyRendererSsaoPolish(BuildStats stats)
        {
            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(PcRendererAssetPath);
            if (subAssets == null || subAssets.Length == 0)
            {
                stats.Notes.Add($"WARN: Renderer asset not found at {PcRendererAssetPath}; skipped SSAO polish.");
                return;
            }

            ScriptableRendererFeature ssaoFeature = null;
            for (int i = 0; i < subAssets.Length; i++)
            {
                ScriptableRendererFeature feature = subAssets[i] as ScriptableRendererFeature;
                if (feature == null) continue;
                string typeName = feature.GetType().Name;
                if (string.Equals(feature.name, "ScreenSpaceAmbientOcclusion", StringComparison.OrdinalIgnoreCase) ||
                    typeName.IndexOf("ScreenSpaceAmbientOcclusion", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ssaoFeature = feature;
                    break;
                }
            }

            if (ssaoFeature == null)
            {
                stats.Notes.Add($"WARN: ScreenSpaceAmbientOcclusion feature not found on {PcRendererAssetPath}.");
                return;
            }

            SerializedObject so = new SerializedObject(ssaoFeature);
            SerializedProperty settings = so.FindProperty("m_Settings");
            if (settings == null)
            {
                stats.Notes.Add($"WARN: ScreenSpaceAmbientOcclusion.m_Settings not found on {PcRendererAssetPath}.");
                return;
            }

            bool dirty = false;

            SerializedProperty samplesProp = settings.FindPropertyRelative("Samples");
            if (samplesProp != null && samplesProp.propertyType == SerializedPropertyType.Enum)
            {
                int highIndex = Array.IndexOf(samplesProp.enumNames, "High");
                if (highIndex >= 0 && samplesProp.enumValueIndex != highIndex)
                {
                    samplesProp.enumValueIndex = highIndex;
                    dirty = true;
                }
            }

            SerializedProperty intensityProp = settings.FindPropertyRelative("Intensity");
            if (intensityProp != null && Mathf.Abs(intensityProp.floatValue - 0.56f) > 0.001f)
            {
                intensityProp.floatValue = 0.56f;
                dirty = true;
            }

            SerializedProperty directProp = settings.FindPropertyRelative("DirectLightingStrength");
            if (directProp != null && Mathf.Abs(directProp.floatValue - 0.07f) > 0.001f)
            {
                directProp.floatValue = 0.07f;
                dirty = true;
            }

            SerializedProperty radiusProp = settings.FindPropertyRelative("Radius");
            if (radiusProp != null && Mathf.Abs(radiusProp.floatValue - 0.36f) > 0.001f)
            {
                radiusProp.floatValue = 0.36f;
                dirty = true;
            }

            SerializedProperty falloffProp = settings.FindPropertyRelative("Falloff");
            if (falloffProp != null && Mathf.Abs(falloffProp.floatValue - 72f) > 0.01f)
            {
                falloffProp.floatValue = 72f;
                dirty = true;
            }

            SerializedProperty downsampleProp = settings.FindPropertyRelative("Downsample");
            if (downsampleProp != null && !downsampleProp.boolValue)
            {
                downsampleProp.boolValue = true;
                dirty = true;
            }

            if (dirty)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(ssaoFeature);
            }

            stats.RendererSsaoPolished = true;
        }

        private static void ConfigureAudioImporters(Dictionary<string, object> audioManifest, BuildStats stats)
        {
            var clipRules = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);

            void CollectRulesFromList(List<object> entries)
            {
                if (entries == null) return;
                foreach (object item in entries)
                {
                    var dict = item as Dictionary<string, object>;
                    if (dict == null) continue;
                    var imp = GetDict(dict, "importer");
                    var clips = GetList(dict, "clips");
                    if (imp == null || clips == null) continue;
                    foreach (object c in clips)
                    {
                        string path = c as string;
                        if (!string.IsNullOrEmpty(path)) clipRules[path] = imp;
                    }
                }
            }

            CollectRulesFromList(GetList(audioManifest, "events"));
            CollectRulesFromList(GetList(audioManifest, "surfaceImpacts"));

            var extras = GetDict(audioManifest, "extras");
            if (extras != null)
            {
                foreach (var kvp in extras)
                {
                    var dict = kvp.Value as Dictionary<string, object>;
                    var imp = GetDict(dict, "importer");
                    var clips = GetList(dict, "clips");
                    if (imp == null || clips == null) continue;
                    foreach (object c in clips)
                    {
                        string path = c as string;
                        if (!string.IsNullOrEmpty(path)) clipRules[path] = imp;
                    }
                }
            }

            var loops = GetDict(audioManifest, "loops");
            if (loops != null)
            {
                foreach (var kvp in loops)
                {
                    var dict = kvp.Value as Dictionary<string, object>;
                    var imp = GetDict(dict, "importer");
                    string clipPath = GetString(dict, "clip");
                    if (imp != null && !string.IsNullOrEmpty(clipPath))
                    {
                        clipRules[clipPath] = imp;
                    }
                }
            }

            // Ensure SFX_LaserToggle.wav has crisp mono PCM import settings even if not yet explicitly ruled
            if (!clipRules.ContainsKey(LaserToggleSfxPath) && File.Exists(Path.GetFullPath(LaserToggleSfxPath)))
            {
                clipRules[LaserToggleSfxPath] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["forceToMono"] = true,
                    ["loadInBackground"] = false,
                    ["preloadAudioData"] = true,
                    ["loadType"] = "DecompressOnLoad",
                    ["compressionFormat"] = "PCM",
                    ["quality"] = 1.0
                };
            }

            // Ensure all 30 BreachHouse, M870 & Player Death/Respawn WAVs have crisp zero-latency PCM import settings
            // (ShotM870_01..03, PlayerDeath_01, and PlayerRespawn_01 keep stereo 2ch; spatial/foley mono clips enforce forceToMono=true)
            if (AssetDatabase.IsValidFolder(BreachAudioFolder))
            {
                string[] breachAudioGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { BreachAudioFolder });
                for (int i = 0; i < breachAudioGuids.Length; i++)
                {
                    string breachClipPath = AssetDatabase.GUIDToAssetPath(breachAudioGuids[i]);
                    if (string.IsNullOrEmpty(breachClipPath) || clipRules.ContainsKey(breachClipPath)) continue;
                    string breachFileName = Path.GetFileName(breachClipPath);
                    bool keepStereo =
                        breachFileName.IndexOf("ShotM870", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        breachFileName.IndexOf("PlayerDeath", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        breachFileName.IndexOf("PlayerRespawn", StringComparison.OrdinalIgnoreCase) >= 0;
                    clipRules[breachClipPath] = new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["forceToMono"] = !keepStereo,
                        ["loadInBackground"] = false,
                        ["preloadAudioData"] = true,
                        ["loadType"] = "DecompressOnLoad",
                        ["compressionFormat"] = "PCM",
                        ["quality"] = 1.0
                    };
                }
            }

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var kvp in clipRules)
                {
                    AudioImporter importer = AssetImporter.GetAtPath(kvp.Key) as AudioImporter;
                    if (importer == null) continue;

                    Dictionary<string, object> rule = kvp.Value;
                    bool forceToMono = GetBool(rule, "forceToMono", true);
                    bool loadInBackground = GetBool(rule, "loadInBackground", false);
                    bool preloadAudioData = GetBool(rule, "preloadAudioData", true);
                    AudioClipLoadType loadType = ParseEnum(GetString(rule, "loadType", "DecompressOnLoad"), AudioClipLoadType.DecompressOnLoad);
                    AudioCompressionFormat format = ParseEnum(GetString(rule, "compressionFormat", "ADPCM"), AudioCompressionFormat.ADPCM);
                    float quality = GetFloat(rule, "quality", 1.0f);

                    AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                    bool dirty = false;

                    if (importer.forceToMono != forceToMono) { importer.forceToMono = forceToMono; dirty = true; }
                    if (importer.loadInBackground != loadInBackground) { importer.loadInBackground = loadInBackground; dirty = true; }
                    if (settings.preloadAudioData != preloadAudioData) { settings.preloadAudioData = preloadAudioData; dirty = true; }
                    if (settings.loadType != loadType) { settings.loadType = loadType; dirty = true; }
                    if (settings.compressionFormat != format) { settings.compressionFormat = format; dirty = true; }
                    if (Mathf.Abs(settings.quality - quality) > 0.005f) { settings.quality = quality; dirty = true; }

                    if (dirty)
                    {
                        importer.defaultSampleSettings = settings;
                        importer.SaveAndReimport();
                        stats.AudioImportersUpdated++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        private static void VerifyUiSpriteImporters(BuildStats stats)
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture", new[] { "Assets/TacOps/UI/Sprites" });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;

                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                string fileName = Path.GetFileName(path);
                Vector4 expectedBorder = Vector4.zero;
                if (string.Equals(fileName, "UI_PanelChamfer.png", StringComparison.OrdinalIgnoreCase))
                    expectedBorder = new Vector4(42f, 42f, 42f, 42f);
                else if (string.Equals(fileName, "UI_ButtonTac.png", StringComparison.OrdinalIgnoreCase))
                    expectedBorder = new Vector4(32f, 22f, 32f, 22f);
                else if (string.Equals(fileName, "UI_BarTac.png", StringComparison.OrdinalIgnoreCase))
                    expectedBorder = new Vector4(12f, 12f, 12f, 12f);

                bool needsReimport = importer.textureType != TextureImporterType.Sprite ||
                                     importer.spriteImportMode != SpriteImportMode.Single ||
                                     (importer.spriteBorder - expectedBorder).sqrMagnitude > 0.01f;
                if (needsReimport)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.spriteBorder = expectedBorder;
                    importer.mipmapEnabled = false;
                    importer.alphaIsTransparency = true;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                }
                stats.UiSpritesVerified++;
            }
        }

        // =====================================================================
        // 2. URP PBR Materials (Weapons, Arena + Decals + Skybox, Enemies)
        // =====================================================================

        private static Dictionary<string, Material> BuildWeaponMaterials(
            Dictionary<string, object> weaponManifest,
            Dictionary<string, object> viewmodelV4Manifest,
            Dictionary<string, object> viewmodelM870Manifest,
            BuildStats stats)
        {
            var result = new Dictionary<string, Material>(StringComparer.Ordinal);
            ApplyWeaponMaterialEntries(GetDict(weaponManifest, "materials"), result, protectOpticOverrides: false, stats);

            if (viewmodelV4Manifest != null)
            {
                Dictionary<string, object> v4Mats = GetDict(viewmodelV4Manifest, "materials") ?? viewmodelV4Manifest;
                ApplyWeaponMaterialEntries(v4Mats, result, protectOpticOverrides: true, stats);
            }

            if (viewmodelM870Manifest != null)
            {
                Dictionary<string, object> m870Mats = GetDict(viewmodelM870Manifest, "materials") ?? viewmodelM870Manifest;
                ApplyWeaponMaterialEntries(m870Mats, result, protectOpticOverrides: true, stats);
            }

            return result;
        }

        private static void ApplyWeaponMaterialEntries(
            Dictionary<string, object> matsDict,
            Dictionary<string, Material> result,
            bool protectOpticOverrides,
            BuildStats stats)
        {
            if (matsDict == null) return;

            foreach (var kvp in matsDict)
            {
                string matName = kvp.Key;
                var spec = kvp.Value as Dictionary<string, object>;
                if (spec == null) continue;

                // Skip non-material top-level metadata dictionaries if manifest puts materials at root
                if (!matName.StartsWith("Mat_", StringComparison.OrdinalIgnoreCase) &&
                    !spec.ContainsKey("shader") &&
                    !spec.ContainsKey("textures") &&
                    !spec.ContainsKey("base_color_tex") &&
                    !spec.ContainsKey("albedo"))
                {
                    continue;
                }

                // Preserve 100% of #132's anti-reflective Mat_Wpn_OpticGlass & crisp Unlit reticle overrides!
                if (protectOpticOverrides && result.ContainsKey(matName) &&
                    (string.Equals(matName, "Mat_Wpn_OpticGlass", StringComparison.Ordinal) ||
                     string.Equals(matName, "Mat_Wpn_ReticleHolo", StringComparison.Ordinal) ||
                     string.Equals(matName, "Mat_Wpn_ReticleReflex", StringComparison.Ordinal)))
                {
                    continue;
                }

                string shaderName = GetString(spec, "shader", "Universal Render Pipeline/Lit");
                string surface = GetString(spec, "surface", "Opaque");
                string blendMode = GetString(spec, "blend_mode", "Alpha");
                bool doubleSided = GetBool(spec, "double_sided", false);

                var textures = GetDict(spec, "textures");
                var props = GetDict(spec, "urp_properties");

                UrpDetailClearCoatSettings detailClearCoat = ParseDetailClearCoat(spec, textures, props);

                bool isTransparent = string.Equals(surface, "Transparent", StringComparison.OrdinalIgnoreCase);
                bool isAdditive = string.Equals(blendMode, "Additive", StringComparison.OrdinalIgnoreCase);
                bool isUnlit = shaderName.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isTransparentLens = GetBool(spec, "is_transparent_lens", false) ||
                                         string.Equals(matName, "Mat_Wpn_OpticGlass", StringComparison.Ordinal);

                // Upgrade opaque Lit materials using ClearCoat to URP Complex Lit so _CLEARCOAT shader variant renders!
                if (!isUnlit && !isTransparentLens && detailClearCoat.ClearCoatEnabled &&
                    string.Equals(shaderName, "Universal Render Pipeline/Lit", StringComparison.OrdinalIgnoreCase) &&
                    Shader.Find("Universal Render Pipeline/Complex Lit") != null)
                {
                    shaderName = "Universal Render Pipeline/Complex Lit";
                }

                string matPath = $"Assets/TacOps/Materials/Weapons/{matName}.mat";
                Material mat = LoadOrCreateMaterial(matPath, shaderName);

                Color baseColor = props != null && props.ContainsKey("_BaseColor")
                    ? GetColor4(props, "_BaseColor", Color.white)
                    : (spec.ContainsKey("base_color")
                        ? GetColor4(spec, "base_color", Color.white)
                        : ParseHex(GetString(spec, "base_color_hex", "#FFFFFF"), Color.white));

                Texture2D baseTex = LoadTex(GetFirstString(spec, textures, "base_color_tex", "base_map", "albedo"));
                Texture2D normalTex = LoadTex(GetFirstString(spec, textures, "normal_tex", "normal_map", "normal"));
                Texture2D metalTex = LoadTex(GetFirstString(spec, textures, "metallic_gloss_tex", "metallic_gloss_map", "metallic_smoothness"));
                Texture2D occTex = LoadTex(GetFirstString(spec, textures, "occlusion_tex", "occlusion_map", "ao"));
                Texture2D emitTex = LoadTex(GetFirstString(spec, textures, "emission_tex", "emission_map", "emission"));

                float defaultMetallic = metalTex != null ? 1f : 0f;
                float defaultSmoothness = metalTex != null ? 1f : 0.12f;
                float metallic = GetFirstFloat(props, spec, defaultMetallic, "_Metallic", "metallic");
                float smoothness = GetFirstFloat(props, spec, defaultSmoothness, "_Smoothness", "smoothness");

                // Tone down primary weapon gunmetal smoothness so anodized receiver/HoloSight bevels read matte tactical rather than wet chrome
                if (string.Equals(matName, "Mat_VM_M4A1_Body", StringComparison.Ordinal) ||
                    string.Equals(matName, "Mat_VM_MP7_Body", StringComparison.Ordinal) ||
                    string.Equals(matName, "Mat_VM_M1911_Body", StringComparison.Ordinal))
                {
                    smoothness = Mathf.Min(smoothness, 0.83f);
                }

                float bumpScale = GetFirstFloat(props, spec, 1f, "_BumpScale", "bump_scale", "normal_scale");
                float occStrength = GetFirstFloat(props, spec, 0.72f, "_OcclusionStrength", "occlusion_strength");
                Vector2 tiling = GetVector2(spec, "tiling", Vector2.one);

                float emissionIntensity = GetFirstFloat(props, spec, 0f, "_EmissionIntensity", "emission_intensity");
                Color emissionRgb = props != null && props.ContainsKey("_EmissionColor")
                    ? GetColor3(props, "_EmissionColor", Color.black)
                    : (spec.ContainsKey("emission_color_rgb")
                        ? GetColor3(spec, "emission_color_rgb", Color.black)
                        : ParseHex(GetString(spec, "emission_color_hex", null), Color.black));
                bool emissionEnabled = props != null && props.ContainsKey("_EmissionEnabled")
                    ? GetBool(props, "_EmissionEnabled", false)
                    : GetBool(spec, "emission_enabled", emitTex != null && emissionIntensity > 0.001f);

                // Anti-reflective coated holographic optic glass: 97% crystal-clear light transmission,
                // zero mirror glare or skybox IBL washout in bright daylight.
                if (isTransparentLens)
                {
                    baseColor = new Color(
                        baseColor.r,
                        baseColor.g,
                        baseColor.b,
                        Mathf.Clamp(baseColor.a, 0.0f, 0.03f));
                    metallic = 0.0f;
                    smoothness = Mathf.Clamp(smoothness, 0.0f, 0.02f);
                    detailClearCoat = UrpDetailClearCoatSettings.Default;
                }

                if (isUnlit)
                {
                    Color hdrBase = emissionEnabled
                        ? new Color(emissionRgb.r * emissionIntensity, emissionRgb.g * emissionIntensity, emissionRgb.b * emissionIntensity, 1f)
                        : baseColor;
                    ConfigureUrpUnlit(mat, baseTex, hdrBase, isTransparent, isAdditive, doubleSided);
                }
                else
                {
                    ConfigureUrpLit(
                        mat,
                        baseTex,
                        normalTex,
                        metalTex,
                        occTex,
                        emitTex,
                        baseColor,
                        metallic,
                        smoothness,
                        bumpScale,
                        occStrength,
                        emissionEnabled,
                        emissionRgb * (emissionIntensity > 0.001f ? emissionIntensity : 1f),
                        tiling,
                        isTransparent,
                        doubleSided,
                        detailClearCoat);

                    if (detailClearCoat.HasDetailMaps) stats.DetailMapMaterialsConfigured++;
                    if (detailClearCoat.ClearCoatEnabled) stats.ClearCoatMaterialsConfigured++;

                    if (isTransparentLens)
                    {
                        ApplyAntiReflectiveOpticGlassOverrides(mat);
                    }
                }

                EditorUtility.SetDirty(mat);
                result[matName] = mat;
                stats.MaterialsCreatedOrUpdated++;
            }
        }

        private static Dictionary<string, Material> BuildArenaMaterials(
            Dictionary<string, object> manifest,
            BuildStats stats,
            out Dictionary<string, Material> decalMaterials,
            out Material skyboxMat)
        {
            var result = new Dictionary<string, Material>(StringComparer.Ordinal);
            decalMaterials = new Dictionary<string, Material>(StringComparer.Ordinal);

            // PBR surface materials
            var matsDict = GetDict(manifest, "materials");
            if (matsDict != null)
            {
                foreach (var kvp in matsDict)
                {
                    string matName = kvp.Key;
                    var spec = kvp.Value as Dictionary<string, object>;
                    if (spec == null) continue;

                    string shaderName = GetString(spec, "shader", "Universal Render Pipeline/Lit");
                    var textures = GetDict(spec, "textures");

                    string matPath = $"Assets/TacOps/Materials/Arena/{matName}.mat";
                    Material mat = LoadOrCreateMaterial(matPath, shaderName);

                    Color baseColor = ParseHex(GetString(spec, "base_color_hex", "#FFFFFF"), Color.white);
                    float metallic = GetFloat(spec, "metallic", 1f);
                    float smoothness = GetFloat(spec, "smoothness", 1f);
                    float normalScale = GetFloat(spec, "normal_scale", 1f);
                    float occStrength = GetFloat(spec, "occlusion_strength", 0.85f);
                    bool emissionEnabled = GetBool(spec, "emission_enabled", false);
                    Color emissionHdr = GetColor3(spec, "emission_hdr_color", Color.black);

                    // Asphalt floor tiles across our 62m x 48m base floor cube (~4m per 2K tile)
                    Vector2 tiling = string.Equals(matName, "M_AsphaltFloor", StringComparison.Ordinal)
                        ? new Vector2(14f, 12f)
                        : Vector2.one;

                    // Physically energy-conserving daylight PBR tints (<= 1.0) so sunlit concrete stays crisp
                    // without chalky blowout while 3-bounce GPU baked GI fills shadowed lanes naturally.
                    if (string.Equals(matName, "M_AsphaltFloor", StringComparison.Ordinal))
                    {
                        baseColor *= new Color(0.96f, 0.97f, 1.00f, 1f);
                        smoothness = Mathf.Min(smoothness, 0.68f);
                        occStrength = 0.72f;
                    }
                    else if (string.Equals(matName, "M_WeatheredConcrete", StringComparison.Ordinal))
                    {
                        baseColor *= new Color(0.94f, 0.95f, 0.96f, 1f);
                        smoothness = Mathf.Min(smoothness, 0.74f);
                        normalScale = Mathf.Max(normalScale, 1.05f);
                        occStrength = 0.72f;
                    }
                    else if (string.Equals(matName, "M_OliveSteel", StringComparison.Ordinal))
                    {
                        baseColor *= new Color(0.96f, 0.98f, 0.94f, 1f);
                        smoothness = Mathf.Min(smoothness, 0.80f);
                        occStrength = 0.72f;
                    }
                    else if (string.Equals(matName, "M_RustSteel", StringComparison.Ordinal))
                    {
                        baseColor *= new Color(0.97f, 0.95f, 0.93f, 1f);
                        smoothness = Mathf.Min(smoothness, 0.80f);
                        occStrength = 0.72f;
                    }
                    else if (string.Equals(matName, "M_SandbagBurlap", StringComparison.Ordinal))
                    {
                        baseColor *= new Color(0.91f, 0.90f, 0.87f, 1f);
                        occStrength = 0.74f;
                    }
                    else if (string.Equals(matName, "M_DarkGunmetal", StringComparison.Ordinal))
                    {
                        baseColor *= new Color(0.96f, 0.97f, 1.00f, 1f);
                        smoothness = Mathf.Min(smoothness, 0.82f);
                        occStrength = 0.68f;
                    }
                    else if (string.Equals(matName, "M_SteelGrating", StringComparison.Ordinal))
                    {
                        baseColor *= new Color(0.96f, 0.98f, 1.00f, 1f);
                        smoothness = Mathf.Min(smoothness, 0.82f);
                        occStrength = 0.64f;
                    }
                    else if (string.Equals(matName, "M_CratePolymer", StringComparison.Ordinal))
                    {
                        baseColor *= new Color(0.95f, 0.97f, 0.93f, 1f);
                        occStrength = 0.72f;
                    }
                    else if (string.Equals(matName, "M_WoodPlanks", StringComparison.Ordinal))
                    {
                        baseColor *= new Color(0.96f, 0.94f, 0.91f, 1f);
                        occStrength = 0.72f;
                    }
                    else if (string.Equals(matName, "M_FloodlightLens", StringComparison.Ordinal))
                    {
                        // Daytime standby fixture glow (subtle warm filament, zero nighttime glare)
                        emissionHdr *= 0.35f;
                    }
                    else if (string.Equals(matName, "M_WarningBeacon", StringComparison.Ordinal))
                    {
                        emissionHdr *= 0.75f;
                    }
                    else if (string.Equals(matName, "M_ResupplyScreen", StringComparison.Ordinal))
                    {
                        emissionHdr *= 0.95f;
                    }

                    baseColor = new Color(
                        Mathf.Min(baseColor.r, 1.0f),
                        Mathf.Min(baseColor.g, 1.0f),
                        Mathf.Min(baseColor.b, 1.0f),
                        baseColor.a);

                    ConfigureUrpLit(
                        mat,
                        LoadTex(GetString(textures, "albedo")),
                        LoadTex(GetString(textures, "normal")),
                        LoadTex(GetString(textures, "metallic_smoothness")),
                        LoadTex(GetString(textures, "ao")),
                        LoadTex(GetString(textures, "emission")),
                        baseColor,
                        metallic,
                        smoothness,
                        normalScale,
                        occStrength,
                        emissionEnabled,
                        emissionHdr,
                        tiling,
                        isTransparent: false,
                        doubleSided: false);

                    EditorUtility.SetDirty(mat);
                    result[matName] = mat;
                    stats.MaterialsCreatedOrUpdated++;
                }
            }

            // URP Decals (Shader Graphs/Decal)
            var decalsDict = GetDict(manifest, "decals");
            if (decalsDict != null)
            {
                foreach (var kvp in decalsDict)
                {
                    string decalName = kvp.Key;
                    var spec = kvp.Value as Dictionary<string, object>;
                    if (spec == null) continue;

                    string shaderName = GetString(spec, "shader", "Shader Graphs/Decal");
                    string matPath = $"Assets/TacOps/Materials/Arena/Decals/{decalName}.mat";
                    Material mat = LoadOrCreateMaterial(matPath, shaderName);

                    Texture2D albedo = LoadTex(GetString(spec, "albedo"));
                    Texture2D normal = LoadTex(GetString(spec, "normal"));

                    if (mat.HasProperty("Base_Map")) mat.SetTexture("Base_Map", albedo);
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedo);
                    mat.mainTexture = albedo;

                    if (normal != null && mat.HasProperty("Normal_Map"))
                    {
                        mat.SetTexture("Normal_Map", normal);
                        if (mat.HasProperty("Normal_Blend")) mat.SetFloat("Normal_Blend", 0.85f);
                    }
                    else if (mat.HasProperty("Normal_Blend"))
                    {
                        mat.SetFloat("Normal_Blend", 0.0f);
                    }

                    EditorUtility.SetDirty(mat);
                    decalMaterials[decalName] = mat;
                    stats.MaterialsCreatedOrUpdated++;
                }
            }

            // Crisp Natural Daylight Cubemap Skybox (Poly Haven CC0 kloofendal_48d_partly_cloudy_puresky)
            skyboxMat = LoadOrCreateMaterial(SkyboxMatPath, "Skybox/Cubemap");
            Cubemap skyCube = AssetDatabase.LoadAssetAtPath<Cubemap>(SkyboxHdriPath);
            if (skyCube == null)
            {
                throw new InvalidOperationException($"Failed to load Cubemap at {SkyboxHdriPath}. Ensure Sky_DaylightTactical.hdr imported as 2K TextureCube.");
            }
            skyboxMat.SetTexture("_Tex", skyCube);
            // Skybox/Cubemap multiplies by unity_ColorSpaceDouble (~4.59x linear), so ~0.51 sRGB keeps crisp rich blue daylight sky
            skyboxMat.SetColor("_Tint", new Color(0.505f, 0.508f, 0.514f, 1f));
            skyboxMat.SetFloat("_Exposure", 1.16f);
            // Skybox/Cubemap rotation = 174 deg locks HDRI sun disc centroid (u = 214.32 deg, elev = 47.74 deg)
            // directly to DirectionalKeyLight_DaySun Euler(47.74, 40.32, 0) for dramatic 3/4 cross-lighting.
            skyboxMat.SetFloat("_Rotation", TacOpsLightingOverhaulV14.SkyboxRotationDeg);
            EditorUtility.SetDirty(skyboxMat);
            stats.MaterialsCreatedOrUpdated++;

            return result;
        }

        private static Dictionary<string, Material> BuildEnemyMaterials(Dictionary<string, object> manifest, BuildStats stats)
        {
            var result = new Dictionary<string, Material>(StringComparer.Ordinal);
            var matsDict = GetDict(manifest, "materials");
            if (matsDict != null)
            {
                foreach (var kvp in matsDict)
                {
                    string matName = kvp.Key;
                    var spec = kvp.Value as Dictionary<string, object>;
                    if (spec == null) continue;

                    string shaderName = GetString(spec, "shader", "Universal Render Pipeline/Lit");
                    var nestedTextures = GetDict(spec, "textures");
                    var nestedProps = GetDict(spec, "urp_properties");
                    UrpDetailClearCoatSettings detailClearCoat = ParseDetailClearCoat(spec, nestedTextures, nestedProps);

                    if (detailClearCoat.ClearCoatEnabled &&
                        string.Equals(shaderName, "Universal Render Pipeline/Lit", StringComparison.OrdinalIgnoreCase) &&
                        Shader.Find("Universal Render Pipeline/Complex Lit") != null)
                    {
                        shaderName = "Universal Render Pipeline/Complex Lit";
                    }

                    string matPath = $"Assets/TacOps/Materials/Enemies/{matName}.mat";
                    Material mat = LoadOrCreateMaterial(matPath, shaderName);

                    Color baseColor = spec.ContainsKey("base_color")
                        ? GetColor4(spec, "base_color", Color.white)
                        : ParseHex(GetString(spec, "base_color_hex", "#FFFFFF"), Color.white);
                    float metallic = GetFirstFloat(spec, nestedProps, 1f, "metallic", "_Metallic");
                    float smoothness = GetFirstFloat(spec, nestedProps, 1f, "smoothness", "_Smoothness");
                    float bumpScale = GetFirstFloat(spec, nestedProps, 1f, "bump_scale", "normal_scale", "_BumpScale");
                    float occStrength = GetFirstFloat(spec, nestedProps, 1f, "occlusion_strength", "_OcclusionStrength");
                    Vector2 tiling = GetVector2(spec, "tiling", Vector2.one);

                    string albedoPath = GetFirstString(spec, nestedTextures, "albedo", "base_color_tex", "base_map");
                    string normalPath = GetFirstString(spec, nestedTextures, "normal", "normal_tex", "normal_map");
                    string metalSmoothPath = GetFirstString(spec, nestedTextures, "metallic_smoothness", "metallic_gloss_tex", "metallic_gloss_map");
                    string aoPath = GetFirstString(spec, nestedTextures, "ao", "occlusion_tex", "occlusion_map");
                    string emissionPath = GetFirstString(spec, nestedTextures, "emission", "emission_tex", "emission_map");

                    float emissionIntensity = GetFirstFloat(spec, nestedProps, 0f, "emission_intensity", "_EmissionIntensity");
                    Color emissionRgb = spec.ContainsKey("emission_color_rgb")
                        ? GetColor3(spec, "emission_color_rgb", Color.black)
                        : ParseHex(GetString(spec, "emission_color_hex", null), Color.white);
                    bool emissionEnabled = GetBool(spec, "emission_enabled", !string.IsNullOrEmpty(emissionPath) && emissionIntensity > 0.001f);
                    Color emissionHdr = emissionEnabled
                        ? (emissionIntensity > 0.001f ? emissionRgb * emissionIntensity : emissionRgb)
                        : Color.black;

                    Texture2D albedoTex = LoadTex(albedoPath);
                    Texture2D emissionTex = LoadTex(emissionPath);

                    ApplyEnemyReadabilityOverrides(
                        matName,
                        albedoTex,
                        ref baseColor,
                        ref occStrength,
                        ref emissionEnabled,
                        ref emissionTex,
                        ref emissionHdr);

                    ConfigureUrpLit(
                        mat,
                        albedoTex,
                        LoadTex(normalPath),
                        LoadTex(metalSmoothPath),
                        LoadTex(aoPath),
                        emissionTex,
                        baseColor,
                        metallic,
                        smoothness,
                        bumpScale,
                        occStrength,
                        emissionEnabled,
                        emissionHdr,
                        tiling,
                        isTransparent: false,
                        doubleSided: false,
                        detailClearCoat);

                    if (detailClearCoat.HasDetailMaps) stats.DetailMapMaterialsConfigured++;
                    if (detailClearCoat.ClearCoatEnabled) stats.ClearCoatMaterialsConfigured++;

                    EditorUtility.SetDirty(mat);
                    result[matName] = mat;
                    stats.MaterialsCreatedOrUpdated++;
                }
            }

            // Elite Commander Variant Materials (resilient to both v1 multi-slot and v2 3-view projected enemy textures)
            Texture2D GetMatTex(string matKey, int propId, string fallbackPath)
            {
                if (!string.IsNullOrEmpty(matKey) && result.TryGetValue(matKey, out Material srcMat) && srcMat != null)
                {
                    Texture2D tex = srcMat.GetTexture(propId) as Texture2D;
                    if (tex != null) return tex;
                }
                return LoadTex(fallbackPath);
            }

            Vector2 GetMatTiling(string matKey, Vector2 fallback)
            {
                if (!string.IsNullOrEmpty(matKey) && result.TryGetValue(matKey, out Material srcMat) && srcMat != null)
                {
                    return srcMat.GetTextureScale(BaseMapId);
                }
                return fallback;
            }

            UrpDetailClearCoatSettings GetMatDetailClearCoat(string matKey)
            {
                UrpDetailClearCoatSettings copy = UrpDetailClearCoatSettings.Default;
                if (!string.IsNullOrEmpty(matKey) && result.TryGetValue(matKey, out Material srcMat) && srcMat != null)
                {
                    if (srcMat.HasProperty(DetailAlbedoMapId))
                    {
                        copy.DetailAlbedoMap = srcMat.GetTexture(DetailAlbedoMapId) as Texture2D;
                        copy.DetailTiling = srcMat.GetTextureScale(DetailAlbedoMapId);
                    }
                    if (srcMat.HasProperty(DetailNormalMapId)) copy.DetailNormalMap = srcMat.GetTexture(DetailNormalMapId) as Texture2D;
                    if (srcMat.HasProperty(DetailMaskId)) copy.DetailMask = srcMat.GetTexture(DetailMaskId) as Texture2D;
                    if (srcMat.HasProperty(DetailAlbedoMapScaleId)) copy.DetailAlbedoScale = srcMat.GetFloat(DetailAlbedoMapScaleId);
                    if (srcMat.HasProperty(DetailNormalMapScaleId)) copy.DetailNormalScale = srcMat.GetFloat(DetailNormalMapScaleId);
                    if (srcMat.HasProperty(ClearCoatId) && srcMat.GetFloat(ClearCoatId) > 0.5f)
                    {
                        copy.ClearCoatEnabled = true;
                        copy.ClearCoatMask = srcMat.HasProperty(ClearCoatMaskId) ? srcMat.GetFloat(ClearCoatMaskId) : 0f;
                        copy.ClearCoatSmoothness = srcMat.HasProperty(ClearCoatSmoothnessId) ? srcMat.GetFloat(ClearCoatSmoothnessId) : 0.9f;
                    }
                }
                return copy;
            }

            string heavyBaseMatKey = FindHeavyBaseMaterialKey(manifest, result);
            string visorSourceKey = result.ContainsKey("Mat_Enemy_Visor_Amber")
                ? "Mat_Enemy_Visor_Amber"
                : (result.ContainsKey("Mat_Enemy_Visor_Crimson") ? "Mat_Enemy_Visor_Crimson" : heavyBaseMatKey);

            if (!result.ContainsKey("Mat_Enemy_Commander_Visor"))
            {
                UrpDetailClearCoatSettings visorExtra = GetMatDetailClearCoat(visorSourceKey);
                string visorShader = visorExtra.ClearCoatEnabled && Shader.Find("Universal Render Pipeline/Complex Lit") != null
                    ? "Universal Render Pipeline/Complex Lit"
                    : "Universal Render Pipeline/Lit";
                Material cmdVisor = LoadOrCreateMaterial("Assets/TacOps/Materials/Enemies/Mat_Enemy_Commander_Visor.mat", visorShader);
                ConfigureUrpLit(
                    cmdVisor,
                    GetMatTex(visorSourceKey, BaseMapId, "Assets/TacOps/Textures/Enemies/Enemy_Visor_Amber_Albedo.png"),
                    GetMatTex(visorSourceKey, BumpMapId, "Assets/TacOps/Textures/Enemies/Enemy_Visor_Amber_Normal.png"),
                    GetMatTex(visorSourceKey, MetallicGlossMapId, "Assets/TacOps/Textures/Enemies/Enemy_Visor_Amber_MetallicSmoothness.png"),
                    GetMatTex(visorSourceKey, OcclusionMapId, "Assets/TacOps/Textures/Enemies/Enemy_Visor_Amber_AO.png"),
                    GetMatTex(visorSourceKey, EmissionMapId, "Assets/TacOps/Textures/Enemies/Enemy_Visor_Amber_Emission.png"),
                    new Color(1.00f, 0.56f, 0.22f, 1f),
                    1f, 1f, 0.4f, 0.38f,
                    emissionEnabled: true,
                    emissionHdr: new Color(1.0f, 0.42f, 0.10f) * 2.20f,
                    tiling: GetMatTiling(visorSourceKey, new Vector2(2f, 2f)),
                    isTransparent: false,
                    doubleSided: false,
                    visorExtra);
                EditorUtility.SetDirty(cmdVisor);
                result["Mat_Enemy_Commander_Visor"] = cmdVisor;
                stats.MaterialsCreatedOrUpdated++;
            }

            if (!result.ContainsKey("Mat_Enemy_Commander_Armor"))
            {
                UrpDetailClearCoatSettings armorExtra = GetMatDetailClearCoat(heavyBaseMatKey);
                string armorShader = armorExtra.ClearCoatEnabled && Shader.Find("Universal Render Pipeline/Complex Lit") != null
                    ? "Universal Render Pipeline/Complex Lit"
                    : "Universal Render Pipeline/Lit";
                Material cmdArmor = LoadOrCreateMaterial("Assets/TacOps/Materials/Enemies/Mat_Enemy_Commander_Armor.mat", armorShader);
                Texture2D cmdArmorAlbedo = GetMatTex(heavyBaseMatKey, BaseMapId, "Assets/TacOps/Textures/Enemies/Enemy_Heavy_Armor_Albedo.png");
                ConfigureUrpLit(
                    cmdArmor,
                    cmdArmorAlbedo,
                    GetMatTex(heavyBaseMatKey, BumpMapId, "Assets/TacOps/Textures/Enemies/Enemy_Heavy_Armor_Normal.png"),
                    GetMatTex(heavyBaseMatKey, MetallicGlossMapId, "Assets/TacOps/Textures/Enemies/Enemy_Heavy_Armor_MetallicSmoothness.png"),
                    GetMatTex(heavyBaseMatKey, OcclusionMapId, "Assets/TacOps/Textures/Enemies/Enemy_Heavy_Armor_AO.png"),
                    null,
                    new Color(0.95f, 0.98f, 1.00f, 1f),
                    1f, 1f, 1.15f, 0.40f,
                    emissionEnabled: false,
                    emissionHdr: Color.black,
                    tiling: GetMatTiling(heavyBaseMatKey, Vector2.one),
                    isTransparent: false,
                    doubleSided: false,
                    armorExtra);
                EditorUtility.SetDirty(cmdArmor);
                result["Mat_Enemy_Commander_Armor"] = cmdArmor;
                stats.MaterialsCreatedOrUpdated++;
            }

            if (!result.ContainsKey("Mat_Enemy_Commander_Trim"))
            {
                string trimSourceKey = result.ContainsKey("Mat_Enemy_Heavy_HazardTrim") ? "Mat_Enemy_Heavy_HazardTrim" : heavyBaseMatKey;
                UrpDetailClearCoatSettings trimExtra = GetMatDetailClearCoat(trimSourceKey);
                string trimShader = trimExtra.ClearCoatEnabled && Shader.Find("Universal Render Pipeline/Complex Lit") != null
                    ? "Universal Render Pipeline/Complex Lit"
                    : "Universal Render Pipeline/Lit";
                Material cmdTrim = LoadOrCreateMaterial("Assets/TacOps/Materials/Enemies/Mat_Enemy_Commander_Trim.mat", trimShader);
                ConfigureUrpLit(
                    cmdTrim,
                    GetMatTex(trimSourceKey, BaseMapId, "Assets/TacOps/Textures/Enemies/Enemy_Heavy_HazardTrim_Albedo.png"),
                    GetMatTex(trimSourceKey, BumpMapId, "Assets/TacOps/Textures/Enemies/Enemy_Heavy_HazardTrim_Normal.png"),
                    GetMatTex(trimSourceKey, MetallicGlossMapId, "Assets/TacOps/Textures/Enemies/Enemy_Heavy_HazardTrim_MetallicSmoothness.png"),
                    GetMatTex(trimSourceKey, OcclusionMapId, "Assets/TacOps/Textures/Enemies/Enemy_Heavy_HazardTrim_AO.png"),
                    GetMatTex(visorSourceKey, EmissionMapId, "Assets/TacOps/Textures/Enemies/Enemy_Visor_Amber_Emission.png"),
                    new Color(1.00f, 0.74f, 0.24f, 1f),
                    1f, 1f, 0.9f, 0.38f,
                    emissionEnabled: true,
                    emissionHdr: new Color(0.55f, 0.32f, 0.06f),
                    tiling: GetMatTiling(trimSourceKey, new Vector2(3f, 3f)),
                    isTransparent: false,
                    doubleSided: false,
                    trimExtra);
                EditorUtility.SetDirty(cmdTrim);
                result["Mat_Enemy_Commander_Trim"] = cmdTrim;
                stats.MaterialsCreatedOrUpdated++;
            }

            // Clean up orphaned stale v2 Mat_Enemy_*_Body.mat assets if unused by v3 manifest
            string[] existingEnemyMatGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/TacOps/Materials/Enemies" });
            for (int i = 0; i < existingEnemyMatGuids.Length; i++)
            {
                string matAssetPath = AssetDatabase.GUIDToAssetPath(existingEnemyMatGuids[i]);
                string matFileName = Path.GetFileNameWithoutExtension(matAssetPath);
                if (!result.ContainsKey(matFileName) &&
                    matFileName.StartsWith("Mat_Enemy_", StringComparison.Ordinal) &&
                    matFileName.EndsWith("_Body", StringComparison.Ordinal))
                {
                    if (AssetDatabase.DeleteAsset(matAssetPath))
                    {
                        stats.StaleEnemyMaterialsDeleted++;
                        stats.Notes.Add($"Removed orphaned stale v2 enemy material: {matAssetPath}");
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Calibrates enemy tactical materials for crisp 5m-60m silhouette readability in both daylight and
        /// shaded interiors: reduces overly heavy baked contact AO, lifts near-black cloth/armor albedos into
        /// Restores physically grounded, energy-conserving enemy operator albedos (&lt;= 1.0) with balanced
        /// occlusion (0.48-0.58) and zero unlit flat uniform emission floor so operators catch real warm-sun,
        /// cool-sky IBL, and dense 3D LightProbe indirect GI while retaining crisp visor/role optics.
        /// </summary>
        private static void ApplyEnemyReadabilityOverrides(
            string matName,
            Texture2D albedoTex,
            ref Color baseColor,
            ref float occStrength,
            ref bool emissionEnabled,
            ref Texture2D emissionTex,
            ref Color emissionHdr)
        {
            switch (matName)
            {
                case "Mat_Enemy_Rifleman_Uniform":
                    baseColor = new Color(0.97f, 1.00f, 0.95f, 1f);
                    occStrength = 0.40f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Rifleman_Gear":
                    baseColor = new Color(0.97f, 0.96f, 0.91f, 1f);
                    occStrength = 0.40f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Helmet_Olive":
                    baseColor = new Color(0.96f, 0.99f, 0.92f, 1f);
                    occStrength = 0.38f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Rifleman_TacGear":
                    baseColor = new Color(0.98f, 0.97f, 0.95f, 1f);
                    occStrength = 0.42f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Boots_Tan":
                    baseColor = new Color(0.95f, 0.93f, 0.90f, 1f);
                    occStrength = 0.42f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Rusher_Uniform":
                    baseColor = new Color(0.96f, 0.98f, 1.00f, 1f);
                    occStrength = 0.38f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Rusher_Gear":
                    baseColor = new Color(0.98f, 0.98f, 1.00f, 1f);
                    occStrength = 0.40f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Helmet_Slate":
                    baseColor = new Color(0.96f, 0.98f, 1.00f, 1f);
                    occStrength = 0.38f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Rusher_TacGear":
                    baseColor = new Color(0.98f, 0.98f, 1.00f, 1f);
                    occStrength = 0.40f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Rusher_CrimsonTrim":
                    baseColor = new Color(1.00f, 0.86f, 0.84f, 1f);
                    occStrength = 0.38f;
                    emissionEnabled = albedoTex != null;
                    emissionTex = albedoTex;
                    emissionHdr = new Color(0.42f, 0.08f, 0.07f);
                    break;

                case "Mat_Enemy_Heavy_UnderSuit":
                    baseColor = new Color(0.97f, 0.99f, 0.96f, 1f);
                    occStrength = 0.40f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Heavy_Armor":
                    baseColor = new Color(0.96f, 0.98f, 1.00f, 1f);
                    occStrength = 0.42f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Heavy_Gear":
                    baseColor = new Color(0.97f, 0.98f, 0.93f, 1f);
                    occStrength = 0.42f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Heavy_TacGear":
                    baseColor = new Color(0.98f, 0.97f, 0.96f, 1f);
                    occStrength = 0.42f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_Heavy_HazardTrim":
                    baseColor = new Color(1.00f, 0.88f, 0.84f, 1f);
                    occStrength = 0.38f;
                    emissionEnabled = albedoTex != null;
                    emissionTex = albedoTex;
                    emissionHdr = new Color(0.45f, 0.10f, 0.07f);
                    break;

                case "Mat_Enemy_Skin":
                    baseColor = new Color(0.98f, 0.96f, 0.94f, 1f);
                    occStrength = 0.38f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_TacGear_Dark":
                    baseColor = new Color(0.97f, 0.98f, 1.00f, 1f);
                    occStrength = 0.43f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_WeaponMetal":
                    baseColor = new Color(0.96f, 0.98f, 1.00f, 1f);
                    occStrength = 0.44f;
                    emissionEnabled = false;
                    emissionTex = null;
                    emissionHdr = Color.black;
                    break;

                case "Mat_Enemy_BrassAmmo":
                    baseColor = new Color(1.00f, 0.98f, 0.94f, 1f);
                    occStrength = 0.42f;
                    break;

                case "Mat_Enemy_Visor_Amber":
                    baseColor = new Color(1.00f, 0.98f, 0.94f, 1f);
                    occStrength = 0.38f;
                    emissionEnabled = true;
                    emissionHdr = new Color(1.0f, 0.68f, 0.08f) * 1.40f;
                    break;

                case "Mat_Enemy_Visor_Crimson":
                    baseColor = new Color(1.00f, 0.94f, 0.94f, 1f);
                    occStrength = 0.38f;
                    emissionEnabled = true;
                    emissionHdr = new Color(1.0f, 0.24f, 0.18f) * 1.65f;
                    break;
            }
        }

        private static string FindHeavyBaseMaterialKey(Dictionary<string, object> enemyManifest, Dictionary<string, Material> enemyMaterials)
        {
            if (enemyMaterials.ContainsKey("Mat_Enemy_Heavy_Armor"))
            {
                return "Mat_Enemy_Heavy_Armor";
            }

            var charsDict = GetDict(enemyManifest, "characters");
            var heavySpec = GetDict(charsDict, "HeavyGunner");
            var heavySlots = GetList(heavySpec, "materials");
            if (heavySlots != null)
            {
                foreach (object s in heavySlots)
                {
                    string name = s as string;
                    if (string.IsNullOrEmpty(name) || !enemyMaterials.ContainsKey(name)) continue;
                    if (name.IndexOf("Visor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Weapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Brass", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }
                    return name;
                }
            }
            return null;
        }

        private static Material LoadOrCreateMaterial(string assetPath, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                throw new InvalidOperationException($"Shader not found: {shaderName}");
            }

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

        private static UrpDetailClearCoatSettings ParseDetailClearCoat(
            Dictionary<string, object> spec,
            Dictionary<string, object> textures,
            Dictionary<string, object> props)
        {
            UrpDetailClearCoatSettings settings = UrpDetailClearCoatSettings.Default;
            if (spec == null)
            {
                return settings;
            }

            settings.DetailAlbedoMap = LoadTex(GetFirstString(spec, textures, "detail_albedo_tex", "detail_albedo_map", "detail_albedo"));
            settings.DetailNormalMap = LoadTex(GetFirstString(spec, textures, "detail_normal_tex", "detail_normal_map", "detail_normal"));
            settings.DetailMask = LoadTex(GetFirstString(spec, textures, "detail_mask_tex", "detail_mask_map", "detail_mask"));

            Vector2 tiling = GetVector2Flexible(spec, "detail_tiling", Vector2.zero);
            if (tiling.x <= 0.001f || tiling.y <= 0.001f)
            {
                tiling = GetVector2Flexible(props, "detail_tiling", Vector2.one);
            }
            settings.DetailTiling = (tiling.x > 0.001f && tiling.y > 0.001f) ? tiling : Vector2.one;

            settings.DetailAlbedoScale = GetFirstFloat(spec, props, 1f, "detail_albedo_scale", "_DetailAlbedoMapScale");
            settings.DetailNormalScale = GetFirstFloat(spec, props, 1f, "detail_normal_scale", "_DetailNormalMapScale");

            bool ccEnabled = GetBool(spec, "clearcoat", GetBool(props, "clearcoat", false));
            float ccMask = GetFirstFloat(spec, props, 0f, "clearcoat_mask", "_ClearCoatMask");
            float ccSmooth = GetFirstFloat(spec, props, 0.90f, "clearcoat_smoothness", "_ClearCoatSmoothness");

            settings.ClearCoatEnabled = ccEnabled && ccMask > 0.001f;
            settings.ClearCoatMask = Mathf.Clamp01(ccMask);
            settings.ClearCoatSmoothness = Mathf.Clamp01(ccSmooth);

            return settings;
        }

        private static void ConfigureUrpLit(
            Material mat,
            Texture2D baseMap,
            Texture2D normalMap,
            Texture2D metallicGlossMap,
            Texture2D occlusionMap,
            Texture2D emissionMap,
            Color baseColor,
            float metallic,
            float smoothness,
            float bumpScale,
            float occlusionStrength,
            bool emissionEnabled,
            Color emissionHdr,
            Vector2 tiling,
            bool isTransparent,
            bool doubleSided,
            UrpDetailClearCoatSettings? detailClearCoat = null)
        {
            mat.SetColor(BaseColorId, baseColor);
            mat.SetTexture(BaseMapId, baseMap);
            mat.SetTextureScale(BaseMapId, tiling);

            if (normalMap != null)
            {
                mat.SetTexture(BumpMapId, normalMap);
                mat.SetTextureScale(BumpMapId, tiling);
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
                mat.SetTextureScale(MetallicGlossMapId, tiling);
                mat.SetFloat(MetallicId, metallic);
                mat.SetFloat(SmoothnessId, smoothness);
                mat.SetFloat(SmoothnessTextureChannelId, 0f); // Metallic Alpha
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
                mat.SetTextureScale(OcclusionMapId, tiling);
                mat.SetFloat(OcclusionStrengthId, occlusionStrength);
                mat.EnableKeyword("_OCCLUSIONMAP");
            }
            else
            {
                mat.SetTexture(OcclusionMapId, null);
                mat.DisableKeyword("_OCCLUSIONMAP");
            }

            if (emissionEnabled)
            {
                mat.SetTexture(EmissionMapId, emissionMap);
                if (emissionMap != null) mat.SetTextureScale(EmissionMapId, tiling);
                mat.SetColor(EmissionColorId, emissionHdr);
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.SetTexture(EmissionMapId, null);
                mat.SetColor(EmissionColorId, Color.black);
                mat.DisableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }

            // Unity 6000.6 URP Secondary Detail Maps (_DetailAlbedoMap, _DetailNormalMap, _DetailMask, _DetailAlbedoMap_ST)
            UrpDetailClearCoatSettings extra = detailClearCoat ?? UrpDetailClearCoatSettings.Default;
            if (extra.HasDetailMaps)
            {
                Vector2 dTiling = (extra.DetailTiling.x > 0.001f && extra.DetailTiling.y > 0.001f) ? extra.DetailTiling : Vector2.one;
                float dAlbedoScale = Mathf.Clamp(extra.DetailAlbedoScale, 0f, 2f);
                float dNormalScale = Mathf.Clamp(extra.DetailNormalScale, 0f, 2f);

                if (mat.HasProperty(DetailMaskId)) mat.SetTexture(DetailMaskId, extra.DetailMask);
                if (mat.HasProperty(DetailAlbedoMapId))
                {
                    mat.SetTexture(DetailAlbedoMapId, extra.DetailAlbedoMap);
                    mat.SetTextureScale(DetailAlbedoMapId, dTiling);
                    mat.SetTextureOffset(DetailAlbedoMapId, Vector2.zero);
                }
                if (mat.HasProperty(DetailNormalMapId))
                {
                    mat.SetTexture(DetailNormalMapId, extra.DetailNormalMap);
                    mat.SetTextureScale(DetailNormalMapId, dTiling);
                    mat.SetTextureOffset(DetailNormalMapId, Vector2.zero);
                }
                if (mat.HasProperty(DetailAlbedoMapScaleId)) mat.SetFloat(DetailAlbedoMapScaleId, dAlbedoScale);
                if (mat.HasProperty(DetailNormalMapScaleId)) mat.SetFloat(DetailNormalMapScaleId, dNormalScale);

                bool isScaled = extra.DetailAlbedoMap != null && Mathf.Abs(dAlbedoScale - 1f) > 0.001f;
                if (isScaled)
                {
                    mat.DisableKeyword("_DETAIL_MULX2");
                    mat.EnableKeyword("_DETAIL_SCALED");
                }
                else
                {
                    mat.EnableKeyword("_DETAIL_MULX2");
                    mat.DisableKeyword("_DETAIL_SCALED");
                }
            }
            else
            {
                if (mat.HasProperty(DetailMaskId)) mat.SetTexture(DetailMaskId, null);
                if (mat.HasProperty(DetailAlbedoMapId))
                {
                    mat.SetTexture(DetailAlbedoMapId, null);
                    mat.SetTextureScale(DetailAlbedoMapId, Vector2.one);
                    mat.SetTextureOffset(DetailAlbedoMapId, Vector2.zero);
                }
                if (mat.HasProperty(DetailNormalMapId))
                {
                    mat.SetTexture(DetailNormalMapId, null);
                    mat.SetTextureScale(DetailNormalMapId, Vector2.one);
                    mat.SetTextureOffset(DetailNormalMapId, Vector2.zero);
                }
                if (mat.HasProperty(DetailAlbedoMapScaleId)) mat.SetFloat(DetailAlbedoMapScaleId, 1f);
                if (mat.HasProperty(DetailNormalMapScaleId)) mat.SetFloat(DetailNormalMapScaleId, 1f);
                mat.DisableKeyword("_DETAIL_MULX2");
                mat.DisableKeyword("_DETAIL_SCALED");
            }

            // Optional ClearCoat (_CLEARCOAT, _ClearCoatMask, _ClearCoatSmoothness)
            if (extra.ClearCoatEnabled)
            {
                if (mat.HasProperty(ClearCoatId)) mat.SetFloat(ClearCoatId, 1f);
                if (mat.HasProperty(ClearCoatMaskId)) mat.SetFloat(ClearCoatMaskId, Mathf.Clamp01(extra.ClearCoatMask));
                if (mat.HasProperty(ClearCoatSmoothnessId)) mat.SetFloat(ClearCoatSmoothnessId, Mathf.Clamp01(extra.ClearCoatSmoothness));
                mat.EnableKeyword("_CLEARCOAT");
                mat.DisableKeyword("_CLEARCOATMAP");
            }
            else
            {
                if (mat.HasProperty(ClearCoatId)) mat.SetFloat(ClearCoatId, 0f);
                if (mat.HasProperty(ClearCoatMaskId)) mat.SetFloat(ClearCoatMaskId, 0f);
                if (mat.HasProperty(ClearCoatSmoothnessId)) mat.SetFloat(ClearCoatSmoothnessId, 0f);
                mat.DisableKeyword("_CLEARCOAT");
                mat.DisableKeyword("_CLEARCOATMAP");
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

        private static void ApplyAntiReflectiveOpticGlassOverrides(Material mat)
        {
            if (mat == null) return;

            // Kill directional specular highlights, skybox/probe environment reflections, and URP 17 SSR
            if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");

            if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
            mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");

            if (mat.HasProperty("_ScreenSpaceReflections")) mat.SetFloat("_ScreenSpaceReflections", 0f);
            mat.EnableKeyword("_SCREENSPACEREFLECTIONS_OFF");

            if (mat.HasProperty("_ScreenSpaceReflectionsContributeTransparent")) mat.SetFloat("_ScreenSpaceReflectionsContributeTransparent", 0f);
            mat.EnableKeyword("_SCREENSPACEREFLECTIONSCONTRIBUTETRANSPARENT_OFF");

            // Disable Preserve Specular / Premultiply so URP ValidateMaterial never flips _SrcBlend back to One
            if (mat.HasProperty("_BlendModePreserveSpecular")) mat.SetFloat("_BlendModePreserveSpecular", 0f);
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);

            // Never cast or receive shadows on transparent optic lenses; keep renderQueue=3000 (strictly behind reticles at 3005)
            if (mat.HasProperty("_ReceiveShadows")) mat.SetFloat("_ReceiveShadows", 0f);
            mat.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            if (mat.HasProperty("_QueueOffset")) mat.SetFloat("_QueueOffset", 0f);
            mat.SetShaderPassEnabled("SHADOWCASTER", false);
            mat.SetShaderPassEnabled("DepthOnly", false);
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        private static void ConfigureUrpUnlit(
            Material mat,
            Texture2D baseMap,
            Color baseColor,
            bool isTransparent,
            bool isAdditive,
            bool doubleSided)
        {
            mat.SetTexture(BaseMapId, baseMap);
            mat.SetColor(BaseColorId, baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            mat.SetFloat("_Cull", doubleSided ? 0f : 2f);

            if (isTransparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", isAdditive ? 2f : 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)(isAdditive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)(isAdditive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                mat.SetFloat("_ZWrite", 0f);
                mat.SetFloat("_AlphaClip", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Transparent");
                // Lock _QueueOffset=5 so URP ValidateMaterial preserves queue 3005 (always drawn cleanly over OpticGlass at 3000)
                if (mat.HasProperty("_QueueOffset")) mat.SetFloat("_QueueOffset", 5f);
                mat.SetShaderPassEnabled("SHADOWCASTER", false);
                mat.SetShaderPassEnabled("DepthOnly", false);
                mat.renderQueue = (int)RenderQueue.Transparent + 5;
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_ZWrite", 1f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Opaque");
                if (mat.HasProperty("_QueueOffset")) mat.SetFloat("_QueueOffset", 0f);
                mat.renderQueue = -1;
            }
        }

        private static void RemapModelMaterials(
            Dictionary<string, object> manifest,
            string collectionKey,
            string fbxKey,
            string slotsKey,
            Dictionary<string, Material> materials,
            BuildStats stats)
        {
            var assetsDict = GetDict(manifest, collectionKey);
            if (assetsDict == null) return;

            foreach (var kvp in assetsDict)
            {
                var assetSpec = kvp.Value as Dictionary<string, object>;
                if (assetSpec == null) continue;

                string fbxPath = GetString(assetSpec, fbxKey);
                var slots = GetList(assetSpec, slotsKey);
                if (string.IsNullOrEmpty(fbxPath) || slots == null) continue;

                bool forceArmsReimport = fbxPath.IndexOf("VM_FPSArms_Tactical", StringComparison.OrdinalIgnoreCase) >= 0;
                RemapSingleFbx(fbxPath, slots, materials, stats, forceReimport: forceArmsReimport, cleanStaleRemaps: false);
            }
        }

        private static void RemapViewmodelV4Rigs(
            Dictionary<string, object> viewmodelV4Manifest,
            Dictionary<string, object> viewmodelM870Manifest,
            Dictionary<string, Material> weaponMaterials,
            BuildStats stats)
        {
            if (viewmodelV4Manifest != null)
            {
                RemapModelMaterials(viewmodelV4Manifest, "assets", "fbx_path", "material_slots", weaponMaterials, stats);
                RemapModelMaterials(viewmodelV4Manifest, "rigs", "fbx_path", "material_slots", weaponMaterials, stats);
                RemapModelMaterials(viewmodelV4Manifest, "models", "fbx_path", "materials", weaponMaterials, stats);
            }

            if (viewmodelM870Manifest != null)
            {
                RemapModelMaterials(viewmodelM870Manifest, "assets", "fbx_path", "material_slots", weaponMaterials, stats);
            }

            string[] v4FbxPaths =
            {
                TacOpsViewmodelAnimControllerBuilder.M4A1FbxPath,
                TacOpsViewmodelAnimControllerBuilder.MP7FbxPath,
                TacOpsViewmodelAnimControllerBuilder.M1911FbxPath,
                TacOpsViewmodelAnimControllerBuilder.M870FbxPath
            };

            for (int i = 0; i < v4FbxPaths.Length; i++)
            {
                string fbxPath = v4FbxPaths[i];
                ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null) continue;

                var discoveredSlots = new List<object>();
                UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
                if (subAssets != null)
                {
                    for (int s = 0; s < subAssets.Length; s++)
                    {
                        Material embedded = subAssets[s] as Material;
                        if (embedded == null || string.IsNullOrEmpty(embedded.name)) continue;

                        if (weaponMaterials.ContainsKey(embedded.name))
                        {
                            discoveredSlots.Add(embedded.name);
                        }
                        else
                        {
                            int dotIdx = embedded.name.LastIndexOf('.');
                            if (dotIdx > 0 && dotIdx == embedded.name.Length - 4 &&
                                char.IsDigit(embedded.name[dotIdx + 1]) &&
                                char.IsDigit(embedded.name[dotIdx + 2]) &&
                                char.IsDigit(embedded.name[dotIdx + 3]))
                            {
                                string baseMatName = embedded.name.Substring(0, dotIdx);
                                if (weaponMaterials.TryGetValue(baseMatName, out Material matByBase) && matByBase != null)
                                {
                                    weaponMaterials[embedded.name] = matByBase;
                                    discoveredSlots.Add(embedded.name);
                                }
                            }
                        }
                    }
                }

                if (discoveredSlots.Count > 0)
                {
                    RemapSingleFbx(fbxPath, discoveredSlots, weaponMaterials, stats, forceReimport: false, cleanStaleRemaps: false);
                }
            }
        }

        private static void RemapEnemyModelMaterials(
            Dictionary<string, object> enemyManifest,
            Dictionary<string, Material> enemyMaterials,
            BuildStats stats)
        {
            var charsDict = GetDict(enemyManifest, "characters");
            if (charsDict == null) return;

            foreach (var kvp in charsDict)
            {
                var spec = kvp.Value as Dictionary<string, object>;
                if (spec == null) continue;

                string fbxPath = GetString(spec, "fbx_path");
                var slots = GetList(spec, "materials");
                if (string.IsNullOrEmpty(fbxPath) || slots == null) continue;

                // Force clean reimport of v3 skinned hard-surface enemy FBXs and purge any stale v2 *_Body remaps
                RemapSingleFbx(fbxPath, slots, enemyMaterials, stats, forceReimport: true, cleanStaleRemaps: true);
            }
        }

        private static void RemapSingleFbx(
            string fbxPath,
            List<object> slots,
            Dictionary<string, Material> materials,
            BuildStats stats,
            bool forceReimport = false,
            bool cleanStaleRemaps = false)
        {
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null) return;

            bool changed = false;
            var existingMap = importer.GetExternalObjectMap();

            if (cleanStaleRemaps && existingMap != null && existingMap.Count > 0)
            {
                var validSlotNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (object slotObj in slots)
                {
                    string slotName = slotObj as string;
                    if (!string.IsNullOrEmpty(slotName)) validSlotNames.Add(slotName);
                }

                foreach (var kvp in existingMap)
                {
                    if (kvp.Key.type == typeof(Material) && !validSlotNames.Contains(kvp.Key.name))
                    {
                        importer.RemoveRemap(kvp.Key);
                        changed = true;
                    }
                }
            }

            foreach (object slotObj in slots)
            {
                string slotName = slotObj as string;
                if (string.IsNullOrEmpty(slotName) || !materials.TryGetValue(slotName, out Material targetMat) || targetMat == null)
                {
                    continue;
                }

                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), slotName);
                if (!existingMap.TryGetValue(id, out UnityEngine.Object currentObj) || currentObj != targetMat)
                {
                    importer.AddRemap(id, targetMat);
                    changed = true;
                }
            }

            if (changed || forceReimport)
            {
                importer.SaveAndReimport();
                stats.ModelsRemapped++;
            }
        }

        // =====================================================================
        // 3. Audio Library SO
        // =====================================================================

        private static TacOpsAudioLibrarySO BuildAudioLibraryAsset(Dictionary<string, object> audioManifest, BuildStats stats)
        {
            TacOpsAudioLibrarySO library = AssetDatabase.LoadAssetAtPath<TacOpsAudioLibrarySO>(AudioLibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<TacOpsAudioLibrarySO>();
                AssetDatabase.CreateAsset(library, AudioLibraryPath);
            }

            // Events (All SoundEventIds incl. SoundEventId.LaserToggle)
            var eventsList = GetList(audioManifest, "events");
            var builtEvents = new List<SoundEventEntry>();
            bool hasLaserToggle = false;
            if (eventsList != null)
            {
                foreach (object item in eventsList)
                {
                    var d = item as Dictionary<string, object>;
                    if (d == null) continue;
                    SoundEventId eventId = ParseEnum(GetString(d, "soundEventId"), SoundEventId.None);
                    if (eventId == SoundEventId.None) continue;

                    AudioClip[] clips = LoadAudioClips(GetList(d, "clips"));
                    if (eventId == SoundEventId.LaserToggle && clips.Length > 0)
                    {
                        hasLaserToggle = true;
                    }

                    builtEvents.Add(new SoundEventEntry
                    {
                        EventId = eventId,
                        Clips = clips,
                        Bus = ParseEnum(GetString(d, "bus", "SFX"), AudioBusGroup.SFX),
                        Volume = GetFloat(d, "volume", 1f),
                        PitchMin = GetFloat(d, "pitchMin", 0.97f),
                        PitchMax = GetFloat(d, "pitchMax", 1.03f),
                        SpatialBlend = GetFloat(d, "spatialBlend", 1f),
                        MinDistance = GetFloat(d, "minDistance", 1.5f),
                        MaxDistance = GetFloat(d, "maxDistance", 60f),
                        Priority = GetInt(d, "priority", 64),
                        DuckStrength = GetFloat(d, "duckStrength", 0f),
                        DuckDuration = GetFloat(d, "duckDuration", 0.22f)
                    });
                }
            }

            // Defensive fallback: wire SFX_LaserToggle.wav directly if present on disk but not yet populated from manifest
            if (!hasLaserToggle)
            {
                AudioClip laserClip = AssetDatabase.LoadAssetAtPath<AudioClip>(LaserToggleSfxPath);
                if (laserClip != null)
                {
                    builtEvents.RemoveAll(e => e != null && e.EventId == SoundEventId.LaserToggle);
                    builtEvents.Add(new SoundEventEntry
                    {
                        EventId = SoundEventId.LaserToggle,
                        Clips = new[] { laserClip },
                        Bus = AudioBusGroup.SFX,
                        Volume = 0.58f,
                        PitchMin = 0.97f,
                        PitchMax = 1.04f,
                        SpatialBlend = 0f,
                        MinDistance = 1f,
                        MaxDistance = 12f,
                        Priority = 72,
                        DuckStrength = 0f,
                        DuckDuration = 0f
                    });
                    hasLaserToggle = true;
                }
                else
                {
                    stats.Notes.Add($"INFO: {LaserToggleSfxPath} not found yet for SoundEventId.LaserToggle.");
                }
            }

            stats.LaserToggleSfxWired = hasLaserToggle;
            library.Events = builtEvents.ToArray();

            // Surface Impacts (7 SurfaceTypes)
            var impactsList = GetList(audioManifest, "surfaceImpacts");
            var builtImpacts = new List<SurfaceImpactEntry>();
            if (impactsList != null)
            {
                foreach (object item in impactsList)
                {
                    var d = item as Dictionary<string, object>;
                    if (d == null) continue;
                    builtImpacts.Add(new SurfaceImpactEntry
                    {
                        Surface = ParseEnum(GetString(d, "surfaceType"), SurfaceType.Concrete),
                        Clips = LoadAudioClips(GetList(d, "clips")),
                        Volume = GetFloat(d, "volume", 0.72f),
                        PitchMin = GetFloat(d, "pitchMin", 0.92f),
                        PitchMax = GetFloat(d, "pitchMax", 1.08f),
                        MinDistance = GetFloat(d, "minDistance", 1.5f),
                        MaxDistance = GetFloat(d, "maxDistance", 42f)
                    });
                }
            }
            library.SurfaceImpacts = builtImpacts.ToArray();

            // Extras
            var extras = GetDict(audioManifest, "extras");
            if (extras != null)
            {
                ApplyExtraSound(GetDict(extras, "reloadSlideRelease"), library.ReloadSlideRelease);
                ApplyExtraSound(GetDict(extras, "hitmarkerArmorVisor"), library.HitmarkerArmorVisor);
                ApplyExtraSound(GetDict(extras, "shellCasing"), library.ShellCasing);
            }

            // Loops
            var loops = GetDict(audioManifest, "loops");
            if (loops != null)
            {
                var amb = GetDict(loops, "ambienceKillhouseDusk");
                if (amb != null)
                {
                    library.AmbienceLoop = AssetDatabase.LoadAssetAtPath<AudioClip>(GetString(amb, "clip"));
                    library.AmbienceBaseVolume = GetFloat(amb, "baseVolume", 0.42f);
                }
                var combat = GetDict(loops, "musicCombatPulse");
                if (combat != null)
                {
                    library.CombatMusicLoop = AssetDatabase.LoadAssetAtPath<AudioClip>(GetString(combat, "clip"));
                    library.CombatMusicBaseVolume = GetFloat(combat, "baseVolume", 0.56f);
                }
                var tension = GetDict(loops, "musicTensionBed");
                if (tension != null)
                {
                    library.TensionMusicLoop = AssetDatabase.LoadAssetAtPath<AudioClip>(GetString(tension, "clip"));
                    library.TensionMusicBaseVolume = GetFloat(tension, "baseVolume", 0.46f);
                }
                var hb = GetDict(loops, "playerHeartbeat");
                if (hb != null)
                {
                    library.HeartbeatLoop = AssetDatabase.LoadAssetAtPath<AudioClip>(GetString(hb, "clip"));
                    library.HeartbeatBaseVolume = GetFloat(hb, "baseVolume", 0.72f);
                }
            }

            library.InvalidateCache();
            EditorUtility.SetDirty(library);
            stats.DataAssetsCreated++;
            return library;
        }

        private static void ApplyExtraSound(Dictionary<string, object> d, SoundEventEntry target)
        {
            if (d == null || target == null) return;
            target.Clips = LoadAudioClips(GetList(d, "clips"));
            target.Bus = ParseEnum(GetString(d, "bus", "SFX"), target.Bus);
            target.Volume = GetFloat(d, "volume", target.Volume);
            target.PitchMin = GetFloat(d, "pitchMin", target.PitchMin);
            target.PitchMax = GetFloat(d, "pitchMax", target.PitchMax);
            target.SpatialBlend = GetFloat(d, "spatialBlend", target.SpatialBlend);
            target.MinDistance = GetFloat(d, "minDistance", target.MinDistance);
            target.MaxDistance = GetFloat(d, "maxDistance", target.MaxDistance);
        }

        private static AudioClip[] LoadAudioClips(List<object> paths)
        {
            if (paths == null || paths.Count == 0) return Array.Empty<AudioClip>();
            var list = new List<AudioClip>(paths.Count);
            foreach (object p in paths)
            {
                string path = p as string;
                if (string.IsNullOrEmpty(path)) continue;
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null) list.Add(clip);
            }
            return list.ToArray();
        }

        private static readonly (string FieldName, string SfxKey, string[] Paths)[] BreachAudioBindingTable =
        {
            ("breachShotM870Clips", "ShotM870", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_ShotM870_01.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_ShotM870_02.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_ShotM870_03.wav"
            }),
            ("breachPumpRackClips", "PumpRack", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_PumpRack_01.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_PumpRack_02.wav"
            }),
            ("breachShellInsertClips", "ShellInsert", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_ShellInsert_01.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_ShellInsert_02.wav"
            }),
            ("breachWoodBreakClips", "WoodBreak", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_WoodBreak_01.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_WoodBreak_02.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_WoodBreak_03.wav"
            }),
            ("breachDrywallBreakClips", "DrywallBreak", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_DrywallBreak_01.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_DrywallBreak_02.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_DrywallBreak_03.wav"
            }),
            ("breachGlassShatterClips", "GlassShatter", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_GlassShatter_01.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_GlassShatter_02.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_GlassShatter_03.wav"
            }),
            ("breachDoorKickClips", "DoorKick", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_DoorKick_01.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_DoorKick_02.wav"
            }),
            ("breachPropaneHissClips", "PropaneHiss", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_PropaneHiss_01.wav"
            }),
            ("breachExtinguisherHissClips", "ExtinguisherHiss", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_ExtinguisherHiss_01.wav"
            }),
            ("breachMegaExplosionClips", "MegaExplosion", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_MegaExplosion_01.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_MegaExplosion_02.wav"
            }),
            ("breachPlayerKickClips", "PlayerKick", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_PlayerKick_01.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_PlayerKick_02.wav"
            }),
            ("breachPropGrabClips", "PropGrab", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_PropGrab_01.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_PropGrab_02.wav"
            }),
            ("breachPropThrowClips", "PropThrow", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_PropThrow_01.wav",
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_PropThrow_02.wav"
            }),
            ("breachPlayerDeathClips", "PlayerDeath", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_PlayerDeath_01.wav"
            }),
            ("breachPlayerRespawnClips", "PlayerRespawn", new[]
            {
                "Assets/TacOps/Audio/SFX/Breach/SFX_Breach_PlayerRespawn_01.wav"
            })
        };

        /// <summary>
        /// Binds all 30 BreachHouse, M870, and Player Death/Respawn WAV clips onto <see cref="TacOpsAudioManager"/>'s
        /// serialized <c>breach*Clips</c> fields so both Killhouse_Main and BreachHouse
        /// persist 100% non-null audio references.
        /// </summary>
        public static int BindBreachAudioClips(TacOpsAudioManager audioMgr, out int nullCount)
        {
            nullCount = 0;
            if (audioMgr == null)
            {
                nullCount = 30;
                return 0;
            }

            int totalBound = 0;
            SerializedObject audioSo = new SerializedObject(audioMgr);
            for (int i = 0; i < BreachAudioBindingTable.Length; i++)
            {
                var entry = BreachAudioBindingTable[i];
                AudioClip[] clips = new AudioClip[entry.Paths.Length];
                for (int c = 0; c < entry.Paths.Length; c++)
                {
                    AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(entry.Paths[c]);
                    clips[c] = clip;
                    if (clip != null)
                    {
                        totalBound++;
                    }
                    else
                    {
                        nullCount++;
                        Debug.LogError($"[TacOpsSceneBuilder] Missing BreachHouse audio clip at '{entry.Paths[c]}' for {entry.FieldName}.");
                    }
                }

                SerializedProperty arrProp = audioSo.FindProperty(entry.FieldName);
                if (arrProp != null && arrProp.isArray)
                {
                    arrProp.arraySize = clips.Length;
                    for (int c = 0; c < clips.Length; c++)
                    {
                        arrProp.GetArrayElementAtIndex(c).objectReferenceValue = clips[c];
                    }
                }
                else
                {
                    audioMgr.SetBreachAudioClips(entry.SfxKey, clips);
                }
            }

            audioSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(audioMgr);
            return totalBound;
        }

        // =====================================================================
        // 3B. Simplified Chinese TMP Fallback Glyph Pre-Bake & Verification
        // =====================================================================

        private static void VerifyAndPrebakeCjkFallbackGlyphs(TacOpsUiAssetsSO uiAssets, BuildStats stats)
        {
            TMP_FontAsset cjkFallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(CjkFallbackFontPath);
            if (cjkFallback == null)
            {
                stats.Notes.Add($"WARN: CJK fallback font not found at {CjkFallbackFontPath}");
                return;
            }

            TMP_FontAsset primaryFont = uiAssets != null && uiAssets.FontAsset != null
                ? uiAssets.FontAsset
                : AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TacOpsUiAssetsSO.DefaultFontPath);

            if (primaryFont != null)
            {
                if (primaryFont.fallbackFontAssetTable == null)
                {
                    primaryFont.fallbackFontAssetTable = new List<TMP_FontAsset>();
                }
                if (!primaryFont.fallbackFontAssetTable.Contains(cjkFallback))
                {
                    primaryFont.fallbackFontAssetTable.Insert(0, cjkFallback);
                    EditorUtility.SetDirty(primaryFont);
                }
                // Unity 6000.6 TMP bold lookup checks fontWeightTable[7].regularTypeface for special chars like Ellipsis (\u2026).
                // Bind the already-bold SDF assets cleanly so Bold TMP labels never emit Ellipsis fallback warnings.
                if (primaryFont.fontWeightTable != null && primaryFont.fontWeightTable.Length > 7 && primaryFont.fontWeightTable[7].regularTypeface == null)
                {
                    primaryFont.fontWeightTable[7].regularTypeface = primaryFont;
                    EditorUtility.SetDirty(primaryFont);
                }
                primaryFont.TryAddCharacters("\u2026", out _, includeFontFeatures: false);
                EditorUtility.SetDirty(primaryFont);
            }

            if (cjkFallback.fontWeightTable != null && cjkFallback.fontWeightTable.Length > 7 && cjkFallback.fontWeightTable[7].regularTypeface == null)
            {
                cjkFallback.fontWeightTable[7].regularTypeface = cjkFallback;
                EditorUtility.SetDirty(cjkFallback);
            }

            // Invoke TacOpsLoc.GetAllChineseCharacters() when present so 100% of localized UI glyphs are pre-baked
            string charsToVerify = null;
            Type locType = typeof(TacOpsUiAssetsSO).Assembly.GetType("TacOps.UI.TacOpsLoc");
            if (locType != null)
            {
                MethodInfo getCharsMethod = locType.GetMethod("GetAllChineseCharacters", BindingFlags.Public | BindingFlags.Static);
                if (getCharsMethod != null && getCharsMethod.GetParameters().Length == 0)
                {
                    charsToVerify = getCharsMethod.Invoke(null, null) as string;
                }
            }

            if (string.IsNullOrEmpty(charsToVerify))
            {
                stats.Notes.Add("INFO: TacOpsLoc.GetAllChineseCharacters() not yet available; skipped CJK glyph expansion.");
                return;
            }

            // Ensure clean brand-free WeaponDataSO Chinese display name glyphs & TMP Ellipsis (\u2026) are pre-baked
            const string weaponDisplayExtraChars = "战术卡宾枪近战冲锋枪手枪破门霰弹枪\u2026";
            var extraBuilder = new StringBuilder(charsToVerify.Length + weaponDisplayExtraChars.Length);
            extraBuilder.Append(charsToVerify);
            for (int c = 0; c < weaponDisplayExtraChars.Length; c++)
            {
                char ch = weaponDisplayExtraChars[c];
                if (charsToVerify.IndexOf(ch) < 0)
                {
                    extraBuilder.Append(ch);
                }
            }
            charsToVerify = extraBuilder.ToString();

            stats.CjkGlyphsChecked = charsToVerify.Length;

            cjkFallback.TryAddCharacters(charsToVerify, out string missingAfterAdd, includeFontFeatures: false);
            EditorUtility.SetDirty(cjkFallback);
            if (cjkFallback.atlasTextures != null)
            {
                foreach (Texture2D atlasTex in cjkFallback.atlasTextures)
                {
                    if (atlasTex != null) EditorUtility.SetDirty(atlasTex);
                }
            }
            AssetDatabase.SaveAssets();

            int missingCount = string.IsNullOrEmpty(missingAfterAdd) ? 0 : missingAfterAdd.Length;
            if (primaryFont != null)
            {
                primaryFont.HasCharacters(charsToVerify, out uint[] missingUnicodes, searchFallbacks: true, tryAddCharacter: false);
                missingCount = missingUnicodes != null ? missingUnicodes.Length : 0;
            }

            stats.CjkGlyphsMissing = missingCount;
            if (missingCount > 0)
            {
                stats.Notes.Add($"WARN: CJK fallback missing {missingCount} glyphs out of {charsToVerify.Length} (unadded='{missingAfterAdd}').");
            }
            else
            {
                stats.Notes.Add($"CJK Fallback OK: {charsToVerify.Length}/{charsToVerify.Length} Chinese UI characters verified in {CjkFallbackFontPath}.");
            }
        }

        [MenuItem("TacOps/Sync Breach Audio & Prebake CJK")]
        public static void SyncBreachAudioAndPrebakeCjkAllScenesMenu()
        {
            Debug.Log(SyncBreachAudioAndPrebakeCjkAllScenes());
        }

        public static string SyncBreachAudioAndPrebakeCjkAllScenes()
        {
            BuildStats stats = new BuildStats();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 1. Configure PCM import settings for all 30 BreachHouse/M870/Death/Respawn WAVs
            if (AssetDatabase.IsValidFolder(BreachAudioFolder))
            {
                string[] breachAudioGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { BreachAudioFolder });
                AssetDatabase.StartAssetEditing();
                try
                {
                    for (int i = 0; i < breachAudioGuids.Length; i++)
                    {
                        string path = AssetDatabase.GUIDToAssetPath(breachAudioGuids[i]);
                        AudioImporter importer = AssetImporter.GetAtPath(path) as AudioImporter;
                        if (importer == null) continue;

                        string fileName = Path.GetFileName(path);
                        bool keepStereo =
                            fileName.IndexOf("ShotM870", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fileName.IndexOf("PlayerDeath", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fileName.IndexOf("PlayerRespawn", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool forceToMono = !keepStereo;
                        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                        bool dirty = false;

                        if (importer.forceToMono != forceToMono) { importer.forceToMono = forceToMono; dirty = true; }
                        if (importer.loadInBackground) { importer.loadInBackground = false; dirty = true; }
                        if (!settings.preloadAudioData) { settings.preloadAudioData = true; dirty = true; }
                        if (settings.loadType != AudioClipLoadType.DecompressOnLoad) { settings.loadType = AudioClipLoadType.DecompressOnLoad; dirty = true; }
                        if (settings.compressionFormat != AudioCompressionFormat.PCM) { settings.compressionFormat = AudioCompressionFormat.PCM; dirty = true; }
                        if (Mathf.Abs(settings.quality - 1.0f) > 0.005f) { settings.quality = 1.0f; dirty = true; }

                        if (dirty)
                        {
                            importer.defaultSampleSettings = settings;
                            importer.SaveAndReimport();
                            stats.AudioImportersUpdated++;
                        }
                    }
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 2. Re-bake CJK Fallback SDF from TacOpsLoc.GetAllChineseCharacters()
            TacOpsUiAssetsSO uiAssets = TacOpsUiAssembler.EnsureUiAssetsSO();
            VerifyAndPrebakeCjkFallbackGlyphs(uiAssets, stats);

            // 3. Re-bind all 30 breach WAVs onto TacOpsAudioManager in BOTH BreachHouse.unity AND Killhouse_Main.unity
            var sb = new StringBuilder();
            sb.AppendLine($"ImportersUpdated={stats.AudioImportersUpdated}, CjkGlyphs={stats.CjkGlyphsChecked}, CjkMissing={stats.CjkGlyphsMissing}");

            string[] targetScenes = { KillhouseSceneOrDefault(), BreachHouseScenePath };
            for (int s = 0; s < targetScenes.Length; s++)
            {
                string scenePath = targetScenes[s];
                if (!File.Exists(Path.GetFullPath(scenePath)))
                {
                    sb.AppendLine($"SceneMissing={scenePath}");
                    continue;
                }

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                TacOpsAudioManager audioMgr = UnityEngine.Object.FindAnyObjectByType<TacOpsAudioManager>();
                int bound = BindBreachAudioClips(audioMgr, out int nulls);
                EditorSceneManager.MarkSceneDirty(scene);
                bool saved = EditorSceneManager.SaveScene(scene);
                sb.AppendLine($"Scene={scene.name}: Bound={bound}/30, Null={nulls}, Saved={saved}");
            }

            AssetDatabase.SaveAssets();
            foreach (string note in stats.Notes)
            {
                sb.AppendLine("Note: " + note);
            }
            return sb.ToString();
        }

        private static string KillhouseSceneOrDefault() => ScenePath;

        // =====================================================================
        // 4. Weapon Prefabs & WeaponDataSOs
        // =====================================================================

        private static Dictionary<string, GameObject> BuildWeaponPrefabs(Dictionary<string, Material> weaponMaterials, BuildStats stats)
        {
            var prefabs = new Dictionary<string, GameObject>(StringComparer.Ordinal);

            (string key, WeaponId weaponId, string v4RigFbxPath, string legacyFbxPath, string prefabPath)[] vmSpecs =
            {
                ("M4A1", WeaponId.M4A1, TacOpsViewmodelAnimControllerBuilder.M4A1FbxPath, "Assets/TacOps/Models/Weapons/VM_M4A1_Tactical.fbx", "Assets/TacOps/Prefabs/Weapons/PF_VM_M4A1.prefab"),
                ("MP7", WeaponId.MP7, TacOpsViewmodelAnimControllerBuilder.MP7FbxPath, "Assets/TacOps/Models/Weapons/VM_MP7_CQB.fbx", "Assets/TacOps/Prefabs/Weapons/PF_VM_MP7.prefab"),
                ("M1911", WeaponId.M1911, TacOpsViewmodelAnimControllerBuilder.M1911FbxPath, "Assets/TacOps/Models/Weapons/VM_M1911_Tac.fbx", "Assets/TacOps/Prefabs/Weapons/PF_VM_M1911.prefab"),
                ("M870", WeaponId.M870, TacOpsViewmodelAnimControllerBuilder.M870FbxPath, TacOpsViewmodelAnimControllerBuilder.M870FbxPath, "Assets/TacOps/Prefabs/Weapons/PF_VM_M870.prefab"),
                ("FPSArms", WeaponId.None, null, "Assets/TacOps/Models/Weapons/VM_FPSArms_Tactical.fbx", "Assets/TacOps/Prefabs/Weapons/PF_VM_FPSArms.prefab"),
                ("FragVM", WeaponId.None, null, "Assets/TacOps/Models/Weapons/VM_FragGrenade_M67.fbx", "Assets/TacOps/Prefabs/Weapons/PF_VM_FragM67.prefab")
            };

            foreach (var spec in vmSpecs)
            {
                bool useUnifiedV4Rig = !string.IsNullOrEmpty(spec.v4RigFbxPath) &&
                                       AssetDatabase.LoadAssetAtPath<GameObject>(spec.v4RigFbxPath) != null;
                string activeFbxPath = useUnifiedV4Rig ? spec.v4RigFbxPath : spec.legacyFbxPath;

                GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(activeFbxPath);
                if (src == null) throw new InvalidOperationException($"Missing weapon FBX: {activeFbxPath}");

                GameObject instance = UnityEngine.Object.Instantiate(src);
                instance.name = Path.GetFileNameWithoutExtension(spec.prefabPath);
                ApplyMaterialsByName(instance, weaponMaterials);
                TacOpsLayers.SetLayerRecursively(instance, TacOpsLayers.Viewmodel);

                // Viewmodels should not cast headless body shadows on the world floor;
                // OpticLens & OpticReticle renderers also disable shadows and reflection/light probes for zero glass glare (#132).
                foreach (Renderer r in instance.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    if (r is SkinnedMeshRenderer smr)
                    {
                        smr.updateWhenOffscreen = true;
                    }

                    string goName = r.gameObject.name;
                    string matName = r.sharedMaterial != null ? r.sharedMaterial.name : string.Empty;
                    bool isOpticLensOrReticle =
                        goName.IndexOf("OpticLens", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        goName.IndexOf("OpticReticle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        matName.IndexOf("OpticGlass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        matName.IndexOf("Reticle", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isOpticLensOrReticle)
                    {
                        r.receiveShadows = false;
                        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                        r.lightProbeUsage = LightProbeUsage.Off;
                    }
                }

                if (useUnifiedV4Rig)
                {
                    RuntimeAnimatorController vmController = TacOpsViewmodelAnimControllerBuilder.LoadController(spec.weaponId);
                    if (vmController != null)
                    {
                        if (TacOpsViewmodelAnimControllerBuilder.BindViewmodelPrefabAnimator(instance, vmController))
                        {
                            stats.ViewmodelAnimControllersBuilt++;
                        }
                    }
                    else
                    {
                        stats.Notes.Add($"WARN: Unified viewmodel FBX '{activeFbxPath}' present but controller '{TacOpsViewmodelAnimControllerBuilder.GetControllerPath(spec.weaponId)}' missing.");
                    }

                    SkinnedMeshRenderer[] vmSmrs = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    stats.ViewmodelSkinnedRenderers += vmSmrs.Length;
                    stats.ViewmodelUnifiedRigsAssembled++;
                }

                if (string.Equals(spec.key, "FPSArms", StringComparison.Ordinal))
                {
                    stats.FpsArmsTotalTransforms = instance.GetComponentsInChildren<Transform>(true).Length;
                    int armsNodesFound = 0;
                    for (int n = 0; n < MandatoryFpsArmsNodeNames.Length; n++)
                    {
                        string nodeName = MandatoryFpsArmsNodeNames[n];
                        if (FindDeepChild(instance.transform, nodeName) != null)
                        {
                            armsNodesFound++;
                        }
                        else
                        {
                            stats.Notes.Add($"WARN: PF_VM_FPSArms missing articulated node '{nodeName}' in {activeFbxPath}");
                        }
                    }
                    stats.FpsArmsNodesVerified = armsNodesFound;
                }

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, spec.prefabPath);
                UnityEngine.Object.DestroyImmediate(instance);
                AssetDatabase.ImportAsset(spec.prefabPath, ImportAssetOptions.ForceSynchronousImport);
                saved = AssetDatabase.LoadAssetAtPath<GameObject>(spec.prefabPath);
                prefabs[spec.key] = saved;
                stats.PrefabsCreated++;
            }

            // World-thrown Frag Grenade Prefab (Layer 12 Projectile, ContinuousSpeculative Rigidbody, SphereCollider, TacOpsFragGrenade)
            GameObject fragSrc = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Models/Weapons/VM_FragGrenade_M67.fbx");
            GameObject fragRoot = new GameObject("PF_FragGrenade_M67");
            GameObject fragVisual = UnityEngine.Object.Instantiate(fragSrc, fragRoot.transform);
            fragVisual.name = "Visual";
            fragVisual.transform.localPosition = Vector3.zero;
            fragVisual.transform.localRotation = Quaternion.identity;
            ApplyMaterialsByName(fragVisual, weaponMaterials);
            TacOpsLayers.SetLayerRecursively(fragRoot, TacOpsLayers.Projectile);

            Rigidbody rb = fragRoot.AddComponent<Rigidbody>();
            rb.mass = 0.42f;
            rb.linearDamping = 0.15f;
            rb.angularDamping = 0.35f;
            rb.useGravity = true;
            rb.isKinematic = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            SphereCollider sphere = fragRoot.AddComponent<SphereCollider>();
            sphere.center = new Vector3(0f, 0.01f, 0f);
            sphere.radius = 0.065f;

            fragRoot.AddComponent<TacOpsFragGrenade>();

            GameObject savedFrag = PrefabUtility.SaveAsPrefabAsset(fragRoot, "Assets/TacOps/Prefabs/Weapons/PF_FragGrenade_M67.prefab");
            UnityEngine.Object.DestroyImmediate(fragRoot);
            prefabs["FragWorld"] = savedFrag;
            stats.PrefabsCreated++;

            return prefabs;
        }

        private static Dictionary<WeaponId, WeaponDataSO> BuildWeaponDataAssets(Dictionary<string, GameObject> weaponPrefabs, BuildStats stats)
        {
            var result = new Dictionary<WeaponId, WeaponDataSO>();

            WeaponDataSO m4a1 = LoadOrCreateSO<WeaponDataSO>("Assets/TacOps/Data/Weapons/Weapon_M4A1.asset");
            TacOpsWeaponPresets.ApplyM4A1(m4a1);
            m4a1.DisplayName = "TR15";
            m4a1.ViewmodelPrefab = weaponPrefabs["M4A1"];
            EditorUtility.SetDirty(m4a1);
            result[WeaponId.M4A1] = m4a1;
            stats.DataAssetsCreated++;

            WeaponDataSO mp7 = LoadOrCreateSO<WeaponDataSO>("Assets/TacOps/Data/Weapons/Weapon_MP7.asset");
            TacOpsWeaponPresets.ApplyMP7(mp7);
            mp7.DisplayName = "MKR9";
            mp7.ViewmodelPrefab = weaponPrefabs["MP7"];
            EditorUtility.SetDirty(mp7);
            result[WeaponId.MP7] = mp7;
            stats.DataAssetsCreated++;

            WeaponDataSO m1911 = LoadOrCreateSO<WeaponDataSO>("Assets/TacOps/Data/Weapons/Weapon_M1911.asset");
            TacOpsWeaponPresets.ApplyM1911(m1911);
            m1911.DisplayName = "WK-11 Viper";
            m1911.ViewmodelPrefab = weaponPrefabs["M1911"];
            EditorUtility.SetDirty(m1911);
            result[WeaponId.M1911] = m1911;
            stats.DataAssetsCreated++;

            WeaponDataSO m870 = LoadOrCreateSO<WeaponDataSO>("Assets/TacOps/Data/Weapons/WeaponData_M870.asset");
            TacOpsWeaponPresets.ApplyM870(m870);
            m870.DisplayName = "Herrington 11-87 Police";
            m870.ViewmodelPrefab = weaponPrefabs["M870"];
            EditorUtility.SetDirty(m870);
            result[WeaponId.M870] = m870;
            stats.DataAssetsCreated++;

            return result;
        }

        // =====================================================================
        // 5. Enemy Data Assets & Articulated Prefabs with Locational Hitboxes
        // =====================================================================

        private static Dictionary<EnemyRole, EnemyArchetypeSO> BuildEnemyDataAssets(BuildStats stats)
        {
            var result = new Dictionary<EnemyRole, EnemyArchetypeSO>();

            EnemyArchetypeSO rifleman = LoadOrCreateSO<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_Rifleman.asset");
            TacOpsEnemyPresets.ApplyRifleman(rifleman);
            EditorUtility.SetDirty(rifleman);
            result[EnemyRole.Rifleman] = rifleman;
            stats.DataAssetsCreated++;

            EnemyArchetypeSO rusher = LoadOrCreateSO<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_Rusher.asset");
            TacOpsEnemyPresets.ApplyRusher(rusher);
            EditorUtility.SetDirty(rusher);
            result[EnemyRole.Rusher] = rusher;
            stats.DataAssetsCreated++;

            EnemyArchetypeSO heavy = LoadOrCreateSO<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_HeavyGunner.asset");
            TacOpsEnemyPresets.ApplyHeavyGunner(heavy);
            EditorUtility.SetDirty(heavy);
            result[EnemyRole.HeavyGunner] = heavy;
            stats.DataAssetsCreated++;

            EnemyArchetypeSO commander = LoadOrCreateSO<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_Commander.asset");
            TacOpsEnemyPresets.ApplyCommander(commander);
            EditorUtility.SetDirty(commander);
            result[EnemyRole.Commander] = commander;
            stats.DataAssetsCreated++;

            return result;
        }

        private static Dictionary<EnemyRole, GameObject> BuildEnemyPrefabs(
            Dictionary<string, object> enemyManifest,
            Dictionary<string, Material> enemyMaterials,
            Dictionary<EnemyRole, EnemyArchetypeSO> enemyDataAssets,
            BuildStats stats)
        {
            var result = new Dictionary<EnemyRole, GameObject>();
            var charsDict = GetDict(enemyManifest, "characters");

            // Configure all 3 v3 enemy FBX ModelImporters (Generic, CreateFromThisModel, optimizeGameObjects = false,
            // 15 baked clips with Armature| prefix stripped) and build shared 3-layer TacOps_Enemy.controller + Mask_Enemy_ArmsOnly.mask
            RuntimeAnimatorController enemyAnimController =
                TacOpsEnemyAnimControllerBuilder.BuildOrUpdateEnemyAnimatorController(
                    TacOpsEnemyAnimControllerBuilder.DefaultSampleEnemyFbxPath);
            if (enemyAnimController == null)
            {
                throw new InvalidOperationException("Failed to build shared v3 enemy AnimatorController (TacOps_Enemy.controller).");
            }
            AuditEnemyAnimatorController(enemyAnimController as AnimatorController, stats);

            (EnemyRole role, string manifestKey, string fbxPath, string prefabPath, bool isCommanderVariant)[] specs =
            {
                (EnemyRole.Rifleman, "Rifleman", "Assets/TacOps/Models/Enemies/Enemy_Rifleman.fbx", "Assets/TacOps/Prefabs/Enemies/PF_Enemy_Rifleman.prefab", false),
                (EnemyRole.Rusher, "Rusher", "Assets/TacOps/Models/Enemies/Enemy_Rusher.fbx", "Assets/TacOps/Prefabs/Enemies/PF_Enemy_Rusher.prefab", false),
                (EnemyRole.HeavyGunner, "HeavyGunner", "Assets/TacOps/Models/Enemies/Enemy_HeavyGunner.fbx", "Assets/TacOps/Prefabs/Enemies/PF_Enemy_HeavyGunner.prefab", false),
                (EnemyRole.Commander, "HeavyGunner", "Assets/TacOps/Models/Enemies/Enemy_HeavyGunner.fbx", "Assets/TacOps/Prefabs/Enemies/PF_Enemy_Commander.prefab", true)
            };

            foreach (var spec in specs)
            {
                GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(spec.fbxPath);
                if (src == null) throw new InvalidOperationException($"Missing enemy FBX: {spec.fbxPath}");

                var charSpec = GetDict(charsDict, spec.manifestKey);
                float uniformModelScale = spec.isCommanderVariant
                    ? 1.05f
                    : GetFloat(charSpec, "recommended_unity_model_scale", 1.0f);

                GameObject root = new GameObject(Path.GetFileNameWithoutExtension(spec.prefabPath));
                root.layer = TacOpsLayers.EnemyBody;
                root.tag = TacOpsLayers.TagEnemy;

                GameObject model = UnityEngine.Object.Instantiate(src, root.transform);
                model.name = "Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * uniformModelScale;

                TacOpsEnemyAnimControllerBuilder.BindEnemyPrefabAnimator(root, enemyAnimController);

                ApplyMaterialsByName(model, enemyMaterials);
                if (spec.isCommanderVariant)
                {
                    SwapMaterialByName(model, "Mat_Enemy_Visor_Crimson", enemyMaterials["Mat_Enemy_Commander_Visor"]);
                    SwapMaterialByName(model, "Mat_Enemy_Heavy_Armor", enemyMaterials["Mat_Enemy_Commander_Armor"]);
                    SwapMaterialByName(model, "Mat_Enemy_Heavy_HazardTrim", enemyMaterials["Mat_Enemy_Commander_Trim"]);

                    // Also support fallback HeavyGunner base material name if renamed
                    string heavyBaseMatKey = FindHeavyBaseMaterialKey(enemyManifest, enemyMaterials);
                    if (!string.IsNullOrEmpty(heavyBaseMatKey) &&
                        !string.Equals(heavyBaseMatKey, "Mat_Enemy_Heavy_Armor", StringComparison.Ordinal) &&
                        enemyMaterials.TryGetValue("Mat_Enemy_Commander_Armor", out Material cmdArmorMat))
                    {
                        SwapMaterialByName(model, heavyBaseMatKey, cmdArmorMat);
                    }
                }

                // Verify all 53 uniform v3 Armature bones + 4 mandatory sockets are live Transforms
                int foundBones = 0;
                for (int b = 0; b < MandatoryEnemyBoneNames.Length; b++)
                {
                    string boneName = MandatoryEnemyBoneNames[b];
                    if (FindDeepChild(model.transform, boneName) != null)
                    {
                        foundBones++;
                    }
                    else
                    {
                        stats.Notes.Add($"WARN: {spec.role} missing mandatory v3 bone '{boneName}' in {spec.fbxPath}");
                    }
                }
                stats.EnemyBonesVerified += foundBones;

                int foundSockets = 0;
                for (int s = 0; s < MandatoryEnemySocketNames.Length; s++)
                {
                    string socketName = MandatoryEnemySocketNames[s];
                    if (FindDeepChild(model.transform, socketName) != null)
                    {
                        foundSockets++;
                    }
                    else
                    {
                        stats.Notes.Add($"WARN: {spec.role} missing mandatory socket '{socketName}' in {spec.fbxPath}");
                    }
                }
                stats.EnemySocketsVerified += foundSockets;

                TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.EnemyBody);

                EnemyArchetypeSO arch = enemyDataAssets[spec.role];
                bool isHeavyBody = spec.role == EnemyRole.HeavyGunner || spec.role == EnemyRole.Commander;

                NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
                agent.speed = arch.WalkSpeed;
                agent.angularSpeed = arch.AngularSpeed;
                agent.acceleration = arch.Acceleration;
                agent.stoppingDistance = 0.25f;
                agent.radius = isHeavyBody ? 0.46f : 0.40f;
                agent.height = isHeavyBody ? 1.92f : 1.85f;
                agent.baseOffset = 0f;
                agent.autoBraking = true;
                agent.autoRepath = true;
                agent.autoTraverseOffMeshLink = true;

                CapsuleCollider bodyCol = root.AddComponent<CapsuleCollider>();
                bodyCol.center = new Vector3(0f, isHeavyBody ? 0.98f : 0.93f, 0f);
                bodyCol.radius = isHeavyBody ? 0.36f : 0.31f;
                bodyCol.height = isHeavyBody ? 1.96f : 1.86f;

                TacOpsEnemyAnimator animator = root.AddComponent<TacOpsEnemyAnimator>();
                TacOpsEnemyRagdoll ragdoll = root.AddComponent<TacOpsEnemyRagdoll>();
                TacOpsEnemyAI ai = root.AddComponent<TacOpsEnemyAI>();

                SerializedObject aiSo = new SerializedObject(ai);
                aiSo.FindProperty("archetype").objectReferenceValue = arch;
                aiSo.FindProperty("enemyAnimator").objectReferenceValue = animator;
                aiSo.FindProperty("enemyRagdoll").objectReferenceValue = ragdoll;
                aiSo.FindProperty("bodyCollider").objectReferenceValue = bodyCol;
                aiSo.ApplyModifiedPropertiesWithoutUndo();

                // Author pre-baked locational Layer 9 (EnemyHitbox) colliders matching enemy_materials_manifest.json radii/bones
                var bonesSpec = GetDict(charSpec, "bones");
                AttachManifestHitboxes(root.transform, ai, spec.role, bonesSpec);
                stats.EnemyHitboxesAttached += root.GetComponentsInChildren<TacOpsHitbox>(true).Length;

                // Strip any non-hitbox MeshCollider before saving enemy prefab
                foreach (MeshCollider mc in root.GetComponentsInChildren<MeshCollider>(true))
                {
                    if (mc != null && mc.GetComponent<TacOpsHitbox>() == null)
                    {
                        UnityEngine.Object.DestroyImmediate(mc);
                    }
                }

                // Audit enemy prefab integrity (SkinnedMeshRenderers, MeshColliders == 0, DefaultMaterials == 0)
                SkinnedMeshRenderer[] smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                stats.SkinnedEnemyRenderers += smrs.Length;
                if (smrs.Length == 0)
                {
                    stats.Notes.Add($"FAIL: {spec.role} prefab has 0 SkinnedMeshRenderers!");
                }
                int remainingMeshColliders = root.GetComponentsInChildren<MeshCollider>(true).Length;
                stats.EnemyMeshColliders += remainingMeshColliders;
                if (remainingMeshColliders > 0)
                {
                    stats.Notes.Add($"FAIL: {spec.role} prefab still has {remainingMeshColliders} MeshColliders!");
                }
                AuditPrefabMaterials(root, spec.role.ToString(), stats);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, spec.prefabPath);
                UnityEngine.Object.DestroyImmediate(root);
                result[spec.role] = saved;
                stats.PrefabsCreated++;
            }

            return result;
        }

        private static void AuditEnemyAnimatorController(AnimatorController controller, BuildStats stats)
        {
            if (controller == null)
            {
                stats.AnimatorStatesWithNullMotion++;
                stats.Notes.Add("FAIL: TacOps_Enemy.controller is null.");
                return;
            }

            var uniqueClips = new HashSet<AnimationClip>();
            AnimatorControllerLayer[] layers = controller.layers;
            for (int l = 0; l < layers.Length; l++)
            {
                AnimatorControllerLayer layer = layers[l];
                if (layer.stateMachine == null) continue;
                bool isAdditiveLayer = layer.blendingMode == AnimatorLayerBlendingMode.Additive;

                ChildAnimatorState[] states = layer.stateMachine.states;
                for (int s = 0; s < states.Length; s++)
                {
                    AnimatorState st = states[s].state;
                    if (st == null) continue;

                    // On an Additive layer, the resting "Empty" state intentionally has null motion (zero additive delta).
                    if (isAdditiveLayer && string.Equals(st.name, "Empty", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (st.motion == null)
                    {
                        stats.AnimatorStatesWithNullMotion++;
                        stats.Notes.Add($"FAIL: AnimatorController '{controller.name}' Layer '{layer.name}' State '{st.name}' has null motion!");
                    }
                    else if (st.motion is BlendTree bt)
                    {
                        ChildMotion[] children = bt.children;
                        if (children == null || children.Length == 0)
                        {
                            stats.AnimatorStatesWithNullMotion++;
                            stats.Notes.Add($"FAIL: BlendTree '{bt.name}' in State '{st.name}' has 0 children!");
                        }
                        else
                        {
                            for (int c = 0; c < children.Length; c++)
                            {
                                if (children[c].motion == null)
                                {
                                    stats.AnimatorStatesWithNullMotion++;
                                    stats.Notes.Add($"FAIL: BlendTree '{bt.name}' child #{c} has null motion!");
                                }
                                else if (children[c].motion is AnimationClip childClip)
                                {
                                    uniqueClips.Add(childClip);
                                }
                            }
                        }
                    }
                    else if (st.motion is AnimationClip stateClip)
                    {
                        uniqueClips.Add(stateClip);
                    }
                }
            }

            stats.AnimatorClipsBound = uniqueClips.Count;
        }

        private static void AuditPrefabMaterials(GameObject root, string label, BuildStats stats)
        {
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null ||
                        m.name.IndexOf("Default-Material", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        m.name.IndexOf("Lit (Instance)", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        stats.EnemyPrefabDefaultMaterials++;
                        stats.Notes.Add($"FAIL: {label} renderer '{r.name}' has Default/Null material '{(m != null ? m.name : "NULL")}'");
                        continue;
                    }
                    if (m.shader == null ||
                        m.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        m.shader.name == "Standard")
                    {
                        stats.EnemyPrefabPinkShaders++;
                        stats.Notes.Add($"FAIL: {label} renderer '{r.name}' has invalid/pink shader '{m.shader?.name}' ({m.name})");
                    }
                }
            }
        }

        private static void AttachManifestHitboxes(
            Transform enemyRoot,
            TacOpsEnemyAI ai,
            EnemyRole role,
            Dictionary<string, object> bonesSpec)
        {
            float GetHitboxRadius(string boneName, float fallback)
            {
                var boneDict = GetDict(bonesSpec, boneName);
                return GetFloat(boneDict, "hitbox_capsule_radius", fallback);
            }

            Transform head = FindDeepChild(enemyRoot, "Head");
            Transform chest = FindDeepChild(enemyRoot, "Chest");
            Transform spine = FindDeepChild(enemyRoot, "Spine");
            Transform hips = FindDeepChild(enemyRoot, "Hips");

            if (head != null)
            {
                float headRad = Mathf.Max(0.115f, GetHitboxRadius("Head", 0.125f) * 1.12f);
                AddSphereHitbox(head, ai, "Hitbox_Head", HitZone.Head, new Vector3(0f, 0.10f, 0.01f), headRad);

                if (role == EnemyRole.HeavyGunner || role == EnemyRole.Commander)
                {
                    AddBoxHitbox(head, ai, "Hitbox_ArmorVisor", HitZone.ArmorVisor, new Vector3(0f, 0.13f, 0.155f), new Vector3(0.22f, 0.10f, 0.085f));
                }
            }

            if (chest != null)
            {
                float r = GetHitboxRadius("Chest", 0.175f);
                AddCapsuleHitbox(chest, ai, "Hitbox_Chest", HitZone.Torso, new Vector3(0f, 0.12f, 0f), r, Mathf.Max(r * 2f, 0.36f), 1);
            }

            if (spine != null)
            {
                float r = GetHitboxRadius("Spine", 0.15f);
                AddCapsuleHitbox(spine, ai, "Hitbox_Spine", HitZone.Torso, new Vector3(0f, 0.08f, 0f), r, Mathf.Max(r * 2f, 0.24f), 1);
            }

            if (hips != null)
            {
                float r = GetHitboxRadius("Hips", 0.16f);
                AddCapsuleHitbox(hips, ai, "Hitbox_Hips", HitZone.Torso, new Vector3(0f, 0.02f, 0f), r, Mathf.Max(r * 2f, 0.24f), 0);
            }

            AddLimbCapsuleHitbox(enemyRoot, ai, "UpperArm_L", "Forearm_L", GetHitboxRadius("UpperArm_L", 0.058f));
            AddLimbCapsuleHitbox(enemyRoot, ai, "Forearm_L", "Hand_L", GetHitboxRadius("Forearm_L", 0.048f));
            AddLimbCapsuleHitbox(enemyRoot, ai, "UpperArm_R", "Forearm_R", GetHitboxRadius("UpperArm_R", 0.058f));
            AddLimbCapsuleHitbox(enemyRoot, ai, "Forearm_R", "Hand_R", GetHitboxRadius("Forearm_R", 0.048f));
            AddLimbCapsuleHitbox(enemyRoot, ai, "Thigh_L", "Shin_L", GetHitboxRadius("Thigh_L", 0.082f));
            AddLimbCapsuleHitbox(enemyRoot, ai, "Shin_L", "Foot_L", GetHitboxRadius("Shin_L", 0.066f));
            AddLimbCapsuleHitbox(enemyRoot, ai, "Thigh_R", "Shin_R", GetHitboxRadius("Thigh_R", 0.082f));
            AddLimbCapsuleHitbox(enemyRoot, ai, "Shin_R", "Foot_R", GetHitboxRadius("Shin_R", 0.066f));
        }

        private static void AddSphereHitbox(Transform bone, TacOpsEnemyAI owner, string name, HitZone zone, Vector3 center, float radius)
        {
            GameObject go = new GameObject(name);
            go.layer = TacOpsLayers.EnemyHitbox;
            go.transform.SetParent(bone, false);
            SphereCollider col = go.AddComponent<SphereCollider>();
            col.center = center;
            col.radius = radius;
            TacOpsHitbox hb = go.AddComponent<TacOpsHitbox>();
            hb.Configure(owner, zone, bone);
        }

        private static void AddBoxHitbox(Transform bone, TacOpsEnemyAI owner, string name, HitZone zone, Vector3 center, Vector3 size)
        {
            GameObject go = new GameObject(name);
            go.layer = TacOpsLayers.EnemyHitbox;
            go.transform.SetParent(bone, false);
            BoxCollider col = go.AddComponent<BoxCollider>();
            col.center = center;
            col.size = size;
            TacOpsHitbox hb = go.AddComponent<TacOpsHitbox>();
            hb.Configure(owner, zone, bone);
        }

        private static void AddCapsuleHitbox(Transform bone, TacOpsEnemyAI owner, string name, HitZone zone, Vector3 center, float radius, float height, int direction)
        {
            GameObject go = new GameObject(name);
            go.layer = TacOpsLayers.EnemyHitbox;
            go.transform.SetParent(bone, false);
            CapsuleCollider col = go.AddComponent<CapsuleCollider>();
            col.center = center;
            col.radius = radius;
            col.height = height;
            col.direction = direction;
            TacOpsHitbox hb = go.AddComponent<TacOpsHitbox>();
            hb.Configure(owner, zone, bone);
        }

        private static void AddLimbCapsuleHitbox(Transform root, TacOpsEnemyAI owner, string boneName, string childBoneName, float radius)
        {
            Transform bone = FindDeepChild(root, boneName);
            if (bone == null) return;
            Transform child = FindDeepChild(root, childBoneName);

            Vector3 center = Vector3.down * 0.16f;
            float height = 0.34f;
            int direction = 1;

            if (child != null)
            {
                Vector3 localToChild = bone.InverseTransformPoint(child.position);
                float len = localToChild.magnitude;
                if (len > 0.05f)
                {
                    center = localToChild * 0.5f;
                    height = Mathf.Max(radius * 2f, len * 0.94f);
                    float ax = Mathf.Abs(localToChild.x);
                    float ay = Mathf.Abs(localToChild.y);
                    float az = Mathf.Abs(localToChild.z);
                    direction = (ax >= ay && ax >= az) ? 0 : (ay >= ax && ay >= az ? 1 : 2);
                }
            }

            AddCapsuleHitbox(bone, owner, $"Hitbox_{boneName}", HitZone.Limb, center, radius, height, direction);
        }

        // =====================================================================
        // 6. Combat Prop Prefabs (Explosive Barrel & Resupply Station)
        // =====================================================================

        private static GameObject BuildExplosiveBarrelPrefab(Dictionary<string, Material> arenaMaterials, BuildStats stats)
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Models/Arena/ExplosiveBarrel_Red.fbx");
            if (src == null) throw new InvalidOperationException("Missing ExplosiveBarrel_Red.fbx");

            GameObject root = new GameObject("PF_ExplosiveBarrel");
            root.tag = TacOpsLayers.TagDestructible;

            GameObject visual = UnityEngine.Object.Instantiate(src, root.transform);
            visual.name = "Visual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            ApplyMaterialsByName(visual, arenaMaterials);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Destructible);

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

            TacOpsExplosiveBarrel barrel = root.AddComponent<TacOpsExplosiveBarrel>();
            SerializedObject so = new SerializedObject(barrel);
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

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, "Assets/TacOps/Prefabs/Props/PF_ExplosiveBarrel.prefab");
            UnityEngine.Object.DestroyImmediate(root);
            stats.PrefabsCreated++;
            return saved;
        }

        private static GameObject BuildResupplyStationPrefab(Dictionary<string, Material> arenaMaterials, BuildStats stats)
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Models/Arena/AmmoResupplyStation.fbx");
            if (src == null) throw new InvalidOperationException("Missing AmmoResupplyStation.fbx");

            GameObject root = new GameObject("PF_ResupplyStation");
            root.tag = TacOpsLayers.TagInteractable;

            GameObject visual = UnityEngine.Object.Instantiate(src, root.transform);
            visual.name = "Visual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            ApplyMaterialsByName(visual, arenaMaterials);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Interactable);

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.85f, 0.02f);
            col.size = new Vector3(1.56f, 1.69f, 0.94f);

            NavMeshObstacle obstacle = root.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = new Vector3(0f, 0.85f, 0.02f);
            obstacle.size = new Vector3(1.64f, 1.72f, 1.02f);
            obstacle.carving = true;

            GameObject lightGo = new GameObject("ResupplyCyanLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.38f, 0.55f);
            lightGo.layer = TacOpsLayers.Interactable;
            Light cyanLight = lightGo.AddComponent<Light>();
            cyanLight.type = LightType.Point;
            cyanLight.color = TacOpsPalette.InteriorCyan;
            cyanLight.intensity = 1.8f;
            cyanLight.range = 5.5f;
            cyanLight.shadows = LightShadows.None;

            TacOpsResupplyStation station = root.AddComponent<TacOpsResupplyStation>();
            var ledRenderers = new List<Renderer>();
            foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.IndexOf("CyanLED", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    r.name.IndexOf("Screen", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ledRenderers.Add(r);
                }
            }

            SerializedObject so = new SerializedObject(station);
            so.FindProperty("statusLight").objectReferenceValue = cyanLight;
            SerializedProperty ledProp = so.FindProperty("emissiveLedRenderers");
            ledProp.arraySize = ledRenderers.Count;
            for (int i = 0; i < ledRenderers.Count; i++)
            {
                ledProp.GetArrayElementAtIndex(i).objectReferenceValue = ledRenderers[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, "Assets/TacOps/Prefabs/Props/PF_ResupplyStation.prefab");
            UnityEngine.Object.DestroyImmediate(root);
            stats.PrefabsCreated++;
            return saved;
        }

        // =====================================================================
        // 7. Player Prefab (3-Camera URP Stack + ProceduralWeaponRig + Input)
        // =====================================================================

        private static GameObject BuildPlayerPrefab(
            Dictionary<string, GameObject> weaponPrefabs,
            Dictionary<WeaponId, WeaponDataSO> weaponDataAssets,
            BuildStats stats)
        {
            InputActionAsset inputActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (inputActions == null) throw new InvalidOperationException($"Missing InputActionAsset at {InputActionsPath}");

            GameObject root = new GameObject("TacOps_Player");
            root.layer = TacOpsLayers.Player;
            root.tag = TacOpsLayers.TagPlayer;

            // CharacterController ONLY (NEVER Rigidbody on Player)
            CharacterController cc = root.AddComponent<CharacterController>();
            cc.height = 1.80f;
            cc.radius = 0.36f;
            cc.center = new Vector3(0f, 0.90f, 0f);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 45f;
            cc.skinWidth = 0.04f;
            cc.minMoveDistance = 0f;

            TacOpsPlayerInput playerInput = root.AddComponent<TacOpsPlayerInput>();
            SerializedObject inputSo = new SerializedObject(playerInput);
            inputSo.FindProperty("inputActions").objectReferenceValue = inputActions;
            inputSo.ApplyModifiedPropertiesWithoutUndo();

            TacOpsCameraRig cameraRig = root.AddComponent<TacOpsCameraRig>();
            TacOpsPlayerHealth playerHealth = root.AddComponent<TacOpsPlayerHealth>();
            TacOpsPlayerMotor playerMotor = root.AddComponent<TacOpsPlayerMotor>();
            TacOpsWeaponController weaponController = root.AddComponent<TacOpsWeaponController>();
            CinemachineImpulseSource impulseSource = root.AddComponent<CinemachineImpulseSource>();
            stats.PlayerHealthWired = playerHealth != null;

            // Camera Pitch Pivot (Eye height 1.65m) -> Effects Holder
            GameObject pitchPivot = new GameObject("CameraPitchPivot");
            pitchPivot.layer = TacOpsLayers.Player;
            pitchPivot.transform.SetParent(root.transform, false);
            pitchPivot.transform.localPosition = new Vector3(0f, 1.65f, 0f);

            GameObject effectsHolder = new GameObject("CameraEffectsHolder");
            effectsHolder.layer = TacOpsLayers.Player;
            effectsHolder.transform.SetParent(pitchPivot.transform, false);
            effectsHolder.transform.localPosition = Vector3.zero;

            // Camera 1: MainCamera (Base, FOV 78, renderPostProcessing=true for unified URP 17 ACES/Bloom/Vignette stack, single AudioListener, CinemachineBrain)
            GameObject mainCamGo = new GameObject("MainCamera");
            mainCamGo.tag = "MainCamera";
            mainCamGo.layer = TacOpsLayers.Player;
            mainCamGo.transform.SetParent(effectsHolder.transform, false);
            Camera mainCam = mainCamGo.AddComponent<Camera>();
            mainCam.fieldOfView = 78f;
            mainCam.nearClipPlane = 0.08f;
            mainCam.farClipPlane = HarborDepotMaterialLibrary.DefaultCameraFarClip;
            mainCam.cullingMask = TacOpsLayers.MainCameraCullingMask;
            mainCam.allowHDR = true;
            mainCam.allowMSAA = true;
            mainCam.clearFlags = CameraClearFlags.Skybox;

            mainCamGo.AddComponent<AudioListener>();
            mainCamGo.AddComponent<TacOpsAudioLimiter>();
            CinemachineBrain brain = mainCamGo.AddComponent<CinemachineBrain>();
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);

            UniversalAdditionalCameraData mainUacd = mainCamGo.AddComponent<UniversalAdditionalCameraData>();
            mainUacd.renderType = CameraRenderType.Base;
            mainUacd.renderPostProcessing = true;
            mainUacd.requiresDepthOption = CameraOverrideOption.On;
            mainUacd.requiresColorOption = CameraOverrideOption.On;
            mainUacd.renderShadows = true;

            // Camera 2: ViewmodelCamera (Overlay 1, FOV 60, near 0.01, far >= 60 for barrel-aligned tactical laser, renderPostProcessing=true)
            GameObject vmCamGo = new GameObject("ViewmodelCamera");
            vmCamGo.layer = TacOpsLayers.Viewmodel;
            vmCamGo.transform.SetParent(effectsHolder.transform, false);
            Camera vmCam = vmCamGo.AddComponent<Camera>();
            vmCam.fieldOfView = 60f;
            vmCam.nearClipPlane = 0.01f;
            vmCam.farClipPlane = 65f;
            vmCam.cullingMask = TacOpsLayers.ViewmodelCameraCullingMask;
            vmCam.allowHDR = true;
            vmCam.allowMSAA = true;
            stats.ViewmodelCameraFarClip = vmCam.farClipPlane;

            UniversalAdditionalCameraData vmUacd = vmCamGo.AddComponent<UniversalAdditionalCameraData>();
            vmUacd.renderType = CameraRenderType.Overlay;
            vmUacd.renderPostProcessing = true;
            vmUacd.renderShadows = false;

            // Camera 3: UICamera (Overlay 2, UI layer only, renderPostProcessing=false)
            GameObject uiCamGo = new GameObject("UICamera");
            uiCamGo.layer = TacOpsLayers.UI;
            uiCamGo.transform.SetParent(effectsHolder.transform, false);
            Camera uiCam = uiCamGo.AddComponent<Camera>();
            uiCam.fieldOfView = 60f;
            uiCam.nearClipPlane = 0.1f;
            uiCam.farClipPlane = 10f;
            uiCam.cullingMask = TacOpsLayers.UICameraCullingMask;
            uiCam.allowHDR = false;
            uiCam.allowMSAA = true;

            UniversalAdditionalCameraData uiUacd = uiCamGo.AddComponent<UniversalAdditionalCameraData>();
            uiUacd.renderType = CameraRenderType.Overlay;
            uiUacd.renderPostProcessing = false;
            uiUacd.renderShadows = false;

            // Bind 3-Camera URP Stack: MainCamera -> [ViewmodelCamera, UICamera]
            mainUacd.cameraStack.Clear();
            mainUacd.cameraStack.Add(vmCam);
            mainUacd.cameraStack.Add(uiCam);

            // ProceduralWeaponRig under ViewmodelCamera holding WeaponProceduralPivot -> VM_{M4A1,MP7,M1911} + FragM67
            GameObject rigGo = new GameObject("ProceduralWeaponRig");
            rigGo.layer = TacOpsLayers.Viewmodel;
            rigGo.transform.SetParent(vmCamGo.transform, false);
            ProceduralWeaponRig weaponRig = rigGo.AddComponent<ProceduralWeaponRig>();

            GameObject weaponPivot = new GameObject("WeaponProceduralPivot");
            weaponPivot.layer = TacOpsLayers.Viewmodel;
            weaponPivot.transform.SetParent(rigGo.transform, false);
            weaponPivot.transform.localPosition = weaponDataAssets[WeaponId.M1911].HipLocalOffset;

            GameObject m4a1Inst = (GameObject)PrefabUtility.InstantiatePrefab(weaponPrefabs["M4A1"], weaponPivot.transform);
            m4a1Inst.name = "VM_M4A1_Instance";
            m4a1Inst.transform.localPosition = Vector3.zero;
            m4a1Inst.transform.localRotation = Quaternion.identity;
            m4a1Inst.SetActive(false);

            GameObject mp7Inst = (GameObject)PrefabUtility.InstantiatePrefab(weaponPrefabs["MP7"], weaponPivot.transform);
            mp7Inst.name = "VM_MP7_Instance";
            mp7Inst.transform.localPosition = Vector3.zero;
            mp7Inst.transform.localRotation = Quaternion.identity;
            mp7Inst.SetActive(false);

            GameObject m1911Inst = (GameObject)PrefabUtility.InstantiatePrefab(weaponPrefabs["M1911"], weaponPivot.transform);
            m1911Inst.name = "VM_M1911_Instance";
            m1911Inst.transform.localPosition = Vector3.zero;
            m1911Inst.transform.localRotation = Quaternion.identity;
            m1911Inst.SetActive(true);

            GameObject m870Inst = (GameObject)PrefabUtility.InstantiatePrefab(weaponPrefabs["M870"], weaponPivot.transform);
            m870Inst.name = "VM_M870_Instance";
            m870Inst.transform.localPosition = Vector3.zero;
            m870Inst.transform.localRotation = Quaternion.identity;
            m870Inst.SetActive(false);

            bool allWeaponsUseUnifiedSkinnedRig =
                HasBoundAnimatorController(m4a1Inst) &&
                HasBoundAnimatorController(mp7Inst) &&
                HasBoundAnimatorController(m1911Inst) &&
                HasBoundAnimatorController(m870Inst);

            Transform legacyArmsTransform = null;
            if (!allWeaponsUseUnifiedSkinnedRig && weaponPrefabs.TryGetValue("FPSArms", out GameObject armsPrefab) && armsPrefab != null)
            {
                GameObject armsInst = (GameObject)PrefabUtility.InstantiatePrefab(armsPrefab, weaponPivot.transform);
                armsInst.name = "VM_FPSArms_Instance";
                armsInst.transform.localPosition = Vector3.zero;
                armsInst.transform.localRotation = Quaternion.identity;
                armsInst.SetActive(true);
                legacyArmsTransform = armsInst.transform;
            }

            GameObject fragVmInst = (GameObject)PrefabUtility.InstantiatePrefab(weaponPrefabs["FragVM"], rigGo.transform);
            fragVmInst.name = "VM_FragGrenade_Instance";
            fragVmInst.transform.localPosition = new Vector3(0.14f, -0.16f, 0.34f);
            fragVmInst.transform.localRotation = Quaternion.identity;
            fragVmInst.SetActive(false);

            TacOpsLayers.SetLayerRecursively(rigGo, TacOpsLayers.Viewmodel);

            // Wire all component references deterministically
            cameraRig.ConfigureReferences(
                playerInput,
                root.transform,
                pitchPivot.transform,
                effectsHolder.transform,
                mainCam,
                vmCam,
                impulseSource);

            playerMotor.ConfigureReferences(playerInput, cameraRig);
            SerializedObject motorSo = new SerializedObject(playerMotor);
            motorSo.FindProperty("controller").objectReferenceValue = cc;
            SerializedProperty healthProp = motorSo.FindProperty("playerHealth");
            if (healthProp != null) healthProp.objectReferenceValue = playerHealth;
            motorSo.ApplyModifiedPropertiesWithoutUndo();

            weaponRig.ConfigureReferences(vmCam, weaponPivot.transform, legacyArmsTransform, fragVmInst);
            weaponRig.SetCameraRig(cameraRig);
            weaponRig.SetWeaponController(weaponController);
            SerializedObject rigSo = new SerializedObject(weaponRig);
            SerializedProperty rigCamProp = rigSo.FindProperty("cameraRig");
            if (rigCamProp != null) rigCamProp.objectReferenceValue = cameraRig;
            rigSo.ApplyModifiedPropertiesWithoutUndo();

            weaponController.ConfigureReferences(playerInput, playerMotor, cameraRig, weaponRig, mainCam.transform);
            weaponController.SetWeaponDataAssets(
                weaponDataAssets[WeaponId.M4A1],
                weaponDataAssets[WeaponId.MP7],
                weaponDataAssets[WeaponId.M1911],
                weaponPrefabs["FragWorld"]);
            weaponController.SetBreacherWeaponData(weaponDataAssets[WeaponId.M870], m870Inst);

            SerializedObject wcSo = new SerializedObject(weaponController);
            wcSo.FindProperty("m4a1ViewmodelInstance").objectReferenceValue = m4a1Inst;
            wcSo.FindProperty("mp7ViewmodelInstance").objectReferenceValue = mp7Inst;
            wcSo.FindProperty("m1911ViewmodelInstance").objectReferenceValue = m1911Inst;
            wcSo.FindProperty("m870Data").objectReferenceValue = weaponDataAssets[WeaponId.M870];
            wcSo.FindProperty("m870ViewmodelInstance").objectReferenceValue = m870Inst;
            stats.M870Wired = weaponDataAssets[WeaponId.M870] != null && m870Inst != null;
            stats.WeaponViewmodelsWired =
                (m4a1Inst != null ? 1 : 0) +
                (mp7Inst != null ? 1 : 0) +
                (m1911Inst != null ? 1 : 0) +
                (m870Inst != null ? 1 : 0);

            // Phase 9B/9C Tactical Physics Sandbox: Grab/Throw ([E]/[LMB]) & Kinetic Breach Kick ([F]/MMB)
            TacOpsPhysicsGrabAndKick grabAndKick = root.AddComponent<TacOpsPhysicsGrabAndKick>();
            grabAndKick.ConfigureReferences(playerInput, playerMotor, cameraRig, cc, mainCam.transform);
            SerializedObject grabSo = new SerializedObject(grabAndKick);
            grabSo.FindProperty("playerInput").objectReferenceValue = playerInput;
            grabSo.FindProperty("playerMotor").objectReferenceValue = playerMotor;
            grabSo.FindProperty("cameraRig").objectReferenceValue = cameraRig;
            grabSo.FindProperty("playerController").objectReferenceValue = cc;
            grabSo.FindProperty("aimOrigin").objectReferenceValue = mainCam.transform;
            grabSo.ApplyModifiedPropertiesWithoutUndo();
            stats.PhysicsGrabAndKickWired = true;

            EnsureAndWireTacticalLaser(
                root,
                mainCam,
                vmCam,
                weaponRig,
                weaponController,
                playerInput,
                playerMotor,
                cameraRig,
                wcSo,
                stats);

            wcSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, "Assets/TacOps/Prefabs/Player/TacOps_Player.prefab");
            UnityEngine.Object.DestroyImmediate(root);
            stats.PrefabsCreated++;
            return saved;
        }

        private static void EnsureAndWireTacticalLaser(
            GameObject playerRoot,
            Camera mainCam,
            Camera vmCam,
            ProceduralWeaponRig weaponRig,
            TacOpsWeaponController weaponController,
            TacOpsPlayerInput playerInput,
            TacOpsPlayerMotor playerMotor,
            TacOpsCameraRig cameraRig,
            SerializedObject weaponControllerSo,
            BuildStats stats)
        {
            Type laserType = typeof(TacOpsWeaponController).Assembly.GetType("TacOps.Weapons.TacOpsTacticalLaser");
            if (laserType == null || !typeof(Component).IsAssignableFrom(laserType))
            {
                stats.Notes.Add("INFO: TacOps.Weapons.TacOpsTacticalLaser not found yet; player laser wiring deferred.");
                return;
            }

            Component laser = playerRoot.GetComponent(laserType) ?? playerRoot.GetComponentInChildren(laserType, true);
            if (laser == null)
            {
                laser = playerRoot.AddComponent(laserType);
            }

            // 1. If TacOpsTacticalLaser exposes a matching ConfigureReferences(...) helper, invoke it first
            MethodInfo[] methods = laserType.GetMethods(BindingFlags.Public | BindingFlags.Instance);
            for (int m = 0; m < methods.Length; m++)
            {
                MethodInfo method = methods[m];
                if (!string.Equals(method.Name, "ConfigureReferences", StringComparison.Ordinal)) continue;
                ParameterInfo[] parms = method.GetParameters();
                if (parms.Length == 0) continue;

                object[] args = new object[parms.Length];
                bool allResolved = true;
                for (int p = 0; p < parms.Length; p++)
                {
                    Type pt = parms[p].ParameterType;
                    string pn = parms[p].Name ?? string.Empty;
                    if (pt == typeof(Camera))
                    {
                        bool isVm = pn.IndexOf("view", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    pn.IndexOf("vm", StringComparison.OrdinalIgnoreCase) >= 0;
                        args[p] = isVm ? vmCam : mainCam;
                    }
                    else if (pt == typeof(ProceduralWeaponRig)) { args[p] = weaponRig; }
                    else if (pt == typeof(TacOpsWeaponController)) { args[p] = weaponController; }
                    else if (pt == typeof(TacOpsPlayerInput)) { args[p] = playerInput; }
                    else if (pt == typeof(TacOpsPlayerMotor)) { args[p] = playerMotor; }
                    else if (pt == typeof(TacOpsCameraRig)) { args[p] = cameraRig; }
                    else if (pt == typeof(Transform)) { args[p] = mainCam.transform; }
                    else if (parms[p].HasDefaultValue) { args[p] = parms[p].DefaultValue; }
                    else { allResolved = false; break; }
                }

                if (allResolved)
                {
                    method.Invoke(laser, args);
                    break;
                }
            }

            // 2. Also populate any serialized reference fields cleanly by inspecting field types & names
            SerializedObject laserSo = new SerializedObject(laser);
            FieldInfo[] fields = laserType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int f = 0; f < fields.Length; f++)
            {
                FieldInfo field = fields[f];
                bool isSerialized = field.IsPublic || field.IsDefined(typeof(SerializeField), true);
                if (!isSerialized) continue;

                SerializedProperty prop = laserSo.FindProperty(field.Name);
                if (prop == null || prop.propertyType != SerializedPropertyType.ObjectReference) continue;

                Type ft = field.FieldType;
                if (ft == typeof(Camera))
                {
                    bool isVm = field.Name.IndexOf("view", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                field.Name.IndexOf("vm", StringComparison.OrdinalIgnoreCase) >= 0;
                    prop.objectReferenceValue = isVm ? vmCam : mainCam;
                }
                else if (ft == typeof(ProceduralWeaponRig)) { prop.objectReferenceValue = weaponRig; }
                else if (ft == typeof(TacOpsWeaponController)) { prop.objectReferenceValue = weaponController; }
                else if (ft == typeof(TacOpsPlayerInput)) { prop.objectReferenceValue = playerInput; }
                else if (ft == typeof(TacOpsPlayerMotor)) { prop.objectReferenceValue = playerMotor; }
                else if (ft == typeof(TacOpsCameraRig)) { prop.objectReferenceValue = cameraRig; }
            }
            laserSo.ApplyModifiedPropertiesWithoutUndo();

            // 3. Back-wire laser reference onto TacOpsWeaponController if it declares a serialized field of TacOpsTacticalLaser
            FieldInfo[] wcFields = typeof(TacOpsWeaponController).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int f = 0; f < wcFields.Length; f++)
            {
                if (wcFields[f].FieldType != laserType) continue;
                SerializedProperty wcProp = weaponControllerSo.FindProperty(wcFields[f].Name);
                if (wcProp != null && wcProp.propertyType == SerializedPropertyType.ObjectReference)
                {
                    wcProp.objectReferenceValue = laser;
                }
            }

            stats.TacticalLaserWired = true;
        }

        // =====================================================================
        // 8. Killhouse_Main.unity Scene Assembly
        // =====================================================================

        private static void BuildKillhouseScene(
            Dictionary<string, Material> arenaMaterials,
            Dictionary<string, Material> decalMaterials,
            Material skyboxMat,
            TacOpsAudioLibrarySO audioLibrary,
            TacOpsUiAssetsSO uiAssets,
            GameObject playerPrefab,
            GameObject barrelPrefab,
            GameObject resupplyPrefab,
            Dictionary<EnemyRole, EnemyArchetypeSO> enemyDataAssets,
            Dictionary<EnemyRole, GameObject> enemyPrefabs,
            BuildStats stats)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // EditorSceneManager.NewScene unloads unreferenced ScriptableObjects/assets from memory.
            // Re-acquire fresh live AssetDatabase references immediately after creating the clean scene.
            uiAssets = AssetDatabase.LoadAssetAtPath<TacOpsUiAssetsSO>(TacOpsUiAssetsSO.DefaultAssetPath)
                ?? TacOpsUiAssembler.EnsureUiAssetsSO();
            audioLibrary = AssetDatabase.LoadAssetAtPath<TacOpsAudioLibrarySO>(AudioLibraryPath);
            skyboxMat = AssetDatabase.LoadAssetAtPath<Material>(SkyboxMatPath);
            playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Player/TacOps_Player.prefab");
            barrelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Props/PF_ExplosiveBarrel.prefab");
            resupplyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Props/PF_ResupplyStation.prefab");

            var freshArenaMats = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (string key in new List<string>(arenaMaterials.Keys))
            {
                freshArenaMats[key] = AssetDatabase.LoadAssetAtPath<Material>($"Assets/TacOps/Materials/Arena/{key}.mat");
            }
            arenaMaterials = freshArenaMats;

            var freshDecalMats = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (string key in new List<string>(decalMaterials.Keys))
            {
                freshDecalMats[key] = AssetDatabase.LoadAssetAtPath<Material>($"Assets/TacOps/Materials/Arena/Decals/{key}.mat");
            }
            decalMaterials = freshDecalMats;

            enemyDataAssets = new Dictionary<EnemyRole, EnemyArchetypeSO>
            {
                [EnemyRole.Rifleman] = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_Rifleman.asset"),
                [EnemyRole.Rusher] = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_Rusher.asset"),
                [EnemyRole.HeavyGunner] = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_HeavyGunner.asset"),
                [EnemyRole.Commander] = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>("Assets/TacOps/Data/Enemies/Enemy_Commander.asset")
            };
            enemyPrefabs = new Dictionary<EnemyRole, GameObject>
            {
                [EnemyRole.Rifleman] = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Enemies/PF_Enemy_Rifleman.prefab"),
                [EnemyRole.Rusher] = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Enemies/PF_Enemy_Rusher.prefab"),
                [EnemyRole.HeavyGunner] = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Enemies/PF_Enemy_HeavyGunner.prefab"),
                [EnemyRole.Commander] = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Enemies/PF_Enemy_Commander.prefab")
            };

            // Root organization containers
            GameObject envRoot = new GameObject("Environment_Killhouse");
            envRoot.layer = TacOpsLayers.Environment;
            GameObject lightingRoot = new GameObject("Lighting_And_Atmosphere");
            GameObject propsRoot = new GameObject("Combat_Props");
            GameObject tacticalRoot = new GameObject("Tactical_Navigation");
            GameObject managersRoot = new GameObject("TacOps_Managers");

            // Load Arena FBX assets
            GameObject fbxWall = LoadFbx("Assets/TacOps/Models/Arena/Killhouse_Wall_4m.fbx");
            GameObject fbxDoor = LoadFbx("Assets/TacOps/Models/Arena/Killhouse_Wall_Doorway.fbx");
            GameObject fbxWindow = LoadFbx("Assets/TacOps/Models/Arena/Killhouse_Wall_Window.fbx");
            GameObject fbxPillar = LoadFbx("Assets/TacOps/Models/Arena/Killhouse_Pillar.fbx");
            GameObject fbxContainer = LoadFbx("Assets/TacOps/Models/Arena/ShippingContainer_20ft.fbx");
            GameObject fbxPassThrough = LoadFbx("Assets/TacOps/Models/Arena/ShippingContainer_PassThrough.fbx");
            GameObject fbxJersey = LoadFbx("Assets/TacOps/Models/Arena/JerseyBarrier_Concrete.fbx");
            GameObject fbxSandbag = LoadFbx("Assets/TacOps/Models/Arena/SandbagWall_Curved.fbx");
            GameObject fbxCatwalk = LoadFbx("Assets/TacOps/Models/Arena/SteelCatwalk_Platform.fbx");
            GameObject fbxStairs = LoadFbx("Assets/TacOps/Models/Arena/SteelCatwalk_Stairs.fbx");
            GameObject fbxCrates = LoadFbx("Assets/TacOps/Models/Arena/MilitaryCrate_Stack.fbx");
            GameObject fbxFloodlight = LoadFbx("Assets/TacOps/Models/Arena/FloodlightTower.fbx");
            GameObject fbxGateArch = LoadFbx("Assets/TacOps/Models/Arena/Compound_Gate_Arch.fbx");

            // -----------------------------------------------------------------
            // A. Ground Floor Slab (52m x 44m playable + East breach vestibule)
            // -----------------------------------------------------------------
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "AsphaltCourtyard_Floor";
            floor.transform.SetParent(envRoot.transform, false);
            floor.transform.position = new Vector3(3.0f, -0.5f, 0.0f);
            floor.transform.localScale = new Vector3(62.0f, 1.0f, 48.0f); // Covers X:-28..+34, Z:-24..+24, top Y=0.000m
            floor.layer = TacOpsLayers.Environment;
            floor.isStatic = true;
            floor.GetComponent<MeshRenderer>().sharedMaterial = arenaMaterials["M_AsphaltFloor"];

            // -----------------------------------------------------------------
            // B. Perimeter Walls (52m X: -26..+26, 44m Z: -22..+22) + East 3-Bay Breach Vestibule
            // -----------------------------------------------------------------
            Transform perimeterGroup = CreateGroup(envRoot.transform, "Perimeter_Walls");

            // North Perimeter (Z = +22.0, X = -24..+24 step 4m -> exact 52m)
            for (int x = -24; x <= 24; x += 4)
            {
                PlaceArenaPiece(fbxWall, $"Wall_North_{x}", perimeterGroup, new Vector3(x, 0f, 22.0f), 0f, arenaMaterials);
            }
            // Extend North wall across East breach vestibule (X = +26..+32, 3cm Z-stagger prevents co-planar Z-fighting)
            PlaceArenaPiece(fbxWall, "Wall_North_Vestibule_28", perimeterGroup, new Vector3(28.0f, 0f, 22.0f), 0f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Wall_North_Vestibule_30", perimeterGroup, new Vector3(30.0f, 0f, 22.03f), 0f, arenaMaterials);

            // South Perimeter (Z = -22.0, X = -24..+24 step 4m -> exact 52m)
            for (int x = -24; x <= 24; x += 4)
            {
                PlaceArenaPiece(fbxWall, $"Wall_South_{x}", perimeterGroup, new Vector3(x, 0f, -22.0f), 180f, arenaMaterials);
            }
            PlaceArenaPiece(fbxWall, "Wall_South_Vestibule_28", perimeterGroup, new Vector3(28.0f, 0f, -22.0f), 180f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Wall_South_Vestibule_30", perimeterGroup, new Vector3(30.0f, 0f, -22.03f), 180f, arenaMaterials);

            // West Perimeter (X = -26.0, Z = -20..+20 step 4m -> exact 44m)
            for (int z = -20; z <= 20; z += 4)
            {
                PlaceArenaPiece(fbxWall, $"Wall_West_{z}", perimeterGroup, new Vector3(-26.0f, 0f, z), 90f, arenaMaterials);
            }

            // East Back Enclosure behind Breach Gates (X = +32.0, Z = -20..+20 step 4m) so zero sky gap shows behind gates
            for (int z = -20; z <= 20; z += 4)
            {
                PlaceArenaPiece(fbxWall, $"Wall_EastBack_{z}", perimeterGroup, new Vector3(32.0f, 0f, z), -90f, arenaMaterials);
            }

            // Clean neutral-daylight fill colors for covered/shaded tactical interiors, tunnels & alcoves
            Color daylightInteriorFill = ParseHex("#EEF5FC", new Color(0.933f, 0.961f, 0.988f, 1f));
            Color warmInteriorFill = ParseHex("#FFF3E0", new Color(1.0f, 0.953f, 0.878f, 1f));

            // East 3-Bay Breach Gate Wall (X = +25.7m)
            float[] gateZs = { 12.0f, 0.0f, -12.0f };
            for (int i = 0; i < gateZs.Length; i++)
            {
                float gz = gateZs[i];
                GameObject arch = PlaceArenaPiece(fbxGateArch, $"East_BreachGate_{i + 1}", perimeterGroup, new Vector3(25.7f, 0f, gz), -90f, arenaMaterials);
                // Subtle Mixed practical bounce inside the shaded East Breach Vestibule (occluded indirect GI in lightmaps)
                CreatePracticalPointLight(
                    $"EastVestibule_DaylightFill_{i + 1}",
                    lightingRoot.transform,
                    new Vector3(28.4f, 3.0f, gz),
                    daylightInteriorFill,
                    9.8f,
                    12.0f);
                // Frame arch sides with structural pillars
                PlaceArenaPiece(fbxPillar, $"EastGate_PillarN_{i + 1}", perimeterGroup, new Vector3(25.7f, 0f, gz + 2.95f), 0f, arenaMaterials);
                PlaceArenaPiece(fbxPillar, $"EastGate_PillarS_{i + 1}", perimeterGroup, new Vector3(25.7f, 0f, gz - 2.95f), 0f, arenaMaterials);
                _ = arch;
            }
            // East wall infill panels between & outside the 3 gate arches (3cm X-stagger prevents co-planar Z-fighting)
            PlaceArenaPiece(fbxWall, "Wall_East_Fill_20", perimeterGroup, new Vector3(25.83f, 0f, 20.0f), -90f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Wall_East_Fill_17", perimeterGroup, new Vector3(25.80f, 0f, 17.0f), -90f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Wall_East_Fill_7_1", perimeterGroup, new Vector3(25.83f, 0f, 7.1f), -90f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Wall_East_Fill_4_9", perimeterGroup, new Vector3(25.80f, 0f, 4.9f), -90f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Wall_East_Fill_N4_9", perimeterGroup, new Vector3(25.80f, 0f, -4.9f), -90f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Wall_East_Fill_N7_1", perimeterGroup, new Vector3(25.83f, 0f, -7.1f), -90f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Wall_East_Fill_N17", perimeterGroup, new Vector3(25.80f, 0f, -17.0f), -90f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Wall_East_Fill_N20", perimeterGroup, new Vector3(25.83f, 0f, -20.0f), -90f, arenaMaterials);

            // Corner & Structural Perimeter Pillars
            Vector3[] pillarPositions =
            {
                new Vector3(-26f, 0f, 22f), new Vector3(-26f, 0f, -22f),
                new Vector3(25.8f, 0f, 22f), new Vector3(25.8f, 0f, -22f),
                new Vector3(32f, 0f, 22f), new Vector3(32f, 0f, -22f),
                new Vector3(-14f, 0f, 22f), new Vector3(-2f, 0f, 22f), new Vector3(10f, 0f, 22f),
                new Vector3(-14f, 0f, -22f), new Vector3(-2f, 0f, -22f), new Vector3(10f, 0f, -22f),
                new Vector3(-26f, 0f, 10f), new Vector3(-26f, 0f, -10f)
            };
            for (int i = 0; i < pillarPositions.Length; i++)
            {
                PlaceArenaPiece(fbxPillar, $"Perimeter_Pillar_{i + 1:00}", perimeterGroup, pillarPositions[i], 0f, arenaMaterials);
            }

            // -----------------------------------------------------------------
            // C. West Staging Bay (X = -26..-16) with 3 Tactical Lane Exits
            // -----------------------------------------------------------------
            Transform stagingGroup = CreateGroup(envRoot.transform, "West_Staging_Bay");
            // North exit open Z = +12..+18, Center main exit open Z = -4..+4, South exit open Z = -18..-12
            PlaceArenaPiece(fbxWall, "Staging_Wall_N20", stagingGroup, new Vector3(-16.0f, 0f, 20.0f), 90f, arenaMaterials);
            PlaceArenaPiece(fbxPillar, "Staging_Pillar_N18", stagingGroup, new Vector3(-16.0f, 0f, 18.0f), 0f, arenaMaterials);
            PlaceArenaPiece(fbxPillar, "Staging_Pillar_N12", stagingGroup, new Vector3(-16.0f, 0f, 12.0f), 0f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Staging_Wall_N10", stagingGroup, new Vector3(-16.0f, 0f, 10.0f), 90f, arenaMaterials);
            PlaceArenaPiece(fbxWindow, "Staging_Window_N6", stagingGroup, new Vector3(-16.0f, 0f, 6.0f), 90f, arenaMaterials);
            PlaceArenaPiece(fbxPillar, "Staging_Pillar_N4", stagingGroup, new Vector3(-16.0f, 0f, 4.0f), 0f, arenaMaterials);
            PlaceArenaPiece(fbxPillar, "Staging_Pillar_S4", stagingGroup, new Vector3(-16.0f, 0f, -4.0f), 0f, arenaMaterials);
            PlaceArenaPiece(fbxWindow, "Staging_Window_S6", stagingGroup, new Vector3(-16.0f, 0f, -6.0f), 90f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Staging_Wall_S10", stagingGroup, new Vector3(-16.0f, 0f, -10.0f), 90f, arenaMaterials);
            PlaceArenaPiece(fbxPillar, "Staging_Pillar_S12", stagingGroup, new Vector3(-16.0f, 0f, -12.0f), 0f, arenaMaterials);
            PlaceArenaPiece(fbxPillar, "Staging_Pillar_S18", stagingGroup, new Vector3(-16.0f, 0f, -18.0f), 0f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "Staging_Wall_S20", stagingGroup, new Vector3(-16.0f, 0f, -20.0f), 90f, arenaMaterials);

            // Tactical spawn-safety baffles & cover alcoves shielding PlayerSpawnPoint (-20.5, 0, 0) and staging wings
            // from frame-1 crossfire through Staging_Window_N6/S6 while preserving clean 2.2m+ movement lanes & vault cover.
            PlaceArenaPiece(fbxWall, "SpawnBaffle_AlcoveWall_North", stagingGroup, new Vector3(-18.0f, 0f, +4.0f), 0f, arenaMaterials);
            PlaceArenaPiece(fbxWall, "SpawnBaffle_AlcoveWall_South", stagingGroup, new Vector3(-18.0f, 0f, -4.0f), 180f, arenaMaterials);
            PlaceArenaPiece(fbxJersey, "SpawnBaffle_CenterForward_Jersey", stagingGroup, new Vector3(-15.0f, 0f, 0.0f), 90f, arenaMaterials);
            PlaceArenaPiece(fbxJersey, "SpawnBaffle_NorthWing_Jersey", stagingGroup, new Vector3(-18.2f, 0f, +15.8f), 78f, arenaMaterials);
            PlaceArenaPiece(fbxJersey, "SpawnBaffle_SouthWing_Jersey", stagingGroup, new Vector3(-18.2f, 0f, -15.8f), -78f, arenaMaterials);

            // Staging Bay props & Armory Resupply Stations (West Staging + East Wall for continuous FFA access)
            GameObject resupplyInst = (GameObject)PrefabUtility.InstantiatePrefab(resupplyPrefab, propsRoot.transform);
            resupplyInst.name = "PF_ResupplyStation";
            resupplyInst.transform.position = new Vector3(-22.2f, 0f, 4.4f);
            resupplyInst.transform.rotation = Quaternion.Euler(0f, 138f, 0f);
            stats.ResupplyStationsPlaced++;

            GameObject resupplyEastInst = (GameObject)PrefabUtility.InstantiatePrefab(resupplyPrefab, propsRoot.transform);
            resupplyEastInst.name = "PF_ResupplyStation_East";
            resupplyEastInst.transform.position = new Vector3(24.0f, 0f, -6.0f);
            resupplyEastInst.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
            stats.ResupplyStationsPlaced++;

            PlaceArenaPiece(fbxCrates, "Staging_Crates_SW", stagingGroup, new Vector3(-23.2f, 0f, -5.2f), 18f, arenaMaterials);
            PlaceArenaPiece(fbxCrates, "Staging_Crates_NW", stagingGroup, new Vector3(-23.5f, 0f, 11.8f), -12f, arenaMaterials);
            // Subtle Mixed practical fill across West Staging Bay (baked multi-bounce GI preserves crisp shadow depth)
            CreatePracticalPointLight("Staging_DaylightFill_Center", lightingRoot.transform, new Vector3(-20.2f, 3.0f, 0.0f), daylightInteriorFill, 8.8f, 12.0f);
            CreatePracticalPointLight("Staging_DaylightFill_North", lightingRoot.transform, new Vector3(-19.5f, 2.9f, 8.5f), warmInteriorFill, 7.6f, 11.0f);
            CreatePracticalPointLight("Staging_DaylightFill_South", lightingRoot.transform, new Vector3(-19.5f, 2.9f, -8.5f), warmInteriorFill, 7.6f, 11.0f);

            // -----------------------------------------------------------------
            // D. Center Killbox Courtyard (Angled Containers, Jersey Barriers, Sandbags, Barrels, Floodlights)
            // -----------------------------------------------------------------
            Transform centerGroup = CreateGroup(envRoot.transform, "Center_Killbox_Courtyard");

            // Hero Angled Shipping Containers (Olive & Rust variants)
            PlaceArenaPiece(fbxContainer, "Container_CenterWest_Olive", centerGroup, new Vector3(-5.8f, 0f, 4.4f), 18f, arenaMaterials);
            GameObject rustCenterEast = PlaceArenaPiece(fbxContainer, "Container_CenterEast_Rust", centerGroup, new Vector3(6.8f, 0f, -3.6f), -20f, arenaMaterials);
            SwapMaterialByName(rustCenterEast, "M_OliveSteel", arenaMaterials["M_RustSteel"]);

            PlaceArenaPiece(fbxContainer, "Container_FarEast_Olive", centerGroup, new Vector3(15.6f, 0f, 5.4f), 78f, arenaMaterials);
            GameObject rustMidSouth = PlaceArenaPiece(fbxContainer, "Container_MidSouth_Rust", centerGroup, new Vector3(-1.2f, 0f, -9.6f), -7f, arenaMaterials);
            SwapMaterialByName(rustMidSouth, "M_OliveSteel", arenaMaterials["M_RustSteel"]);

            // 1.15m Concrete Jersey Barriers
            PlaceArenaPiece(fbxJersey, "JerseyBarrier_WestPush", centerGroup, new Vector3(-10.8f, 0f, -2.4f), 84f, arenaMaterials);
            PlaceArenaPiece(fbxJersey, "JerseyBarrier_CenterNorth", centerGroup, new Vector3(1.6f, 0f, 5.4f), 76f, arenaMaterials);
            PlaceArenaPiece(fbxJersey, "JerseyBarrier_CenterMid", centerGroup, new Vector3(0.4f, 0f, -1.4f), 96f, arenaMaterials);
            PlaceArenaPiece(fbxJersey, "JerseyBarrier_EastNorth", centerGroup, new Vector3(10.8f, 0f, 2.2f), 88f, arenaMaterials);
            PlaceArenaPiece(fbxJersey, "JerseyBarrier_EastSouth", centerGroup, new Vector3(13.6f, 0f, -6.4f), 72f, arenaMaterials);
            PlaceArenaPiece(fbxJersey, "JerseyBarrier_EastFunnel", centerGroup, new Vector3(19.6f, 0f, -0.4f), 90f, arenaMaterials);

            // Curved Sandbag Positions (concave defender side = local +Z; 1.12x bulk for rich silhouette)
            Vector3 sandbagScale = new Vector3(1.12f, 1.04f, 1.12f);
            PlaceArenaPiece(fbxSandbag, "Sandbag_WestOverlook", centerGroup, new Vector3(-12.0f, 0f, 4.2f), -78f, arenaMaterials).transform.localScale = sandbagScale;
            PlaceArenaPiece(fbxSandbag, "Sandbag_NorthMidNest", centerGroup, new Vector3(9.4f, 0f, 8.8f), 104f, arenaMaterials).transform.localScale = sandbagScale;
            PlaceArenaPiece(fbxSandbag, "Sandbag_EastCenterNest", centerGroup, new Vector3(17.8f, 0f, 1.9f), 86f, arenaMaterials).transform.localScale = sandbagScale;
            PlaceArenaPiece(fbxSandbag, "Sandbag_SouthEastNest", centerGroup, new Vector3(18.0f, 0f, -9.0f), 64f, arenaMaterials).transform.localScale = sandbagScale;

            // Foreground tactical crate & sandbag clusters for rich Title aerial composition & mid-courtyard micro-cover
            PlaceArenaPiece(fbxCrates, "Courtyard_Crates_WestSouth", centerGroup, new Vector3(-7.6f, 0f, -5.8f), 28f, arenaMaterials);
            PlaceArenaPiece(fbxCrates, "Courtyard_Crates_NorthCenter", centerGroup, new Vector3(4.4f, 0f, 10.8f), -22f, arenaMaterials);
            PlaceArenaPiece(fbxSandbag, "Sandbag_CenterSouthPush", centerGroup, new Vector3(-4.2f, 0f, -4.4f), -58f, arenaMaterials).transform.localScale = sandbagScale;

            // Stage 3 Killhouse Tactical Upgrade: pre-warmed DebrisPool + breachable wood walls, kickable doors,
            // breakable crates, and smoke fire extinguishers (NavMesh baked on Layer 10 Environment ONLY so paths flow through!)
            GameObject debrisPoolGo = new GameObject("TacOps_DebrisPool");
            debrisPoolGo.AddComponent<TacOpsDebrisPool>();

            Dictionary<string, GameObject> sharedBreachPf = TacOpsBreachHouseBuilder.EnsureSharedPrefabs();
            Transform breachGrp = CreateGroup(propsRoot.transform, "Destructibles_Breachables");
            if (sharedBreachPf != null)
            {
                if (sharedBreachPf.TryGetValue("SoftWall_Wood", out GameObject swWood) && swWood != null)
                {
                    (string name, Vector3 pos, float yaw)[] softWalls =
                    {
                        ("KH_Staging_NorthBreach_Wood", new Vector3(-16.0f, 0f, +16.5f), 90f),
                        ("KH_Staging_SouthBreach_Wood", new Vector3(-16.0f, 0f, -16.5f), 90f),
                        ("KH_NorthFlank_Breach_Wood",   new Vector3( -1.0f, 0f, +13.5f),  0f),
                        ("KH_SouthAlley_Breach_Wood",   new Vector3(+10.8f, 0f, -16.5f), 90f)
                    };
                    for (int i = 0; i < softWalls.Length; i++)
                    {
                        GameObject sw = (GameObject)PrefabUtility.InstantiatePrefab(swWood, breachGrp);
                        sw.name = softWalls[i].name;
                        sw.transform.position = softWalls[i].pos;
                        sw.transform.rotation = Quaternion.Euler(0f, softWalls[i].yaw, 0f);
                    }
                }

                if (sharedBreachPf.TryGetValue("Arch_DoorFrame", out GameObject doorFramePf)
                    && sharedBreachPf.TryGetValue("DestructibleDoor", out GameObject doorPf)
                    && doorFramePf != null && doorPf != null)
                {
                    (string name, Vector3 pos, float yaw)[] breachDoors =
                    {
                        ("KH_Staging_NorthDoor", new Vector3(-16.0f, 0f, +13.5f), 90f),
                        ("KH_Staging_SouthDoor", new Vector3(-16.0f, 0f, -13.5f), 90f)
                    };
                    for (int i = 0; i < breachDoors.Length; i++)
                    {
                        GameObject fr = (GameObject)PrefabUtility.InstantiatePrefab(doorFramePf, stagingGroup);
                        fr.name = $"{breachDoors[i].name}_Frame";
                        fr.transform.position = breachDoors[i].pos;
                        fr.transform.rotation = Quaternion.Euler(0f, breachDoors[i].yaw, 0f);

                        GameObject dr = (GameObject)PrefabUtility.InstantiatePrefab(doorPf, breachGrp);
                        dr.name = breachDoors[i].name;
                        dr.transform.position = breachDoors[i].pos;
                        dr.transform.rotation = Quaternion.Euler(0f, breachDoors[i].yaw, 0f);
                    }
                }

                if (sharedBreachPf.TryGetValue("WoodCrate", out GameObject cratePf) && cratePf != null)
                {
                    (Vector3 pos, float yaw)[] khCrates =
                    {
                        (new Vector3(-11.2f, 0.02f, +8.4f),  15f),
                        (new Vector3(-11.0f, 0.02f, -9.2f), -18f),
                        (new Vector3( +2.2f, 0.02f, +8.8f),  24f),
                        (new Vector3( +6.8f, 0.02f, +4.2f), -12f),
                        (new Vector3(+14.2f, 0.02f, -1.6f),  30f),
                        (new Vector3(+11.8f, 0.02f, +11.6f), -22f)
                    };
                    for (int i = 0; i < khCrates.Length; i++)
                    {
                        GameObject c = (GameObject)PrefabUtility.InstantiatePrefab(cratePf, breachGrp);
                        c.name = $"PF_KH_WoodCrate_{i + 1:00}";
                        c.transform.position = khCrates[i].pos;
                        c.transform.rotation = Quaternion.Euler(0f, khCrates[i].yaw, 0f);
                    }
                }

                if (sharedBreachPf.TryGetValue("FireExtinguisher", out GameObject extPf) && extPf != null)
                {
                    Vector3[] khExts =
                    {
                        new Vector3(-14.6f, 0.02f, +3.4f),
                        new Vector3( +5.6f, 0.02f, -5.8f),
                        new Vector3(+16.6f, 0.02f, +8.2f)
                    };
                    for (int i = 0; i < khExts.Length; i++)
                    {
                        GameObject e = (GameObject)PrefabUtility.InstantiatePrefab(extPf, breachGrp);
                        e.name = $"PF_KH_FireExtinguisher_{i + 1:00}";
                        e.transform.position = khExts[i];
                        e.transform.rotation = Quaternion.Euler(0f, i * 45f, 0f);
                    }
                }
            }

            // 5 Strategic Explosive Barrels (including Center chain-reaction pair!)
            Vector3[] barrelPositions =
            {
                new Vector3(1.4f, 0f, 0.8f),    // Center Killbox Barrel A (chains with B!)
                new Vector3(3.1f, 0f, 2.1f),    // Center Killbox Barrel B (2.1m away for chain blast!)
                new Vector3(9.1f, 0f, -1.5f),   // Center-East Rust Container flank
                new Vector3(17.4f, 0f, 4.5f),   // East Breach Funnel
                new Vector3(8.2f, 0f, -15.2f)   // South CQB Flank Alley choke
            };
            for (int i = 0; i < barrelPositions.Length; i++)
            {
                GameObject barrel = (GameObject)PrefabUtility.InstantiatePrefab(barrelPrefab, propsRoot.transform);
                barrel.name = $"PF_ExplosiveBarrel_{i + 1:00}";
                barrel.transform.position = barrelPositions[i];
                barrel.transform.rotation = Quaternion.Euler(0f, i * 67f, 0f);
                stats.ExplosiveBarrelsPlaced++;
            }

            // 4 Courtyard Floodlight Towers rebalanced to low daytime standby (subtle warm accent, sun owns crisp primary shadows)
            (string name, Vector3 pos, float yaw)[] towerSpecs =
            {
                ("FloodlightTower_NW", new Vector3(-14.2f, 0f, 19.6f), 140f),
                ("FloodlightTower_SW", new Vector3(-14.2f, 0f, -19.6f), 42f),
                ("FloodlightTower_NE", new Vector3(22.2f, 0f, 19.6f), -134f),
                ("FloodlightTower_SE", new Vector3(22.2f, 0f, -19.6f), -44f)
            };
            foreach (var t in towerSpecs)
            {
                GameObject tower = PlaceArenaPiece(fbxFloodlight, t.name, centerGroup, t.pos, t.yaw, arenaMaterials);
                GameObject spotGo = new GameObject("AmberFloodSpot");
                spotGo.transform.SetParent(tower.transform, false);
                spotGo.transform.localPosition = new Vector3(0f, 6.22f, 0.35f);
                spotGo.transform.localRotation = Quaternion.Euler(33f, 0f, 0f);

                Light spot = spotGo.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.lightmapBakeType = LightmapBakeType.Baked;
                spot.color = TacOpsPalette.FloodlightAmber;
                spot.intensity = 14f;
                spot.bounceIntensity = 1.15f;
                spot.range = 28f;
                spot.spotAngle = 84f;
                spot.innerSpotAngle = 42f;
                spot.shadows = LightShadows.None;

                stats.FloodlightTowersPlaced++;
            }

            // Gentle Mixed bounce accents between angled shipping containers (real skybox SH + 3-bounce GI carry shadow fill)
            CreatePracticalPointLight("Killbox_ContainerBounce_West", lightingRoot.transform, new Vector3(-2.5f, 3.4f, 1.0f), daylightInteriorFill, 4.8f, 10.5f);
            CreatePracticalPointLight("Killbox_ContainerBounce_East", lightingRoot.transform, new Vector3(10.5f, 3.4f, 0.5f), warmInteriorFill, 4.8f, 10.5f);

            // -----------------------------------------------------------------
            // E. North 3.2m Elevated Steel Catwalk (3 connected 4m platforms + dual snapped stairs + NavMeshLinks)
            // -----------------------------------------------------------------
            Transform northGroup = CreateGroup(envRoot.transform, "North_Elevated_Catwalk");
            float catwalkZ = 17.4f;
            float[] catwalkXs = { -4.0f, 0.0f, 4.0f };
            for (int i = 0; i < catwalkXs.Length; i++)
            {
                GameObject plat = PlaceArenaPiece(fbxCatwalk, $"SteelCatwalk_Platform_{i + 1}", northGroup, new Vector3(catwalkXs[i], 0f, catwalkZ), 0f, arenaMaterials);
                // Verified live bounds: Guardrail_East sits on local -X (-1.96), Guardrail_West sits on local +X (+1.96).
                // Disable both -X and +X guardrails on all 3 platforms so platforms chain seamlessly AND open directly onto West & East stairs!
                DisableChildByName(plat, "Guardrail_East");
                DisableChildByName(plat, "Guardrail_West");
            }

            // West Stairs: climbs East from X=-10.4 (Y=0) to X=-6.0 (Y=3.20) flush with West Platform's -X edge
            GameObject westStairs = PlaceArenaPiece(fbxStairs, "SteelCatwalk_Stairs_West", northGroup, new Vector3(-8.20f, 0f, catwalkZ), -90f, arenaMaterials, addMeshColliders: false);
            AddSmoothStairRampCollider(westStairs);

            // East Stairs: climbs West from X=+10.4 (Y=0) to X=+6.0 (Y=3.20) flush with East Platform's +X edge
            GameObject eastStairs = PlaceArenaPiece(fbxStairs, "SteelCatwalk_Stairs_East", northGroup, new Vector3(8.20f, 0f, catwalkZ), 90f, arenaMaterials, addMeshColliders: false);
            AddSmoothStairRampCollider(eastStairs);

            // NavMeshLinks bridging floor <-> 3.2m catwalk cleanly on both ends
            CreateCatwalkNavMeshLink("Catwalk_NavMeshLink_West", tacticalRoot.transform, new Vector3(-10.8f, 0f, catwalkZ), new Vector3(-5.2f, 3.20f, catwalkZ));
            CreateCatwalkNavMeshLink("Catwalk_NavMeshLink_East", tacticalRoot.transform, new Vector3(10.8f, 0f, catwalkZ), new Vector3(5.2f, 3.20f, catwalkZ));

            // North lane ground cover + crisp neutral-daylight fill under the catwalk deck & both steel staircases
            PlaceArenaPiece(fbxCrates, "NorthLane_Crates_West", northGroup, new Vector3(-6.2f, 0f, 11.4f), -16f, arenaMaterials);
            PlaceArenaPiece(fbxJersey, "NorthLane_Barrier_East", northGroup, new Vector3(14.5f, 0f, 14.2f), 82f, arenaMaterials);
            CreatePracticalPointLight("NorthCatwalk_UnderDaylightFill", lightingRoot.transform, new Vector3(0.0f, 2.35f, catwalkZ), daylightInteriorFill, 9.8f, 12.0f);
            CreatePracticalPointLight("NorthCatwalk_UnderFill_West", lightingRoot.transform, new Vector3(-6.5f, 2.35f, catwalkZ), warmInteriorFill, 7.6f, 11.0f);
            CreatePracticalPointLight("NorthCatwalk_UnderFill_East", lightingRoot.transform, new Vector3(+6.5f, 2.35f, catwalkZ), warmInteriorFill, 7.6f, 11.0f);

            // -----------------------------------------------------------------
            // F. South CQB Flank Alley (Pass-Through Container + Crate Stacks + Cover)
            // -----------------------------------------------------------------
            Transform southGroup = CreateGroup(envRoot.transform, "South_CQB_Flank_Alley");
            PlaceArenaPiece(fbxPassThrough, "Container_SouthPassThrough", southGroup, new Vector3(-2.4f, 0f, -16.2f), 0f, arenaMaterials);
            CreatePracticalPointLight("SouthTunnel_DaylightFill", lightingRoot.transform, new Vector3(-2.4f, 1.95f, -16.2f), warmInteriorFill, 12.0f, 10.5f);
            CreatePracticalPointLight("SouthAlley_DaylightFill_West", lightingRoot.transform, new Vector3(-10.0f, 2.8f, -16.0f), daylightInteriorFill, 5.2f, 10.5f);
            CreatePracticalPointLight("SouthAlley_DaylightFill_East", lightingRoot.transform, new Vector3(+9.5f, 2.8f, -16.0f), daylightInteriorFill, 5.2f, 10.5f);

            PlaceArenaPiece(fbxCrates, "SouthAlley_Crates_West", southGroup, new Vector3(-11.4f, 0f, -15.4f), 20f, arenaMaterials);
            PlaceArenaPiece(fbxCrates, "SouthAlley_Crates_MidEast", southGroup, new Vector3(4.8f, 0f, -17.8f), -14f, arenaMaterials);
            PlaceArenaPiece(fbxCrates, "SouthAlley_Crates_East", southGroup, new Vector3(12.2f, 0f, -13.6f), 26f, arenaMaterials);
            PlaceArenaPiece(fbxJersey, "SouthAlley_Barrier_East", southGroup, new Vector3(15.2f, 0f, -16.6f), 86f, arenaMaterials);

            // -----------------------------------------------------------------
            // G. URP DecalProjector Tactical Stencils & Scorch Marks
            // -----------------------------------------------------------------
            Transform decalsGroup = CreateGroup(envRoot.transform, "Tactical_Decals");
            PlaceFloorDecal("Decal_LaneA_West", decalsGroup, new Vector3(-11.2f, 0.08f, 13.8f), 90f, new Vector3(2.4f, 2.4f, 0.5f), decalMaterials["Decal_TacticalLaneStencil_A"]);
            PlaceFloorDecal("Decal_LaneB_West", decalsGroup, new Vector3(-11.5f, 0.08f, -13.0f), 90f, new Vector3(2.4f, 2.4f, 0.5f), decalMaterials["Decal_TacticalLaneStencil_B"]);
            PlaceFloorDecal("Decal_LaneA_East", decalsGroup, new Vector3(20.6f, 0.08f, 12.0f), -90f, new Vector3(2.4f, 2.4f, 0.5f), decalMaterials["Decal_TacticalLaneStencil_A"]);
            PlaceFloorDecal("Decal_LaneB_East", decalsGroup, new Vector3(20.6f, 0.08f, -12.0f), -90f, new Vector3(2.4f, 2.4f, 0.5f), decalMaterials["Decal_TacticalLaneStencil_B"]);
            PlaceFloorDecal("Decal_CourtyardScorch_1", decalsGroup, new Vector3(-1.8f, 0.08f, 0.4f), 22f, new Vector3(3.4f, 3.4f, 0.5f), decalMaterials["Decal_ScorchMark"]);
            PlaceFloorDecal("Decal_CourtyardScorch_2", decalsGroup, new Vector3(11.4f, 0.08f, -2.2f), 115f, new Vector3(3.0f, 3.0f, 0.5f), decalMaterials["Decal_ScorchMark"]);

            // -----------------------------------------------------------------
            // G2. Phase 17 Subtle Distant Skyline & 2 Outer-Apron Waist-High Vault Hesco Barriers
            //     (Preserves classic Killhouse sightlines, all spawns, and all 3 ReflectionProbes!)
            // -----------------------------------------------------------------
            if (HarborDepotMaterialLibrary.HasManifest())
            {
                Dictionary<string, Material> hdMats = HarborDepotMaterialLibrary.ReloadFreshMaterials();
                Transform vaultApronGrp = CreateGroup(envRoot.transform, "OuterApron_Vault_Barriers");
                HarborDepotMaterialLibrary.PlaceHdHescoBarrier("Killhouse_Hesco_WestStagingSouth", vaultApronGrp, new Vector3(-20.8f, 0f, -10.4f), 6f, hdMats);
                HarborDepotMaterialLibrary.PlaceHdHescoBarrier("Killhouse_Hesco_NorthEastApron", vaultApronGrp, new Vector3(+16.2f, 0f, +19.0f), 86f, hdMats);

                GameObject skylineRoot = new GameObject("Killhouse_Distant_Skyline_L0");
                skylineRoot.layer = TacOpsLayers.Default;
                (string name, Vector3 pos, float yaw)[] khCranes =
                {
                    ("KH_Skyline_Crane_NE", new Vector3(+62f, 0f, +64f), -18f),
                    ("KH_Skyline_Crane_NW", new Vector3(-56f, 0f, +68f), +14f)
                };
                (string name, Vector3 pos, float yaw)[] khWarehouses =
                {
                    ("KH_Skyline_Warehouse_NW", new Vector3(-74f, 0f, +36f),  82f),
                    ("KH_Skyline_Warehouse_SW", new Vector3(-76f, 0f, -34f),  96f),
                    ("KH_Skyline_Warehouse_SE", new Vector3(+80f, 0f, -32f), -84f),
                    ("KH_Skyline_Warehouse_NE", new Vector3(+82f, 0f, +28f), -92f)
                };
                (string name, Vector3 pos, float yaw)[] khSilos =
                {
                    ("KH_Skyline_Silo_SouthW", new Vector3(-36f, 0f, -68f), +22f),
                    ("KH_Skyline_Silo_EastN",  new Vector3(+76f, 0f, +58f), -30f)
                };
                HarborDepotMaterialLibrary.PlaceExteriorSkylineRing(
                    skylineRoot.transform, hdMats, includeHarborWater: false, cranes: khCranes, warehouses: khWarehouses, silos: khSilos, apronY: -0.26f, compoundHalfX: 32f, compoundHalfZ: 22f);
            }

            // -----------------------------------------------------------------
            // H. Crisp Daylight Lighting, Mist, ACES Volume, Reflection & Light Probes
            // -----------------------------------------------------------------
            ConfigureLightingAndAtmosphere(lightingRoot.transform, skyboxMat);

            // -----------------------------------------------------------------
            // I. Player Spawn, Player Prefab Instance, Title Orbit Camera
            // -----------------------------------------------------------------
            GameObject playerSpawnGo = new GameObject("PlayerSpawnPoint");
            playerSpawnGo.transform.SetParent(tacticalRoot.transform, false);
            playerSpawnGo.transform.position = new Vector3(-20.5f, 0f, 0f);
            playerSpawnGo.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

            GameObject playerInstance = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerInstance.name = "TacOps_Player";
            playerInstance.transform.SetPositionAndRotation(playerSpawnGo.transform.position, playerSpawnGo.transform.rotation);

            Camera mainCamera = FindDeepChild(playerInstance.transform, "MainCamera").GetComponent<Camera>();
            Camera viewmodelCamera = FindDeepChild(playerInstance.transform, "ViewmodelCamera").GetComponent<Camera>();
            Camera uiCamera = FindDeepChild(playerInstance.transform, "UICamera").GetComponent<Camera>();
            Transform cameraEffectsHolder = FindDeepChild(playerInstance.transform, "CameraEffectsHolder");
            CinemachineBrain mainCameraBrain = mainCamera.GetComponent<CinemachineBrain>();

            // Re-verify 3-camera URP stack, 720m far clip (distant mountain ring) & Post-Processing on scene instance
            mainCamera.farClipPlane = HarborDepotMaterialLibrary.DefaultCameraFarClip;
            UniversalAdditionalCameraData mainUacd = mainCamera.GetUniversalAdditionalCameraData();
            mainUacd.renderPostProcessing = true;
            mainUacd.cameraStack.Clear();
            mainUacd.cameraStack.Add(viewmodelCamera);
            mainUacd.cameraStack.Add(uiCamera);

            if (mainCamera.GetComponent<TacOpsAudioLimiter>() == null)
            {
                mainCamera.gameObject.AddComponent<TacOpsAudioLimiter>();
            }

            // Title Orbit Camera + OrbitCenterPoint (elevated 3/4 establishing vista overlooking lit Killhouse)
            GameObject orbitCenterGo = new GameObject("OrbitCenterPoint");
            orbitCenterGo.transform.SetParent(tacticalRoot.transform, false);
            orbitCenterGo.transform.position = new Vector3(2.0f, 1.8f, 0.0f);

            GameObject orbitCamGo = new GameObject("TitleOrbitCam");
            orbitCamGo.transform.SetParent(tacticalRoot.transform, false);
            float startRad = 28f * Mathf.Deg2Rad;
            orbitCamGo.transform.position = orbitCenterGo.transform.position + new Vector3(Mathf.Cos(startRad) * 21.5f, 9.5f, Mathf.Sin(startRad) * 21.5f);
            orbitCamGo.transform.LookAt(orbitCenterGo.transform.position + Vector3.up * 0.8f, Vector3.up);
            CinemachineCamera titleOrbitCam = orbitCamGo.AddComponent<CinemachineCamera>();
            LensSettings orbitLens = titleOrbitCam.Lens;
            orbitLens.FieldOfView = 58f;
            orbitLens.NearClipPlane = 0.1f;
            orbitLens.FarClipPlane = HarborDepotMaterialLibrary.DefaultCameraFarClip;
            titleOrbitCam.Lens = orbitLens;
            titleOrbitCam.Priority = 20;

            // -----------------------------------------------------------------
            // J. 24 Tactical Cover Points + 5 Enemy Spawn Points
            // -----------------------------------------------------------------
            List<TacOpsCoverPoint> coverPoints = PlaceTacticalCoverPoints(tacticalRoot.transform, stats);
            CreateEnemySpawns(tacticalRoot.transform, out Transform[] primarySpawns, out Transform[] flankSpawns, stats);

            // -----------------------------------------------------------------
            // K. UI Hierarchy & Core Managers (WorldDamagePopup, Audio, VFX, Squad, Wave, ArmoryShop, GameLoop)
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

            // Audio Manager (base library + all 30 BreachHouse/M870/Death/Respawn WAV clips!)
            GameObject audioGo = new GameObject("TacOps_AudioManager");
            audioGo.transform.SetParent(managersRoot.transform, false);
            TacOpsAudioManager audioMgr = audioGo.AddComponent<TacOpsAudioManager>();
            SerializedObject audioSo = new SerializedObject(audioMgr);
            audioSo.FindProperty("library").objectReferenceValue = audioLibrary;
            audioSo.ApplyModifiedPropertiesWithoutUndo();
            stats.BreachAudioClipsBound = BindBreachAudioClips(audioMgr, out stats.BreachAudioClipsNull);

            // VFX Manager (wired with real URP Decal materials from Arena/Decals/)
            GameObject vfxGo = new GameObject("TacOps_VfxManager");
            vfxGo.transform.SetParent(managersRoot.transform, false);
            TacOpsVfxManager vfxMgr = vfxGo.AddComponent<TacOpsVfxManager>();
            vfxMgr.SetDecalMaterials(
                decalMaterials["Decal_BulletConcrete"],
                decalMaterials["Decal_BulletMetal"],
                decalMaterials["Decal_ScorchMark"]);
            EditorUtility.SetDirty(vfxMgr);

            // Squad Coordinator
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

            // Runtime enemy container
            GameObject enemyContainerGo = new GameObject("Enemies_Runtime");
            enemyContainerGo.transform.SetParent(managersRoot.transform, false);

            // Wave Director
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

            // Game Loop (Single authoritative GameState owner) + Armory Shop
            GameObject loopGo = new GameObject("TacOps_GameLoop");
            loopGo.transform.SetParent(managersRoot.transform, false);
            TacOpsArmoryShop armoryShop = loopGo.AddComponent<TacOpsArmoryShop>();
            stats.ArmoryShopWired = armoryShop != null;
            TacOpsGameLoop gameLoop = loopGo.AddComponent<TacOpsGameLoop>();
            InputActionAsset inputActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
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
            EditorUtility.SetDirty(gameLoop);

            // -----------------------------------------------------------------
            // L. Bake & Persist NavMesh via Unity.AI.Navigation.NavMeshSurface
            // -----------------------------------------------------------------
            TacOpsStairGeometry.FitScene();
            BakeAndVerifyNavMesh(tacticalRoot.transform, playerSpawnGo.transform, primarySpawns, flankSpawns, coverPoints, stats);

            // -----------------------------------------------------------------
            // M. Scene Integrity Self-Audit & Save
            // -----------------------------------------------------------------
            AuditSceneIntegrity(scene, stats);

            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            if (!saved)
            {
                throw new InvalidOperationException($"Failed to save scene at {ScenePath}");
            }
        }

        private static GameObject PlaceArenaPiece(
            GameObject fbx,
            string name,
            Transform parent,
            Vector3 position,
            float yawDegrees,
            Dictionary<string, Material> arenaMaterials,
            bool addMeshColliders = true)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(fbx, parent);
            go.name = name;
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            go.transform.localScale = Vector3.one;

            ApplyMaterialsByName(go, arenaMaterials);
            TacOpsLayers.SetLayerRecursively(go, TacOpsLayers.Environment);

            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.isStatic = true;
            }

            if (addMeshColliders)
            {
                foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    if (mf.GetComponent<Collider>() == null)
                    {
                        MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        mc.convex = false;
                    }
                }
            }

            return go;
        }

        private static void AddSmoothStairRampCollider(GameObject stairsRoot)
        {
            // Smooth inclined BoxCollider matching SteelCatwalk_Stairs tread slope (3.20m rise over 4.40m run = 36.03 deg)
            // Gives butter-smooth FPS CharacterController climbing and crisp NavMesh generation!
            GameObject ramp = new GameObject("Stairs_WalkableRampCollider");
            ramp.layer = TacOpsLayers.Environment;
            ramp.isStatic = true;
            ramp.transform.SetParent(stairsRoot.transform, false);
            ramp.transform.localPosition = new Vector3(0f, 1.50f, 0f);
            // Local stairs climb from Z=+2.20 (Y=0) to Z=-2.20 (Y=3.20) -> tilt +36.03 deg around local X
            ramp.transform.localRotation = Quaternion.Euler(36.027f, 0f, 0f);

            BoxCollider box = ramp.AddComponent<BoxCollider>();
            box.size = new Vector3(1.52f, 0.22f, 5.46f);

            // Top flush landing pad bridging stair lip to catwalk deck at Y=3.20m
            GameObject topLip = new GameObject("Stairs_TopLandingLip");
            topLip.layer = TacOpsLayers.Environment;
            topLip.isStatic = true;
            topLip.transform.SetParent(stairsRoot.transform, false);
            topLip.transform.localPosition = new Vector3(0f, 3.10f, -2.18f);
            BoxCollider lipBox = topLip.AddComponent<BoxCollider>();
            lipBox.size = new Vector3(1.56f, 0.20f, 0.45f);

            // Side handrail containment colliders (left & right along the stairs)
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

        private static void PlaceFloorDecal(string name, Transform parent, Vector3 pos, float yawDeg, Vector3 size, Material decalMat)
        {
            GameObject go = new GameObject(name);
            go.layer = TacOpsLayers.Environment;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(90f, yawDeg, 0f);

            DecalProjector proj = go.AddComponent<DecalProjector>();
            proj.material = decalMat;
            proj.size = size;
            proj.pivot = new Vector3(0f, 0f, size.z * 0.5f);
            proj.fadeFactor = 0.88f;
            proj.drawDistance = 65f;
        }

        private static void ConfigureLightingAndAtmosphere(Transform lightingRoot, Material skyboxMat)
        {
            // Authentic HDRI Skybox Spherical-Harmonics Ambient (warm sunlit faces vs cool azure sky-filled shadows)
            RenderSettings.skybox = skyboxMat;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = TacOpsLightingOverhaulV14.AmbientIntensity;
            RenderSettings.subtractiveShadowColor = ParseHex(TacOpsLightingOverhaulV14.SubtractiveShadowHex, new Color(0.353f, 0.439f, 0.565f, 1f));
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = TacOpsLightingOverhaulV14.ReflectionIntensity;

            // ExponentialSquared Rayleigh aerial perspective: <2% haze at 50m, 4.3% at 75m, ~55% across 320m coastal ridge
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = ParseHex(TacOpsLightingOverhaulV14.HorizonFogHex, new Color(0.753f, 0.796f, 0.878f, 1f));
            RenderSettings.fogDensity = TacOpsLightingOverhaulV14.HorizonFogDensity;

            // Physical Mixed Directional Key Sun aligned to exact 0.0 deg HDRI skybox sun disc (47.74 pitch, 40.32 yaw)
            // Unphysical shadowless opposite-angle DirectionalFillLight_SkyBounce intentionally removed; real GPU GI + sky SH fill shade.
            GameObject keyGo = new GameObject("DirectionalKeyLight_DaySun");
            keyGo.transform.SetParent(lightingRoot, false);
            keyGo.transform.position = new Vector3(0f, 22f, 0f);
            keyGo.transform.rotation = Quaternion.Euler(TacOpsLightingOverhaulV14.SunPitchDeg, TacOpsLightingOverhaulV14.SunYawDeg, 0f);
            Light keyLight = keyGo.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.lightmapBakeType = LightmapBakeType.Mixed;
            keyLight.color = ParseHex(TacOpsLightingOverhaulV14.SunColorHex, new Color(1.0f, 0.933f, 0.831f, 1f));
            keyLight.intensity = TacOpsLightingOverhaulV14.SunIntensity;
            keyLight.bounceIntensity = TacOpsLightingOverhaulV14.SunBounceIntensity;
            keyLight.shadows = LightShadows.Soft;
            keyLight.shadowStrength = TacOpsLightingOverhaulV14.SunShadowStrength;
            keyLight.shadowBias = TacOpsLightingOverhaulV14.SunShadowBias;
            keyLight.shadowNormalBias = TacOpsLightingOverhaulV14.SunShadowNormalBias;
            RenderSettings.sun = keyLight;

            // Global Daylight ACES Post-Processing Volume (updated deterministically in TacOps_VolumeProfile.asset)
            VolumeProfile profile = ConfigureDaylightVolumeProfile();
            GameObject volGo = new GameObject("GlobalPostProcessVolume");
            volGo.layer = TacOpsLayers.Default;
            volGo.transform.SetParent(lightingRoot, false);
            Volume volume = volGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.weight = 1f;
            volume.sharedProfile = profile;

            // Refresh Unity environment skybox/ambient cubemap BEFORE baking our 3 HDR Box-Projected ReflectionProbes
            DynamicGI.UpdateEnvironment();

            // 3 Box-Projected ReflectionProbes baked directly under the bright daytime sky & bounce lighting
            (string name, Vector3 pos, Vector3 size)[] probeSpecs =
            {
                ("ReflectionProbe_WestStaging", new Vector3(-20.5f, 2.6f, 0f), new Vector3(14f, 7.5f, 44f)),
                ("ReflectionProbe_CenterKillbox", new Vector3(2.5f, 3.2f, 0f), new Vector3(34f, 10.5f, 36f)),
                ("ReflectionProbe_EastBreach", new Vector3(20.5f, 2.8f, 0f), new Vector3(22f, 9.0f, 44f))
            };
            foreach (var p in probeSpecs)
            {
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

            // LightProbeGroup grid covering ground, eye/weapon height, and 3.2m North Catwalk
            GameObject lpGo = new GameObject("Killhouse_LightProbeGroup");
            lpGo.transform.SetParent(lightingRoot, false);
            LightProbeGroup lpg = lpGo.AddComponent<LightProbeGroup>();
            var probes = new List<Vector3>(200);
            float[] ys = { 0.65f, 2.25f, 4.40f };
            for (int yi = 0; yi < ys.Length; yi++)
            {
                for (float x = -24f; x <= 26f; x += 6.25f)
                {
                    for (float z = -20f; z <= 20f; z += 6.66f)
                    {
                        probes.Add(new Vector3(x, ys[yi], z));
                    }
                }
            }
            lpg.probePositions = probes.ToArray();
        }

        public static VolumeProfile ConfigureDaylightVolumeProfile()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }

            Tonemapping tonemapping = GetOrAddVolumeOverride<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);
            EditorUtility.SetDirty(tonemapping);

            Bloom bloom = GetOrAddVolumeOverride<Bloom>(profile);
            bloom.threshold.Override(1.55f);
            bloom.intensity.Override(0.13f);
            bloom.scatter.Override(0.48f);
            EditorUtility.SetDirty(bloom);

            ColorAdjustments colorAdj = GetOrAddVolumeOverride<ColorAdjustments>(profile);
            colorAdj.contrast.Override(4f);
            colorAdj.saturation.Override(-12f);
            colorAdj.postExposure.Override(-0.02f);
            EditorUtility.SetDirty(colorAdj);

            Vignette vignette = GetOrAddVolumeOverride<Vignette>(profile);
            vignette.intensity.Override(0.06f);
            vignette.smoothness.Override(0.55f);
            vignette.color.Override(ParseHex("#121822", TacOpsPalette.ShadowSlate));
            EditorUtility.SetDirty(vignette);

            FilmGrain filmGrain = GetOrAddVolumeOverride<FilmGrain>(profile);
            filmGrain.type.Override(FilmGrainLookup.Thin1);
            filmGrain.intensity.Override(0f);
            filmGrain.active = false;
            EditorUtility.SetDirty(filmGrain);

            WhiteBalance whiteBalance = GetOrAddVolumeOverride<WhiteBalance>(profile);
            whiteBalance.temperature.Override(7f);
            whiteBalance.tint.Override(0f);
            EditorUtility.SetDirty(whiteBalance);

            // Calm, grounded tactical palette: tame harsh blue-channel saturation and sunlit concrete glare for long-session eye comfort
            ShadowsMidtonesHighlights smh = GetOrAddVolumeOverride<ShadowsMidtonesHighlights>(profile);
            smh.shadows.Override(new Vector4(0.98f, 0.99f, 1.015f, 0.09f));
            smh.midtones.Override(new Vector4(1.00f, 1.00f, 1.00f, 0.01f));
            smh.highlights.Override(new Vector4(1.01f, 1.00f, 0.98f, -0.07f));
            smh.shadowsStart.Override(0.00f);
            smh.shadowsEnd.Override(0.35f);
            smh.highlightsStart.Override(0.55f);
            smh.highlightsEnd.Override(1.00f);
            EditorUtility.SetDirty(smh);

            // Anchored true black point (lift.w = 0 strictly — zero milky grey pedestal!) with neutral calm balance
            LiftGammaGain lgg = GetOrAddVolumeOverride<LiftGammaGain>(profile);
            lgg.lift.Override(new Vector4(1.00f, 1.00f, 1.00f, 0.00f));
            lgg.gamma.Override(new Vector4(1.00f, 1.00f, 1.00f, 0.01f));
            lgg.gain.Override(new Vector4(1.00f, 1.00f, 0.99f, 0.00f));
            EditorUtility.SetDirty(lgg);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static T GetOrAddVolumeOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T component) || component == null)
            {
                component = profile.Add<T>(overrides: true);
                component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(component, profile);
            }
            component.active = true;
            return component;
        }

        private static Light CreatePracticalPointLight(string name, Transform parent, Vector3 pos, Color color, float intensity, float range)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.lightmapBakeType = LightmapBakeType.Baked;
            l.color = color;
            l.intensity = intensity;
            l.bounceIntensity = 1.80f;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        private static List<TacOpsCoverPoint> PlaceTacticalCoverPoints(Transform parent, BuildStats stats)
        {
            Transform group = CreateGroup(parent, "CoverPoints");
            var list = new List<TacOpsCoverPoint>(26);

            // (name, worldPos, forwardAimDir toward barrier/west threat, coverType, isFlank)
            (string name, Vector3 pos, Vector3 facing, CoverType type, bool flank)[] nodes =
            {
                // Center Killbox Barriers & Sandbags (oriented West toward player staging/push)
                ("CP_CenterNorth_Barrier",    new Vector3(2.8f,  0f,  5.1f),  new Vector3(-1f, 0f,  0.2f), CoverType.Crouch,   false),
                ("CP_CenterMid_Barrier",      new Vector3(1.7f,  0f, -1.5f),  new Vector3(-1f, 0f, -0.1f), CoverType.Crouch,   false),
                ("CP_EastNorth_Barrier",      new Vector3(12.1f, 0f,  2.2f),  new Vector3(-1f, 0f,  0.0f), CoverType.Crouch,   false),
                ("CP_EastSouth_Barrier",      new Vector3(14.9f, 0f, -6.7f),  new Vector3(-1f, 0f,  0.3f), CoverType.Crouch,   false),
                ("CP_EastFunnel_Barrier",     new Vector3(20.9f, 0f, -0.4f),  new Vector3(-1f, 0f,  0.0f), CoverType.Crouch,   false),
                ("CP_NorthMid_Sandbag",       new Vector3(10.6f, 0f,  9.1f),  new Vector3(-1f, 0f, -0.25f),CoverType.Crouch,   false),
                ("CP_EastCenter_Sandbag",     new Vector3(19.0f, 0f,  1.9f),  new Vector3(-1f, 0f,  0.0f), CoverType.Crouch,   false),
                ("CP_SouthEast_Sandbag",      new Vector3(19.2f, 0f, -9.5f),  new Vector3(-0.9f, 0f, 0.4f),CoverType.Crouch,   false),
                ("CP_WestPush_Barrier_East",  new Vector3(-9.5f, 0f, -2.5f),  new Vector3(-1f, 0f,  0.1f), CoverType.Crouch,   false),

                // Hero Shipping Container Standing Corners (peek left/right around steel corners)
                ("CP_ContainerCW_EastEdge",   new Vector3(-2.0f, 0f,  4.8f),  new Vector3(-1f, 0f, -0.2f), CoverType.Standing, false),
                ("CP_ContainerCW_NorthEdge",  new Vector3(-4.2f, 0f,  7.2f),  new Vector3(-0.8f, 0f,-0.6f),CoverType.Standing, true),
                ("CP_ContainerCE_EastEdge",   new Vector3(10.5f, 0f, -4.6f),  new Vector3(-1f, 0f,  0.2f), CoverType.Standing, false),
                ("CP_ContainerCE_NorthEdge",  new Vector3(6.2f,  0f, -0.6f),  new Vector3(-0.9f, 0f,-0.3f),CoverType.Standing, false),
                ("CP_ContainerFE_SouthEdge",  new Vector3(17.8f, 0f,  5.6f),  new Vector3(-1f, 0f, -0.1f), CoverType.Standing, false),
                ("CP_ContainerFE_NorthEdge",  new Vector3(15.2f, 0f,  9.8f),  new Vector3(-1f, 0f, -0.2f), CoverType.Standing, false),
                ("CP_ContainerMS_EastEdge",   new Vector3(3.0f,  0f, -9.8f),  new Vector3(-1f, 0f,  0.2f), CoverType.Standing, true),

                // North Catwalk Overwatch & North Flank Lane (elevated Y=3.20m + ground approach)
                ("CP_NorthCatwalk_West",      new Vector3(-3.8f, 3.20f, 17.8f), new Vector3(-0.3f, 0f, -1f), CoverType.Crouch, true),
                ("CP_NorthCatwalk_Center",    new Vector3(0.0f,  3.20f, 17.8f), new Vector3(-0.2f, 0f, -1f), CoverType.Crouch, true),
                ("CP_NorthCatwalk_East",      new Vector3(3.8f,  3.20f, 17.8f), new Vector3(-0.3f, 0f, -1f), CoverType.Crouch, true),
                ("CP_NorthLane_Barrier",      new Vector3(15.8f, 0f,  14.2f),   new Vector3(-1f, 0f, -0.1f), CoverType.Crouch, true),

                // South CQB Flank Alley (for aggressive Rushers flanking via Pass-Through Container!)
                ("CP_SouthAlley_BarrierE",    new Vector3(16.5f, 0f, -16.6f),   new Vector3(-1f, 0f,  0.1f), CoverType.Crouch, true),
                ("CP_SouthAlley_CratesE",     new Vector3(13.8f, 0f, -13.9f),   new Vector3(-1f, 0f,  0.2f), CoverType.Crouch, true),
                ("CP_SouthAlley_CratesMid",   new Vector3(6.4f,  0f, -17.6f),   new Vector3(-1f, 0f,  0.2f), CoverType.Crouch, true),
                ("CP_SouthAlley_TunnelExit",  new Vector3(-6.8f, 0f, -15.6f),   new Vector3(-1f, 0f,  0.3f), CoverType.Standing, true),
                ("CP_SouthAlley_CratesW",     new Vector3(-9.8f, 0f, -15.2f),   new Vector3(-1f, 0f,  0.4f), CoverType.Crouch, true)
            };

            foreach (var n in nodes)
            {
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

        private static void CreateEnemySpawns(
            Transform parent,
            out Transform[] primarySpawns,
            out Transform[] flankSpawns,
            BuildStats stats)
        {
            Transform group = CreateGroup(parent, "EnemySpawns");

            // 8 Primary FFA Spawns spanning East Breach Bays, Center Courtyard, and North/South Lanes
            (string name, Vector3 pos, float yaw)[] primarySpecs =
            {
                ("Spawn_EastBreach_1",      new Vector3( 27.6f, 0f,  12.0f), -90f),
                ("Spawn_EastBreach_2",      new Vector3( 27.6f, 0f,   0.0f), -90f),
                ("Spawn_EastBreach_3",      new Vector3( 27.6f, 0f, -12.0f), -90f),
                ("Spawn_NorthLane_East",    new Vector3( 20.5f, 0f,  16.5f), -125f),
                ("Spawn_SouthAlley_East",   new Vector3( 20.5f, 0f, -16.5f), -55f),
                ("Spawn_CenterNorth",       new Vector3(  4.2f, 0f,   8.2f), 180f),
                ("Spawn_CenterSouth",       new Vector3(  6.0f, 0f, -11.5f),   0f),
                ("Spawn_MidEast_Courtyard", new Vector3( 15.0f, 0f,  -1.0f), -90f)
            };
            primarySpawns = new Transform[primarySpecs.Length];
            for (int i = 0; i < primarySpecs.Length; i++)
            {
                GameObject go = new GameObject(primarySpecs[i].name);
                go.transform.SetParent(group, false);
                go.transform.position = primarySpecs[i].pos;
                go.transform.rotation = Quaternion.Euler(0f, primarySpecs[i].yaw, 0f);
                primarySpawns[i] = go.transform;
                stats.EnemySpawnsPlaced++;
            }

            // 6 Flank & Multi-Elevation FFA Spawns (West Staging wings, North Catwalk, NW/SW/Mid-West pockets)
            (string name, Vector3 pos, float yaw)[] flankSpecs =
            {
                ("Spawn_WestStaging_North", new Vector3(-20.5f, 0.00f,  15.5f), 110f),
                ("Spawn_WestStaging_South", new Vector3(-20.5f, 0.00f, -15.5f),  70f),
                ("Spawn_NorthCatwalk_Deck", new Vector3(  0.0f, 3.20f,  17.4f), 180f),
                ("Spawn_NorthLane_West",    new Vector3(-11.5f, 0.00f,  14.0f), 120f),
                ("Spawn_SouthAlley_West",   new Vector3(-11.0f, 0.00f, -18.5f),  45f),
                ("Spawn_MidWest_Pocket",    new Vector3(-7.2f, 0.00f,   9.4f), 135f)
            };
            flankSpawns = new Transform[flankSpecs.Length];
            for (int i = 0; i < flankSpecs.Length; i++)
            {
                GameObject go = new GameObject(flankSpecs[i].name);
                go.transform.SetParent(group, false);
                go.transform.position = flankSpecs[i].pos;
                go.transform.rotation = Quaternion.Euler(0f, flankSpecs[i].yaw, 0f);
                flankSpawns[i] = go.transform;
                stats.EnemySpawnsPlaced++;
            }
        }

        // =====================================================================
        // NavMesh Baking & Verification (Unity.AI.Navigation.NavMeshSurface)
        // =====================================================================

        private static void BakeAndVerifyNavMesh(
            Transform tacticalRoot,
            Transform playerSpawn,
            Transform[] primarySpawns,
            Transform[] flankSpawns,
            List<TacOpsCoverPoint> coverPoints,
            BuildStats stats)
        {
            // Configure Humanoid (agentTypeID 0) NavMesh settings to Tactical Killhouse metrics (radius 0.42, height 1.85, step 0.45, slope 45)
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
                    humanoid.FindPropertyRelative("agentSlope").floatValue = 45f;
                    navSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // Configure NavMeshSurface with crisp voxelSize (0.14m = 0.42/3) on Layer 10 Environment ONLY
            // so paths flow continuously beneath breachable Wood SoftWalls & Doors (which carve dynamically!).
            GameObject navGo = new GameObject("Killhouse_NavMeshSurface");
            navGo.transform.SetParent(tacticalRoot, false);

            NavMeshSurface surface = navGo.AddComponent<NavMeshSurface>();
            surface.agentTypeID = 0; // Humanoid
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = TacOpsLayers.NavigationMask;
            surface.ignoreNavMeshAgent = true;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.14f;
            surface.overrideTileSize = true;
            surface.tileSize = 128;

            // Remove stale asset if re-building cleanly
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath) != null)
            {
                AssetDatabase.DeleteAsset(NavMeshAssetPath);
            }

            // Build NavMesh using Unity 6 Unity.AI.Navigation.NavMeshSurface.BuildNavMesh()
            surface.BuildNavMesh();

            if (surface.navMeshData == null)
            {
                throw new InvalidOperationException("NavMeshSurface.BuildNavMesh() produced null navMeshData!");
            }

            // Persist NavMeshData as a real project asset so it survives scene reload & Standalone builds!
            NavMeshData bakedCopy = UnityEngine.Object.Instantiate(surface.navMeshData);
            bakedCopy.name = "Killhouse_Main_NavMesh";
            AssetDatabase.CreateAsset(bakedCopy, NavMeshAssetPath);
            AssetDatabase.SaveAssets();

            surface.RemoveData();
            surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath);
            surface.AddData();
            EditorUtility.SetDirty(surface);

            // Force NavMeshLink registration in Editor for immediate path validation
            NavMeshLink[] links = UnityEngine.Object.FindObjectsByType<NavMeshLink>();
            foreach (NavMeshLink link in links)
            {
                link.UpdateLink();
            }

            stats.NavMeshValid = surface.navMeshData != null;

            // Snap CoverPoints gently onto exact NavMesh if slightly offset by barrier edges
            foreach (TacOpsCoverPoint cp in coverPoints)
            {
                if (NavMesh.SamplePosition(cp.transform.position, out NavMeshHit cpHit, 2.0f, NavMesh.AllAreas))
                {
                    cp.transform.position = cpHit.position;
                }
                else
                {
                    stats.Notes.Add($"WARN: CoverPoint {cp.name} at {cp.transform.position} could not sample NavMesh within 2m!");
                }
            }

            // Verify PathComplete from EVERY Enemy Spawn Point to Player Spawn Point
            Vector3 targetPos = playerSpawn.position;
            if (NavMesh.SamplePosition(targetPos, out NavMeshHit playerHit, 2.0f, NavMesh.AllAreas))
            {
                targetPos = playerHit.position;
            }

            var allSpawns = new List<Transform>();
            allSpawns.AddRange(primarySpawns);
            allSpawns.AddRange(flankSpawns);

            foreach (Transform sp in allSpawns)
            {
                stats.NavMeshPathsTotal++;
                Vector3 startPos = sp.position;
                if (NavMesh.SamplePosition(startPos, out NavMeshHit spHit, 2.0f, NavMesh.AllAreas))
                {
                    startPos = spHit.position;
                    sp.position = spHit.position;
                }

                NavMeshPath path = new NavMeshPath();
                bool calculated = NavMesh.CalculatePath(startPos, targetPos, NavMesh.AllAreas, path);
                if (calculated && path.status == NavMeshPathStatus.PathComplete)
                {
                    stats.NavMeshPathsVerified++;
                }
                else
                {
                    stats.Notes.Add($"FAIL: NavMesh path from {sp.name} ({startPos}) to PlayerSpawn ({targetPos}) -> calculated={calculated}, status={path.status}");
                }
            }
        }

        // =====================================================================
        // Scene Integrity Audit
        // =====================================================================

        private static void AuditSceneIntegrity(Scene scene, BuildStats stats)
        {
            AudioListener[] listeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include);
            stats.AudioListenerCount = listeners.Length;

            GameObject[] roots = scene.GetRootGameObjects();
            foreach (GameObject root in roots)
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    Component[] comps = t.GetComponents<Component>();
                    foreach (Component c in comps)
                    {
                        if (c == null)
                        {
                            stats.MissingScriptViolations++;
                            stats.Notes.Add($"Missing script on {t.name}");
                        }
                    }

                    Renderer r = t.GetComponent<Renderer>();
                    if (r != null)
                    {
                        foreach (Material m in r.sharedMaterials)
                        {
                            if (m == null)
                            {
                                stats.DefaultMaterialViolations++;
                                stats.Notes.Add($"Null material on {t.name}");
                                continue;
                            }
                            if (m.name.IndexOf("Default-Material", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                m.name.IndexOf("Lit (Instance)", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                stats.DefaultMaterialViolations++;
                                stats.Notes.Add($"Default material '{m.name}' on {t.name}");
                            }
                            if (m.shader == null || m.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                m.shader.name == "Standard")
                            {
                                stats.PinkShaderViolations++;
                                stats.Notes.Add($"Invalid/Pink shader '{m.shader?.name}' on {t.name} ({m.name})");
                            }
                        }
                    }
                }
            }
        }

        // =====================================================================
        // Utility Helpers
        // =====================================================================

        private static GameObject LoadFbx(string path)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) throw new InvalidOperationException($"Missing required FBX asset: {path}");
            return go;
        }

        private static Texture2D LoadTex(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static T LoadOrCreateSO<T>(string assetPath) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (existing != null) return existing;
            T created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, assetPath);
            return created;
        }

        private static Transform CreateGroup(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            if (parent != null) go.layer = parent.gameObject.layer;
            return go.transform;
        }

        private static void DisableChildByName(GameObject root, string childName)
        {
            Transform found = FindDeepChild(root.transform, childName);
            if (found != null)
            {
                found.gameObject.SetActive(false);
            }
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
                    string cleanName = shared[i].name.Replace(" (Instance)", string.Empty);
                    if (!materials.TryGetValue(cleanName, out Material replacement))
                    {
                        int dotIdx = cleanName.LastIndexOf('.');
                        if (dotIdx > 0 && dotIdx == cleanName.Length - 4 &&
                            char.IsDigit(cleanName[dotIdx + 1]) && char.IsDigit(cleanName[dotIdx + 2]) && char.IsDigit(cleanName[dotIdx + 3]))
                        {
                            materials.TryGetValue(cleanName.Substring(0, dotIdx), out replacement);
                        }
                    }
                    if (replacement != null && shared[i] != replacement)
                    {
                        shared[i] = replacement;
                        changed = true;
                    }
                }
                if (changed)
                {
                    r.sharedMaterials = shared;
                }
            }
        }

        private static void SwapMaterialByName(GameObject root, string oldMaterialName, Material newMaterial)
        {
            if (newMaterial == null) return;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] shared = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null) continue;
                    string cleanName = shared[i].name.Replace(" (Instance)", string.Empty);
                    if (string.Equals(cleanName, oldMaterialName, StringComparison.Ordinal))
                    {
                        shared[i] = newMaterial;
                        changed = true;
                    }
                }
                if (changed)
                {
                    r.sharedMaterials = shared;
                }
            }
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

        private static Color ParseHex(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color c))
            {
                return c;
            }
            return fallback;
        }

        private static TEnum ParseEnum<TEnum>(string value, TEnum fallback) where TEnum : struct
        {
            if (!string.IsNullOrEmpty(value) && Enum.TryParse(value, true, out TEnum parsed))
            {
                return parsed;
            }
            return fallback;
        }

        private static string FormatReport(BuildStats s)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TacOpsSceneBuilder: Killhouse_Main (Phase 6C v3 Integration) Build Complete ===");
            sb.AppendLine($"Importers: TexturesUpdated={s.TextureImportersUpdated}, AudioUpdated={s.AudioImportersUpdated}, UiSpritesVerified={s.UiSpritesVerified}");
            sb.AppendLine($"Materials: Created/Updated={s.MaterialsCreatedOrUpdated}, DetailMapMats={s.DetailMapMaterialsConfigured}, ClearCoatMats={s.ClearCoatMaterialsConfigured}, ModelsRemapped={s.ModelsRemapped}, StaleEnemyMaterialsDeleted={s.StaleEnemyMaterialsDeleted}");
            sb.AppendLine($"Assets: DataSOs={s.DataAssetsCreated}, Prefabs={s.PrefabsCreated}");
            sb.AppendLine($"Phase7B: ViewmodelUnifiedRigs={s.ViewmodelUnifiedRigsAssembled}/4, ViewmodelAnimControllers={s.ViewmodelAnimControllersBuilt}, ViewmodelSkinnedRenderers={s.ViewmodelSkinnedRenderers}, RendererSsaoPolished={s.RendererSsaoPolished}");
            sb.AppendLine($"Phase9C: M870Wired={s.M870Wired}, PhysicsGrabAndKickWired={s.PhysicsGrabAndKickWired}, BreachAudioClipsBound={s.BreachAudioClipsBound}/30 (Null={s.BreachAudioClipsNull})");
            sb.AppendLine($"Phase10B: PlayerHealthWired={s.PlayerHealthWired}, WeaponViewmodelsWired={s.WeaponViewmodelsWired}/4, ArmoryShopWired={s.ArmoryShopWired}, WorldDamagePopupWired={s.WorldDamagePopupWired}, ResupplyStations={s.ResupplyStationsPlaced}");
            sb.AppendLine($"Phase6C: LaserToggleSfxWired={s.LaserToggleSfxWired}, TacticalLaserWired={s.TacticalLaserWired}, ViewmodelCameraFarClip={s.ViewmodelCameraFarClip:F1}, FpsArmsNodesVerified={s.FpsArmsNodesVerified}/{MandatoryFpsArmsNodeNames.Length} (transforms={s.FpsArmsTotalTransforms})");
            sb.AppendLine($"EnemiesV3: EnemyBonesVerified={s.EnemyBonesVerified}/{MandatoryEnemyBoneNames.Length * 4}, EnemySocketsVerified={s.EnemySocketsVerified}/{MandatoryEnemySocketNames.Length * 4}, SkinnedEnemyRenderers={s.SkinnedEnemyRenderers}, EnemyHitboxes={s.EnemyHitboxesAttached}, EnemyMeshColliders={s.EnemyMeshColliders}, EnemyPrefabDefaultMaterials={s.EnemyPrefabDefaultMaterials}, EnemyPrefabPinkShaders={s.EnemyPrefabPinkShaders}");
            sb.AppendLine($"Animator: AnimatorStatesWithNullMotion={s.AnimatorStatesWithNullMotion}, AnimatorClipsBound={s.AnimatorClipsBound}");
            sb.AppendLine($"Localization: CjkGlyphsChecked={s.CjkGlyphsChecked}, CjkGlyphsMissing={s.CjkGlyphsMissing}");
            sb.AppendLine($"Scene: CoverPoints={s.CoverPointsPlaced}, EnemySpawns={s.EnemySpawnsPlaced}, ExplosiveBarrels={s.ExplosiveBarrelsPlaced}, FloodlightTowers={s.FloodlightTowersPlaced}");
            sb.AppendLine($"NavMesh: Valid={s.NavMeshValid}, PathComplete={s.NavMeshPathsVerified}/{s.NavMeshPathsTotal}");
            sb.AppendLine($"Audit: AudioListeners={s.AudioListenerCount}, DefaultMaterials={s.DefaultMaterialViolations}, PinkShaders={s.PinkShaderViolations}, MissingScripts={s.MissingScriptViolations}");
            if (s.Notes.Count > 0)
            {
                sb.AppendLine("Notes:");
                foreach (string n in s.Notes) sb.AppendLine("  - " + n);
            }
            return sb.ToString();
        }

        // =====================================================================
        // Lightweight Self-Contained JSON Parser (Zero External Dependencies)
        // =====================================================================

        private static bool HasBoundAnimatorController(GameObject go)
        {
            if (go == null) return false;
            Animator anim = go.GetComponentInChildren<Animator>(true);
            return anim != null && anim.runtimeAnimatorController != null;
        }

        private static Dictionary<string, object> LoadOptionalJsonObject(string assetPath)
        {
            string fullPath = Path.GetFullPath(assetPath);
            if (!File.Exists(fullPath))
            {
                return null;
            }
            string raw = File.ReadAllText(fullPath, Encoding.UTF8);
            object parsed = MiniJsonParser.Parse(raw);
            return parsed as Dictionary<string, object>;
        }

        private static string GetFirstString(Dictionary<string, object> primary, Dictionary<string, object> secondary, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                string val = GetString(primary, keys[i]);
                if (!string.IsNullOrEmpty(val)) return val;
                val = GetString(secondary, keys[i]);
                if (!string.IsNullOrEmpty(val)) return val;
            }
            return null;
        }

        private static float GetFirstFloat(Dictionary<string, object> primary, Dictionary<string, object> secondary, float fallback, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (primary != null && primary.TryGetValue(keys[i], out object v1) && v1 != null)
                {
                    if (v1 is double d1) return (float)d1;
                    if (v1 is long l1) return l1;
                }
                if (secondary != null && secondary.TryGetValue(keys[i], out object v2) && v2 != null)
                {
                    if (v2 is double d2) return (float)d2;
                    if (v2 is long l2) return l2;
                }
            }
            return fallback;
        }

        private static Vector2 GetVector2Flexible(Dictionary<string, object> d, string key, Vector2 fallback)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            if (v is List<object> arr && arr.Count >= 2)
            {
                return new Vector2(
                    Convert.ToSingle(arr[0], CultureInfo.InvariantCulture),
                    Convert.ToSingle(arr[1], CultureInfo.InvariantCulture));
            }
            if (v is double dbl) return new Vector2((float)dbl, (float)dbl);
            if (v is long l) return new Vector2(l, l);
            return fallback;
        }

        private static Dictionary<string, object> LoadJsonObject(string assetPath)
        {
            string fullPath = Path.GetFullPath(assetPath);
            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException($"Required manifest JSON not found: {assetPath}", fullPath);
            }
            string raw = File.ReadAllText(fullPath, Encoding.UTF8);
            object parsed = MiniJsonParser.Parse(raw);
            return parsed as Dictionary<string, object>
                ?? throw new InvalidOperationException($"Manifest root is not a JSON object: {assetPath}");
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v)) return null;
            return v as Dictionary<string, object>;
        }

        private static List<object> GetList(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v)) return null;
            return v as List<object>;
        }

        private static string GetString(Dictionary<string, object> d, string key, string fallback = null)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            return v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static bool GetBool(Dictionary<string, object> d, string key, bool fallback = false)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            if (v is bool b) return b;
            return fallback;
        }

        private static float GetFloat(Dictionary<string, object> d, string key, float fallback = 0f)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            if (v is double dbl) return (float)dbl;
            if (v is long l) return l;
            return fallback;
        }

        private static int GetInt(Dictionary<string, object> d, string key, int fallback = 0)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            if (v is long l) return (int)l;
            if (v is double dbl) return Mathf.RoundToInt((float)dbl);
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

        private static Color GetColor3(Dictionary<string, object> d, string key, Color fallback)
        {
            var arr = GetList(d, key);
            if (arr == null || arr.Count < 3) return fallback;
            float r = Convert.ToSingle(arr[0], CultureInfo.InvariantCulture);
            float g = Convert.ToSingle(arr[1], CultureInfo.InvariantCulture);
            float b = Convert.ToSingle(arr[2], CultureInfo.InvariantCulture);
            return new Color(r, g, b, 1f);
        }

        private static Vector2 GetVector2(Dictionary<string, object> d, string key, Vector2 fallback)
        {
            var arr = GetList(d, key);
            if (arr == null || arr.Count < 2) return fallback;
            return new Vector2(
                Convert.ToSingle(arr[0], CultureInfo.InvariantCulture),
                Convert.ToSingle(arr[1], CultureInfo.InvariantCulture));
        }

        private sealed class MiniJsonParser
        {
            private readonly string _src;
            private int _pos;

            private MiniJsonParser(string src) { _src = src; }

            public static object Parse(string json)
            {
                var p = new MiniJsonParser(json);
                return p.ParseValue();
            }

            private void SkipWs()
            {
                while (_pos < _src.Length && char.IsWhiteSpace(_src[_pos])) _pos++;
            }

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
                _pos++; // '{'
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
                _pos++; // '['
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
                _pos++; // '"'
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
                    else
                    {
                        sb.Append(c);
                    }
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
                    if (char.IsDigit(c) || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
                string token = _src.Substring(start, _pos - start);
                if (isFloat)
                {
                    return double.Parse(token, CultureInfo.InvariantCulture);
                }
                if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
                {
                    return l;
                }
                return double.Parse(token, CultureInfo.InvariantCulture);
            }
        }
    }
}
