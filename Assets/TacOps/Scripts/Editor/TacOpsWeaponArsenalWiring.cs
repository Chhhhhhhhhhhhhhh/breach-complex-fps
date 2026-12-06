using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using TacOps.Contracts;
using TacOps.Player;
using TacOps.UI;
using TacOps.VFX;
using TacOps.Weapons;

namespace TacOps.Editor
{
    /// <summary>
    /// Idempotent Editor wiring utility for the expanded 8-gun arsenal:
    /// imports new weapon textures (HC50/KR76/MG55/SR7), creates the 6 new weapon/scope materials
    /// without altering existing materials, builds all 8 viewmodel AnimatorControllers, remaps FBX
    /// materials, assembles all 8 <c>PF_VM_*.prefab</c> viewmodel prefabs, updates all 8
    /// <c>WeaponDataSO</c> assets, pre-bakes 100% of <c>TacOpsLoc</c> Chinese glyphs into the CJK
    /// SDF fallback font, updates <c>TacOps_Player.prefab</c>, and refreshes both
    /// <c>BreachHouse.unity</c> and <c>Killhouse_Main.unity</c> (Player wiring, VFX tracer defaults,
    /// and complete 8-gun Armory Shop / Weapon Mode / 8-slot HUD UI).
    /// </summary>
    public static class TacOpsWeaponArsenalWiring
    {
        public const string BreachHouseScenePath = "Assets/TacOps/Scenes/BreachHouse.unity";
        public const string KillhouseScenePath = "Assets/TacOps/Scenes/Killhouse_Main.unity";
        public const string PlayerPrefabPath = "Assets/TacOps/Prefabs/Player/TacOps_Player.prefab";
        public const string WeaponMaterialsFolder = "Assets/TacOps/Materials/Weapons";
        public const string WeaponPrefabsFolder = "Assets/TacOps/Prefabs/Weapons";
        public const string WeaponDataFolder = "Assets/TacOps/Data/Weapons";
        public const string CjkFallbackFontPath = "Assets/TacOps/UI/Fonts/TacOps_CJK_Fallback SDF.asset";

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

        private readonly struct WeaponSpec
        {
            public readonly WeaponId Id;
            public readonly string Code;
            public readonly string Key;
            public readonly string DisplayNameZh;
            public readonly string FbxPath;
            public readonly string PrefabPath;
            public readonly string DataAssetPath;
            public readonly string InstanceName;
            public readonly string DataFieldName;
            public readonly string InstanceFieldName;
            public readonly string[] ExpectedMaterialSlots;

            public WeaponSpec(
                WeaponId id,
                string code,
                string key,
                string displayNameZh,
                string fbxPath,
                string prefabPath,
                string dataAssetPath,
                string instanceName,
                string dataFieldName,
                string instanceFieldName,
                string[] expectedMaterialSlots)
            {
                Id = id;
                Code = code;
                Key = key;
                DisplayNameZh = displayNameZh;
                FbxPath = fbxPath;
                PrefabPath = prefabPath;
                DataAssetPath = dataAssetPath;
                InstanceName = instanceName;
                DataFieldName = dataFieldName;
                InstanceFieldName = instanceFieldName;
                ExpectedMaterialSlots = expectedMaterialSlots;
            }
        }

        private static readonly WeaponSpec[] ArsenalSpecs =
        {
            new WeaponSpec(
                WeaponId.M1911,
                "P45",
                "M1911",
                "P45 战术手枪",
                TacOpsViewmodelAnimControllerBuilder.M1911FbxPath,
                "Assets/TacOps/Prefabs/Weapons/PF_VM_M1911.prefab",
                "Assets/TacOps/Data/Weapons/Weapon_M1911.asset",
                "VM_M1911_Instance",
                "m1911Data",
                "m1911ViewmodelInstance",
                new[]
                {
                    "Mat_ArmsV4_Sleeve", "Mat_ArmsV4_WatchFace", "Mat_ArmsV4_Hardware", "Mat_ArmsV4_Gloves",
                    "Mat_VM_M1911_Body", "Mat_Wpn_Tritium"
                }),
            new WeaponSpec(
                WeaponId.HC50,
                "HC50",
                "HC50",
                "HC-50 重型手枪",
                TacOpsViewmodelAnimControllerBuilder.HC50FbxPath,
                "Assets/TacOps/Prefabs/Weapons/PF_VM_HC50.prefab",
                "Assets/TacOps/Data/Weapons/WeaponData_HC50.asset",
                "VM_HC50_Instance",
                "hc50Data",
                "hc50ViewmodelInstance",
                new[]
                {
                    "Mat_ArmsV4_Sleeve", "Mat_ArmsV4_WatchFace", "Mat_ArmsV4_Hardware", "Mat_ArmsV4_Gloves",
                    "Mat_VM_HC50_Body", "Mat_Wpn_OpticGlass", "Mat_Wpn_ReticleReflex", "Mat_Wpn_Tritium"
                }),
            new WeaponSpec(
                WeaponId.MP7,
                "PDW7",
                "MP7",
                "PDW-7 战术冲锋枪",
                TacOpsViewmodelAnimControllerBuilder.MP7FbxPath,
                "Assets/TacOps/Prefabs/Weapons/PF_VM_MP7.prefab",
                "Assets/TacOps/Data/Weapons/Weapon_MP7.asset",
                "VM_MP7_Instance",
                "mp7Data",
                "mp7ViewmodelInstance",
                new[]
                {
                    "Mat_ArmsV4_Sleeve", "Mat_ArmsV4_WatchFace", "Mat_ArmsV4_Hardware", "Mat_ArmsV4_Gloves",
                    "Mat_VM_MP7_Body", "Mat_Wpn_OpticGlass", "Mat_Wpn_ReticleReflex", "Mat_Wpn_PeqLed"
                }),
            new WeaponSpec(
                WeaponId.M870,
                "B12",
                "M870",
                "B12 破门霰弹枪",
                TacOpsViewmodelAnimControllerBuilder.M870FbxPath,
                "Assets/TacOps/Prefabs/Weapons/PF_VM_M870.prefab",
                "Assets/TacOps/Data/Weapons/WeaponData_M870.asset",
                "VM_M870_Instance",
                "m870Data",
                "m870ViewmodelInstance",
                new[]
                {
                    "Mat_ArmsV4_Sleeve", "Mat_ArmsV4_WatchFace", "Mat_ArmsV4_Hardware", "Mat_ArmsV4_Gloves",
                    "Mat_VM_M870_Body", "Mat_VM_M870_Shell", "Mat_Wpn_Tritium"
                }),
            new WeaponSpec(
                WeaponId.M4A1,
                "VX4",
                "M4A1",
                "VX-4 突击步枪",
                TacOpsViewmodelAnimControllerBuilder.M4A1FbxPath,
                "Assets/TacOps/Prefabs/Weapons/PF_VM_M4A1.prefab",
                "Assets/TacOps/Data/Weapons/Weapon_M4A1.asset",
                "VM_M4A1_Instance",
                "m4a1Data",
                "m4a1ViewmodelInstance",
                new[]
                {
                    "Mat_ArmsV4_Sleeve", "Mat_ArmsV4_WatchFace", "Mat_ArmsV4_Hardware", "Mat_ArmsV4_Gloves",
                    "Mat_VM_M4A1_Body", "Mat_Wpn_OpticGlass", "Mat_Wpn_ReticleReflex", "Mat_Wpn_PeqLed"
                }),
            new WeaponSpec(
                WeaponId.KR76,
                "KR76",
                "KR76",
                "KR-76 重型突击步枪",
                TacOpsViewmodelAnimControllerBuilder.KR76FbxPath,
                "Assets/TacOps/Prefabs/Weapons/PF_VM_KR76.prefab",
                "Assets/TacOps/Data/Weapons/WeaponData_KR76.asset",
                "VM_KR76_Instance",
                "kr76Data",
                "kr76ViewmodelInstance",
                new[]
                {
                    "Mat_ArmsV4_Sleeve", "Mat_ArmsV4_WatchFace", "Mat_ArmsV4_Hardware", "Mat_ArmsV4_Gloves",
                    "Mat_VM_KR76_Body", "Mat_Wpn_OpticGlass", "Mat_Wpn_ReticleReflex", "Mat_Wpn_PeqLed"
                }),
            new WeaponSpec(
                WeaponId.MG55,
                "MG55",
                "MG55",
                "MG-55 班用轻机枪",
                TacOpsViewmodelAnimControllerBuilder.MG55FbxPath,
                "Assets/TacOps/Prefabs/Weapons/PF_VM_MG55.prefab",
                "Assets/TacOps/Data/Weapons/WeaponData_MG55.asset",
                "VM_MG55_Instance",
                "mg55Data",
                "mg55ViewmodelInstance",
                new[]
                {
                    "Mat_ArmsV4_Sleeve", "Mat_ArmsV4_WatchFace", "Mat_ArmsV4_Hardware", "Mat_ArmsV4_Gloves",
                    "Mat_VM_MG55_Body", "Mat_VM_MG55_Belt", "Mat_Wpn_OpticGlass", "Mat_Wpn_ReticleReflex", "Mat_Wpn_PeqLed"
                }),
            new WeaponSpec(
                WeaponId.SR7,
                "SR7",
                "SR7",
                "SR-7 精确狙击步枪",
                TacOpsViewmodelAnimControllerBuilder.SR7FbxPath,
                "Assets/TacOps/Prefabs/Weapons/PF_VM_SR7.prefab",
                "Assets/TacOps/Data/Weapons/WeaponData_SR7.asset",
                "VM_SR7_Instance",
                "sr7Data",
                "sr7ViewmodelInstance",
                new[]
                {
                    "Mat_ArmsV4_Sleeve", "Mat_ArmsV4_WatchFace", "Mat_ArmsV4_Hardware", "Mat_ArmsV4_Gloves",
                    "Mat_VM_SR7_Body", "Mat_Wpn_OpticGlass", "Mat_Wpn_SR7_PiPLens", "Mat_Wpn_ReticleScope", "Mat_Wpn_PeqLed"
                })
        };

        private static readonly string[] SharedExistingMaterialNames =
        {
            "Mat_ArmsV4_Sleeve",
            "Mat_ArmsV4_WatchFace",
            "Mat_ArmsV4_Hardware",
            "Mat_ArmsV4_Gloves",
            "Mat_VM_M4A1_Body",
            "Mat_VM_MP7_Body",
            "Mat_VM_M1911_Body",
            "Mat_VM_M870_Body",
            "Mat_VM_M870_Shell",
            "Mat_Wpn_OpticGlass",
            "Mat_Wpn_ReticleReflex",
            "Mat_Wpn_ReticleHolo",
            "Mat_Wpn_PeqLed",
            "Mat_Wpn_Tritium"
        };

        /// <summary>
        /// Batchmode &amp; menu entry point: wires all 8 weapons, materials, prefabs, WeaponDataSOs,
        /// CJK fallback glyphs, <c>TacOps_Player.prefab</c>, and both gameplay scenes cleanly.
        /// Invoke via <c>-executeMethod TacOps.Editor.TacOpsWeaponArsenalWiring.WireArsenalAllScenes</c>.
        /// </summary>
        [MenuItem("TacOps/Wire 8-Gun Arsenal All Scenes")]
        public static void WireArsenalAllScenes()
        {
            string report = WireArsenalAllScenesWithReport();
            Debug.Log(report);
        }

        public static string WireArsenalAllScenesWithReport()
        {
            var sb = new StringBuilder(1024);
            sb.AppendLine("[TacOpsWeaponArsenalWiring] === Starting 8-Gun Arsenal Wiring ===");

            EnsureFolderPath(WeaponMaterialsFolder);
            EnsureFolderPath(WeaponPrefabsFolder);
            EnsureFolderPath(WeaponDataFolder);

            // 1. Configure texture importers for the 4 new weapon directories
            int texturesConfigured = ConfigureNewWeaponTextures();
            sb.AppendLine($"  Textures configured/verified: {texturesConfigured}");

            // 2. Load existing shared weapon materials (read-only) & create/update only the 6 new materials
            Dictionary<string, Material> weaponMaterials = BuildAndLoadWeaponMaterialMap(out int newMatsBuilt, out int sharedMatsLoaded);
            sb.AppendLine($"  Materials: {newMatsBuilt} new created/updated, {sharedMatsLoaded} existing loaded read-only");

            // 3. Build/update all 8 viewmodel Generic AnimatorControllers + FBX import settings + AnimationEvents
            Dictionary<WeaponId, RuntimeAnimatorController> animControllers = TacOpsViewmodelAnimControllerBuilder.BuildAllControllers();
            sb.AppendLine($"  AnimatorControllers built/verified: {animControllers.Count}/{ArsenalSpecs.Length}");

            // 4. Remap material slots on all 8 FBX ModelImporters so FBX imports resolve every material cleanly
            int fbxsRemapped = RemapAllWeaponFbxMaterials(weaponMaterials);
            sb.AppendLine($"  FBX importers remapped: {fbxsRemapped}/{ArsenalSpecs.Length}");

            // 5. Build/update all 8 PF_VM_*.prefab viewmodel prefabs
            Dictionary<WeaponId, GameObject> vmPrefabs = BuildAllWeaponViewmodelPrefabs(weaponMaterials, animControllers);
            sb.AppendLine($"  Viewmodel prefabs assembled: {vmPrefabs.Count}/{ArsenalSpecs.Length}");

            // 6. Create/update all 8 WeaponDataSO assets with calibrated stats, eye-relief, velocity & ViewmodelPrefab
            Dictionary<WeaponId, WeaponDataSO> weaponDataAssets = BuildAllWeaponDataAssets(vmPrefabs);
            sb.AppendLine($"  WeaponDataSO assets updated: {weaponDataAssets.Count}/{ArsenalSpecs.Length}");

            // 7. Pre-bake 100% of TacOpsLoc Chinese glyphs into TacOps_CJK_Fallback SDF.asset
            PrebakeCjkGlyphs(sb);

            // 8. Update TacOps_Player.prefab with all 8 VM instances, WeaponDataSOs, eye-relief & VM FOV
            bool playerPrefabWired = WirePlayerPrefab(weaponDataAssets, vmPrefabs, sb);
            sb.AppendLine($"  TacOps_Player.prefab wired: {playerPrefabWired}");

            AssetDatabase.SaveAssets();

            // 9. Update both scenes (BreachHouse.unity & Killhouse_Main.unity)
            string[] targetScenes = { BreachHouseScenePath, KillhouseScenePath };
            for (int i = 0; i < targetScenes.Length; i++)
            {
                string scenePath = targetScenes[i];
                if (!File.Exists(scenePath))
                {
                    sb.AppendLine($"  Scene skipped (not found): {scenePath}");
                    continue;
                }

                WireSingleScene(scenePath, weaponDataAssets, vmPrefabs, sb);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            sb.AppendLine("[TacOpsWeaponArsenalWiring] === 8-Gun Arsenal Wiring COMPLETE ===");
            return sb.ToString();
        }

        // =====================================================================
        // 1. Texture Importers (New 4 Weapon Folders Only)
        // =====================================================================

        private static int ConfigureNewWeaponTextures()
        {
            string[] folders =
            {
                "Assets/TacOps/Textures/Weapons/HC50",
                "Assets/TacOps/Textures/Weapons/KR76",
                "Assets/TacOps/Textures/Weapons/MG55",
                "Assets/TacOps/Textures/Weapons/SR7"
            };

            int count = 0;
            for (int f = 0; f < folders.Length; f++)
            {
                string folder = folders[f];
                if (!AssetDatabase.IsValidFolder(folder))
                {
                    continue;
                }

                string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
                    {
                        continue;
                    }

                    string fileName = Path.GetFileNameWithoutExtension(path);
                    bool isNormal = fileName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase);
                    bool isLinearMap =
                        fileName.EndsWith("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase) ||
                        fileName.EndsWith("_AO", StringComparison.OrdinalIgnoreCase);
                    bool isReticle = fileName.IndexOf("Reticle", StringComparison.OrdinalIgnoreCase) >= 0;

                    bool dirty = false;
                    TextureImporterType desiredType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    if (importer.textureType != desiredType)
                    {
                        importer.textureType = desiredType;
                        dirty = true;
                    }

                    bool desiredSrgb = !isNormal && !isLinearMap;
                    if (importer.sRGBTexture != desiredSrgb)
                    {
                        importer.sRGBTexture = desiredSrgb;
                        dirty = true;
                    }

                    bool desiredAlpha = isReticle || fileName.EndsWith("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase);
                    if (isReticle && !importer.alphaIsTransparency)
                    {
                        importer.alphaIsTransparency = true;
                        dirty = true;
                    }

                    if (isReticle && importer.mipmapEnabled)
                    {
                        importer.mipmapEnabled = false;
                        dirty = true;
                    }

                    if (desiredAlpha && importer.alphaSource != TextureImporterAlphaSource.FromInput)
                    {
                        importer.alphaSource = TextureImporterAlphaSource.FromInput;
                        dirty = true;
                    }

                    int desiredMaxSize = isReticle ? 1024 : 2048;
                    if (importer.maxTextureSize != desiredMaxSize)
                    {
                        importer.maxTextureSize = desiredMaxSize;
                        dirty = true;
                    }

                    if (dirty)
                    {
                        importer.SaveAndReimport();
                    }
                    count++;
                }
            }

            return count;
        }

        // =====================================================================
        // 2. Weapon Materials (Read-Only Existing + 6 New Materials)
        // =====================================================================

        private static Dictionary<string, Material> BuildAndLoadWeaponMaterialMap(out int newMatsBuilt, out int sharedMatsLoaded)
        {
            var map = new Dictionary<string, Material>(StringComparer.Ordinal);
            sharedMatsLoaded = 0;
            newMatsBuilt = 0;

            // Load existing shared materials read-only (only calibrate Mat_Wpn_ReticleReflex HDR red so M4 Red Dot reads pure vivid red under ACES)
            for (int i = 0; i < SharedExistingMaterialNames.Length; i++)
            {
                string matName = SharedExistingMaterialNames[i];
                string matPath = $"{WeaponMaterialsFolder}/{matName}.mat";
                Material existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (existing != null)
                {
                    if (string.Equals(matName, "Mat_Wpn_ReticleReflex", StringComparison.Ordinal))
                    {
                        Color pureRedHdr = new Color(4.20f, 0.16f, 0.12f, 1.0f);
                        if (existing.HasProperty(BaseColorId)) existing.SetColor(BaseColorId, pureRedHdr);
                        if (existing.HasProperty("_Color")) existing.SetColor("_Color", pureRedHdr);
                        EditorUtility.SetDirty(existing);
                    }
                    map[matName] = existing;
                    sharedMatsLoaded++;
                }
            }

            // Create/update the 5 new URP Lit body/belt PBR materials
            map["Mat_VM_HC50_Body"] = CreateOrUpdateWeaponLitMaterial(
                $"{WeaponMaterialsFolder}/Mat_VM_HC50_Body.mat",
                "Assets/TacOps/Textures/Weapons/HC50/Tex_HC50_Body_Albedo.png",
                "Assets/TacOps/Textures/Weapons/HC50/Tex_HC50_Body_Normal.png",
                "Assets/TacOps/Textures/Weapons/HC50/Tex_HC50_Body_MetallicSmoothness.png",
                "Assets/TacOps/Textures/Weapons/HC50/Tex_HC50_Body_AO.png",
                metallic: 1.0f,
                smoothness: 0.90f,
                occlusionStrength: 0.68f);
            newMatsBuilt++;

            map["Mat_VM_KR76_Body"] = CreateOrUpdateWeaponLitMaterial(
                $"{WeaponMaterialsFolder}/Mat_VM_KR76_Body.mat",
                "Assets/TacOps/Textures/Weapons/KR76/Tex_KR76_Body_Albedo.png",
                "Assets/TacOps/Textures/Weapons/KR76/Tex_KR76_Body_Normal.png",
                "Assets/TacOps/Textures/Weapons/KR76/Tex_KR76_Body_MetallicSmoothness.png",
                "Assets/TacOps/Textures/Weapons/KR76/Tex_KR76_Body_AO.png",
                metallic: 1.0f,
                smoothness: 0.84f,
                occlusionStrength: 0.74f);
            newMatsBuilt++;

            map["Mat_VM_MG55_Body"] = CreateOrUpdateWeaponLitMaterial(
                $"{WeaponMaterialsFolder}/Mat_VM_MG55_Body.mat",
                "Assets/TacOps/Textures/Weapons/MG55/Tex_MG55_Body_Albedo.png",
                "Assets/TacOps/Textures/Weapons/MG55/Tex_MG55_Body_Normal.png",
                "Assets/TacOps/Textures/Weapons/MG55/Tex_MG55_Body_MetallicSmoothness.png",
                "Assets/TacOps/Textures/Weapons/MG55/Tex_MG55_Body_AO.png",
                metallic: 1.0f,
                smoothness: 0.85f,
                occlusionStrength: 0.72f);
            newMatsBuilt++;

            map["Mat_VM_MG55_Belt"] = CreateOrUpdateWeaponLitMaterial(
                $"{WeaponMaterialsFolder}/Mat_VM_MG55_Belt.mat",
                "Assets/TacOps/Textures/Weapons/MG55/Tex_MG55_Belt_Albedo.png",
                "Assets/TacOps/Textures/Weapons/MG55/Tex_MG55_Belt_Normal.png",
                "Assets/TacOps/Textures/Weapons/MG55/Tex_MG55_Belt_MetallicSmoothness.png",
                "Assets/TacOps/Textures/Weapons/MG55/Tex_MG55_Belt_AO.png",
                metallic: 1.0f,
                smoothness: 0.95f,
                occlusionStrength: 0.65f);
            newMatsBuilt++;

            map["Mat_VM_SR7_Body"] = CreateOrUpdateWeaponLitMaterial(
                $"{WeaponMaterialsFolder}/Mat_VM_SR7_Body.mat",
                "Assets/TacOps/Textures/Weapons/SR7/Tex_SR7_Body_Albedo.png",
                "Assets/TacOps/Textures/Weapons/SR7/Tex_SR7_Body_Normal.png",
                "Assets/TacOps/Textures/Weapons/SR7/Tex_SR7_Body_MetallicSmoothness.png",
                "Assets/TacOps/Textures/Weapons/SR7/Tex_SR7_Body_AO.png",
                metallic: 1.0f,
                smoothness: 0.85f,
                occlusionStrength: 0.74f);
            newMatsBuilt++;

            // Create/update the True 3D Dual-Render PiP Sniper Scope Lens material (referencing TacOps/PiPScopeLens so builds never strip it!)
            map["Mat_Wpn_SR7_PiPLens"] = CreateOrUpdatePipScopeLensMaterial(
                $"{WeaponMaterialsFolder}/Mat_Wpn_SR7_PiPLens.mat");
            newMatsBuilt++;

            // Keep legacy scope reticle material available if referenced by older prefabs
            map["Mat_Wpn_ReticleScope"] = CreateOrUpdateScopeReticleMaterial(
                $"{WeaponMaterialsFolder}/Mat_Wpn_ReticleScope.mat",
                "Assets/TacOps/Textures/Weapons/SR7/Wpn_ReticleScope_Albedo.png");
            newMatsBuilt++;

            return map;
        }

        private static Material CreateOrUpdatePipScopeLensMaterial(string matPath)
        {
            const string shaderAssetPath = "Assets/TacOps/Shaders/TacOps_PiPScopeLens.shader";
            Shader pipShader = Shader.Find("TacOps/PiPScopeLens");
            if (pipShader == null)
            {
                AssetDatabase.ImportAsset(shaderAssetPath, ImportAssetOptions.ForceSynchronousImport);
                pipShader = Shader.Find("TacOps/PiPScopeLens") ?? AssetDatabase.LoadAssetAtPath<Shader>(shaderAssetPath);
            }
            if (pipShader == null)
            {
                Debug.LogError($"[TacOpsWeaponArsenalWiring] Missing shader 'TacOps/PiPScopeLens' at {shaderAssetPath}!");
                pipShader = Shader.Find("Universal Render Pipeline/Unlit");
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(pipShader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (pipShader != null && mat.shader != pipShader)
            {
                mat.shader = pipShader;
            }

            mat.SetOverrideTag("RenderType", "Opaque");
            mat.renderQueue = (int)RenderQueue.Geometry + 5;
            if (mat.HasProperty("_ReticleDotColor")) mat.SetColor("_ReticleDotColor", new Color(0.902f, 0.141f, 0.161f, 1.0f));
            if (mat.HasProperty("_AdsBlend")) mat.SetFloat("_AdsBlend", 0.0f);
            if (mat.HasProperty("_EyeOffset")) mat.SetVector("_EyeOffset", Vector4.zero);
            if (mat.HasProperty("_BarrelDistortion")) mat.SetFloat("_BarrelDistortion", 0.045f);
            if (mat.HasProperty("_LensTint")) mat.SetColor("_LensTint", new Color(0.975f, 0.992f, 1.012f, 1.0f));
            if (mat.HasProperty("_GlassReflectionColor")) mat.SetColor("_GlassReflectionColor", new Color(0.022f, 0.036f, 0.052f, 1.0f));
            if (mat.HasProperty("_RimFresnelColor")) mat.SetColor("_RimFresnelColor", new Color(0.14f, 0.34f, 0.42f, 1.0f));
            if (mat.HasProperty("_ShadowRadius")) mat.SetFloat("_ShadowRadius", 0.975f);
            if (mat.HasProperty("_ShadowSoftness")) mat.SetFloat("_ShadowSoftness", 0.145f);
            if (mat.HasProperty("_ReticleScale")) mat.SetFloat("_ReticleScale", 1.10f);
            if (mat.HasProperty("_DotRadiusUV")) mat.SetFloat("_DotRadiusUV", 0.0030f);

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateWeaponLitMaterial(
            string matPath,
            string albedoPath,
            string normalPath,
            string metallicSmoothnessPath,
            string aoPath,
            float metallic,
            float smoothness,
            float occlusionStrength)
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(litShader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (litShader != null && mat.shader != litShader)
            {
                mat.shader = litShader;
            }

            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            Texture2D metalGloss = AssetDatabase.LoadAssetAtPath<Texture2D>(metallicSmoothnessPath);
            Texture2D ao = AssetDatabase.LoadAssetAtPath<Texture2D>(aoPath);

            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_Cull", 2f);
            mat.SetFloat("_ZWrite", 1f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Opaque");
            mat.renderQueue = -1;

            mat.SetColor(BaseColorId, Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            mat.SetTexture(BaseMapId, albedo);

            mat.SetTexture(BumpMapId, normal);
            mat.SetFloat(BumpScaleId, 1.0f);
            if (normal != null) mat.EnableKeyword("_NORMALMAP");
            else mat.DisableKeyword("_NORMALMAP");

            mat.SetTexture(MetallicGlossMapId, metalGloss);
            mat.SetFloat(MetallicId, metallic);
            mat.SetFloat(SmoothnessId, smoothness);
            if (mat.HasProperty(SmoothnessTextureChannelId))
            {
                mat.SetFloat(SmoothnessTextureChannelId, 0f); // Metallic Alpha
            }
            if (metalGloss != null) mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            else mat.DisableKeyword("_METALLICSPECGLOSSMAP");

            mat.SetTexture(OcclusionMapId, ao);
            mat.SetFloat(OcclusionStrengthId, occlusionStrength);
            if (ao != null) mat.EnableKeyword("_OCCLUSIONMAP");
            else mat.DisableKeyword("_OCCLUSIONMAP");

            mat.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateScopeReticleMaterial(string matPath, string reticleAlbedoPath)
        {
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(unlitShader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (unlitShader != null && mat.shader != unlitShader)
            {
                mat.shader = unlitShader;
            }

            Texture2D reticleTex = AssetDatabase.LoadAssetAtPath<Texture2D>(reticleAlbedoPath);
            // Non-blooming dark-etched optical tint on the 3D scope tube so hipfire and the 0.14s raise
            // show clean dark coated glass with zero neon-red additive glare before full optical lens takeover.
            Color dimEtchedGlass = new Color(0.18f, 0.20f, 0.24f, 0.35f);

            mat.SetTexture(BaseMapId, reticleTex);
            mat.SetColor(BaseColorId, dimEtchedGlass);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", dimEtchedGlass);
            mat.SetFloat("_Cull", 0f); // Double-sided
            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_Blend", 0f);   // Standard alpha blend (zero HDR additive bloom)
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            if (mat.HasProperty("_QueueOffset")) mat.SetFloat("_QueueOffset", 5f);
            mat.SetShaderPassEnabled("SHADOWCASTER", false);
            mat.SetShaderPassEnabled("DepthOnly", false);
            mat.renderQueue = (int)RenderQueue.Transparent + 5;

            EditorUtility.SetDirty(mat);
            return mat;
        }

        // =====================================================================
        // 3. FBX Material Remapping & PF_VM_*.prefab Assembly
        // =====================================================================

        private static int RemapAllWeaponFbxMaterials(Dictionary<string, Material> weaponMaterials)
        {
            int remapped = 0;
            for (int i = 0; i < ArsenalSpecs.Length; i++)
            {
                WeaponSpec spec = ArsenalSpecs[i];
                if (!(AssetImporter.GetAtPath(spec.FbxPath) is ModelImporter importer))
                {
                    Debug.LogWarning($"[TacOpsWeaponArsenalWiring] Missing ModelImporter for {spec.FbxPath}");
                    continue;
                }

                bool anyChanged = false;
                if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard)
                {
                    importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                    anyChanged = true;
                }

                Dictionary<AssetImporter.SourceAssetIdentifier, UnityEngine.Object> existingRemaps = importer.GetExternalObjectMap();
                for (int s = 0; s < spec.ExpectedMaterialSlots.Length; s++)
                {
                    string slotName = spec.ExpectedMaterialSlots[s];
                    if (!weaponMaterials.TryGetValue(slotName, out Material mat) || mat == null)
                    {
                        continue;
                    }

                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), slotName);
                    if (!existingRemaps.TryGetValue(id, out UnityEngine.Object currentObj) || currentObj != mat)
                    {
                        importer.AddRemap(id, mat);
                        anyChanged = true;
                    }
                }

                if (anyChanged)
                {
                    importer.SaveAndReimport();
                }
                remapped++;
            }

            return remapped;
        }

        private static Dictionary<WeaponId, GameObject> BuildAllWeaponViewmodelPrefabs(
            Dictionary<string, Material> weaponMaterials,
            Dictionary<WeaponId, RuntimeAnimatorController> animControllers)
        {
            var prefabs = new Dictionary<WeaponId, GameObject>();

            for (int i = 0; i < ArsenalSpecs.Length; i++)
            {
                WeaponSpec spec = ArsenalSpecs[i];
                GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(spec.FbxPath);
                if (src == null)
                {
                    Debug.LogError($"[TacOpsWeaponArsenalWiring] Missing weapon FBX: {spec.FbxPath}");
                    continue;
                }

                GameObject instance = UnityEngine.Object.Instantiate(src);
                instance.name = Path.GetFileNameWithoutExtension(spec.PrefabPath);
                ApplyMaterialsByName(instance, weaponMaterials);
                TacOpsLayers.SetLayerRecursively(instance, TacOpsLayers.Viewmodel);

                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
                {
                    Renderer r = renderers[rIdx];
                    if (r == null) continue;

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
                        goName.IndexOf("PiPLens", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        matName.IndexOf("OpticGlass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        matName.IndexOf("Reticle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        matName.IndexOf("PiPLens", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isOpticLensOrReticle)
                    {
                        r.receiveShadows = false;
                        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                        r.lightProbeUsage = LightProbeUsage.Off;
                    }
                }

                if (!animControllers.TryGetValue(spec.Id, out RuntimeAnimatorController controller) || controller == null)
                {
                    controller = TacOpsViewmodelAnimControllerBuilder.LoadController(spec.Id);
                }
                if (controller != null)
                {
                    TacOpsViewmodelAnimControllerBuilder.BindViewmodelPrefabAnimator(instance, controller);
                }

                PrefabUtility.SaveAsPrefabAsset(instance, spec.PrefabPath);
                UnityEngine.Object.DestroyImmediate(instance);
                AssetDatabase.ImportAsset(spec.PrefabPath, ImportAssetOptions.ForceSynchronousImport);
                GameObject saved = AssetDatabase.LoadAssetAtPath<GameObject>(spec.PrefabPath);
                if (saved != null)
                {
                    prefabs[spec.Id] = saved;
                }
            }

            return prefabs;
        }

        private static void ApplyMaterialsByName(GameObject root, Dictionary<string, Material> materials)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
            {
                Renderer r = renderers[rIdx];
                if (r == null) continue;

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

        // =====================================================================
        // 4. WeaponDataSO Assets (All 8 Weapons)
        // =====================================================================

        private static Dictionary<WeaponId, WeaponDataSO> BuildAllWeaponDataAssets(Dictionary<WeaponId, GameObject> vmPrefabs)
        {
            var result = new Dictionary<WeaponId, WeaponDataSO>();

            for (int i = 0; i < ArsenalSpecs.Length; i++)
            {
                WeaponSpec spec = ArsenalSpecs[i];
                WeaponDataSO asset = AssetDatabase.LoadAssetAtPath<WeaponDataSO>(spec.DataAssetPath);
                if (asset == null)
                {
                    asset = ScriptableObject.CreateInstance<WeaponDataSO>();
                    AssetDatabase.CreateAsset(asset, spec.DataAssetPath);
                }

                TacOpsWeaponPresets.ApplyPreset(asset, spec.Id);
                asset.DisplayName = spec.DisplayNameZh;
                if (vmPrefabs.TryGetValue(spec.Id, out GameObject vmPrefab) && vmPrefab != null)
                {
                    asset.ViewmodelPrefab = vmPrefab;
                }

                EditorUtility.SetDirty(asset);
                result[spec.Id] = asset;
            }

            return result;
        }

        // =====================================================================
        // 5. CJK Fallback SDF Pre-Bake (All New Weapon / Shop / Mode Chinese Glyphs)
        // =====================================================================

        private static void PrebakeCjkGlyphs(StringBuilder sb)
        {
            TMP_FontAsset cjkFallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(CjkFallbackFontPath);
            TMP_FontAsset primaryFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TacOpsUiAssetsSO.DefaultFontPath);

            if (cjkFallback == null)
            {
                sb.AppendLine($"  WARN: CJK fallback font not found at {CjkFallbackFontPath}");
                return;
            }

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
                primaryFont.TryAddCharacters("\u2026", out _, includeFontFeatures: false);
                EditorUtility.SetDirty(primaryFont);
            }

            string allChars = TacOpsLoc.GetAllChineseCharacters();
            const string extraWeaponNames = "战术手枪重型冲锋破门霰弹突击步枪班用轻机精确狙击\u2026";
            var merged = new StringBuilder(allChars.Length + extraWeaponNames.Length);
            merged.Append(allChars);
            for (int i = 0; i < extraWeaponNames.Length; i++)
            {
                char ch = extraWeaponNames[i];
                if (allChars.IndexOf(ch) < 0)
                {
                    merged.Append(ch);
                }
            }

            string charsToBake = merged.ToString();
            cjkFallback.TryAddCharacters(charsToBake, out string missingAfterAdd, includeFontFeatures: false);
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

            int missingCount = string.IsNullOrEmpty(missingAfterAdd) ? 0 : missingAfterAdd.Length;
            if (primaryFont != null)
            {
                primaryFont.HasCharacters(charsToBake, out uint[] missingUnicodes, searchFallbacks: true, tryAddCharacter: false);
                missingCount = missingUnicodes != null ? missingUnicodes.Length : 0;
            }

            sb.AppendLine($"  CJK Fallback pre-bake: {charsToBake.Length - missingCount}/{charsToBake.Length} glyphs verified (missing={missingCount})");
        }

        // =====================================================================
        // 6. Player Prefab Wiring (All 8 VM Instances + Eye-Relief + VM FOV)
        // =====================================================================

        private static bool WirePlayerPrefab(
            Dictionary<WeaponId, WeaponDataSO> weaponDataAssets,
            Dictionary<WeaponId, GameObject> vmPrefabs,
            StringBuilder sb)
        {
            if (!File.Exists(PlayerPrefabPath))
            {
                sb.AppendLine($"  WARN: Player prefab missing at {PlayerPrefabPath}");
                return false;
            }

            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (prefabRoot == null)
            {
                sb.AppendLine($"  WARN: Failed to load prefab contents for {PlayerPrefabPath}");
                return false;
            }

            try
            {
                WirePlayerHierarchyInPlace(prefabRoot, weaponDataAssets, vmPrefabs, isPrefabContents: true, sb);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, PlayerPrefabPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static void WirePlayerHierarchyInPlace(
            GameObject playerRoot,
            Dictionary<WeaponId, WeaponDataSO> weaponDataAssets,
            Dictionary<WeaponId, GameObject> vmPrefabs,
            bool isPrefabContents,
            StringBuilder sb)
        {
            TacOpsWeaponController weaponController = playerRoot.GetComponentInChildren<TacOpsWeaponController>(true);
            ProceduralWeaponRig weaponRig = playerRoot.GetComponentInChildren<ProceduralWeaponRig>(true);
            TacOpsCameraRig cameraRig = playerRoot.GetComponentInChildren<TacOpsCameraRig>(true);

            // Tune ViewmodelCamera base hip FOV to 68 deg, nearClip 0.01m (zero PiP ocular clipping) & smooth ADS FOV
            Transform vmCamTf = FindDeepChild(playerRoot.transform, "ViewmodelCamera");
            if (vmCamTf != null)
            {
                Camera vmCam = vmCamTf.GetComponent<Camera>();
                if (vmCam != null)
                {
                    vmCam.fieldOfView = 68f;
                    vmCam.nearClipPlane = 0.01f;
                    EditorUtility.SetDirty(vmCam);
                }
            }

            if (cameraRig != null)
            {
                SerializedObject camSo = new SerializedObject(cameraRig);
                SetFloatProp(camSo, "viewmodelHipFov", 68f);
                SetFloatProp(camSo, "viewmodelAdsFov", 63f);
                SetFloatProp(camSo, "fovSmoothSpeed", 20f);
                camSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(cameraRig);
            }

            if (weaponRig != null)
            {
                SerializedObject rigSo = new SerializedObject(weaponRig);
                SetFloatProp(rigSo, "rifleEyeReliefZ", 0.265f);
                SetFloatProp(rigSo, "smgEyeReliefZ", 0.250f);
                SetFloatProp(rigSo, "pistolEyeReliefZ", 0.305f);
                SetFloatProp(rigSo, "lmgEyeReliefZ", 0.270f);
                SetFloatProp(rigSo, "sniperEyeReliefZ", 0.107f);
                SetFloatProp(rigSo, "opticReticleQuadScale", 0.50f);
                rigSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(weaponRig);
            }

            Transform weaponPivot = weaponRig != null && weaponRig.WeaponPivot != null
                ? weaponRig.WeaponPivot
                : FindDeepChild(playerRoot.transform, "WeaponProceduralPivot");

            var boundInstances = new Dictionary<WeaponId, GameObject>();

            if (weaponPivot != null)
            {
                if (weaponDataAssets.TryGetValue(WeaponId.M1911, out WeaponDataSO starterData) && starterData != null)
                {
                    weaponPivot.localPosition = starterData.HipLocalOffset;
                }

                // Remove old VM_*_Instance children cleanly when editing prefab contents or non-prefab scene object
                if (isPrefabContents || !PrefabUtility.IsPartOfPrefabInstance(playerRoot))
                {
                    for (int i = 0; i < ArsenalSpecs.Length; i++)
                    {
                        WeaponSpec spec = ArsenalSpecs[i];
                        Transform existingChild = weaponPivot.Find(spec.InstanceName);
                        if (existingChild != null)
                        {
                            UnityEngine.Object.DestroyImmediate(existingChild.gameObject);
                        }

                        if (!vmPrefabs.TryGetValue(spec.Id, out GameObject vmPrefab) || vmPrefab == null)
                        {
                            continue;
                        }

                        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(vmPrefab, weaponPivot);
                        inst.name = spec.InstanceName;
                        inst.transform.localPosition = Vector3.zero;
                        inst.transform.localRotation = Quaternion.identity;
                        inst.transform.localScale = Vector3.one;
                        TacOpsLayers.SetLayerRecursively(inst, TacOpsLayers.Viewmodel);
                        inst.SetActive(spec.Id == WeaponId.M1911);
                        boundInstances[spec.Id] = inst;
                    }
                }
                else
                {
                    for (int i = 0; i < ArsenalSpecs.Length; i++)
                    {
                        WeaponSpec spec = ArsenalSpecs[i];
                        Transform existingChild = weaponPivot.Find(spec.InstanceName);
                        if (existingChild != null)
                        {
                            boundInstances[spec.Id] = existingChild.gameObject;
                        }
                    }
                }
            }

            if (weaponController != null)
            {
                SerializedObject wcSo = new SerializedObject(weaponController);
                int dataWired = 0;
                int vmWired = 0;

                for (int i = 0; i < ArsenalSpecs.Length; i++)
                {
                    WeaponSpec spec = ArsenalSpecs[i];
                    if (weaponDataAssets.TryGetValue(spec.Id, out WeaponDataSO data) && data != null)
                    {
                        SerializedProperty dataProp = wcSo.FindProperty(spec.DataFieldName);
                        if (dataProp != null)
                        {
                            dataProp.objectReferenceValue = data;
                            dataWired++;
                        }
                    }

                    if (boundInstances.TryGetValue(spec.Id, out GameObject inst) && inst != null)
                    {
                        SerializedProperty instProp = wcSo.FindProperty(spec.InstanceFieldName);
                        if (instProp != null)
                        {
                            instProp.objectReferenceValue = inst;
                            vmWired++;
                        }
                    }
                }

                wcSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(weaponController);
                sb.AppendLine($"    Player '{playerRoot.name}': {dataWired}/8 WeaponDataSO + {vmWired}/8 VM instances bound");
            }
        }

        // =====================================================================
        // 7. Per-Scene Wiring (BreachHouse.unity & Killhouse_Main.unity)
        // =====================================================================

        private static void WireSingleScene(
            string scenePath,
            Dictionary<WeaponId, WeaponDataSO> weaponDataAssets,
            Dictionary<WeaponId, GameObject> vmPrefabs,
            StringBuilder sb)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            sb.AppendLine($"  --- Wiring Scene: {scene.name} ({scenePath}) ---");

            // Re-acquire fresh references after scene load
            TacOpsUiAssetsSO uiAssets = AssetDatabase.LoadAssetAtPath<TacOpsUiAssetsSO>(TacOpsUiAssetsSO.DefaultAssetPath)
                ?? TacOpsUiAssembler.EnsureUiAssetsSO();

            // A. Sync Player instance (revert any stale prefab overrides so updated TacOps_Player.prefab flows cleanly)
            TacOpsWeaponController wc = UnityEngine.Object.FindAnyObjectByType<TacOpsWeaponController>(FindObjectsInactive.Include);
            Camera uiCamera = null;
            if (wc != null)
            {
                GameObject playerRoot = wc.gameObject;
                if (PrefabUtility.IsPartOfPrefabInstance(playerRoot))
                {
                    RevertArsenalOverridesOnPrefabInstance(playerRoot);
                    int foundVms = 0;
                    Transform pivot = FindDeepChild(playerRoot.transform, "WeaponProceduralPivot");
                    if (pivot != null)
                    {
                        for (int i = 0; i < ArsenalSpecs.Length; i++)
                        {
                            if (pivot.Find(ArsenalSpecs[i].InstanceName) != null)
                            {
                                foundVms++;
                            }
                        }
                    }
                    sb.AppendLine($"    Prefab instance TacOps_Player synced ({foundVms}/8 VM instances active under WeaponProceduralPivot)");
                }
                else
                {
                    WirePlayerHierarchyInPlace(playerRoot, weaponDataAssets, vmPrefabs, isPrefabContents: false, sb);
                }

                Transform uiCamTf = FindDeepChild(playerRoot.transform, "UICamera");
                if (uiCamTf != null)
                {
                    uiCamera = uiCamTf.GetComponent<Camera>();
                }
            }

            if (uiCamera == null)
            {
                Camera[] allCams = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include);
                for (int i = 0; i < allCams.Length; i++)
                {
                    if (allCams[i] != null && string.Equals(allCams[i].name, "UICamera", StringComparison.Ordinal))
                    {
                        uiCamera = allCams[i];
                        break;
                    }
                }
            }

            // B. Upgrade TacOpsVfxManager serialized high-velocity tracer default (560 m/s baseline)
            TacOpsVfxManager vfxMgr = UnityEngine.Object.FindAnyObjectByType<TacOpsVfxManager>(FindObjectsInactive.Include);
            if (vfxMgr != null)
            {
                SerializedObject vfxSo = new SerializedObject(vfxMgr);
                SetFloatProp(vfxSo, "tracerSpeed", 560f);
                vfxSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(vfxMgr);
                sb.AppendLine("    TacOpsVfxManager tracerSpeed updated to 560 m/s");
            }

            // C. Rebuild TacOps_UI_Root so Title Weapon Mode toggle, Pause Weapon Mode toggle,
            //    Categorized 8-Gun Armory Shop, and 8-Chip HUD Slot Strip are baked into the scene
            GameObject[] rootObjs = scene.GetRootGameObjects();
            for (int i = 0; i < rootObjs.Length; i++)
            {
                if (rootObjs[i] != null && string.Equals(rootObjs[i].name, "TacOps_UI_Root", StringComparison.Ordinal))
                {
                    UnityEngine.Object.DestroyImmediate(rootObjs[i]);
                }
            }

            if (uiAssets != null)
            {
                TacOpsUiAssembler.BuildResult uiResult = TacOpsUiAssembler.BuildCompleteUi(
                    uiAssets,
                    uiCamera,
                    parent: null,
                    ensureEventSystem: true);

                if (uiResult.HudCanvas != null)
                {
                    TacOpsWorldDamagePopup damagePopup = uiResult.HudCanvas.GetComponent<TacOpsWorldDamagePopup>();
                    if (damagePopup == null)
                    {
                        damagePopup = uiResult.HudCanvas.gameObject.AddComponent<TacOpsWorldDamagePopup>();
                    }
                    damagePopup.Configure(uiResult.HudCanvas, uiAssets);
                    EditorUtility.SetDirty(damagePopup);
                }

                sb.AppendLine($"    TacOps_UI_Root rebuilt cleanly (UICamera={(uiCamera != null ? uiCamera.name : "OverlayFallback")})");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, scenePath);
            sb.AppendLine($"    Scene saved: {saved}");
        }

        private static void RevertArsenalOverridesOnPrefabInstance(GameObject playerRoot)
        {
            TacOpsWeaponController wc = playerRoot.GetComponentInChildren<TacOpsWeaponController>(true);
            if (wc != null)
            {
                SerializedObject wcSo = new SerializedObject(wc);
                for (int i = 0; i < ArsenalSpecs.Length; i++)
                {
                    RevertPropIfOverridden(wcSo, ArsenalSpecs[i].DataFieldName);
                    RevertPropIfOverridden(wcSo, ArsenalSpecs[i].InstanceFieldName);
                }
                wcSo.ApplyModifiedPropertiesWithoutUndo();
            }

            TacOpsCameraRig camRig = playerRoot.GetComponentInChildren<TacOpsCameraRig>(true);
            if (camRig != null)
            {
                SerializedObject camSo = new SerializedObject(camRig);
                RevertPropIfOverridden(camSo, "viewmodelHipFov");
                RevertPropIfOverridden(camSo, "viewmodelAdsFov");
                RevertPropIfOverridden(camSo, "fovSmoothSpeed");
                camSo.ApplyModifiedPropertiesWithoutUndo();
            }

            ProceduralWeaponRig rig = playerRoot.GetComponentInChildren<ProceduralWeaponRig>(true);
            if (rig != null)
            {
                SerializedObject rigSo = new SerializedObject(rig);
                RevertPropIfOverridden(rigSo, "rifleEyeReliefZ");
                RevertPropIfOverridden(rigSo, "smgEyeReliefZ");
                RevertPropIfOverridden(rigSo, "pistolEyeReliefZ");
                RevertPropIfOverridden(rigSo, "lmgEyeReliefZ");
                RevertPropIfOverridden(rigSo, "sniperEyeReliefZ");
                RevertPropIfOverridden(rigSo, "opticReticleQuadScale");
                rigSo.ApplyModifiedPropertiesWithoutUndo();
            }

            Transform vmCamTf = FindDeepChild(playerRoot.transform, "ViewmodelCamera");
            if (vmCamTf != null)
            {
                Camera vmCam = vmCamTf.GetComponent<Camera>();
                if (vmCam != null)
                {
                    SerializedObject camObj = new SerializedObject(vmCam);
                    RevertPropIfOverridden(camObj, "field of view");
                    RevertPropIfOverridden(camObj, "near clip plane");
                    camObj.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        private static void RevertPropIfOverridden(SerializedObject so, string propName)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null && prop.prefabOverride)
            {
                PrefabUtility.RevertPropertyOverride(prop, InteractionMode.AutomatedAction);
            }
        }

        private static void SetFloatProp(SerializedObject so, string propName, float value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null && prop.propertyType == SerializedPropertyType.Float)
            {
                prop.floatValue = value;
            }
        }

        private static Transform FindDeepChild(Transform root, string exactName)
        {
            if (root == null) return null;
            if (string.Equals(root.name, exactName, StringComparison.Ordinal)) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeepChild(root.GetChild(i), exactName);
                if (found != null) return found;
            }
            return null;
        }

        private static void EnsureFolderPath(string assetFolderPath)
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
    }
}
