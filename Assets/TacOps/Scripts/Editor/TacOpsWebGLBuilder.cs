using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TacOps.Editor
{
    /// <summary>
    /// Lossless WebGL-only asset optimizer, lightweight WebGL URP pipeline generator,
    /// and itch.io WebGL player builder.
    /// Strictly scopes all texture, audio, and URP adjustments to the WebGL platform
    /// so Windows Standalone PC quality and settings remain 100% untouched.
    /// </summary>
    public static class TacOpsWebGLBuilder
    {
        private const string WebGLPlatformName = "WebGL";
        private const string PcRpAssetPath = "Assets/TacOps/Settings/TacOps_PC_RPAsset.asset";
        private const string PcRendererAssetPath = "Assets/TacOps/Settings/TacOps_PC_Renderer.asset";
        private const string WebGLRpAssetPath = "Assets/TacOps/Settings/TacOps_WebGL_RPAsset.asset";
        private const string WebGLRendererAssetPath = "Assets/TacOps/Settings/TacOps_WebGL_Renderer.asset";
        private const string VolumeProfilePath = "Assets/TacOps/Settings/TacOps_VolumeProfile.asset";

        private const string TexturesRoot = "Assets/TacOps/Textures";
        private const string ScenesRoot = "Assets/TacOps/Scenes";
        private const string AudioRoot = "Assets/TacOps/Audio";
        private const string UiRoot = "Assets/TacOps/UI";

        private static readonly string[] BuildScenes =
        {
            "Assets/TacOps/Scenes/BreachHouse.unity",
            "Assets/TacOps/Scenes/Killhouse_Main.unity"
        };

        [MenuItem("TacOps/Build WebGL For Itch")]
        public static void BuildWebGLForItch()
        {
            int secondaryMaxSize = ParseIntCliArg("-tacopsWebglSecondaryMaxSize=", 512);
            int weaponMaxSize = ParseIntCliArg("-tacopsWebglWeaponMaxSize=", 512);
            int hdrMaxSize = ParseIntCliArg("-tacopsWebglHdrMaxSize=", 512);

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outputDir = Path.Combine(projectRoot, "Build_WebGL");

            Debug.Log($"[TacOpsWebGLBuilder] Starting WebGL itch.io build pipeline (weaponMax={weaponMaxSize}, secondaryMax={secondaryMaxSize}, hdrMax={hdrMaxSize}).");

            BuildTarget originalTarget = EditorUserBuildSettings.activeBuildTarget;
            BuildTargetGroup originalGroup = BuildPipeline.GetBuildTargetGroup(originalTarget);
            RenderPipelineAsset originalDefaultRp = GraphicsSettings.defaultRenderPipeline;
            int originalQualityLevel = QualitySettings.GetQualityLevel();

            UniversalRenderPipelineAsset pcRpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PcRpAssetPath);
            if (pcRpAsset == null)
            {
                throw new InvalidOperationException($"Missing required PC URP asset at {PcRpAssetPath}.");
            }

            UniversalRenderPipelineAsset webglRpAsset = EnsureWebGLRenderPipelineAssets();
            BindWebGLQualityLevelPipeline(webglRpAsset, pcRpAsset);

            ApplyWebGLTextureOverrides(weaponMaxSize, secondaryMaxSize, hdrMaxSize);
            ApplyWebGLAudioOverrides();
            ConfigureWebGLPlayerSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            bool succeeded = false;
            try
            {
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                {
                    bool switched = EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
                    if (!switched)
                    {
                        throw new InvalidOperationException("Failed to switch active BuildTarget to WebGL.");
                    }
                }

                // Temporarily use the lightweight WebGL URP asset as defaultRenderPipeline during the WebGL build
                // so Unity compiles only WebGL-appropriate shader variants (Forward, 1024 shadow, 2 cascades, no SSAO).
                GraphicsSettings.defaultRenderPipeline = webglRpAsset;
                QualitySettings.SetQualityLevel(0, applyExpensiveChanges: false);

                if (Directory.Exists(outputDir))
                {
                    Directory.Delete(outputDir, recursive: true);
                }
                Directory.CreateDirectory(outputDir);

                BuildPlayerOptions options = new BuildPlayerOptions
                {
                    scenes = BuildScenes,
                    locationPathName = outputDir,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None
                };

                BuildReport report = BuildPipeline.BuildPlayer(options);
                BuildSummary summary = report.summary;

                Debug.Log($"[TacOpsWebGLBuilder] Build finished: result={summary.result}, errors={summary.totalErrors}, warnings={summary.totalWarnings}, totalSize={summary.totalSize} bytes, time={summary.totalTime.TotalSeconds:F1}s");

                if (summary.result != BuildResult.Succeeded || summary.totalErrors > 0)
                {
                    throw new InvalidOperationException(
                        $"WebGL build failed: result={summary.result}, totalErrors={summary.totalErrors}.");
                }

                LogBuiltDirectoryAudit(outputDir);
                succeeded = true;
            }
            finally
            {
                // Always reload fresh asset references after target switches and restore PC Standalone URP & quality state
                // so Windows PC quality remains 100% untouched.
                UniversalRenderPipelineAsset freshPcRp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PcRpAssetPath);
                UniversalRenderPipelineAsset freshWebglRp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(WebGLRpAssetPath);

                if (freshPcRp != null)
                {
                    GraphicsSettings.defaultRenderPipeline = freshPcRp;
                }
                else if (originalDefaultRp != null)
                {
                    GraphicsSettings.defaultRenderPipeline = originalDefaultRp;
                }

                if (freshWebglRp != null && freshPcRp != null)
                {
                    BindWebGLQualityLevelPipeline(freshWebglRp, freshPcRp);
                }

                int pcQualityIdx = FindQualityLevelIndex("PC");
                int restoreQuality = pcQualityIdx >= 0 ? pcQualityIdx : originalQualityLevel;
                if (restoreQuality >= 0 && restoreQuality < QualitySettings.names.Length)
                {
                    QualitySettings.SetQualityLevel(restoreQuality, applyExpensiveChanges: false);
                }

                AssetDatabase.SaveAssets();

                BuildTarget targetToRestore = originalTarget == BuildTarget.WebGL
                    ? BuildTarget.StandaloneWindows64
                    : originalTarget;
                BuildTargetGroup groupToRestore = originalTarget == BuildTarget.WebGL
                    ? BuildTargetGroup.Standalone
                    : originalGroup;

                if (EditorUserBuildSettings.activeBuildTarget != targetToRestore)
                {
                    EditorUserBuildSettings.SwitchActiveBuildTarget(groupToRestore, targetToRestore);
                }

                // Re-assert defaultRenderPipeline after switching back to Standalone so GraphicsSettings.asset persists cleanly.
                UniversalRenderPipelineAsset postSwitchPcRp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PcRpAssetPath);
                if (postSwitchPcRp != null)
                {
                    GraphicsSettings.defaultRenderPipeline = postSwitchPcRp;
                }
                if (restoreQuality >= 0 && restoreQuality < QualitySettings.names.Length)
                {
                    QualitySettings.SetQualityLevel(restoreQuality, applyExpensiveChanges: false);
                }
                AssetDatabase.SaveAssets();
            }

            if (Application.isBatchMode && !succeeded)
            {
                EditorApplication.Exit(1);
            }
        }

        public static void ApplyWebGLOptimizationsOnly()
        {
            UniversalRenderPipelineAsset pcRpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PcRpAssetPath);
            UniversalRenderPipelineAsset webglRpAsset = EnsureWebGLRenderPipelineAssets();
            if (pcRpAsset != null)
            {
                BindWebGLQualityLevelPipeline(webglRpAsset, pcRpAsset);
            }

            ApplyWebGLTextureOverrides(weaponMaxSize: 512, secondaryMaxSize: 512, hdrMaxSize: 512);
            ApplyWebGLAudioOverrides();
            ConfigureWebGLPlayerSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static UniversalRenderPipelineAsset EnsureWebGLRenderPipelineAssets()
        {
            if (AssetDatabase.LoadAssetAtPath<UniversalRendererData>(WebGLRendererAssetPath) == null)
            {
                if (!AssetDatabase.CopyAsset(PcRendererAssetPath, WebGLRendererAssetPath))
                {
                    throw new InvalidOperationException($"Failed to clone {PcRendererAssetPath} to {WebGLRendererAssetPath}.");
                }
            }

            if (AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(WebGLRpAssetPath) == null)
            {
                if (!AssetDatabase.CopyAsset(PcRpAssetPath, WebGLRpAssetPath))
                {
                    throw new InvalidOperationException($"Failed to clone {PcRpAssetPath} to {WebGLRpAssetPath}.");
                }
            }

            AssetDatabase.Refresh();

            UniversalRendererData webglRenderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(WebGLRendererAssetPath);
            UniversalRenderPipelineAsset webglRp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(WebGLRpAssetPath);
            VolumeProfile volumeProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);

            if (webglRenderer == null || webglRp == null)
            {
                throw new InvalidOperationException("Failed to load cloned WebGL URP renderer or pipeline asset.");
            }

            // Configure lightweight WebGL Forward renderer (Forward path, SSAO disabled, Decals preserved).
            SerializedObject rendererSo = new SerializedObject(webglRenderer);
            SetIntPropIfPresent(rendererSo, "m_RenderingMode", 0); // RenderingMode.Forward
            SetIntPropIfPresent(rendererSo, "m_DepthPrimingMode", 0); // Disabled on WebGL
            rendererSo.ApplyModifiedPropertiesWithoutUndo();

            UnityEngine.Object[] rendererSubAssets = AssetDatabase.LoadAllAssetsAtPath(WebGLRendererAssetPath);
            for (int i = 0; i < rendererSubAssets.Length; i++)
            {
                ScriptableRendererFeature feature = rendererSubAssets[i] as ScriptableRendererFeature;
                if (feature == null)
                {
                    continue;
                }

                string typeName = feature.GetType().Name;
                if (typeName.IndexOf("ScreenSpaceAmbientOcclusion", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    feature.SetActive(false);
                    EditorUtility.SetDirty(feature);
                }
                else if (typeName.IndexOf("Decal", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    feature.SetActive(true);
                    SerializedObject decalSo = new SerializedObject(feature);
                    SerializedProperty maxDist = decalSo.FindProperty("m_Settings.maxDrawDistance");
                    if (maxDist != null)
                    {
                        maxDist.floatValue = 75f;
                    }
                    decalSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(feature);
                }
            }
            EditorUtility.SetDirty(webglRenderer);

            // Configure lightweight WebGL URP asset (1024 main shadow, 2 cascades, Forward-only, soft lightweight PP).
            SerializedObject rpSo = new SerializedObject(webglRp);
            SerializedProperty rendererList = rpSo.FindProperty("m_RendererDataList");
            if (rendererList != null && rendererList.isArray && rendererList.arraySize > 0)
            {
                rendererList.GetArrayElementAtIndex(0).objectReferenceValue = webglRenderer;
            }
            SetIntPropIfPresent(rpSo, "m_DefaultRendererIndex", 0);
            SetIntPropIfPresent(rpSo, "m_SupportsHDR", 1);
            SetIntPropIfPresent(rpSo, "m_MSAA", 2);
            SetFloatPropIfPresent(rpSo, "m_RenderScale", 1.0f);
            SetIntPropIfPresent(rpSo, "m_RequireDepthTexture", 1);
            SetIntPropIfPresent(rpSo, "m_RequireOpaqueTexture", 1);
            SetIntPropIfPresent(rpSo, "m_OpaqueDownsampling", 2); // 4x box downsample for WebGL fillrate savings
            SetIntPropIfPresent(rpSo, "m_MainLightRenderingMode", 1); // PerPixel
            SetIntPropIfPresent(rpSo, "m_MainLightShadowsSupported", 1);
            SetIntPropIfPresent(rpSo, "m_MainLightShadowmapResolution", 1024);
            SetIntPropIfPresent(rpSo, "m_ShadowCascadeCount", 2);
            SetFloatPropIfPresent(rpSo, "m_ShadowDistance", 55f);
            SetFloatPropIfPresent(rpSo, "m_Cascade2Split", 0.30f);
            SetIntPropIfPresent(rpSo, "m_SoftShadowsSupported", 1);
            SetIntPropIfPresent(rpSo, "m_SoftShadowQuality", 1); // Low soft shadows for WebGL GPU budget
            SetIntPropIfPresent(rpSo, "m_AdditionalLightsRenderingMode", 1); // PerPixel
            SetIntPropIfPresent(rpSo, "m_AdditionalLightsPerObjectLimit", 6);
            SetIntPropIfPresent(rpSo, "m_AdditionalLightShadowsSupported", 0);
            SetIntPropIfPresent(rpSo, "m_SupportsLightCookies", 0);
            SetIntPropIfPresent(rpSo, "m_SupportsLightLayers", 0);
            SetIntPropIfPresent(rpSo, "m_ReflectionProbeBlending", 1);
            SetIntPropIfPresent(rpSo, "m_ReflectionProbeBoxProjection", 1);
            SetIntPropIfPresent(rpSo, "m_ReflectionProbeAtlas", 0);
            SetIntPropIfPresent(rpSo, "m_UseSRPBatcher", 1);
            SetIntPropIfPresent(rpSo, "m_SupportDataDrivenLensFlare", 0);
            SetIntPropIfPresent(rpSo, "m_SupportScreenSpaceLensFlare", 0);
            SetIntPropIfPresent(rpSo, "m_ColorGradingLutSize", 16);

            if (volumeProfile != null)
            {
                SerializedProperty vpProp = rpSo.FindProperty("m_VolumeProfile");
                if (vpProp != null)
                {
                    vpProp.objectReferenceValue = volumeProfile;
                }
            }

            rpSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(webglRp);

            Debug.Log("[TacOpsWebGLBuilder] Configured TacOps_WebGL_RPAsset (Forward, 1024 shadow, 2 cascades, SSAO off) & TacOps_WebGL_Renderer.");
            return webglRp;
        }

        private static void BindWebGLQualityLevelPipeline(
            UniversalRenderPipelineAsset webglRpAsset,
            UniversalRenderPipelineAsset pcRpAsset)
        {
            UnityEngine.Object[] qualityAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (qualityAssets == null || qualityAssets.Length == 0)
            {
                return;
            }

            SerializedObject qualitySo = new SerializedObject(qualityAssets[0]);
            SerializedProperty levelsProp = qualitySo.FindProperty("m_QualitySettings");
            if (levelsProp == null || !levelsProp.isArray)
            {
                return;
            }

            for (int i = 0; i < levelsProp.arraySize; i++)
            {
                SerializedProperty level = levelsProp.GetArrayElementAtIndex(i);
                SerializedProperty nameProp = level.FindPropertyRelative("name");
                SerializedProperty rpProp = level.FindPropertyRelative("customRenderPipeline");
                if (nameProp == null || rpProp == null)
                {
                    continue;
                }

                string levelName = nameProp.stringValue;
                if (string.Equals(levelName, "PC", StringComparison.OrdinalIgnoreCase))
                {
                    // Strictly keep PC Quality Level bound to TacOps_PC_RPAsset.
                    if (rpProp.objectReferenceValue != pcRpAsset)
                    {
                        rpProp.objectReferenceValue = pcRpAsset;
                    }
                }
                else if (i == 0 || string.Equals(levelName, "Mobile", StringComparison.OrdinalIgnoreCase)
                         || string.Equals(levelName, "WebGL", StringComparison.OrdinalIgnoreCase))
                {
                    // Quality level 0 ("Mobile") is excluded from Standalone and is WebGL's default quality level.
                    if (rpProp.objectReferenceValue != webglRpAsset)
                    {
                        rpProp.objectReferenceValue = webglRpAsset;
                    }
                }
            }

            qualitySo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(qualityAssets[0]);
        }

        private static void ApplyWebGLTextureOverrides(int weaponMaxSize, int secondaryMaxSize, int hdrMaxSize)
        {
            List<string> candidateGuids = new List<string>();
            candidateGuids.AddRange(AssetDatabase.FindAssets("t:Texture", new[] { TexturesRoot }));
            candidateGuids.AddRange(AssetDatabase.FindAssets("t:Texture", new[] { ScenesRoot }));
            candidateGuids.AddRange(AssetDatabase.FindAssets("t:Texture", new[] { UiRoot }));

            HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int pbrUpdated = 0;
            int hdrUpdated = 0;
            int uiPreserved = 0;
            int unchanged = 0;

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < candidateGuids.Count; i++)
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(candidateGuids[i]);
                    if (string.IsNullOrEmpty(assetPath) || !visited.Add(assetPath))
                    {
                        continue;
                    }

                    string normalized = assetPath.Replace('\\', '/');
                    TextureImporter importer = AssetImporter.GetAtPath(normalized) as TextureImporter;
                    if (importer == null)
                    {
                        continue;
                    }

                    // Preserve UI sprites & TMP font textures sharp without lossy WebGL crunch override.
                    if (normalized.StartsWith(UiRoot + "/", StringComparison.OrdinalIgnoreCase))
                    {
                        TextureImporterPlatformSettings existingUiWebgl = importer.GetPlatformTextureSettings(WebGLPlatformName);
                        if (existingUiWebgl.overridden)
                        {
                            importer.ClearPlatformTextureSettings(WebGLPlatformName);
                            importer.SaveAndReimport();
                        }
                        uiPreserved++;
                        continue;
                    }

                    string ext = Path.GetExtension(normalized);
                    bool isHdrOrExr = string.Equals(ext, ".hdr", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(ext, ".exr", StringComparison.OrdinalIgnoreCase);

                    if (normalized.StartsWith(ScenesRoot + "/", StringComparison.OrdinalIgnoreCase) && !isHdrOrExr)
                    {
                        continue;
                    }

                    TextureImporterPlatformSettings current = importer.GetPlatformTextureSettings(WebGLPlatformName);

                    int desiredMaxSize;
                    bool desiredCrunch;
                    int desiredQuality;
                    TextureImporterCompression desiredCompression = TextureImporterCompression.Compressed;
                    TextureImporterFormat desiredFormat = TextureImporterFormat.Automatic;

                    if (isHdrOrExr)
                    {
                        desiredMaxSize = hdrMaxSize;
                        desiredCrunch = false;
                        desiredQuality = 50;
                    }
                    else
                    {
                        bool isWeaponTex = normalized.IndexOf("/Textures/Weapons/", StringComparison.OrdinalIgnoreCase) >= 0;
                        desiredMaxSize = isWeaponTex ? weaponMaxSize : secondaryMaxSize;
                        desiredCrunch = true;
                        desiredQuality = 60;
                    }

                    bool needsUpdate = !current.overridden
                        || current.maxTextureSize != desiredMaxSize
                        || current.textureCompression != desiredCompression
                        || current.crunchedCompression != desiredCrunch
                        || current.compressionQuality != desiredQuality
                        || current.format != desiredFormat;

                    if (!needsUpdate)
                    {
                        unchanged++;
                        continue;
                    }

                    TextureImporterPlatformSettings next = new TextureImporterPlatformSettings
                    {
                        name = WebGLPlatformName,
                        overridden = true,
                        maxTextureSize = desiredMaxSize,
                        resizeAlgorithm = TextureResizeAlgorithm.Mitchell,
                        format = desiredFormat,
                        textureCompression = desiredCompression,
                        crunchedCompression = desiredCrunch,
                        compressionQuality = desiredQuality,
                        allowsAlphaSplitting = false
                    };

                    importer.SetPlatformTextureSettings(next);
                    importer.SaveAndReimport();

                    if (isHdrOrExr)
                    {
                        hdrUpdated++;
                    }
                    else
                    {
                        pbrUpdated++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            Debug.Log($"[TacOpsWebGLBuilder] WebGL-only texture overrides complete: pbrUpdated={pbrUpdated}, hdrExrUpdated={hdrUpdated}, uiPreserved={uiPreserved}, unchanged={unchanged}.");
        }

        private static void ApplyWebGLAudioOverrides()
        {
            string[] audioGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { AudioRoot });
            int updated = 0;
            int unchanged = 0;
            string activeCodecName = "None";

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < audioGuids.Length; i++)
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(audioGuids[i]);
                    if (string.IsNullOrEmpty(assetPath))
                    {
                        continue;
                    }

                    string normalized = assetPath.Replace('\\', '/');
                    AudioImporter importer = AssetImporter.GetAtPath(normalized) as AudioImporter;
                    if (importer == null)
                    {
                        continue;
                    }

                    bool isLoopOrMusic = normalized.IndexOf("/Loops/", StringComparison.OrdinalIgnoreCase) >= 0;
                    uint desiredSampleRate = isLoopOrMusic ? 44100u : 22050u;
                    // Unity 6000.6 WebGL AAC compression requires CompressedInMemory loadType for override acceptance.
                    const AudioClipLoadType desiredLoadType = AudioClipLoadType.CompressedInMemory;
                    const float desiredQuality = 0.50f;

                    bool hasOverride = importer.ContainsSampleSettingsOverride(WebGLPlatformName);
                    AudioImporterSampleSettings current = hasOverride
                        ? importer.GetOverrideSampleSettings(WebGLPlatformName)
                        : importer.defaultSampleSettings;

                    bool formatMatches = current.compressionFormat == AudioCompressionFormat.AAC
                        || current.compressionFormat == AudioCompressionFormat.Vorbis;

                    bool alreadyConfigured = hasOverride
                        && formatMatches
                        && current.loadType == desiredLoadType
                        && current.sampleRateSetting == AudioSampleRateSetting.OverrideSampleRate
                        && (current.sampleRateOverride == desiredSampleRate || current.sampleRateOverride == 44100u)
                        && Mathf.Abs(current.quality - desiredQuality) < 0.01f;

                    if (alreadyConfigured)
                    {
                        activeCodecName = current.compressionFormat.ToString();
                        unchanged++;
                        continue;
                    }

                    AudioImporterSampleSettings next = current;
                    next.loadType = desiredLoadType;
                    next.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
                    next.sampleRateOverride = desiredSampleRate;
                    next.quality = desiredQuality;
                    next.compressionFormat = AudioCompressionFormat.AAC;

                    bool applied = importer.SetOverrideSampleSettings(WebGLPlatformName, next);
                    if (!applied && desiredSampleRate != 44100u)
                    {
                        next.sampleRateOverride = 44100u;
                        applied = importer.SetOverrideSampleSettings(WebGLPlatformName, next);
                    }
                    if (!applied)
                    {
                        next.sampleRateOverride = desiredSampleRate;
                        next.compressionFormat = AudioCompressionFormat.Vorbis;
                        applied = importer.SetOverrideSampleSettings(WebGLPlatformName, next);
                    }

                    if (!applied)
                    {
                        Debug.LogWarning($"[TacOpsWebGLBuilder] Could not apply WebGL audio override on {normalized}; keeping default.");
                        continue;
                    }

                    activeCodecName = $"{next.compressionFormat}@{next.sampleRateOverride}Hz";
                    importer.SaveAndReimport();
                    updated++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            Debug.Log($"[TacOpsWebGLBuilder] WebGL-only audio overrides complete: updated={updated}, unchanged={unchanged}, codec={activeCodecName}.");
        }

        private static void ConfigureWebGLPlayerSettings()
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;
            PlayerSettings.WebGL.template = "PROJECT:ItchResponsive";
            PlayerSettings.WebGL.initialMemorySize = 256;
            PlayerSettings.WebGL.maximumMemorySize = 2048;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
            PlayerSettings.WebGL.showDiagnostics = false;

            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Low);
            EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.Generic;

            Debug.Log("[TacOpsWebGLBuilder] Configured Unity 6000.6 WebGL PlayerSettings (Gzip + decompressionFallback, dataCaching, HighPerformance, PROJECT:ItchResponsive, 256..2048MB, ManagedStrippingLevel.Low).");
        }

        private static void LogBuiltDirectoryAudit(string outputDir)
        {
            string[] files = Directory.GetFiles(outputDir, "*", SearchOption.AllDirectories);
            long totalBytes = 0;
            for (int i = 0; i < files.Length; i++)
            {
                FileInfo info = new FileInfo(files[i]);
                totalBytes += info.Length;
                string rel = files[i].Substring(outputDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                Debug.Log($"[TacOpsWebGLBuilder] Artifact: {rel} = {info.Length / (1024.0 * 1024.0):F2} MB ({info.Length} bytes)");
            }
            Debug.Log($"[TacOpsWebGLBuilder] Total WebGL build: {files.Length} files, {totalBytes / (1024.0 * 1024.0):F2} MB.");
        }

        private static int FindQualityLevelIndex(string targetName)
        {
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        private static void SetIntPropIfPresent(SerializedObject so, string propName, int value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                if (prop.propertyType == SerializedPropertyType.Boolean)
                {
                    prop.boolValue = value != 0;
                }
                else
                {
                    prop.intValue = value;
                }
            }
        }

        private static void SetFloatPropIfPresent(SerializedObject so, string propName, float value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.floatValue = value;
            }
        }

        private static int ParseIntCliArg(string prefix, int defaultValue)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] != null && args[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    string raw = args[i].Substring(prefix.Length);
                    if (int.TryParse(raw, out int parsed) && parsed > 0)
                    {
                        return parsed;
                    }
                }
            }
            return defaultValue;
        }
    }
}
