using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using TacOps.AI;
using TacOps.Combat;
using TacOps.Contracts;
using TacOps.Core;
using TacOps.Destruction;
using TacOps.Player;
using TacOps.UI;
using TacOps.VFX;
using TacOps.Weapons;
using Debug = UnityEngine.Debug;

namespace TacOps.Editor
{
    /// <summary>
    /// Phase 18 (v14) physical daylight, GPU Progressive Lightmapping, dense 3D LightProbe,
    /// box-projected HDR ReflectionProbe, ground contact-shadow, skylight volumetric sun-shaft,
    /// and PBR energy-conservation overhaul utility for all three tactical maps.
    ///
    /// Batchmode entry points:
    ///   -executeMethod TacOps.Editor.TacOpsLightingOverhaulV14.PrepareLightingAssets
    ///   -executeMethod TacOps.Editor.TacOpsLightingOverhaulV14.BakeAllThreeScenes
    ///   -executeMethod TacOps.Editor.TacOpsLightingOverhaulV14.BakeKillhouse
    ///   -executeMethod TacOps.Editor.TacOpsLightingOverhaulV14.BakeBreachHouse
    ///   -executeMethod TacOps.Editor.TacOpsLightingOverhaulV14.BakeHarborDepot
    /// </summary>
    public static class TacOpsLightingOverhaulV14
    {
        // =====================================================================
        // Canonical Phase 18 Physical Daylight Constants (HDRI 0.0-deg Lock)
        // =====================================================================

        /// <summary>
        /// Skybox/Cubemap rotation locking <c>Sky_DaylightTactical.hdr</c> sun-disc centroid
        /// (<c>u = 214.32 deg</c>, <c>elev = 47.74 deg</c>) to exact <c>yaw = 40.32 deg</c>
        /// for dramatic SW-to-NE 3/4 cross-lighting across all three maps.
        /// </summary>
        public const float SkyboxRotationDeg = 174.0f;
        public const float SunPitchDeg = 47.74f;
        public const float SunYawDeg = 40.32f;
        public const string SunColorHex = "#FFEED4";
        public const float SunIntensity = 3.10f;
        public const float SunBounceIntensity = 1.40f;
        public const float SunShadowStrength = 0.84f;
        public const float SunShadowBias = 0.025f;
        public const float SunShadowNormalBias = 0.18f;

        public const float AmbientIntensity = 1.38f;
        public const float ReflectionIntensity = 1.12f;
        public const string SubtractiveShadowHex = "#5A7090";

        public const string HorizonFogHex = "#C4CFE2";
        public const float HorizonFogDensity = 0.0032f;

        // =====================================================================
        // Canonical Asset Paths
        // =====================================================================

        public const string KillhouseScenePath = "Assets/TacOps/Scenes/Killhouse_Main.unity";
        public const string BreachHouseScenePath = "Assets/TacOps/Scenes/BreachHouse.unity";
        public const string HarborDepotScenePath = "Assets/TacOps/Scenes/HarborDepot.unity";

        public const string PcRpAssetPath = "Assets/TacOps/Settings/TacOps_PC_RPAsset.asset";
        public const string PcRendererAssetPath = "Assets/TacOps/Settings/TacOps_PC_Renderer.asset";
        public const string PcLowRpAssetPath = "Assets/TacOps/Settings/TacOps_PC_RPAsset_Low.asset";
        public const string PcLowRendererAssetPath = "Assets/TacOps/Settings/TacOps_PC_Renderer_Low.asset";
        public const string PcUltraRpAssetPath = "Assets/TacOps/Settings/TacOps_PC_RPAsset_Ultra.asset";
        public const string PcUltraRendererAssetPath = "Assets/TacOps/Settings/TacOps_PC_Renderer_Ultra.asset";
        public const string CjkFallbackFontPath = "Assets/TacOps/UI/Fonts/TacOps_CJK_Fallback SDF.asset";
        public const string LightingSettingsAssetPath = "Assets/TacOps/Settings/TacOps_LightingSettings_V14.lighting";

        public const string ContactShadowShaderName = "TacOps/ContactShadow";
        public const string SunShaftShaderName = "TacOps/SunShaft";

        public const string ContactShadowBaseMatPath = "Assets/TacOps/Materials/HarborDepot/Mat_TacOps_ContactShadow.mat";
        public const string ContactShadowTruckMatPath = "Assets/TacOps/Materials/HarborDepot/Mat_TacOps_ContactShadow_Truck.mat";
        public const string ContactShadowForkliftMatPath = "Assets/TacOps/Materials/HarborDepot/Mat_TacOps_ContactShadow_Forklift.mat";
        public const string ContactShadowMediumMatPath = "Assets/TacOps/Materials/HarborDepot/Mat_TacOps_ContactShadow_Medium.mat";
        public const string ContactShadowCrateMatPath = "Assets/TacOps/Materials/HarborDepot/Mat_TacOps_ContactShadow_Crate.mat";
        public const string EnemyFootShadowMatPath = "Assets/TacOps/Materials/Enemies/Mat_TacOps_EnemyFootShadow.mat";
        public const string SunShaftMatPath = "Assets/TacOps/Materials/HarborDepot/Mat_TacOps_SunShaft.mat";

        private const string ContactShadowRootName = "TacOps_V14_ContactShadows";
        private const string SunShaftRootName = "TacOps_V14_SunShafts";
        private const float SkylineMaxArenaExtent = 70.0f;
        private const float ContactShadowLiftY = 0.006f;

        private static readonly string[] AllScenePaths =
        {
            KillhouseScenePath,
            BreachHouseScenePath,
            HarborDepotScenePath
        };

        private static readonly string[] EnemyPrefabPaths =
        {
            "Assets/TacOps/Prefabs/Enemies/PF_Enemy_Rifleman.prefab",
            "Assets/TacOps/Prefabs/Enemies/PF_Enemy_Rusher.prefab",
            "Assets/TacOps/Prefabs/Enemies/PF_Enemy_HeavyGunner.prefab",
            "Assets/TacOps/Prefabs/Enemies/PF_Enemy_Commander.prefab"
        };

        private static readonly string[] StaticFbxFolders =
        {
            "Assets/TacOps/Models/Arena",
            "Assets/TacOps/Models/BreachHouse",
            "Assets/TacOps/Models/HarborDepot"
        };

        // FBX assets representing dynamic, destructible, interactive, or distant skyline meshes (excluded from UV2 generation).
        private static readonly HashSet<string> ExcludedUv2FbxNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "AmmoResupplyStation",
            "ExplosiveBarrel_Red",
            "Env_BreakableGlass",
            "Env_DestructibleDoor",
            "Env_SoftWall_Drywall",
            "Env_SoftWall_Wood",
            "Prop_FireExtinguisher",
            "Prop_OfficeDesk",
            "Prop_PropaneTank",
            "Prop_SteelShelf",
            "Prop_WoodCrate",
            "HD_Skyline_MountainRing",
            "HD_Skyline_GantryCrane",
            "HD_Skyline_SiloCluster",
            "HD_Skyline_WarehouseBlock"
        };

        // Shader property IDs
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int BumpScaleId = Shader.PropertyToID("_BumpScale");
        private static readonly int OcclusionStrengthId = Shader.PropertyToID("_OcclusionStrength");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int SpecularHighlightsId = Shader.PropertyToID("_SpecularHighlights");
        private static readonly int ReceiveShadowsId = Shader.PropertyToID("_ReceiveShadows");
        private static readonly int SurfaceId = Shader.PropertyToID("_Surface");

        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int RectHalfSizeId = Shader.PropertyToID("_RectHalfSize");
        private static readonly int CornerRadiusId = Shader.PropertyToID("_CornerRadius");
        private static readonly int SoftnessId = Shader.PropertyToID("_Softness");

        private static readonly int ShaftColorId = Shader.PropertyToID("_Color");
        private static readonly int ShaftIntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int ShaftSoftDepthFadeId = Shader.PropertyToID("_SoftDepthFade");
        private static readonly int ShaftEdgePowerId = Shader.PropertyToID("_EdgePower");
        private static readonly int ShaftTopFadeId = Shader.PropertyToID("_TopFade");
        private static readonly int ShaftBottomFadeId = Shader.PropertyToID("_BottomFade");
        private static readonly int ShaftFresnelFadeId = Shader.PropertyToID("_FresnelFade");
        private static readonly int ShaftNoiseSpeedId = Shader.PropertyToID("_NoiseSpeed");
        private static readonly int ShaftNoiseStrengthId = Shader.PropertyToID("_NoiseStrength");
        private static readonly int ShaftNearCamFadeId = Shader.PropertyToID("_NearCamFade");

        private struct GroundingMaterials
        {
            public Material Truck;
            public Material Forklift;
            public Material Heavy;
            public Material Medium;
            public Material Crate;
            public Material EnemyFoot;
            public Material SunShaft;
        }

        private struct SceneBakeSummary
        {
            public string SceneName;
            public float LightmapResolution;
            public int StaticLightmapRenderers;
            public int StaticProbeRenderers;
            public int DynamicExcludedRenderers;
            public int SkylineExcludedRenderers;
            public int FakeFillLightsRemoved;
            public int MixedPointLights;
            public int ShadowCastingPointLights;
            public int LightProbesGenerated;
            public int LightProbesFiltered;
            public int ContactShadowsPlaced;
            public int SunShaftQuadsPlaced;
            public int ReflectionProbesRebaked;
            public int LightmapCount;
            public double LightmapMegabytes;
            public double ElapsedSeconds;
            public bool BakeSucceeded;
        }

        private enum ContactShadowTier
        {
            None = 0,
            Truck,
            Forklift,
            Container,
            Generator,
            Hesco,
            CableSpool,
            CoverMedium,
            LargeCrate
        }

        // =====================================================================
        // Public Menu & Batchmode Entry Points
        // =====================================================================

        [MenuItem("TacOps/Lighting v14/1. Prepare Lighting Assets & Enemy Grounding")]
        public static void PrepareLightingAssets()
        {
            Stopwatch sw = Stopwatch.StartNew();
            EnsureFolder("Assets/TacOps/Settings");
            EnsureFolder("Assets/TacOps/Materials/HarborDepot");
            EnsureFolder("Assets/TacOps/Materials/Enemies");

            int uv2Updated = EnsureStaticEnvironmentLightmapUv2(out int uv2Scanned, out int uv2Skipped);
            SyncPcPipelineAndRendererSettings();
            int missingCjk = EnsureChineseFallbackGlyphs();
            TacOpsSceneBuilder.ConfigureDaylightVolumeProfile();
            UpdateSkyboxRotation();

            int envMatsUpdated = EnforceEnergyConservingEnvironmentMaterials();
            int enemyMatsUpdated = EnforceNaturalEnemyMaterials();

            GroundingMaterials gm = EnsureGroundingAndShaftMaterials();
            int shadersRegistered = 0;
            if (EnsureShaderInAlwaysIncluded(ContactShadowShaderName)) shadersRegistered++;
            if (EnsureShaderInAlwaysIncluded(SunShaftShaderName)) shadersRegistered++;

            int enemyPrefabsWired = WireEnemyGroundShadowPrefabs(gm.EnemyFoot);
            LightingSettings ls = GetOrCreateLightingSettings(8.0f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            sw.Stop();

            Debug.Log(
                $"[TacOpsLightingOverhaulV14] PrepareLightingAssets COMPLETE in {sw.Elapsed.TotalSeconds:F1}s | " +
                $"FBX_UV2(scanned={uv2Scanned}, updated={uv2Updated}, skippedDynamicOrSkyline={uv2Skipped}) | " +
                $"EnvMatsClamped={envMatsUpdated} | EnemyMatsCalibrated={enemyMatsUpdated} | " +
                $"AlwaysIncludedAdded={shadersRegistered} | EnemyPrefabsWired={enemyPrefabsWired}/{EnemyPrefabPaths.Length} | " +
                $"MissingCjkGlyphs={missingCjk} | " +
                $"LightingSettings={(ls != null ? AssetDatabase.GetAssetPath(ls) : "MISSING")}.");
        }

        [MenuItem("TacOps/Lighting v14/2. Bake All Three Scenes (GPU Progressive GI)")]
        public static void BakeAllThreeScenes()
        {
            Stopwatch totalSw = Stopwatch.StartNew();
            PrepareLightingAssets();

            var summaries = new List<SceneBakeSummary>(AllScenePaths.Length);
            for (int i = 0; i < AllScenePaths.Length; i++)
            {
                summaries.Add(BakeSceneInternal(AllScenePaths[i], ensureAssetsPrepared: false));
            }

            // Restore HarborDepot default 8 tex/m on the shared LightingSettings asset.
            GetOrCreateLightingSettings(8.0f);
            AssetDatabase.SaveAssets();
            totalSw.Stop();

            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"[TacOpsLightingOverhaulV14] BakeAllThreeScenes COMPLETE in {totalSw.Elapsed.TotalSeconds:F1}s:");
            double totalMb = 0.0;
            bool allOk = true;
            for (int i = 0; i < summaries.Count; i++)
            {
                SceneBakeSummary s = summaries[i];
                totalMb += s.LightmapMegabytes;
                if (!s.BakeSucceeded) allOk = false;
                sb.AppendLine(
                    $"  - {s.SceneName}: ok={s.BakeSucceeded}, res={s.LightmapResolution:F0}t/m, " +
                    $"lightmaps={s.LightmapCount} ({s.LightmapMegabytes:F2} MB), " +
                    $"staticLM={s.StaticLightmapRenderers}, staticLP={s.StaticProbeRenderers}, " +
                    $"dynSkip={s.DynamicExcludedRenderers}, skySkip={s.SkylineExcludedRenderers}, " +
                    $"fakeFillRemoved={s.FakeFillLightsRemoved}, mixedPts={s.MixedPointLights} (softShadow={s.ShadowCastingPointLights}), " +
                    $"probes={s.LightProbesGenerated} (filtered={s.LightProbesFiltered}), " +
                    $"contactPads={s.ContactShadowsPlaced}, sunShafts={s.SunShaftQuadsPlaced}, " +
                    $"reflRebaked={s.ReflectionProbesRebaked}, time={s.ElapsedSeconds:F1}s");
            }
            sb.AppendLine($"  Total baked lightmap texture footprint: {totalMb:F2} MB");
            Debug.Log(sb.ToString());

            if (!allOk)
            {
                throw new InvalidOperationException("[TacOpsLightingOverhaulV14] One or more scene GI bakes reported failure. Inspect Editor log.");
            }
        }

        [MenuItem("TacOps/Lighting v14/Bake Killhouse_Main Only")]
        public static void BakeKillhouse()
        {
            BakeScene(KillhouseScenePath);
        }

        [MenuItem("TacOps/Lighting v14/Bake BreachHouse Only")]
        public static void BakeBreachHouse()
        {
            BakeScene(BreachHouseScenePath);
        }

        [MenuItem("TacOps/Lighting v14/Bake HarborDepot Only")]
        public static void BakeHarborDepot()
        {
            BakeScene(HarborDepotScenePath);
        }

        /// <summary>
        /// Prepares static GI flags, dense 3D LightProbes, physical Mixed sun/interior lights,
        /// ground contact-shadow pads, skylight sun-shaft cards, runs a synchronous GPU Progressive
        /// GI bake (<see cref="MixedLightingMode.IndirectOnly"/>), re-bakes box-projected HDR
        /// <see cref="ReflectionProbe"/>s with the new indirect lighting, and saves the scene.
        /// </summary>
        public static void BakeScene(string scenePath)
        {
            SceneBakeSummary summary = BakeSceneInternal(scenePath, ensureAssetsPrepared: true);
            if (!summary.BakeSucceeded)
            {
                throw new InvalidOperationException($"[TacOpsLightingOverhaulV14] Lightmapping.Bake() failed for '{scenePath}'.");
            }
        }

        // =====================================================================
        // Core Per-Scene GI Pipeline
        // =====================================================================

        private static SceneBakeSummary BakeSceneInternal(string scenePath, bool ensureAssetsPrepared)
        {
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath))
            {
                throw new FileNotFoundException($"Scene not found: {scenePath}", scenePath);
            }

            if (ensureAssetsPrepared)
            {
                PrepareLightingAssets();
            }

            Stopwatch sw = Stopwatch.StartNew();
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            string sceneName = scene.name;
            float targetRes = ResolveLightmapResolution(sceneName);

            GroundingMaterials gm = EnsureGroundingAndShaftMaterials();

            SceneBakeSummary summary = new SceneBakeSummary
            {
                SceneName = sceneName,
                LightmapResolution = targetRes
            };

            // 1. Remove fake shadowless opposite-angle directional fill, enforce HDRI-locked Mixed sun & Skybox ambient.
            Light sun = EnforceSceneDirectAndAmbientLighting(scene, sceneName, ref summary);

            // 2. Remove stale v14 helper groups before tagging & placing fresh deterministic instances.
            DestroySceneRootIfExists(scene, ContactShadowRootName);
            DestroySceneRootIfExists(scene, SunShaftRootName);

            // 3. Tag static architecture & heavy cover as ContributeGI while keeping ALL destructibles/dynamics/skyline clean.
            ClassifySceneStaticGiFlags(scene, ref summary);

            // 4. Sync colliders and generate dense multi-tier 3D LightProbeGroup with solid-geometry clearance.
            Physics.SyncTransforms();
            BuildDenseLightProbeGroup(scene, sceneName, ref summary);

            // 5. Place subtle analytic ground contact-shadow pads under static vehicles, containers, barriers & cover.
            PlaceStaticContactShadows(scene, gm, ref summary);

            // 6. Place subtle diagonal volumetric skylight sun-shafts aligned to exact sun forward vector.
            PlaceSkylightSunShafts(scene, sceneName, sun, gm.SunShaft, ref summary);

            // 7. Wire and configure LightingSettings (ProgressiveGPU, BakedIndirect, 3 bounces, AO, OpenImage denoiser).
            LightingSettings ls = GetOrCreateLightingSettings(targetRes);
            Lightmapping.SetLightingSettingsForScene(scene, ls);
            Lightmapping.lightingSettings = ls;
            Lightmapping.bakedGI = true;
            Lightmapping.realtimeGI = false;

            // Ensure baked environment spherical harmonics match rotated Sky_DaylightTactical.hdr.
            DynamicGI.UpdateEnvironment();

            // Save scene before bake so Unity writes lightmap folder adjacent to exact scene path.
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            // Clear stale lightmaps for this scene and run synchronous GPU Progressive bake.
            Lightmapping.Clear();
            Debug.Log(
                $"[TacOpsLightingOverhaulV14] Starting ProgressiveGPU GI bake for '{sceneName}' " +
                $"(res={targetRes:F0} tex/m, maxSize={ls.lightmapMaxSize}, bounces={ls.minBounces}-{ls.maxBounces}, " +
                $"indirectScale={ls.indirectScale:F2}, AO={ls.aoMaxDistance:F1}m, probes={summary.LightProbesGenerated})...");

            bool baked = Lightmapping.Bake();
            summary.BakeSucceeded = baked;

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            MeasureBakedLightmaps(scenePath, out summary.LightmapCount, out summary.LightmapMegabytes);

            // 8. Re-bake all box-projected HDR ReflectionProbes AFTER GI finishes so cubemaps capture real multi-bounce lighting!
            DynamicGI.UpdateEnvironment();
            summary.ReflectionProbesRebaked = RebakeSceneReflectionProbes(scene, sceneName);

            // 9. Patch Settings panel Graphics & FPS Limit strip directly into the scene's ShellController.
            bool settingsPatched = PatchSettingsUiInScene(scene);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            sw.Stop();
            summary.ElapsedSeconds = sw.Elapsed.TotalSeconds;

            Debug.Log(
                $"[TacOpsLightingOverhaulV14] Finished '{sceneName}' in {summary.ElapsedSeconds:F1}s | " +
                $"ok={summary.BakeSucceeded} | lightmaps={summary.LightmapCount} ({summary.LightmapMegabytes:F2} MB) | " +
                $"staticLM={summary.StaticLightmapRenderers} | staticLP={summary.StaticProbeRenderers} | " +
                $"dynSkip={summary.DynamicExcludedRenderers} | skySkip={summary.SkylineExcludedRenderers} | " +
                $"fakeFillRemoved={summary.FakeFillLightsRemoved} | bakedPts={summary.MixedPointLights} (bakedSoftShadow={summary.ShadowCastingPointLights}) | " +
                $"probes={summary.LightProbesGenerated} (filtered={summary.LightProbesFiltered}) | " +
                $"contactPads={summary.ContactShadowsPlaced} | sunShafts={summary.SunShaftQuadsPlaced} | " +
                $"reflRebaked={summary.ReflectionProbesRebaked} | settingsUiPatched={settingsPatched}.");

            return summary;
        }

        private static float ResolveLightmapResolution(string sceneName)
        {
            if (sceneName.IndexOf("Killhouse", StringComparison.OrdinalIgnoreCase) >= 0) return 12.0f;
            if (sceneName.IndexOf("BreachHouse", StringComparison.OrdinalIgnoreCase) >= 0) return 10.0f;
            return 8.0f; // 112m x 112m HarborDepot
        }

        // =====================================================================
        // 1. Lightmap UV2 Preparation (Static Environment FBXs Only)
        // =====================================================================

        private static int EnsureStaticEnvironmentLightmapUv2(out int scanned, out int skipped)
        {
            scanned = 0;
            skipped = 0;
            int updated = 0;

            var validFolders = new List<string>(StaticFbxFolders.Length);
            for (int i = 0; i < StaticFbxFolders.Length; i++)
            {
                if (AssetDatabase.IsValidFolder(StaticFbxFolders[i]))
                {
                    validFolders.Add(StaticFbxFolders[i]);
                }
            }
            if (validFolders.Count == 0) return 0;

            string[] guids = AssetDatabase.FindAssets("t:Model", validFolders.ToArray());
            var pathsToReimport = new List<string>();

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (string.IsNullOrEmpty(assetPath) || !assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    scanned++;
                    string baseName = Path.GetFileNameWithoutExtension(assetPath);
                    if (ExcludedUv2FbxNames.Contains(baseName))
                    {
                        skipped++;
                        continue;
                    }

                    ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                    if (importer == null) continue;

                    bool dirty = false;
                    if (!importer.generateSecondaryUV)
                    {
                        importer.generateSecondaryUV = true;
                        dirty = true;
                    }
                    if (importer.secondaryUVMarginMethod != ModelImporterSecondaryUVMarginMethod.Calculate)
                    {
                        importer.secondaryUVMarginMethod = ModelImporterSecondaryUVMarginMethod.Calculate;
                        dirty = true;
                    }
                    // Calculate mode with minLightmapResolution = 32 yields ~0.031 normalized UV pack margin (in 0.02-0.04 band)
                    if (Mathf.Abs(importer.secondaryUVMinLightmapResolution - 32.0f) > 0.1f)
                    {
                        importer.secondaryUVMinLightmapResolution = 32.0f;
                        dirty = true;
                    }
                    if (Mathf.Abs(importer.secondaryUVMinObjectScale - 1.0f) > 0.01f)
                    {
                        importer.secondaryUVMinObjectScale = 1.0f;
                        dirty = true;
                    }
                    if (Mathf.Abs(importer.secondaryUVPackMargin - 24.0f) > 0.1f)
                    {
                        importer.secondaryUVPackMargin = 24.0f;
                        dirty = true;
                    }
                    if (Mathf.Abs(importer.secondaryUVHardAngle - 88.0f) > 0.1f)
                    {
                        importer.secondaryUVHardAngle = 88.0f;
                        dirty = true;
                    }
                    if (Mathf.Abs(importer.secondaryUVAngleDistortion - 8.0f) > 0.1f)
                    {
                        importer.secondaryUVAngleDistortion = 8.0f;
                        dirty = true;
                    }
                    if (Mathf.Abs(importer.secondaryUVAreaDistortion - 15.0f) > 0.1f)
                    {
                        importer.secondaryUVAreaDistortion = 15.0f;
                        dirty = true;
                    }

                    if (dirty)
                    {
                        importer.SaveAndReimport();
                        pathsToReimport.Add(assetPath);
                        updated++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            if (pathsToReimport.Count > 0)
            {
                Debug.Log($"[TacOpsLightingOverhaulV14] Generated UV2 lightmap charts on {pathsToReimport.Count} static FBX assets.");
            }
            return updated;
        }

        // =====================================================================
        // 2. URP PC Pipeline Asset, SSAO Renderer & Skybox Rotation Sync
        // =====================================================================

        private static void SyncPcPipelineAndRendererSettings()
        {
            // Clone tier renderer & pipeline assets cleanly from canonical PC Balanced if absent.
            EnsureClonedAsset(PcRendererAssetPath, PcLowRendererAssetPath);
            EnsureClonedAsset(PcRpAssetPath, PcLowRpAssetPath);
            EnsureClonedAsset(PcRendererAssetPath, PcUltraRendererAssetPath);
            EnsureClonedAsset(PcRpAssetPath, PcUltraRpAssetPath);

            // 1. BALANCED (canonical PC default): 2048 main shadow, 95m 4-cascade, cached SoftShadow=3 (zero shader bloat),
            //    2x MSAA, 1024 addAtlas (0 runtime shadow-casting pts), no wasted OpaqueTexture copy, half-res SSAO (-75% px!).
            ConfigureRendererAsset(
                PcRendererAssetPath,
                ssaoActive: true, ssaoDownsample: true,
                ssaoIntensity: 0.56f, ssaoDirect: 0.07f, ssaoRadius: 0.36f, ssaoFalloff: 72.0f,
                decalMaxDist: 95.0f);
            UniversalRenderPipelineAsset balancedRp = ConfigurePipelineAsset(
                PcRpAssetPath, PcRendererAssetPath,
                renderScale: 1.0f, msaa: 2,
                mainShadowRes: 2048, shadowDist: 95.0f, cascadeCount: 4,
                cascade2Split: 0.25f, cascade4Split: new Vector3(0.09f, 0.24f, 0.52f),
                depthBias: 0.045f, normalBias: 0.22f,
                softShadowsSupported: true, softShadowQuality: 3, addShadowRes: 1024);

            // 2. LOW ("流畅"): 0.90 render scale, MSAA off, 1024 shadow, 65m 2-cascade, 1-tap hard shadows (fastest, reuses cached variant), SSAO off.
            ConfigureRendererAsset(
                PcLowRendererAssetPath,
                ssaoActive: false, ssaoDownsample: true,
                ssaoIntensity: 0.45f, ssaoDirect: 0.07f, ssaoRadius: 0.32f, ssaoFalloff: 60.0f,
                decalMaxDist: 60.0f);
            UniversalRenderPipelineAsset lowRp = ConfigurePipelineAsset(
                PcLowRpAssetPath, PcLowRendererAssetPath,
                renderScale: 0.90f, msaa: 1,
                mainShadowRes: 1024, shadowDist: 65.0f, cascadeCount: 2,
                cascade2Split: 0.24f, cascade4Split: new Vector3(0.10f, 0.26f, 0.54f),
                depthBias: 0.055f, normalBias: 0.26f,
                softShadowsSupported: false, softShadowQuality: 3, addShadowRes: 512);

            // 3. ULTRA ("极致"): native 1.0, 4x MSAA, 4096 shadow, 130m 4-cascade, SoftShadow=3, full-res SSAO (still zero 18-pass pt shadows!).
            ConfigureRendererAsset(
                PcUltraRendererAssetPath,
                ssaoActive: true, ssaoDownsample: false,
                ssaoIntensity: 0.56f, ssaoDirect: 0.07f, ssaoRadius: 0.38f, ssaoFalloff: 80.0f,
                decalMaxDist: 120.0f);
            UniversalRenderPipelineAsset ultraRp = ConfigurePipelineAsset(
                PcUltraRpAssetPath, PcUltraRendererAssetPath,
                renderScale: 1.0f, msaa: 4,
                mainShadowRes: 4096, shadowDist: 130.0f, cascadeCount: 4,
                cascade2Split: 0.25f, cascade4Split: new Vector3(0.08f, 0.22f, 0.48f),
                depthBias: 0.04f, normalBias: 0.20f,
                softShadowsSupported: true, softShadowQuality: 3, addShadowRes: 1024);

            SyncPcQualitySettingsLevels(lowRp, balancedRp, ultraRp);

            if (balancedRp != null && GraphicsSettings.defaultRenderPipeline != balancedRp)
            {
                GraphicsSettings.defaultRenderPipeline = balancedRp;
            }
        }

        private static void EnsureClonedAsset(string sourcePath, string destPath)
        {
            if (AssetDatabase.LoadMainAssetAtPath(destPath) != null)
            {
                return;
            }
            if (AssetDatabase.LoadMainAssetAtPath(sourcePath) == null)
            {
                Debug.LogWarning($"[TacOpsLightingOverhaulV14] Source asset missing for clone: {sourcePath}");
                return;
            }
            if (!AssetDatabase.CopyAsset(sourcePath, destPath))
            {
                Debug.LogWarning($"[TacOpsLightingOverhaulV14] Failed to copy {sourcePath} -> {destPath}");
            }
            AssetDatabase.ImportAsset(destPath, ImportAssetOptions.ForceSynchronousImport);
        }

        private static UniversalRenderPipelineAsset ConfigurePipelineAsset(
            string rpPath, string rendererPath,
            float renderScale, int msaa,
            int mainShadowRes, float shadowDist, int cascadeCount,
            float cascade2Split, Vector3 cascade4Split,
            float depthBias, float normalBias,
            bool softShadowsSupported, int softShadowQuality, int addShadowRes)
        {
            UniversalRenderPipelineAsset rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(rpPath);
            if (rp == null) return null;

            ScriptableRendererData rendererData = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(rendererPath);
            SerializedObject so = new SerializedObject(rp);
            bool dirty = false;

            if (rendererData != null)
            {
                SerializedProperty listProp = so.FindProperty("m_RendererDataList");
                if (listProp != null && listProp.isArray && listProp.arraySize > 0)
                {
                    SerializedProperty elem0 = listProp.GetArrayElementAtIndex(0);
                    if (elem0.objectReferenceValue != rendererData)
                    {
                        elem0.objectReferenceValue = rendererData;
                        dirty = true;
                    }
                }
            }

            dirty |= SetFloatIfChanged(so.FindProperty("m_RenderScale"), renderScale, 0.001f);
            dirty |= SetIntIfChanged(so.FindProperty("m_MSAA"), msaa);
            dirty |= SetIntIfChanged(so.FindProperty("m_MainLightShadowmapResolution"), mainShadowRes);
            dirty |= SetFloatIfChanged(so.FindProperty("m_ShadowDistance"), shadowDist, 0.01f);
            dirty |= SetIntIfChanged(so.FindProperty("m_ShadowCascadeCount"), cascadeCount);
            dirty |= SetFloatIfChanged(so.FindProperty("m_Cascade2Split"), cascade2Split, 0.001f);
            dirty |= SetVector3IfChanged(so.FindProperty("m_Cascade4Split"), cascade4Split, 0.001f);
            dirty |= SetFloatIfChanged(so.FindProperty("m_ShadowDepthBias"), depthBias, 0.0005f);
            dirty |= SetFloatIfChanged(so.FindProperty("m_ShadowNormalBias"), normalBias, 0.001f);
            dirty |= SetBoolIfChanged(so.FindProperty("m_SoftShadowsSupported"), softShadowsSupported);
            dirty |= SetIntIfChanged(so.FindProperty("m_SoftShadowQuality"), softShadowQuality);
            dirty |= SetIntIfChanged(so.FindProperty("m_AdditionalLightsShadowmapResolution"), addShadowRes);
            dirty |= SetBoolIfChanged(so.FindProperty("m_MixedLightingSupported"), true);
            dirty |= SetBoolIfChanged(so.FindProperty("m_ReflectionProbeBoxProjection"), true);
            dirty |= SetBoolIfChanged(so.FindProperty("m_ReflectionProbeBlending"), true);
            dirty |= SetBoolIfChanged(so.FindProperty("m_RequireDepthTexture"), true);
            // Zero shaders sample _CameraOpaqueTexture — disabling eliminates a full-screen HDR color copy every frame.
            dirty |= SetBoolIfChanged(so.FindProperty("m_RequireOpaqueTexture"), false);
            // Strip unused URP feature keyword dimensions (zero cookies, zero rendering light layers, zero LOD crossfade,
            // zero Unity terrains in project) to cut ForwardLit shader variants ~8x with zero visual change.
            // Keep LensFlare post-process shader support enabled (true) because Unity 6000.6 PostProcess constructor
            // unconditionally loads LensFlareScreenSpace & LensFlareDataDriven passes; keeping them prevents all 8
            // stripped-shader errors in Player.log with zero runtime GPU cost (passes early-out when inactive) and
            // zero Lit shader variant overhead.
            dirty |= SetBoolIfChanged(so.FindProperty("m_SupportsLightCookies"), false);
            dirty |= SetBoolIfChanged(so.FindProperty("m_SupportsLightLayers"), false);
            dirty |= SetBoolIfChanged(so.FindProperty("m_EnableLODCrossFade"), false);
            dirty |= SetBoolIfChanged(so.FindProperty("m_SupportsTerrainHoles"), false);
            dirty |= SetBoolIfChanged(so.FindProperty("m_SupportDataDrivenLensFlare"), true);
            dirty |= SetBoolIfChanged(so.FindProperty("m_SupportScreenSpaceLensFlare"), true);

            if (dirty)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rp);
            }

            return rp;
        }

        private static void ConfigureRendererAsset(
            string rendererPath,
            bool ssaoActive, bool ssaoDownsample,
            float ssaoIntensity, float ssaoDirect, float ssaoRadius, float ssaoFalloff,
            float decalMaxDist)
        {
            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(rendererPath);
            if (subAssets == null) return;

            for (int i = 0; i < subAssets.Length; i++)
            {
                ScriptableRendererFeature feature = subAssets[i] as ScriptableRendererFeature;
                if (feature == null) continue;
                string typeName = feature.GetType().Name;

                if (string.Equals(feature.name, "ScreenSpaceAmbientOcclusion", StringComparison.OrdinalIgnoreCase) ||
                    typeName.IndexOf("ScreenSpaceAmbientOcclusion", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    SerializedObject so = new SerializedObject(feature);
                    bool dirty = false;
                    dirty |= SetBoolIfChanged(so.FindProperty("m_Active"), ssaoActive);
                    SerializedProperty settings = so.FindProperty("m_Settings");
                    if (settings != null)
                    {
                        dirty |= SetBoolIfChanged(settings.FindPropertyRelative("Downsample"), ssaoDownsample);
                        dirty |= SetFloatIfChanged(settings.FindPropertyRelative("Intensity"), ssaoIntensity, 0.001f);
                        dirty |= SetFloatIfChanged(settings.FindPropertyRelative("DirectLightingStrength"), ssaoDirect, 0.001f);
                        dirty |= SetFloatIfChanged(settings.FindPropertyRelative("Radius"), ssaoRadius, 0.001f);
                        dirty |= SetFloatIfChanged(settings.FindPropertyRelative("Falloff"), ssaoFalloff, 0.01f);
                    }
                    if (dirty)
                    {
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(feature);
                    }
                }
                else if (string.Equals(feature.name, "DecalRendererFeature", StringComparison.OrdinalIgnoreCase) ||
                         typeName.IndexOf("DecalRendererFeature", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    SerializedObject so = new SerializedObject(feature);
                    SerializedProperty settings = so.FindProperty("m_Settings");
                    if (settings != null && SetFloatIfChanged(settings.FindPropertyRelative("maxDrawDistance"), decalMaxDist, 0.01f))
                    {
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(feature);
                    }
                }
            }
        }

        private static void SyncPcQualitySettingsLevels(
            UniversalRenderPipelineAsset lowRp,
            UniversalRenderPipelineAsset balancedRp,
            UniversalRenderPipelineAsset ultraRp)
        {
            UnityEngine.Object[] qualityAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (qualityAssets == null || qualityAssets.Length == 0) return;

            SerializedObject qSo = new SerializedObject(qualityAssets[0]);
            SerializedProperty levelsProp = qSo.FindProperty("m_QualitySettings");
            if (levelsProp == null || !levelsProp.isArray || levelsProp.arraySize < 2) return;

            int pcIndex = FindQualityLevelPropIndex(levelsProp, TacOpsGraphicsSettings.QualityNameBalanced);
            if (pcIndex < 0) pcIndex = 1;

            // Keep index 0 ("Mobile" / WebGL) strictly untouched!
            // PC quality tiers default vSyncCount=0 so runtime TacOpsGraphicsSettings/TacOpsFrameRateGuard
            // controls the 120 FPS default & 60 FPS menu cap cleanly without broken D3D11 VSync transients.
            bool dirty = false;
            dirty |= ConfigureQualityLevelEntry(levelsProp.GetArrayElementAtIndex(pcIndex), TacOpsGraphicsSettings.QualityNameBalanced, balancedRp, aa: 2, aniso: 2, vsync: 0, skinWeights: 4);

            int lowIdx = EnsureClonedQualityLevel(levelsProp, pcIndex, TacOpsGraphicsSettings.QualityNameLow, ref dirty);
            if (lowIdx >= 0)
            {
                dirty |= ConfigureQualityLevelEntry(levelsProp.GetArrayElementAtIndex(lowIdx), TacOpsGraphicsSettings.QualityNameLow, lowRp, aa: 0, aniso: 1, vsync: 0, skinWeights: 2);
            }

            int ultraIdx = EnsureClonedQualityLevel(levelsProp, pcIndex, TacOpsGraphicsSettings.QualityNameUltra, ref dirty);
            if (ultraIdx >= 0)
            {
                dirty |= ConfigureQualityLevelEntry(levelsProp.GetArrayElementAtIndex(ultraIdx), TacOpsGraphicsSettings.QualityNameUltra, ultraRp, aa: 4, aniso: 2, vsync: 0, skinWeights: 4);
            }

            dirty |= SetIntIfChanged(qSo.FindProperty("m_CurrentQuality"), pcIndex);

            if (dirty)
            {
                qSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(qualityAssets[0]);
            }

            if (QualitySettings.GetQualityLevel() != pcIndex)
            {
                QualitySettings.SetQualityLevel(pcIndex, applyExpensiveChanges: false);
            }
        }

        private static int FindQualityLevelPropIndex(SerializedProperty levelsProp, string targetName)
        {
            for (int i = 0; i < levelsProp.arraySize; i++)
            {
                SerializedProperty nameProp = levelsProp.GetArrayElementAtIndex(i).FindPropertyRelative("name");
                if (nameProp != null && string.Equals(nameProp.stringValue, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        private static int EnsureClonedQualityLevel(SerializedProperty levelsProp, int templateIndex, string newName, ref bool dirty)
        {
            int existing = FindQualityLevelPropIndex(levelsProp, newName);
            if (existing >= 0) return existing;

            int newIndex = levelsProp.arraySize;
            levelsProp.InsertArrayElementAtIndex(templateIndex);
            // InsertArrayElementAtIndex duplicates templateIndex right at templateIndex+1; move it to end so indices 0 (Mobile) and 1 (PC) never shift!
            levelsProp.MoveArrayElement(templateIndex + 1, newIndex);
            SerializedProperty created = levelsProp.GetArrayElementAtIndex(newIndex);
            SerializedProperty nameProp = created.FindPropertyRelative("name");
            if (nameProp != null) nameProp.stringValue = newName;
            dirty = true;
            return newIndex;
        }

        private static bool ConfigureQualityLevelEntry(
            SerializedProperty levelProp, string name, UniversalRenderPipelineAsset rp,
            int aa, int aniso, int vsync, int skinWeights)
        {
            if (levelProp == null) return false;
            bool dirty = false;
            SerializedProperty nameProp = levelProp.FindPropertyRelative("name");
            if (nameProp != null && !string.Equals(nameProp.stringValue, name, StringComparison.Ordinal))
            {
                nameProp.stringValue = name;
                dirty = true;
            }
            if (rp != null)
            {
                SerializedProperty rpProp = levelProp.FindPropertyRelative("customRenderPipeline");
                if (rpProp != null && rpProp.objectReferenceValue != rp)
                {
                    rpProp.objectReferenceValue = rp;
                    dirty = true;
                }
            }
            dirty |= SetIntIfChanged(levelProp.FindPropertyRelative("antiAliasing"), aa);
            dirty |= SetIntIfChanged(levelProp.FindPropertyRelative("anisotropicTextures"), aniso);
            dirty |= SetIntIfChanged(levelProp.FindPropertyRelative("vSyncCount"), vsync);
            dirty |= SetIntIfChanged(levelProp.FindPropertyRelative("skinWeights"), skinWeights);
            return dirty;
        }

        private static int EnsureChineseFallbackGlyphs()
        {
            TMP_FontAsset cjkFallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(CjkFallbackFontPath);
            if (cjkFallback == null)
            {
                Debug.LogWarning($"[TacOpsLightingOverhaulV14] CJK fallback font missing at {CjkFallbackFontPath}");
                return -1;
            }

            string allChars = TacOpsLoc.GetAllChineseCharacters();
            cjkFallback.TryAddCharacters(allChars, out string missingAfterAdd, includeFontFeatures: false);
            EditorUtility.SetDirty(cjkFallback);
            if (cjkFallback.atlasTextures != null)
            {
                for (int i = 0; i < cjkFallback.atlasTextures.Length; i++)
                {
                    if (cjkFallback.atlasTextures[i] != null)
                    {
                        EditorUtility.SetDirty(cjkFallback.atlasTextures[i]);
                    }
                }
            }
            return string.IsNullOrEmpty(missingAfterAdd) ? 0 : missingAfterAdd.Length;
        }

        private static bool PatchSettingsUiInScene(Scene scene)
        {
            var shells = CollectSceneComponents<TacOpsShellController>(scene);
            if (shells.Count == 0) return false;

            TacOpsUiAssetsSO uiAssets = AssetDatabase.LoadAssetAtPath<TacOpsUiAssetsSO>("Assets/TacOps/UI/Sprites/TacOpsUiAssets.asset");
            if (uiAssets == null)
            {
                Debug.LogWarning("[TacOpsLightingOverhaulV14] TacOpsUiAssets.asset missing; skipping Settings UI strip patch.");
                return false;
            }

            bool anyPatched = false;
            for (int i = 0; i < shells.Count; i++)
            {
                TacOpsShellController shell = shells[i];
                if (shell == null) continue;

                SerializedObject sSo = new SerializedObject(shell);
                SerializedProperty slideProp = sSo.FindProperty("_settingsPanel.SlideRect");
                RectTransform settingsCard = slideProp != null ? slideProp.objectReferenceValue as RectTransform : null;
                if (settingsCard == null)
                {
                    Transform[] allTf = shell.GetComponentsInChildren<Transform>(true);
                    for (int j = 0; j < allTf.Length; j++)
                    {
                        if (string.Equals(allTf[j].name, "SettingsCard", StringComparison.Ordinal))
                        {
                            settingsCard = allTf[j] as RectTransform;
                            break;
                        }
                    }
                }
                if (settingsCard == null) continue;

                var extraBindings = new List<LocalizedTextBinding>(8);
                TacOpsUiAssembler.EnsureGraphicsSettingsStripOnCard(
                    settingsCard, uiAssets, extraBindings,
                    out UnityEngine.UI.Button[] qBtns, out TacOpsTactileButton[] qTacs,
                    out UnityEngine.UI.Button[] fBtns, out TacOpsTactileButton[] fTacs);
                shell.WirePhase18GraphicsSettings(qBtns, qTacs, fBtns, fTacs);
                shell.AppendLocalizedBindings(extraBindings);
                EditorUtility.SetDirty(shell);
                EditorUtility.SetDirty(settingsCard);
                anyPatched = true;
            }
            return anyPatched;
        }

        private static void UpdateSkyboxRotation()
        {
            Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(TacOpsSceneBuilder.SkyboxMatPath);
            if (skyMat == null) return;
            if (skyMat.HasProperty("_Rotation") && Mathf.Abs(skyMat.GetFloat("_Rotation") - SkyboxRotationDeg) > 0.01f)
            {
                skyMat.SetFloat("_Rotation", SkyboxRotationDeg);
                EditorUtility.SetDirty(skyMat);
            }
        }

        // =====================================================================
        // 3. PBR Energy-Conserving Environment & Natural Enemy Material Audit
        // =====================================================================

        private static int EnforceEnergyConservingEnvironmentMaterials()
        {
            var exactEnvOverrides = new Dictionary<string, (Color baseColor, float smoothness, float occ)>(StringComparer.Ordinal)
            {
                // Arena (Killhouse_Main)
                ["M_AsphaltFloor"]            = (new Color(0.96f, 0.97f, 1.00f, 1f), 0.68f, 0.72f),
                ["M_WeatheredConcrete"]       = (new Color(0.94f, 0.95f, 0.96f, 1f), 0.74f, 0.72f),
                ["M_OliveSteel"]              = (new Color(0.96f, 0.98f, 0.94f, 1f), 0.80f, 0.72f),
                ["M_RustSteel"]               = (new Color(0.97f, 0.95f, 0.93f, 1f), 0.80f, 0.72f),
                ["M_SandbagBurlap"]           = (new Color(0.91f, 0.90f, 0.87f, 1f), -1f,   0.74f),
                ["M_DarkGunmetal"]            = (new Color(0.96f, 0.97f, 1.00f, 1f), 0.82f, 0.68f),
                ["M_SteelGrating"]            = (new Color(0.96f, 0.98f, 1.00f, 1f), 0.82f, 0.64f),
                ["M_CratePolymer"]            = (new Color(0.95f, 0.97f, 0.93f, 1f), -1f,   0.72f),
                ["M_WoodPlanks"]              = (new Color(0.96f, 0.94f, 0.91f, 1f), -1f,   0.72f),

                // BreachHouse (lifted interior wall/floor albedos & softer AO for crisp indoor figure-ground readability)
                ["Mat_BH_Drywall"]            = (new Color(0.92f, 0.91f, 0.89f, 1f), -1f,   0.52f),
                ["Mat_BH_Concrete"]           = (new Color(1.00f, 1.00f, 1.00f, 1f), 0.58f, 0.48f),
                ["Mat_BH_YardConcrete"]       = (new Color(0.94f, 0.95f, 0.97f, 1f), 0.68f, 0.72f),
                ["Mat_BH_DarkMetal"]          = (new Color(1.00f, 1.00f, 1.00f, 1f), -1f,   0.44f),
                ["Mat_BH_StairGrating"]       = (new Color(0.98f, 0.99f, 1.00f, 1f), -1f,   0.54f),
                ["Mat_BH_GalvSteel"]          = (new Color(0.98f, 0.99f, 1.00f, 1f), -1f,   0.56f),
                ["Mat_BH_OfficeSteel"]        = (new Color(1.00f, 1.00f, 1.00f, 1f), -1f,   0.48f),

                // HarborDepot
                ["Mat_HD_DarkSteel"]          = (new Color(0.96f, 0.98f, 1.00f, 1f), -1f,   0.70f),
                ["Mat_HD_SlateSteel"]         = (new Color(0.96f, 0.98f, 1.00f, 1f), -1f,   0.72f),
                ["Mat_HD_TireRubber"]         = (new Color(0.94f, 0.95f, 0.97f, 1f), -1f,   0.72f),
                ["Mat_HD_Concrete"]           = (new Color(0.94f, 0.95f, 0.96f, 1f), 0.72f, 0.74f),
                ["Mat_HD_OlivePaint"]         = (new Color(0.96f, 0.97f, 0.94f, 1f), -1f,   0.74f),
                ["Mat_HD_Container_Navy"]     = (new Color(0.96f, 0.96f, 0.96f, 1f), -1f,   0.74f),
                ["Mat_HD_Container_Olive"]    = (new Color(0.96f, 0.96f, 0.96f, 1f), -1f,   0.74f),
                ["Mat_HD_Container_OxideRed"] = (new Color(0.96f, 0.96f, 0.96f, 1f), -1f,   0.74f),
                ["Mat_HD_Container_Tan"]      = (new Color(0.92f, 0.91f, 0.89f, 1f), -1f,   0.74f),
                ["Mat_HD_HescoFabric"]        = (new Color(0.90f, 0.89f, 0.86f, 1f), -1f,   0.76f),
                ["Mat_HD_SteelGrating"]       = (new Color(0.96f, 0.98f, 1.00f, 1f), -1f,   0.70f),
                ["Mat_HD_OffWhite"]           = (new Color(0.88f, 0.88f, 0.86f, 1f), -1f,   0.74f),
                ["Mat_HD_PortAsphaltYard"]    = (new Color(0.90f, 0.91f, 0.93f, 1f), 0.68f, 0.72f),
                ["Mat_HD_WarehouseFloor"]     = (new Color(0.94f, 0.94f, 0.92f, 1f), 0.78f, 0.68f),
                ["Mat_HD_MotorPoolLane"]      = (new Color(0.98f, 0.99f, 1.00f, 1f), 0.62f, 0.72f),
                ["Mat_HD_ContainerPad"]       = (new Color(0.92f, 0.90f, 0.86f, 1f), 0.64f, 0.72f),
                ["Mat_HD_PerimeterWall"]      = (new Color(0.92f, 0.92f, 0.91f, 1f), 0.62f, 0.74f),
                ["Mat_HD_ExteriorApron"]      = (new Color(0.86f, 0.88f, 0.90f, 1f), 0.54f, 0.68f),
                ["Mat_HD_DockGateSteel"]      = (new Color(0.94f, 0.96f, 0.99f, 1f), 0.70f, 0.68f),
                ["Mat_HD_MountainRidge"]      = (new Color(0.76f, 0.84f, 0.96f, 1f), 0.14f, 0.55f)
            };

            string[] envFolders =
            {
                "Assets/TacOps/Materials/Arena",
                "Assets/TacOps/Materials/BreachHouse",
                "Assets/TacOps/Materials/HarborDepot"
            };

            var valid = new List<string>(envFolders.Length);
            for (int i = 0; i < envFolders.Length; i++)
            {
                if (AssetDatabase.IsValidFolder(envFolders[i])) valid.Add(envFolders[i]);
            }
            if (valid.Count == 0) return 0;

            int updated = 0;
            string[] guids = AssetDatabase.FindAssets("t:Material", valid.ToArray());
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (path.IndexOf("/Decals/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || mat.shader == null) continue;
                if (mat.shader.name.IndexOf("Lit", StringComparison.OrdinalIgnoreCase) < 0) continue;

                bool dirty = false;
                if (exactEnvOverrides.TryGetValue(mat.name, out var spec))
                {
                    if (mat.HasProperty(BaseColorId))
                    {
                        Color cur = mat.GetColor(BaseColorId);
                        Color next = new Color(spec.baseColor.r, spec.baseColor.g, spec.baseColor.b, cur.a);
                        if (!ColorsClose(cur, next)) { mat.SetColor(BaseColorId, next); dirty = true; }
                    }
                    if (spec.smoothness >= 0f && mat.HasProperty(SmoothnessId) && Mathf.Abs(mat.GetFloat(SmoothnessId) - spec.smoothness) > 0.002f)
                    {
                        mat.SetFloat(SmoothnessId, spec.smoothness);
                        dirty = true;
                    }
                    if (spec.occ >= 0f && mat.HasProperty(OcclusionStrengthId) && Mathf.Abs(mat.GetFloat(OcclusionStrengthId) - spec.occ) > 0.002f)
                    {
                        mat.SetFloat(OcclusionStrengthId, spec.occ);
                        dirty = true;
                    }
                }
                else if (mat.HasProperty(BaseColorId))
                {
                    // Safety clamp: no environment Lit material may ever reflect > 1.0 energy.
                    Color cur = mat.GetColor(BaseColorId);
                    if (cur.r > 1.001f || cur.g > 1.001f || cur.b > 1.001f)
                    {
                        mat.SetColor(BaseColorId, new Color(Mathf.Min(cur.r, 1f), Mathf.Min(cur.g, 1f), Mathf.Min(cur.b, 1f), cur.a));
                        dirty = true;
                    }
                }

                if (string.Equals(mat.name, "Mat_HD_MountainRidge", StringComparison.Ordinal))
                {
                    if (mat.HasProperty(BumpScaleId) && Mathf.Abs(mat.GetFloat(BumpScaleId) - 1.35f) > 0.005f)
                    {
                        mat.SetFloat(BumpScaleId, 1.35f);
                        dirty = true;
                    }
                    if (mat.HasProperty(SpecularHighlightsId) && mat.GetFloat(SpecularHighlightsId) > 0.01f)
                    {
                        mat.SetFloat(SpecularHighlightsId, 0f);
                        dirty = true;
                    }
                    if (!mat.IsKeywordEnabled("_SPECULARHIGHLIGHTS_OFF"))
                    {
                        mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                        dirty = true;
                    }
                    if (mat.HasProperty(ReceiveShadowsId) && mat.GetFloat(ReceiveShadowsId) > 0.01f)
                    {
                        mat.SetFloat(ReceiveShadowsId, 0f);
                        dirty = true;
                    }
                    if (!mat.IsKeywordEnabled("_RECEIVE_SHADOWS_OFF"))
                    {
                        mat.EnableKeyword("_RECEIVE_SHADOWS_OFF");
                        dirty = true;
                    }
                }

                if (string.Equals(mat.name, "Mat_HD_LightEmissive", StringComparison.Ordinal))
                {
                    if (mat.globalIlluminationFlags != MaterialGlobalIlluminationFlags.BakedEmissive)
                    {
                        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                        dirty = true;
                    }
                }

                if (dirty)
                {
                    EditorUtility.SetDirty(mat);
                    updated++;
                }
            }

            return updated;
        }

        private static int EnforceNaturalEnemyMaterials()
        {
            const string enemyMatFolder = "Assets/TacOps/Materials/Enemies";
            if (!AssetDatabase.IsValidFolder(enemyMatFolder)) return 0;

            var enemySpecs = new Dictionary<string, (Color bc, float occ, bool keepEmission, Color emHdr)>(StringComparer.Ordinal)
            {
                ["Mat_Enemy_Rifleman_Uniform"]   = (new Color(0.97f, 1.00f, 0.95f, 1f), 0.40f, false, Color.black),
                ["Mat_Enemy_Rifleman_Gear"]      = (new Color(0.97f, 0.96f, 0.91f, 1f), 0.40f, false, Color.black),
                ["Mat_Enemy_Helmet_Olive"]       = (new Color(0.96f, 0.99f, 0.92f, 1f), 0.38f, false, Color.black),
                ["Mat_Enemy_Rifleman_TacGear"]   = (new Color(0.98f, 0.97f, 0.95f, 1f), 0.42f, false, Color.black),
                ["Mat_Enemy_Boots_Tan"]          = (new Color(0.95f, 0.93f, 0.90f, 1f), 0.42f, false, Color.black),

                ["Mat_Enemy_Rusher_Uniform"]     = (new Color(0.96f, 0.98f, 1.00f, 1f), 0.38f, false, Color.black),
                ["Mat_Enemy_Rusher_Gear"]        = (new Color(0.98f, 0.98f, 1.00f, 1f), 0.40f, false, Color.black),
                ["Mat_Enemy_Helmet_Slate"]       = (new Color(0.96f, 0.98f, 1.00f, 1f), 0.38f, false, Color.black),
                ["Mat_Enemy_Rusher_TacGear"]     = (new Color(0.98f, 0.98f, 1.00f, 1f), 0.40f, false, Color.black),
                ["Mat_Enemy_Rusher_CrimsonTrim"] = (new Color(1.00f, 0.86f, 0.84f, 1f), 0.38f, true,  new Color(0.42f, 0.08f, 0.07f)),

                ["Mat_Enemy_Heavy_UnderSuit"]    = (new Color(0.97f, 0.99f, 0.96f, 1f), 0.40f, false, Color.black),
                ["Mat_Enemy_Heavy_Armor"]        = (new Color(0.96f, 0.98f, 1.00f, 1f), 0.42f, false, Color.black),
                ["Mat_Enemy_Heavy_Gear"]         = (new Color(0.97f, 0.98f, 0.93f, 1f), 0.42f, false, Color.black),
                ["Mat_Enemy_Heavy_TacGear"]      = (new Color(0.98f, 0.97f, 0.96f, 1f), 0.42f, false, Color.black),
                ["Mat_Enemy_Heavy_HazardTrim"]   = (new Color(1.00f, 0.88f, 0.84f, 1f), 0.38f, true,  new Color(0.45f, 0.10f, 0.07f)),

                ["Mat_Enemy_Commander_Armor"]    = (new Color(0.95f, 0.98f, 1.00f, 1f), 0.40f, false, Color.black),
                ["Mat_Enemy_Commander_Trim"]     = (new Color(1.00f, 0.74f, 0.24f, 1f), 0.38f, true,  new Color(0.55f, 0.32f, 0.06f)),
                ["Mat_Enemy_Commander_Visor"]    = (new Color(1.00f, 0.56f, 0.22f, 1f), 0.38f, true,  new Color(1.0f, 0.42f, 0.10f) * 2.20f),

                ["Mat_Enemy_Skin"]               = (new Color(0.98f, 0.96f, 0.94f, 1f), 0.38f, false, Color.black),
                ["Mat_Enemy_TacGear_Dark"]       = (new Color(0.97f, 0.98f, 1.00f, 1f), 0.43f, false, Color.black),
                ["Mat_Enemy_WeaponMetal"]        = (new Color(0.96f, 0.98f, 1.00f, 1f), 0.44f, false, Color.black),
                ["Mat_Enemy_BrassAmmo"]          = (new Color(1.00f, 0.98f, 0.94f, 1f), 0.42f, false, Color.black),
                ["Mat_Enemy_Visor_Amber"]        = (new Color(1.00f, 0.98f, 0.94f, 1f), 0.38f, true,  new Color(1.0f, 0.68f, 0.08f) * 1.40f),
                ["Mat_Enemy_Visor_Crimson"]      = (new Color(1.00f, 0.94f, 0.94f, 1f), 0.38f, true,  new Color(1.0f, 0.24f, 0.18f) * 1.65f)
            };

            int updated = 0;
            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { enemyMatFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || mat.shader == null) continue;
                if (mat.shader.name.IndexOf("Lit", StringComparison.OrdinalIgnoreCase) < 0) continue;

                bool dirty = false;
                if (enemySpecs.TryGetValue(mat.name, out var spec))
                {
                    if (mat.HasProperty(BaseColorId))
                    {
                        Color cur = mat.GetColor(BaseColorId);
                        if (!ColorsClose(cur, spec.bc)) { mat.SetColor(BaseColorId, spec.bc); dirty = true; }
                    }
                    if (mat.HasProperty(OcclusionStrengthId) && Mathf.Abs(mat.GetFloat(OcclusionStrengthId) - spec.occ) > 0.002f)
                    {
                        mat.SetFloat(OcclusionStrengthId, spec.occ);
                        dirty = true;
                    }
                    if (!spec.keepEmission)
                    {
                        if (mat.IsKeywordEnabled("_EMISSION")) { mat.DisableKeyword("_EMISSION"); dirty = true; }
                        if (mat.HasProperty(EmissionMapId) && mat.GetTexture(EmissionMapId) != null) { mat.SetTexture(EmissionMapId, null); dirty = true; }
                        if (mat.HasProperty(EmissionColorId) && !ColorsClose(mat.GetColor(EmissionColorId), Color.black))
                        {
                            mat.SetColor(EmissionColorId, Color.black);
                            dirty = true;
                        }
                        if (mat.globalIlluminationFlags != MaterialGlobalIlluminationFlags.EmissiveIsBlack)
                        {
                            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                            dirty = true;
                        }
                    }
                    else
                    {
                        if (!mat.IsKeywordEnabled("_EMISSION")) { mat.EnableKeyword("_EMISSION"); dirty = true; }
                        if (mat.HasProperty(EmissionColorId) && !ColorsClose(mat.GetColor(EmissionColorId), spec.emHdr))
                        {
                            mat.SetColor(EmissionColorId, spec.emHdr);
                            dirty = true;
                        }
                    }
                }
                else if (mat.HasProperty(BaseColorId))
                {
                    Color cur = mat.GetColor(BaseColorId);
                    if (cur.r > 1.001f || cur.g > 1.001f || cur.b > 1.001f)
                    {
                        mat.SetColor(BaseColorId, new Color(Mathf.Min(cur.r, 1f), Mathf.Min(cur.g, 1f), Mathf.Min(cur.b, 1f), cur.a));
                        dirty = true;
                    }
                }

                if (dirty)
                {
                    EditorUtility.SetDirty(mat);
                    updated++;
                }
            }

            return updated;
        }

        // =====================================================================
        // 4. Grounding Contact-Shadow & Sun-Shaft Saved Materials + Enemy Prefabs
        // =====================================================================

        private static GroundingMaterials EnsureGroundingAndShaftMaterials()
        {
            Shader contactShader = Shader.Find(ContactShadowShaderName);
            if (contactShader == null)
            {
                throw new InvalidOperationException($"Shader '{ContactShadowShaderName}' not found. Ensure Assets/TacOps/Shaders/TacOps_ContactShadow.shader compiled cleanly.");
            }
            Shader shaftShader = Shader.Find(SunShaftShaderName);
            if (shaftShader == null)
            {
                throw new InvalidOperationException($"Shader '{SunShaftShaderName}' not found. Ensure Assets/TacOps/Shaders/TacOps_SunShaft.shader compiled cleanly.");
            }

            Color coolShadowTint = new Color(0.03f, 0.045f, 0.075f, 1.0f);

            var gm = new GroundingMaterials
            {
                Truck     = CreateOrUpdateContactShadowMat(ContactShadowTruckMatPath, contactShader, coolShadowTint, 0.58f, new Vector2(0.37f, 0.39f), 0.16f, 0.22f),
                Forklift  = CreateOrUpdateContactShadowMat(ContactShadowForkliftMatPath, contactShader, coolShadowTint, 0.52f, new Vector2(0.36f, 0.38f), 0.18f, 0.22f),
                Heavy     = CreateOrUpdateContactShadowMat(ContactShadowBaseMatPath, contactShader, coolShadowTint, 0.46f, new Vector2(0.40f, 0.40f), 0.14f, 0.19f),
                Medium    = CreateOrUpdateContactShadowMat(ContactShadowMediumMatPath, contactShader, coolShadowTint, 0.38f, new Vector2(0.39f, 0.37f), 0.16f, 0.21f),
                Crate     = CreateOrUpdateContactShadowMat(ContactShadowCrateMatPath, contactShader, coolShadowTint, 0.34f, new Vector2(0.38f, 0.38f), 0.14f, 0.20f),
                EnemyFoot = CreateOrUpdateContactShadowMat(EnemyFootShadowMatPath, contactShader, coolShadowTint, 0.46f, new Vector2(0.38f, 0.38f), 0.50f, 0.24f),
                SunShaft  = CreateOrUpdateSunShaftMat(SunShaftMatPath, shaftShader)
            };
            return gm;
        }

        private static Material CreateOrUpdateContactShadowMat(
            string assetPath,
            Shader shader,
            Color shadowColor,
            float opacity,
            Vector2 rectHalfSize,
            float cornerRadius,
            float softness)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(assetPath) };
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetColor(ShadowColorId, shadowColor);
            mat.SetFloat(OpacityId, opacity);
            mat.SetVector(RectHalfSizeId, new Vector4(rectHalfSize.x, rectHalfSize.y, 0f, 0f));
            mat.SetFloat(CornerRadiusId, cornerRadius);
            mat.SetFloat(SoftnessId, softness);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateSunShaftMat(string assetPath, Shader shader)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(assetPath) };
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            // Calibrated warm golden skylight haze (#FFF0D2, intensity 0.20) — crisp volumetric beams against dark rafters without obscuring enemies!
            mat.SetColor(ShaftColorId, ParseHex("#FFF0D2", new Color(1.0f, 0.941f, 0.824f, 1.0f)));
            mat.SetFloat(ShaftIntensityId, 0.20f);
            mat.SetFloat(ShaftSoftDepthFadeId, 1.60f);
            mat.SetFloat(ShaftEdgePowerId, 1.85f);
            mat.SetFloat(ShaftTopFadeId, 0.18f);
            mat.SetFloat(ShaftBottomFadeId, 0.36f);
            mat.SetFloat(ShaftFresnelFadeId, 1.15f);
            mat.SetFloat(ShaftNoiseSpeedId, 0.14f);
            mat.SetFloat(ShaftNoiseStrengthId, 0.20f);
            mat.SetFloat(ShaftNearCamFadeId, 2.00f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static int WireEnemyGroundShadowPrefabs(Material footShadowMat)
        {
            if (footShadowMat == null) return 0;
            int wired = 0;

            for (int i = 0; i < EnemyPrefabPaths.Length; i++)
            {
                string prefabPath = EnemyPrefabPaths[i];
                if (!File.Exists(prefabPath))
                {
                    Debug.LogWarning($"[TacOpsLightingOverhaulV14] Enemy prefab not found: {prefabPath}");
                    continue;
                }

                GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
                try
                {
                    TacOpsEnemyGroundShadow shadow = contents.GetComponent<TacOpsEnemyGroundShadow>();
                    if (shadow == null)
                    {
                        shadow = contents.AddComponent<TacOpsEnemyGroundShadow>();
                    }

                    bool isHeavy = prefabPath.IndexOf("Heavy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   prefabPath.IndexOf("Commander", StringComparison.OrdinalIgnoreCase) >= 0;
                    float standScale = isHeavy ? 0.94f : 0.82f;
                    float crouchScale = isHeavy ? 1.06f : 0.94f;
                    float baseOpacity = isHeavy ? 0.50f : 0.46f;

                    shadow.ConfigureShadowMaterial(footShadowMat, baseOpacity);
                    SerializedObject so = new SerializedObject(shadow);
                    SerializedProperty matProp = so.FindProperty("_shadowMaterial");
                    if (matProp != null) matProp.objectReferenceValue = footShadowMat;
                    SetFloatIfChanged(so.FindProperty("_standingScale"), standScale, 0.001f);
                    SetFloatIfChanged(so.FindProperty("_crouchingScale"), crouchScale, 0.001f);
                    SetFloatIfChanged(so.FindProperty("_groundOffset"), 0.012f, 0.0005f);
                    SetFloatIfChanged(so.FindProperty("_baseOpacity"), baseOpacity, 0.001f);
                    SetFloatIfChanged(so.FindProperty("_maxAirborneHeight"), 1.65f, 0.005f);
                    so.ApplyModifiedPropertiesWithoutUndo();

                    // Ensure all enemy SkinnedMeshRenderers/MeshRenderers sample dense 3D LightProbes cleanly.
                    Renderer[] renderers = contents.GetComponentsInChildren<Renderer>(true);
                    for (int r = 0; r < renderers.Length; r++)
                    {
                        renderers[r].lightProbeUsage = LightProbeUsage.BlendProbes;
                        renderers[r].reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                    }

                    PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
                    wired++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }

            return wired;
        }

        // =====================================================================
        // 5. Dedicated Unity 6 GPU Progressive LightingSettings Asset
        // =====================================================================

        private static LightingSettings GetOrCreateLightingSettings(float lightmapResolution)
        {
            LightingSettings ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingSettingsAssetPath);
            if (ls == null)
            {
                ls = new LightingSettings { name = "TacOps_LightingSettings_V14" };
                AssetDatabase.CreateAsset(ls, LightingSettingsAssetPath);
            }

            ls.bakedGI = true;
            ls.realtimeGI = false;
            ls.realtimeEnvironmentLighting = false;
            ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            ls.mixedBakeMode = MixedLightingMode.IndirectOnly; // BakedIndirect: crisp 4096 real-time sun shadows + 3-bounce indirect lightmaps, zero destructible shadow ghosts!
            ls.directionalityMode = LightmapsMode.CombinedDirectional;

            ls.minBounces = 2;
            ls.maxBounces = 3;
            ls.indirectScale = 2.15f;
            ls.albedoBoost = 1.32f;

            // Balanced baked GI corner & crevice AO: rich physical grounding with readable -Y ceiling bounce.
            ls.ao = true;
            ls.aoMaxDistance = 1.55f;
            ls.aoExponentIndirect = 0.92f;
            ls.aoExponentDirect = 0.24f;

            ls.lightmapResolution = lightmapResolution;
            ls.indirectResolution = 1.5f;
            ls.lightmapMaxSize = 1024;
            ls.lightmapPadding = 4;
            ls.lightmapCompression = LightmapCompression.HighQuality;
            ls.repackUnderutilizedLightmaps = true;

            ls.sampling = LightingSettings.Sampling.Fixed;
            ls.directSampleCount = 32;
            ls.indirectSampleCount = 192;
            ls.environmentSampleCount = 128;
            ls.lightProbeSampleCountMultiplier = 4.0f;
            ls.environmentImportanceSampling = true;

            ls.filteringMode = LightingSettings.FilterMode.Auto;
            ls.denoiserTypeDirect = LightingSettings.DenoiserType.OpenImage;
            ls.denoiserTypeIndirect = LightingSettings.DenoiserType.OpenImage;
            ls.denoiserTypeAO = LightingSettings.DenoiserType.OpenImage;
            ls.filterTypeDirect = LightingSettings.FilterType.Gaussian;
            ls.filterTypeIndirect = LightingSettings.FilterType.ATrous;
            ls.filterTypeAO = LightingSettings.FilterType.ATrous;
            ls.prioritizeView = false;

            EditorUtility.SetDirty(ls);
            return ls;
        }

        // =====================================================================
        // 6. Scene Direct, Skybox Ambient & Mixed Interior Practical Lights
        // =====================================================================

        private static Light EnforceSceneDirectAndAmbientLighting(Scene scene, string sceneName, ref SceneBakeSummary summary)
        {
            Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(TacOpsSceneBuilder.SkyboxMatPath);
            if (skyMat != null)
            {
                RenderSettings.skybox = skyMat;
            }

            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = AmbientIntensity;
            RenderSettings.subtractiveShadowColor = ParseHex(SubtractiveShadowHex, new Color(0.353f, 0.439f, 0.565f, 1f));
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = ReflectionIntensity;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = ParseHex(HorizonFogHex, new Color(0.753f, 0.796f, 0.878f, 1f));
            RenderSettings.fogDensity = HorizonFogDensity;

            var allLights = CollectSceneComponents<Light>(scene);
            var toDestroy = new List<GameObject>();
            Light keySun = null;

            bool isHarbor = sceneName.IndexOf("HarborDepot", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isBreach = sceneName.IndexOf("BreachHouse", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isKillhouse = sceneName.IndexOf("Killhouse", StringComparison.OrdinalIgnoreCase) >= 0;

            Color warmNeutral = ParseHex("#FFF2DD", new Color(1.000f, 0.949f, 0.867f, 1f));
            Color coolIndustrial = ParseHex("#E8F2FF", new Color(0.910f, 0.949f, 1.000f, 1f));

            for (int i = 0; i < allLights.Count; i++)
            {
                Light l = allLights[i];
                if (l == null) continue;
                string lname = l.gameObject.name;

                if (string.Equals(lname, "DirectionalFillLight_SkyBounce", StringComparison.OrdinalIgnoreCase))
                {
                    toDestroy.Add(l.gameObject);
                    continue;
                }

                if (l.type == LightType.Directional)
                {
                    if (string.Equals(lname, "DirectionalKeyLight_DaySun", StringComparison.OrdinalIgnoreCase) || keySun == null)
                    {
                        keySun = l;
                        l.transform.rotation = Quaternion.Euler(SunPitchDeg, SunYawDeg, 0f);
                        l.lightmapBakeType = LightmapBakeType.Mixed;
                        l.color = ParseHex(SunColorHex, new Color(1.0f, 0.933f, 0.831f, 1f));
                        l.intensity = SunIntensity;
                        l.bounceIntensity = SunBounceIntensity;
                        l.shadows = LightShadows.Soft;
                        l.shadowStrength = SunShadowStrength;
                        l.shadowBias = SunShadowBias;
                        l.shadowNormalBias = SunShadowNormalBias;
                        RenderSettings.sun = l;
                        EditorUtility.SetDirty(l);
                    }
                    continue;
                }

                // Skip dynamic gameplay/muzzle/resupply lights attached to player, enemies, or resupply prefabs.
                if (IsInsideDynamicHierarchy(l.transform))
                {
                    continue;
                }

                if (l.type == LightType.Point)
                {
                    // Baked indoor practicals: direct + soft shadows + multi-bounce GI baked offline into
                    // Directional Lightmaps & 3D LightProbes -> ZERO real-time point-light shadow passes (was 18/frame!).
                    l.lightmapBakeType = LightmapBakeType.Baked;
                    l.bounceIntensity = isKillhouse ? 1.80f : (isBreach ? 2.45f : 2.05f);
                    summary.MixedPointLights++;

                    bool heroShadow = false;
                    if (isHarbor)
                    {
                        heroShadow = string.Equals(lname, "Pool_WH_Lamp_1F_Center", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(lname, "Pool_WH_Lamp_2F_AtriumWS", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(lname, "Pool_WH_Lamp_2F_AtriumES", StringComparison.OrdinalIgnoreCase);

                        if (string.Equals(lname, "Pool_WH_Lamp_1F_Center", StringComparison.OrdinalIgnoreCase))
                        {
                            l.color = warmNeutral; l.intensity = 16.0f; l.range = 15.0f;
                        }
                        else if (string.Equals(lname, "Pool_WH_Lamp_2F_AtriumWS", StringComparison.OrdinalIgnoreCase))
                        {
                            l.color = warmNeutral; l.intensity = 16.5f; l.range = 15.0f;
                        }
                        else if (string.Equals(lname, "Pool_WH_Lamp_2F_AtriumES", StringComparison.OrdinalIgnoreCase))
                        {
                            l.color = coolIndustrial; l.intensity = 16.5f; l.range = 15.0f;
                        }
                        else if (lname.StartsWith("Pool_WH_Lamp_1F_", StringComparison.OrdinalIgnoreCase))
                        {
                            l.intensity = 10.5f;
                            l.range = 12.0f;
                        }
                        else if (lname.StartsWith("Pool_WH_Lamp_2F_Atrium", StringComparison.OrdinalIgnoreCase))
                        {
                            l.intensity = 11.0f;
                            l.range = 13.5f;
                        }
                        else if (lname.StartsWith("Pool_WH_Lamp_2F_", StringComparison.OrdinalIgnoreCase))
                        {
                            l.intensity = 10.0f;
                            l.range = 12.5f;
                        }
                        else if (lname.IndexOf("Tunnel", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            l.color = warmNeutral; l.intensity = 12.0f; l.range = 11.0f;
                        }
                        else if (lname.IndexOf("UnderOverpass", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            l.intensity = 8.5f; l.range = 12.0f;
                        }
                        else if (lname.IndexOf("WestShed", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            l.color = warmNeutral; l.intensity = 9.8f; l.range = 11.5f;
                        }
                    }
                    else if (isBreach)
                    {
                        heroShadow = string.Equals(lname, "Bounce_1F_Reception", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(lname, "Bounce_1F_CargoHall_S", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(lname, "Bounce_1F_CargoHall_N", StringComparison.OrdinalIgnoreCase);

                        Color warmFocal = new Color(1.000f, 0.914f, 0.768f, 1f);
                        Color coolFocal = new Color(0.845f, 0.918f, 1.000f, 1f);
                        Color neutralFill = new Color(0.933f, 0.961f, 1.000f, 1f);

                        if (heroShadow)
                        {
                            bool isCool = string.Equals(lname, "Bounce_1F_CargoHall_S", StringComparison.OrdinalIgnoreCase);
                            l.color = isCool ? coolFocal : warmFocal;
                            l.intensity = 21.5f;
                            l.range = 14.0f;
                        }
                        else if (lname.IndexOf("Tunnel", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            l.color = warmFocal; l.intensity = 16.0f; l.range = 12.5f;
                        }
                        else if (lname.IndexOf("AtriumStair", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            l.color = neutralFill; l.intensity = 16.0f; l.range = 14.5f;
                        }
                        else if (lname.IndexOf("BoilerRoom", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 lname.IndexOf("CentralCrossroads", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            l.color = lname.IndexOf("BoilerRoom", StringComparison.OrdinalIgnoreCase) >= 0 ? warmFocal : coolFocal;
                            l.intensity = 16.5f; l.range = 14.0f;
                        }
                        else if (lname.StartsWith("Bounce_1F_", StringComparison.OrdinalIgnoreCase))
                        {
                            l.intensity = 15.0f; l.range = 13.8f;
                        }
                        else if (lname.StartsWith("Bounce_2F_", StringComparison.OrdinalIgnoreCase))
                        {
                            l.intensity = 14.0f; l.range = 14.0f;
                        }
                        else
                        {
                            l.intensity = 14.5f; l.range = 13.5f;
                        }
                    }
                    else if (isKillhouse)
                    {
                        if (lname.IndexOf("SouthTunnel", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            l.intensity = 12.0f; l.range = 10.5f;
                        }
                        else if (lname.IndexOf("ContainerBounce", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            l.intensity = 4.8f; l.range = 10.5f;
                        }
                        else if (lname.IndexOf("SouthAlley", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            l.intensity = 5.2f; l.range = 10.5f;
                        }
                        else if (lname.IndexOf("NorthCatwalk_UnderDaylightFill", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 lname.IndexOf("EastVestibule", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            l.intensity = 9.8f; l.range = 12.0f;
                        }
                        else if (lname.IndexOf("Staging_DaylightFill_Center", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            l.intensity = 8.8f; l.range = 12.0f;
                        }
                        else
                        {
                            l.intensity = 7.6f; l.range = 11.0f;
                        }
                    }

                    if (heroShadow)
                    {
                        l.shadows = LightShadows.Soft;
                        l.shadowStrength = 0.68f;
                        SerializedObject lSo = new SerializedObject(l);
                        if (SetFloatIfChanged(lSo.FindProperty("m_ShadowRadius"), 0.40f, 0.001f))
                        {
                            lSo.ApplyModifiedPropertiesWithoutUndo();
                        }
                        summary.ShadowCastingPointLights++;
                    }
                    else
                    {
                        l.shadows = LightShadows.None;
                    }

                    EditorUtility.SetDirty(l);
                }
                else if (l.type == LightType.Spot && lname.IndexOf("AmberFloodSpot", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    l.lightmapBakeType = LightmapBakeType.Baked;
                    l.intensity = Mathf.Min(l.intensity, 14.0f);
                    l.bounceIntensity = 1.15f;
                    l.range = Mathf.Min(l.range, 28.0f);
                    l.shadows = LightShadows.None;
                    EditorUtility.SetDirty(l);
                }
            }

            for (int i = 0; i < toDestroy.Count; i++)
            {
                UnityEngine.Object.DestroyImmediate(toDestroy[i]);
                summary.FakeFillLightsRemoved++;
            }

            // Ensure shared GlobalPostProcessVolume references TacOps_VolumeProfile.asset.
            VolumeProfile profile = TacOpsSceneBuilder.ConfigureDaylightVolumeProfile();
            var volumes = CollectSceneComponents<Volume>(scene);
            for (int i = 0; i < volumes.Count; i++)
            {
                if (volumes[i].isGlobal && profile != null && volumes[i].sharedProfile != profile)
                {
                    volumes[i].sharedProfile = profile;
                    EditorUtility.SetDirty(volumes[i]);
                }
            }

            return keySun;
        }

        // =====================================================================
        // 7. Static GI Classification (Zero Shadow Ghosts on Destructibles!)
        // =====================================================================

        private static void ClassifySceneStaticGiFlags(Scene scene, ref SceneBakeSummary summary)
        {
            const StaticEditorFlags giStaticFlags =
                StaticEditorFlags.ContributeGI |
                StaticEditorFlags.ReflectionProbeStatic |
                StaticEditorFlags.OccludeeStatic;

            var renderers = CollectSceneComponents<Renderer>(scene);
            for (int i = 0; i < renderers.Count; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                GameObject go = r.gameObject;

                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
                {
                    ClearContributeGi(go);
                    continue;
                }

                if (r is SkinnedMeshRenderer)
                {
                    ClearContributeGi(go);
                    r.lightProbeUsage = LightProbeUsage.BlendProbes;
                    r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                    summary.DynamicExcludedRenderers++;
                    continue;
                }

                MeshRenderer mr = r as MeshRenderer;
                if (mr == null)
                {
                    ClearContributeGi(go);
                    continue;
                }

                // Exclude dynamic, destructible, interactive, player, bot, or helper objects from ContributeGI.
                if (IsInsideDynamicHierarchy(go.transform) || IsTransparentOrUnlitRenderer(mr))
                {
                    ClearContributeGi(go);
                    mr.lightProbeUsage = LightProbeUsage.BlendProbes;
                    mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                    summary.DynamicExcludedRenderers++;
                    continue;
                }

                // Exclude distant coastal skyline & meshes outside +-70m so 0 lightmap texels are wasted on the 836m mountain ring.
                if (IsDistantSkylineOrOutOfBounds(go.transform, mr.bounds))
                {
                    ClearContributeGi(go);
                    // Preserve ReflectionProbeStatic so distant cranes, water & ridges remain visible in baked HDR cubemaps.
                    StaticEditorFlags cur = GameObjectUtility.GetStaticEditorFlags(go);
                    cur &= ~StaticEditorFlags.ContributeGI;
                    cur |= StaticEditorFlags.ReflectionProbeStatic;
                    GameObjectUtility.SetStaticEditorFlags(go, cur);
                    mr.lightProbeUsage = LightProbeUsage.Off;
                    mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    summary.SkylineExcludedRenderers++;
                    continue;
                }

                // Valid static architecture or heavy cover -> enable ContributeGI | ReflectionProbeStatic | OccludeeStatic!
                StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(go);
                flags |= giStaticFlags;
                GameObjectUtility.SetStaticEditorFlags(go, flags);

                bool hasEmissiveLamp = HasBakedEmissiveMaterial(mr);
                if (ShouldUseLightProbesForStaticThinMesh(go.transform) && !hasEmissiveLamp)
                {
                    // Still casts crisp baked shadows & AO into surrounding lightmaps while receiving GI via dense LightProbes
                    // (prevents hundreds of thin roof-truss / railing / duct struts from fragmenting lightmap atlases).
                    mr.receiveGI = ReceiveGI.LightProbes;
                    mr.lightProbeUsage = LightProbeUsage.BlendProbes;
                    mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                    mr.scaleInLightmap = 0.25f;
                    summary.StaticProbeRenderers++;
                }
                else
                {
                    mr.receiveGI = ReceiveGI.Lightmaps;
                    mr.lightProbeUsage = LightProbeUsage.BlendProbes;
                    mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                    mr.stitchLightmapSeams = true;
                    mr.scaleInLightmap = ResolveLightmapScale(go.transform, mr.bounds, hasEmissiveLamp);
                    summary.StaticLightmapRenderers++;
                }

                EditorUtility.SetDirty(go);
                EditorUtility.SetDirty(mr);
            }
        }

        private static void ClearContributeGi(GameObject go)
        {
            StaticEditorFlags cur = GameObjectUtility.GetStaticEditorFlags(go);
            if ((cur & StaticEditorFlags.ContributeGI) != 0)
            {
                cur &= ~StaticEditorFlags.ContributeGI;
                GameObjectUtility.SetStaticEditorFlags(go, cur);
                EditorUtility.SetDirty(go);
            }
        }

        private static bool IsInsideDynamicHierarchy(Transform tf)
        {
            Transform cur = tf;
            while (cur != null)
            {
                GameObject go = cur.gameObject;
                if (go.GetComponent<TacOpsDestructibleWall>() != null ||
                    go.GetComponent<TacOpsDestructibleCell>() != null ||
                    go.GetComponent<TacOpsDestructibleDoor>() != null ||
                    go.GetComponent<TacOpsBreakableGlass>() != null ||
                    go.GetComponent<TacOpsBreakableCrate>() != null ||
                    go.GetComponent<TacOpsExplosiveBarrel>() != null ||
                    go.GetComponent<TacOpsPropaneTank>() != null ||
                    go.GetComponent<TacOpsFireExtinguisher>() != null ||
                    go.GetComponent<TacOpsPhysicsProp>() != null ||
                    go.GetComponent<TacOpsResupplyStation>() != null ||
                    go.GetComponent<TacOpsEnemyAI>() != null ||
                    go.GetComponent<TacOpsEnemyGroundShadow>() != null ||
                    go.GetComponent<TacOpsPlayerMotor>() != null ||
                    go.GetComponent<TacOpsCameraRig>() != null ||
                    go.GetComponent<TacOpsWeaponController>() != null ||
                    go.GetComponent<TacOpsDebrisPool>() != null ||
                    go.GetComponent<Rigidbody>() != null ||
                    go.GetComponent<CharacterController>() != null ||
                    go.GetComponent<Animator>() != null ||
                    go.GetComponent<DecalProjector>() != null)
                {
                    return true;
                }

                string n = go.name;
                if (n.IndexOf("TacOps_Player", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Enemies_Runtime", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Destructibles_Breachables", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("SoftWalls_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("SoftWall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("BreakableGlass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("WoodCrates_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("ExplosiveBarrel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("PropaneTank", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("FireExtinguisher", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("ResupplyStation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("DebrisPool", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    string.Equals(n, ContactShadowRootName, StringComparison.Ordinal) ||
                    string.Equals(n, SunShaftRootName, StringComparison.Ordinal))
                {
                    return true;
                }

                // Destructible leaf panels placed inside a "Doors_" parent group (keeps concrete door frames static).
                if (n.StartsWith("Env_DestructibleDoor", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("Env_BreakableGlass", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("Env_SoftWall", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                cur = cur.parent;
            }
            return false;
        }

        private static bool IsTransparentOrUnlitRenderer(MeshRenderer mr)
        {
            Material[] mats = mr.sharedMaterials;
            if (mats == null || mats.Length == 0) return false;

            bool allTransparentOrCustom = true;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null || m.shader == null) continue;
                string sn = m.shader.name;
                if (string.Equals(sn, ContactShadowShaderName, StringComparison.Ordinal) ||
                    string.Equals(sn, SunShaftShaderName, StringComparison.Ordinal) ||
                    sn.IndexOf("Decal", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                bool isTransparent = (m.HasProperty(SurfaceId) && m.GetFloat(SurfaceId) >= 0.5f) || m.renderQueue >= 2900;
                if (!isTransparent)
                {
                    allTransparentOrCustom = false;
                }
            }
            return allTransparentOrCustom;
        }

        private static bool IsDistantSkylineOrOutOfBounds(Transform tf, Bounds bounds)
        {
            Transform cur = tf;
            while (cur != null)
            {
                string n = cur.name;
                if (n.IndexOf("Skyline", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("MountainRing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("ExteriorApron", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("HarborWater", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("SeaChannel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("QuaySeawall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("GantryCrane", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("SiloCluster", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("WarehouseBlock", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
                cur = cur.parent;
            }

            Vector3 c = bounds.center;
            if (Mathf.Abs(c.x) > SkylineMaxArenaExtent || Mathf.Abs(c.z) > SkylineMaxArenaExtent)
            {
                return true;
            }
            // Catch oversized world-skirt planes centered at origin (e.g. 500m apron/water slab).
            if (bounds.size.x > 160.0f || bounds.size.z > 160.0f)
            {
                return true;
            }
            return false;
        }

        private static bool HasBakedEmissiveMaterial(MeshRenderer mr)
        {
            Material[] mats = mr.sharedMaterials;
            if (mats == null) return false;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m != null && m.IsKeywordEnabled("_EMISSION") &&
                    (m.globalIlluminationFlags & MaterialGlobalIlluminationFlags.BakedEmissive) != 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool ShouldUseLightProbesForStaticThinMesh(Transform tf)
        {
            Transform cur = tf;
            while (cur != null)
            {
                string n = cur.name;
                if (n.IndexOf("CeilingTruss", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("VentDuct", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("RoofTruss", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("RoofSkylight", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("HighBayLight", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("WH_Lamp_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("BH_Lamp_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Railing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Guardrail", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("FloodlightTower", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
                cur = cur.parent;
            }
            return false;
        }

        private static float ResolveLightmapScale(Transform tf, Bounds bounds, bool hasEmissiveLamp)
        {
            if (hasEmissiveLamp) return 0.35f;

            string path = BuildHierarchyHint(tf);
            if (path.IndexOf("WarehouseFloor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("WH_2F_Slab", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("FloorSlab", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 1.0f;
            }
            // Huge exterior yard ground slabs: slightly coarser texel density keeps total baked lightmaps compact (~10-16 MB)
            if (bounds.size.x >= 35.0f && bounds.size.z >= 35.0f && bounds.size.y <= 2.5f)
            {
                return 0.62f;
            }
            if (path.IndexOf("Truck", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Forklift", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Container", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Hesco", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Generator", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Spool", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("GuardTower", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Sandbag", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Jersey", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Crate", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 0.65f;
            }
            if (path.IndexOf("Perimeter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("DockGate", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 0.72f;
            }
            return 0.90f;
        }

        // =====================================================================
        // 8. Dense Multi-Tier 3D LightProbeGroup Generation
        // =====================================================================

        private static void BuildDenseLightProbeGroup(Scene scene, string sceneName, ref SceneBakeSummary summary)
        {
            var raw = new List<Vector3>(1600);
            bool isHarbor = sceneName.IndexOf("HarborDepot", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isBreach = sceneName.IndexOf("BreachHouse", StringComparison.OrdinalIgnoreCase) >= 0;

            if (isHarbor)
            {
                // Warehouse 1F & 2F dense interior grid (4.5m spacing, 1F: 0.55/1.55/2.65, 2F: 3.95/4.95)
                AddGrid(raw, -16.5f, 16.5f, 4.5f, -13.5f, 13.5f, 4.5f, new[] { 0.55f, 1.55f, 2.65f, 3.95f, 4.95f });
                // Upper double-height atrium probes under open skylights
                AddGrid(raw, -14.0f, 14.0f, 5.5f, -7.0f, 7.0f, 5.5f, new[] { 5.95f });

                // West Checkpoint Breach Shed interior (X: -50..-41, Z: +12..+21)
                AddGrid(raw, -49.0f, -42.0f, 3.5f, 13.0f, 20.0f, 3.5f, new[] { 0.55f, 1.55f, 2.65f });

                // Exterior 3-lane yards (8.0m spacing, skipping central warehouse & shed interior)
                float[] extYs = { 0.65f, 1.75f, 3.60f };
                for (int yi = 0; yi < extYs.Length; yi++)
                {
                    for (float x = -52.0f; x <= 52.0f; x += 8.0f)
                    {
                        for (float z = -52.0f; z <= 52.0f; z += 8.0f)
                        {
                            bool insideWh = Mathf.Abs(x) <= 17.5f && Mathf.Abs(z) <= 14.5f;
                            bool insideShed = x >= -50.2f && x <= -40.8f && z >= 11.8f && z <= 21.2f;
                            if (insideWh || insideShed) continue;
                            raw.Add(new Vector3(x, extYs[yi], z));
                        }
                    }
                }

                // Doorway / indoor-outdoor light transition pairs along warehouse perimeter
                float[] doorXs = { -12.0f, -4.5f, 0.0f, 4.5f, 12.0f };
                for (int i = 0; i < doorXs.Length; i++)
                {
                    AddTransitionPair(raw, new Vector3(doorXs[i], 0f, -15.0f), Vector3.forward, 1.5f);
                    AddTransitionPair(raw, new Vector3(doorXs[i], 0f, +15.0f), Vector3.forward, 1.5f);
                }
                float[] doorZs = { -9.0f, -3.0f, 0.0f, 3.0f, 9.0f };
                for (int i = 0; i < doorZs.Length; i++)
                {
                    AddTransitionPair(raw, new Vector3(-18.0f, 0f, doorZs[i]), Vector3.right, 1.5f);
                    AddTransitionPair(raw, new Vector3(+18.0f, 0f, doorZs[i]), Vector3.right, 1.5f);
                }

                // East CQB shipping container tunnels
                AddTunnelLine(raw, new Vector3(27.0f, 0f, 0.0f), Vector3.right, 4.0f, 2.0f);
                AddTunnelLine(raw, new Vector3(39.0f, 0f, 19.5f), Vector3.forward, 4.0f, 2.0f);

                // East elevated sniper catwalk (underneath & on deck Y = 3.2m)
                for (float z = -8.0f; z <= 8.0f; z += 4.0f)
                {
                    raw.Add(new Vector3(36.0f, 0.65f, z));
                    raw.Add(new Vector3(36.0f, 1.70f, z));
                    raw.Add(new Vector3(36.0f, 3.85f, z));
                    raw.Add(new Vector3(36.0f, 4.90f, z));
                }

                // West & East Guard Towers (Y = 4.0m deck -> probes at 4.60m & 5.60m + stair landings)
                AddGuardTowerProbes(raw, new Vector3(-49.0f, 0f, -14.0f), Vector3.forward);
                AddGuardTowerProbes(raw, new Vector3(+49.0f, 0f, +26.0f), Vector3.back);
            }
            else if (isBreach)
            {
                // Zone 1 Warehouse dense interior grid (4.5m spacing, 1F: 0.55/1.55/2.65, 2F: 3.95/4.95)
                AddGrid(raw, -13.5f, 13.5f, 4.5f, -10.5f, 10.5f, 4.5f, new[] { 0.55f, 1.55f, 2.65f, 3.95f, 4.95f });
                AddGrid(raw, -12.0f, 12.0f, 6.0f, -6.0f, 6.0f, 6.0f, new[] { 5.90f });

                // Zone 4 West & East flanking annexes
                AddGrid(raw, -28.5f, -22.5f, 4.5f, -5.0f, 5.0f, 4.5f, new[] { 0.55f, 1.55f, 2.65f });
                AddGrid(raw, +22.5f, +28.5f, 4.5f, -5.0f, 5.0f, 4.5f, new[] { 0.55f, 1.55f, 2.65f });

                // Exterior 72m x 72m yard grid (8.0m spacing)
                float[] extYs = { 0.65f, 1.75f, 3.60f };
                for (int yi = 0; yi < extYs.Length; yi++)
                {
                    for (float x = -33.0f; x <= 33.0f; x += 8.0f)
                    {
                        for (float z = -33.0f; z <= 33.0f; z += 8.0f)
                        {
                            bool insideWh = Mathf.Abs(x) <= 14.8f && Mathf.Abs(z) <= 11.8f;
                            if (insideWh) continue;
                            raw.Add(new Vector3(x, extYs[yi], z));
                        }
                    }
                }

                // Doorway / window transitions along warehouse facades
                float[] doorXs = { -10.5f, -4.5f, 0.0f, 4.5f, 10.5f };
                for (int i = 0; i < doorXs.Length; i++)
                {
                    AddTransitionPair(raw, new Vector3(doorXs[i], 0f, -12.0f), Vector3.forward, 1.45f);
                    AddTransitionPair(raw, new Vector3(doorXs[i], 0f, +12.0f), Vector3.forward, 1.45f);
                }
                float[] doorZs = { -6.0f, 0.0f, 6.0f };
                for (int i = 0; i < doorZs.Length; i++)
                {
                    AddTransitionPair(raw, new Vector3(-15.0f, 0f, doorZs[i]), Vector3.right, 1.45f);
                    AddTransitionPair(raw, new Vector3(+15.0f, 0f, doorZs[i]), Vector3.right, 1.45f);
                }

                // South & North pass-through tunnels
                AddTunnelLine(raw, new Vector3(-5.2f, 0f, -18.2f), Quaternion.Euler(0f, 14f, 0f) * Vector3.right, 4.0f, 2.0f);
                AddTunnelLine(raw, new Vector3(-22.5f, 0f, +30.5f), Vector3.right, 4.0f, 2.0f);

                // North elevated catwalk (underneath & deck)
                for (float x = -8.0f; x <= 8.0f; x += 4.0f)
                {
                    raw.Add(new Vector3(x, 0.65f, 26.5f));
                    raw.Add(new Vector3(x, 1.70f, 26.5f));
                    raw.Add(new Vector3(x, 3.85f, 26.5f));
                    raw.Add(new Vector3(x, 4.90f, 26.5f));
                }
            }
            else
            {
                // Killhouse_Main (62m x 48m)
                AddGrid(raw, -24.5f, -15.5f, 4.5f, -18.0f, 18.0f, 5.0f, new[] { 0.55f, 1.55f, 2.65f });
                AddGrid(raw, +26.8f, +30.8f, 4.0f, -18.0f, 18.0f, 5.0f, new[] { 0.55f, 1.55f, 2.65f });
                AddGrid(raw, -13.0f, +23.0f, 6.0f, -19.0f, +19.0f, 6.0f, new[] { 0.65f, 1.75f, 3.60f });

                // East 3-bay breach gate arch transitions
                float[] gateZs = { -12.0f, 0.0f, +12.0f };
                for (int i = 0; i < gateZs.Length; i++)
                {
                    AddTransitionPair(raw, new Vector3(25.7f, 0f, gateZs[i]), Vector3.right, 1.5f);
                }

                // South pass-through container tunnel
                AddTunnelLine(raw, new Vector3(-2.4f, 0f, -16.2f), Vector3.right, 4.2f, 2.1f);

                // North 3.2m elevated steel catwalk (underneath & on deck)
                for (float x = -8.0f; x <= 8.0f; x += 4.0f)
                {
                    raw.Add(new Vector3(x, 0.65f, 17.4f));
                    raw.Add(new Vector3(x, 1.70f, 17.4f));
                    raw.Add(new Vector3(x, 3.85f, 17.4f));
                    raw.Add(new Vector3(x, 4.90f, 17.4f));
                }
            }

            // Filter probes stuck inside solid geometry (nudge gently if near surface) and deduplicate within 0.95m.
            var accepted = new List<Vector3>(raw.Count);
            var cellMap = new Dictionary<Vector3Int, List<Vector3>>(raw.Count);
            const float minDist = 0.95f;
            const float minDistSq = minDist * minDist;
            const float clearanceRadius = 0.24f;
            Vector3[] nudges =
            {
                new Vector3(+0.48f, 0f, 0f),
                new Vector3(-0.48f, 0f, 0f),
                new Vector3(0f, 0f, +0.48f),
                new Vector3(0f, 0f, -0.48f),
                new Vector3(0f, +0.32f, 0f)
            };

            int filtered = 0;
            for (int i = 0; i < raw.Count; i++)
            {
                Vector3 candidate = raw[i];
                if (IsInsideSolidGeometry(candidate, clearanceRadius))
                {
                    bool rescued = false;
                    for (int n = 0; n < nudges.Length; n++)
                    {
                        Vector3 alt = candidate + nudges[n];
                        if (!IsInsideSolidGeometry(alt, clearanceRadius))
                        {
                            candidate = alt;
                            rescued = true;
                            break;
                        }
                    }
                    if (!rescued)
                    {
                        filtered++;
                        continue;
                    }
                }

                if (IsTooCloseToExisting(candidate, cellMap, minDist, minDistSq))
                {
                    filtered++;
                    continue;
                }

                accepted.Add(candidate);
                Vector3Int cell = ToGridCell(candidate, minDist);
                if (!cellMap.TryGetValue(cell, out List<Vector3> bucket))
                {
                    bucket = new List<Vector3>(4);
                    cellMap[cell] = bucket;
                }
                bucket.Add(candidate);
            }

            var existingGroups = CollectSceneComponents<LightProbeGroup>(scene);
            LightProbeGroup targetGroup = existingGroups.Count > 0 ? existingGroups[0] : null;
            for (int i = 1; i < existingGroups.Count; i++)
            {
                if (existingGroups[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(existingGroups[i].gameObject);
                }
            }

            if (targetGroup == null)
            {
                GameObject lpGo = new GameObject($"{sceneName}_LightProbeGroup");
                SceneManager.MoveGameObjectToScene(lpGo, scene);
                targetGroup = lpGo.AddComponent<LightProbeGroup>();
            }
            else
            {
                targetGroup.transform.position = Vector3.zero;
                targetGroup.transform.rotation = Quaternion.identity;
                targetGroup.transform.localScale = Vector3.one;
            }

            targetGroup.probePositions = accepted.ToArray();
            targetGroup.dering = true;
            EditorUtility.SetDirty(targetGroup);

            summary.LightProbesGenerated = accepted.Count;
            summary.LightProbesFiltered = filtered;
        }

        private static void AddGrid(List<Vector3> dst, float minX, float maxX, float stepX, float minZ, float maxZ, float stepZ, float[] ys)
        {
            for (int yi = 0; yi < ys.Length; yi++)
            {
                for (float x = minX; x <= maxX + 0.05f; x += stepX)
                {
                    for (float z = minZ; z <= maxZ + 0.05f; z += stepZ)
                    {
                        dst.Add(new Vector3(x, ys[yi], z));
                    }
                }
            }
        }

        private static void AddTransitionPair(List<Vector3> dst, Vector3 wallPoint, Vector3 normalAxis, float offset)
        {
            Vector3 a = wallPoint - normalAxis * offset;
            Vector3 b = wallPoint + normalAxis * offset;
            dst.Add(new Vector3(a.x, 0.70f, a.z));
            dst.Add(new Vector3(a.x, 1.65f, a.z));
            dst.Add(new Vector3(b.x, 0.70f, b.z));
            dst.Add(new Vector3(b.x, 1.65f, b.z));
        }

        private static void AddTunnelLine(List<Vector3> dst, Vector3 center, Vector3 axis, float halfSpan, float step)
        {
            Vector3 dir = axis.normalized;
            for (float t = -halfSpan; t <= halfSpan + 0.05f; t += step)
            {
                Vector3 p = center + dir * t;
                dst.Add(new Vector3(p.x, 0.65f, p.z));
                dst.Add(new Vector3(p.x, 1.60f, p.z));
            }
        }

        private static void AddGuardTowerProbes(List<Vector3> dst, Vector3 basePos, Vector3 stairDir)
        {
            float[] deckYs = { 4.60f, 5.60f };
            for (int yi = 0; yi < deckYs.Length; yi++)
            {
                dst.Add(new Vector3(basePos.x, deckYs[yi], basePos.z));
                dst.Add(new Vector3(basePos.x - 1.1f, deckYs[yi], basePos.z - 1.1f));
                dst.Add(new Vector3(basePos.x + 1.1f, deckYs[yi], basePos.z + 1.1f));
            }
            // Underneath tower legs + stair midpoint
            dst.Add(new Vector3(basePos.x, 0.75f, basePos.z));
            dst.Add(new Vector3(basePos.x, 1.95f, basePos.z));
            Vector3 midStair = basePos + stairDir.normalized * 5.0f;
            dst.Add(new Vector3(midStair.x, 2.65f, midStair.z));
        }

        private static bool IsInsideSolidGeometry(Vector3 pos, float radius)
        {
            return Physics.CheckSphere(pos, radius, TacOpsLayers.EnvironmentMask, QueryTriggerInteraction.Ignore);
        }

        private static Vector3Int ToGridCell(Vector3 p, float cellSize)
        {
            return new Vector3Int(
                Mathf.FloorToInt(p.x / cellSize),
                Mathf.FloorToInt(p.y / cellSize),
                Mathf.FloorToInt(p.z / cellSize));
        }

        private static bool IsTooCloseToExisting(Vector3 p, Dictionary<Vector3Int, List<Vector3>> map, float cellSize, float minDistSq)
        {
            Vector3Int c = ToGridCell(p, cellSize);
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        var key = new Vector3Int(c.x + dx, c.y + dy, c.z + dz);
                        if (!map.TryGetValue(key, out List<Vector3> bucket)) continue;
                        for (int i = 0; i < bucket.Count; i++)
                        {
                            if ((bucket[i] - p).sqrMagnitude < minDistSq)
                            {
                                return true;
                            }
                        }
                    }
                }
            }
            return false;
        }

        // =====================================================================
        // 9. Static Prop Soft Contact-Shadow Ground Pads
        // =====================================================================

        private static void PlaceStaticContactShadows(Scene scene, GroundingMaterials gm, ref SceneBakeSummary summary)
        {
            GameObject container = new GameObject(ContactShadowRootName);
            container.layer = TacOpsLayers.Default;
            SceneManager.MoveGameObjectToScene(container, scene);

            var visitedRoots = new HashSet<Transform>();
            var allTransforms = CollectSceneComponents<Transform>(scene);
            int padIndex = 0;

            for (int i = 0; i < allTransforms.Count; i++)
            {
                Transform tf = allTransforms[i];
                if (tf == null || visitedRoots.Contains(tf)) continue;
                if (IsInsideDynamicHierarchy(tf)) continue;

                ContactShadowTier tier = ClassifyContactShadowPropRoot(tf);
                if (tier == ContactShadowTier.None) continue;

                // Ensure we don't nest pads for child meshes inside an already-matched parent prop root.
                if (HasMatchedAncestor(tf.parent, visitedRoots)) continue;

                MeshRenderer[] mrs = tf.GetComponentsInChildren<MeshRenderer>(false);
                if (mrs == null || mrs.Length == 0) continue;

                // Skip distant skyline props outside +-70m.
                Vector3 rootPos = tf.position;
                if (Mathf.Abs(rootPos.x) > SkylineMaxArenaExtent || Mathf.Abs(rootPos.z) > SkylineMaxArenaExtent) continue;
                if (IsSkylineNameInHierarchy(tf)) continue;

                // Compute oriented local-space XZ footprint across all child meshes so rotated trucks/containers hug snugly!
                if (!TryComputeYawAlignedFootprint(tf, mrs, out Vector3 worldCenterXZ, out float minY, out float sizeX, out float sizeZ, out float yawDeg))
                {
                    continue;
                }

                // Skip upper-stacked containers/props floating high above the floor (only ground objects seated on 1F Y~0 or 2F slab Y~3.3m).
                bool onGroundFloor = minY >= -0.25f && minY <= 0.25f;
                bool onSecondFloor = minY >= 3.05f && minY <= 3.55f;
                if (!onGroundFloor && !onSecondFloor) continue;
                if (sizeX < 0.45f || sizeZ < 0.45f || sizeX > 18.0f || sizeZ > 18.0f) continue;

                Material padMat;
                float skirtX;
                float skirtZ;
                switch (tier)
                {
                    case ContactShadowTier.Truck:
                        padMat = gm.Truck;
                        skirtX = 0.52f;
                        skirtZ = 0.56f;
                        break;
                    case ContactShadowTier.Forklift:
                        padMat = gm.Forklift;
                        skirtX = 0.36f;
                        skirtZ = 0.40f;
                        break;
                    case ContactShadowTier.Container:
                        padMat = gm.Heavy;
                        skirtX = 0.44f;
                        skirtZ = 0.46f;
                        break;
                    case ContactShadowTier.Generator:
                        padMat = gm.Heavy;
                        skirtX = 0.34f;
                        skirtZ = 0.34f;
                        break;
                    case ContactShadowTier.Hesco:
                        padMat = gm.Medium;
                        skirtX = 0.30f;
                        skirtZ = 0.28f;
                        break;
                    case ContactShadowTier.CableSpool:
                        padMat = gm.Medium;
                        skirtX = 0.28f;
                        skirtZ = 0.28f;
                        break;
                    case ContactShadowTier.CoverMedium:
                        padMat = gm.Medium;
                        skirtX = 0.22f;
                        skirtZ = 0.22f;
                        break;
                    case ContactShadowTier.LargeCrate:
                        padMat = gm.Crate;
                        skirtX = 0.24f;
                        skirtZ = 0.24f;
                        break;
                    default:
                        continue;
                }

                // Slight lift on the exact resting surface plane (floor Y=0 or 2F slab Y=3.30) avoids floating/sinking artifacts.
                float floorY = onSecondFloor ? 3.30f : Mathf.Max(0.0f, minY);
                if (onGroundFloor && Mathf.Abs(minY) <= 0.12f) floorY = 0.0f;

                padIndex++;
                GameObject padGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
                padGo.name = $"CS_{padIndex:000}_{tf.name}";
                padGo.layer = TacOpsLayers.Default;
                padGo.transform.SetParent(container.transform, false);
                padGo.transform.position = new Vector3(worldCenterXZ.x, floorY + ContactShadowLiftY, worldCenterXZ.z);
                padGo.transform.rotation = Quaternion.Euler(90.0f, yawDeg, 0.0f);
                padGo.transform.localScale = new Vector3(sizeX + skirtX * 2.0f, sizeZ + skirtZ * 2.0f, 1.0f);

                Collider col = padGo.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.DestroyImmediate(col);

                MeshRenderer padMr = padGo.GetComponent<MeshRenderer>();
                padMr.sharedMaterial = padMat;
                padMr.shadowCastingMode = ShadowCastingMode.Off;
                padMr.receiveShadows = false;
                padMr.lightProbeUsage = LightProbeUsage.Off;
                padMr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                GameObjectUtility.SetStaticEditorFlags(padGo, 0);

                visitedRoots.Add(tf);
                summary.ContactShadowsPlaced++;
            }
        }

        private static ContactShadowTier ClassifyContactShadowPropRoot(Transform tf)
        {
            string n = tf.name;
            // Ignore structural/grouping/tactical-node names.
            if (n.StartsWith("CP_", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Col_", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Spawn_", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Decal_", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("BH_Decal_", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("HD_Decal_", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Pool_", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Slab_", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Bounce_", StringComparison.OrdinalIgnoreCase) ||
                n.IndexOf("Maze", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Desks_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Shelves_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Containers_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Zone", StringComparison.OrdinalIgnoreCase) == 0 ||
                (n.IndexOf("Lane_", StringComparison.OrdinalIgnoreCase) >= 0 && n.IndexOf("Crate", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("Barrier", StringComparison.OrdinalIgnoreCase) < 0))
            {
                return ContactShadowTier.None;
            }

            // Use FBX / prefab source asset name when available for exact classification.
            string assetName = string.Empty;
            GameObject prefabSrc = PrefabUtility.GetCorrespondingObjectFromSource(tf.gameObject);
            if (prefabSrc != null && PrefabUtility.IsAnyPrefabInstanceRoot(tf.gameObject))
            {
                assetName = prefabSrc.name;
            }

            string probe = string.IsNullOrEmpty(assetName) ? n : assetName;

            if (probe.IndexOf("HD_TacticalTruck", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (n.IndexOf("Truck", StringComparison.OrdinalIgnoreCase) >= 0 && HasDirectMeshChildren(tf)))
            {
                return ContactShadowTier.Truck;
            }
            if (probe.IndexOf("HD_Forklift", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (n.IndexOf("Forklift", StringComparison.OrdinalIgnoreCase) >= 0 && HasDirectMeshChildren(tf)))
            {
                return ContactShadowTier.Forklift;
            }
            if (probe.IndexOf("HD_CargoContainer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                probe.IndexOf("ShippingContainer", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ContactShadowTier.Container;
            }
            if (probe.IndexOf("HD_GeneratorUnit", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ContactShadowTier.Generator;
            }
            if (probe.IndexOf("HD_HescoBarrier", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ContactShadowTier.Hesco;
            }
            if (probe.IndexOf("HD_CableSpool", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ContactShadowTier.CableSpool;
            }
            if (probe.IndexOf("MilitaryCrate_Stack", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ContactShadowTier.LargeCrate;
            }
            if (probe.IndexOf("JerseyBarrier", StringComparison.OrdinalIgnoreCase) >= 0 ||
                probe.IndexOf("SandbagWall", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ContactShadowTier.CoverMedium;
            }

            // Fallback name match for non-prefab-linked instantiated FBXs (InstantiateHdBase uses Object.Instantiate).
            if (string.IsNullOrEmpty(assetName) && HasDirectMeshChildren(tf))
            {
                if (n.IndexOf("_Container", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.StartsWith("Container_", StringComparison.OrdinalIgnoreCase) ||
                    n.IndexOf("_Tunnel_", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ContactShadowTier.Container;
                }
                if (n.IndexOf("Generator", StringComparison.OrdinalIgnoreCase) >= 0 && n.IndexOf("Zone", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return ContactShadowTier.Generator;
                }
                if (n.IndexOf("Hesco", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ContactShadowTier.Hesco;
                }
                if (n.IndexOf("Spool", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ContactShadowTier.CableSpool;
                }
                if (n.IndexOf("Crates_", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("MilCrate", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ContactShadowTier.LargeCrate;
                }
                if (n.IndexOf("Jersey", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("BridgeBarrier", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("CatBarrier", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Lane_Barrier", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Sandbag", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ContactShadowTier.CoverMedium;
                }
            }

            return ContactShadowTier.None;
        }

        private static bool HasDirectMeshChildren(Transform tf)
        {
            if (tf.GetComponent<MeshFilter>() != null) return true;
            for (int i = 0; i < tf.childCount; i++)
            {
                Transform c = tf.GetChild(i);
                if (c.GetComponent<MeshFilter>() != null) return true;
            }
            return false;
        }

        private static bool HasMatchedAncestor(Transform parent, HashSet<Transform> matched)
        {
            while (parent != null)
            {
                if (matched.Contains(parent)) return true;
                parent = parent.parent;
            }
            return false;
        }

        private static bool IsSkylineNameInHierarchy(Transform tf)
        {
            while (tf != null)
            {
                if (tf.name.IndexOf("Skyline", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                tf = tf.parent;
            }
            return false;
        }

        private static bool TryComputeYawAlignedFootprint(
            Transform root,
            MeshRenderer[] mrs,
            out Vector3 worldCenterXZ,
            out float minY,
            out float sizeX,
            out float sizeZ,
            out float yawDeg)
        {
            yawDeg = root.eulerAngles.y;
            Quaternion invYaw = Quaternion.Euler(0f, -yawDeg, 0f);
            Vector3 origin = root.position;

            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float minZ = float.PositiveInfinity;
            float maxZ = float.NegativeInfinity;
            minY = float.PositiveInfinity;
            bool any = false;

            for (int i = 0; i < mrs.Length; i++)
            {
                MeshRenderer mr = mrs[i];
                if (mr == null || !mr.enabled) continue;
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                Bounds lb = mf.sharedMesh.bounds;
                Vector3 c = lb.center;
                Vector3 e = lb.extents;
                Transform mt = mr.transform;

                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 wp = mt.TransformPoint(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z));
                            if (wp.y < minY) minY = wp.y;
                            Vector3 rp = invYaw * (wp - origin);
                            if (rp.x < minX) minX = rp.x;
                            if (rp.x > maxX) maxX = rp.x;
                            if (rp.z < minZ) minZ = rp.z;
                            if (rp.z > maxZ) maxZ = rp.z;
                            any = true;
                        }
                    }
                }
            }

            if (!any)
            {
                worldCenterXZ = origin;
                sizeX = 0f;
                sizeZ = 0f;
                return false;
            }

            sizeX = maxX - minX;
            sizeZ = maxZ - minZ;
            Vector3 localMid = new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
            worldCenterXZ = origin + Quaternion.Euler(0f, yawDeg, 0f) * localMid;
            return true;
        }

        // =====================================================================
        // 10. Subtle Volumetric Skylight Sun-Shafts (Exact Sun Vector)
        // =====================================================================

        private static void PlaceSkylightSunShafts(Scene scene, string sceneName, Light sun, Material shaftMat, ref SceneBakeSummary summary)
        {
            if (shaftMat == null) return;

            bool isHarbor = sceneName.IndexOf("HarborDepot", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isBreach = sceneName.IndexOf("BreachHouse", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isHarbor && !isBreach) return;

            Vector3 sunFwd = sun != null
                ? sun.transform.forward.normalized
                : (Quaternion.Euler(SunPitchDeg, SunYawDeg, 0f) * Vector3.forward).normalized;
            if (sunFwd.y >= -0.20f)
            {
                sunFwd = new Vector3(0.435f, -0.740f, 0.513f).normalized;
            }

            (string name, Vector3 topPos, float targetFloorY, float width)[] specs;
            if (isHarbor)
            {
                // 4 open double-height atrium skylight bays (West & East X=+-9, Z=+-6 openings, shifted SW so diagonal shafts land cleanly inside open X∈[+-3..+-15], Z∈[-9..+9]) + 1 subtle 2F skybridge shaft.
                specs = new[]
                {
                    ("SunShaft_WH_WestAtrium_S", new Vector3(-11.2f, 6.48f, -6.2f), 0.0f, 4.4f),
                    ("SunShaft_WH_WestAtrium_N", new Vector3(-11.2f, 6.48f, +1.8f), 0.0f, 4.2f),
                    ("SunShaft_WH_EastAtrium_S", new Vector3( +6.8f, 6.48f, -6.2f), 0.0f, 4.4f),
                    ("SunShaft_WH_EastAtrium_N", new Vector3( +6.8f, 6.48f, +1.8f), 0.0f, 4.2f),
                    ("SunShaft_WH_Skybridge_C",  new Vector3( -1.6f, 6.48f, -1.8f), 3.30f, 3.6f)
                };
            }
            else
            {
                // BreachHouse open Warren skylight truss shafts into West/East stair atriums & 2F Skybridge/Office/Catwalk.
                specs = new[]
                {
                    ("SunShaft_BH_WestStair",  new Vector3(-12.8f, 6.48f, +0.4f), 0.15f, 3.8f),
                    ("SunShaft_BH_EastStair",  new Vector3( +9.6f, 6.48f, +0.4f), 0.15f, 3.8f),
                    ("SunShaft_BH_Skybridge",  new Vector3( -1.5f, 6.48f, +0.8f), 3.30f, 3.8f),
                    ("SunShaft_BH_2F_Office",  new Vector3( -6.2f, 6.48f, -7.8f), 3.30f, 3.6f),
                    ("SunShaft_BH_2F_Catwalk", new Vector3( +4.6f, 6.48f, +5.8f), 3.30f, 3.6f)
                };
            }

            GameObject root = new GameObject(SunShaftRootName);
            root.layer = TacOpsLayers.Default;
            SceneManager.MoveGameObjectToScene(root, scene);

            Vector3 upAxis = -sunFwd;
            Vector3 refRight = Vector3.Cross(Vector3.up, upAxis);
            if (refRight.sqrMagnitude < 0.0001f) refRight = Vector3.right;
            refRight.Normalize();
            Vector3 refFwd = Vector3.Cross(upAxis, refRight).normalized;

            // Two crossed planes per skylight bay (+-42 deg around beam axis) give natural 360-deg volumetric falloff via _FresnelFade.
            float[] cardAnglesRad = { -42f * Mathf.Deg2Rad, +42f * Mathf.Deg2Rad };

            for (int i = 0; i < specs.Length; i++)
            {
                var s = specs[i];
                float dy = Mathf.Max(1.5f, s.topPos.y - s.targetFloorY);
                float length = dy / Mathf.Max(0.25f, -sunFwd.y) + 0.35f; // slight floor sink for seamless SoftDepthFade
                Vector3 center = s.topPos + sunFwd * (length * 0.5f);

                for (int c = 0; c < cardAnglesRad.Length; c++)
                {
                    float phi = cardAnglesRad[c];
                    Vector3 cardNormal = (refFwd * Mathf.Cos(phi) + refRight * Mathf.Sin(phi)).normalized;

                    GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    quad.name = $"{s.name}_{(c == 0 ? "A" : "B")}";
                    quad.layer = TacOpsLayers.Default;
                    quad.transform.SetParent(root.transform, false);
                    quad.transform.position = center;
                    quad.transform.rotation = Quaternion.LookRotation(cardNormal, upAxis);
                    quad.transform.localScale = new Vector3(s.width, length, 1.0f);

                    Collider col = quad.GetComponent<Collider>();
                    if (col != null) UnityEngine.Object.DestroyImmediate(col);

                    MeshRenderer mr = quad.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = shaftMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    mr.lightProbeUsage = LightProbeUsage.Off;
                    mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    GameObjectUtility.SetStaticEditorFlags(quad, 0);

                    summary.SunShaftQuadsPlaced++;
                }
            }
        }

        // =====================================================================
        // 11. Post-GI Box-Projected HDR ReflectionProbe Re-Bake
        // =====================================================================

        private static int RebakeSceneReflectionProbes(Scene scene, string sceneName)
        {
            var probes = CollectSceneComponents<ReflectionProbe>(scene);
            int rebaked = 0;

            bool isHarbor = sceneName.IndexOf("HarborDepot", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isBreach = sceneName.IndexOf("BreachHouse", StringComparison.OrdinalIgnoreCase) >= 0;

            for (int i = 0; i < probes.Count; i++)
            {
                ReflectionProbe rp = probes[i];
                if (rp == null) continue;

                // Tighten interior warehouse box-projection volumes to match concrete walls snugly.
                if (isBreach && string.Equals(rp.name, "ReflectionProbe_BH_1F", StringComparison.OrdinalIgnoreCase))
                {
                    rp.size = new Vector3(31.0f, 3.5f, 25.0f);
                }
                else if (isBreach && string.Equals(rp.name, "ReflectionProbe_BH_2F", StringComparison.OrdinalIgnoreCase))
                {
                    rp.size = new Vector3(31.0f, 3.8f, 25.0f);
                }
                else if (isHarbor && string.Equals(rp.name, "ReflectionProbe_HD_WH_1F", StringComparison.OrdinalIgnoreCase))
                {
                    rp.size = new Vector3(36.5f, 3.4f, 30.5f);
                }
                else if (isHarbor && string.Equals(rp.name, "ReflectionProbe_HD_WH_2F", StringComparison.OrdinalIgnoreCase))
                {
                    rp.size = new Vector3(36.5f, 3.8f, 30.5f);
                }

                rp.boxProjection = true;
                rp.resolution = 256;
                rp.hdr = true;
                rp.intensity = (isBreach && string.Equals(rp.name, "ReflectionProbe_BH_1F", StringComparison.OrdinalIgnoreCase))
                    ? ReflectionIntensity * 1.14f
                    : ReflectionIntensity;
                rp.farClipPlane = HarborDepotMaterialLibrary.DefaultCameraFarClip;
                rp.cullingMask = TacOpsLayers.WorldGeometryMask;
                rp.mode = ReflectionProbeMode.Baked;
                rp.customBakedTexture = null;

                string exrPath = $"Assets/TacOps/Scenes/{rp.name}.exr";
                if (Lightmapping.BakeReflectionProbe(rp, exrPath))
                {
                    AssetDatabase.ImportAsset(exrPath, ImportAssetOptions.ForceSynchronousImport);
                    Texture bakedCube = AssetDatabase.LoadAssetAtPath<Texture>(exrPath);
                    if (bakedCube != null)
                    {
                        rp.mode = ReflectionProbeMode.Custom;
                        rp.customBakedTexture = bakedCube;
                        rebaked++;
                    }
                }
                EditorUtility.SetDirty(rp);
            }

            return rebaked;
        }

        // =====================================================================
        // 12. Helpers
        // =====================================================================

        private static void MeasureBakedLightmaps(string scenePath, out int count, out double megabytes)
        {
            count = LightmapSettings.lightmaps != null ? LightmapSettings.lightmaps.Length : 0;
            long totalBytes = 0L;

            string dir = Path.Combine(Path.GetDirectoryName(scenePath) ?? "Assets/TacOps/Scenes", Path.GetFileNameWithoutExtension(scenePath));
            if (Directory.Exists(dir))
            {
                string[] files = Directory.GetFiles(dir, "*Lightmap*.*", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length; i++)
                {
                    if (files[i].EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        totalBytes += new FileInfo(files[i]).Length;
                    }
                    catch (IOException)
                    {
                        // Ignore transient IO stats failures.
                    }
                }
            }
            megabytes = totalBytes / (1024.0 * 1024.0);
        }

        private static bool EnsureShaderInAlwaysIncluded(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogWarning($"[TacOpsLightingOverhaulV14] Shader '{shaderName}' not found for AlwaysIncludedShaders.");
                return false;
            }

            UnityEngine.Object[] graphicsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (graphicsAssets == null || graphicsAssets.Length == 0) return false;

            SerializedObject so = new SerializedObject(graphicsAssets[0]);
            SerializedProperty listProp = so.FindProperty("m_AlwaysIncludedShaders");
            if (listProp == null || !listProp.isArray) return false;

            for (int i = 0; i < listProp.arraySize; i++)
            {
                SerializedProperty elem = listProp.GetArrayElementAtIndex(i);
                if (elem != null && elem.objectReferenceValue == shader)
                {
                    return false;
                }
            }

            int idx = listProp.arraySize;
            listProp.InsertArrayElementAtIndex(idx);
            listProp.GetArrayElementAtIndex(idx).objectReferenceValue = shader;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(graphicsAssets[0]);
            return true;
        }

        private static List<T> CollectSceneComponents<T>(Scene scene) where T : Component
        {
            var result = new List<T>(256);
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null) continue;
                T[] items = roots[i].GetComponentsInChildren<T>(true);
                for (int j = 0; j < items.Length; j++)
                {
                    result.Add(items[j]);
                }
            }
            return result;
        }

        private static void DestroySceneRootIfExists(Scene scene, string rootName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && string.Equals(roots[i].name, rootName, StringComparison.Ordinal))
                {
                    UnityEngine.Object.DestroyImmediate(roots[i]);
                }
            }
        }

        private static string BuildHierarchyHint(Transform tf)
        {
            if (tf == null) return string.Empty;
            Transform p = tf.parent;
            Transform gp = p != null ? p.parent : null;
            if (gp != null) return $"{gp.name}/{p.name}/{tf.name}";
            if (p != null) return $"{p.name}/{tf.name}";
            return tf.name;
        }

        private static void EnsureFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder)) return;
            string[] parts = assetFolder.Split('/');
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

        private static Color ParseHex(string hex, Color fallback)
        {
            return !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color parsed)
                ? parsed
                : fallback;
        }

        private static bool ColorsClose(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.002f &&
                   Mathf.Abs(a.g - b.g) < 0.002f &&
                   Mathf.Abs(a.b - b.b) < 0.002f &&
                   Mathf.Abs(a.a - b.a) < 0.002f;
        }

        private static bool SetFloatIfChanged(SerializedProperty prop, float target, float eps)
        {
            if (prop == null || prop.propertyType != SerializedPropertyType.Float) return false;
            if (Mathf.Abs(prop.floatValue - target) <= eps) return false;
            prop.floatValue = target;
            return true;
        }

        private static bool SetIntIfChanged(SerializedProperty prop, int target)
        {
            if (prop == null) return false;
            if (prop.propertyType == SerializedPropertyType.Integer || prop.propertyType == SerializedPropertyType.Enum)
            {
                if (prop.intValue == target) return false;
                prop.intValue = target;
                return true;
            }
            return false;
        }

        private static bool SetBoolIfChanged(SerializedProperty prop, bool target)
        {
            if (prop == null || prop.propertyType != SerializedPropertyType.Boolean) return false;
            if (prop.boolValue == target) return false;
            prop.boolValue = target;
            return true;
        }

        private static bool SetVector3IfChanged(SerializedProperty prop, Vector3 target, float eps)
        {
            if (prop == null || prop.propertyType != SerializedPropertyType.Vector3) return false;
            if ((prop.vector3Value - target).sqrMagnitude <= eps * eps) return false;
            prop.vector3Value = target;
            return true;
        }
    }
}
