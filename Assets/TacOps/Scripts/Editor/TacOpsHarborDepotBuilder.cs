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
    /// Shared container paint variants for the arc-length-UV <c>HD_CargoContainer_Weathered.fbx</c> model.
    /// </summary>
    public enum HarborContainerVariant
    {
        Navy,
        Olive,
        OxideRed,
        Tan
    }

    /// <summary>
    /// Shared URP 17.6 material, texture-importer, FBX-remap, decal, ceiling-fixture,
    /// guard-tower, Hesco-barrier, exterior-skyline, and EditorBuildSettings utility used across
    /// <see cref="TacOpsHarborDepotBuilder"/>, <see cref="TacOpsBreachHouseBuilder"/>, and
    /// <see cref="TacOpsSceneBuilder"/>.
    /// </summary>
    public static class HarborDepotMaterialLibrary
    {
        public const string ModelsFolder = "Assets/TacOps/Models/HarborDepot";
        public const string TexturesFolder = "Assets/TacOps/Textures/HarborDepot";
        public const string MaterialsFolder = "Assets/TacOps/Materials/HarborDepot";
        public const string DecalsMaterialsFolder = "Assets/TacOps/Materials/HarborDepot/Decals";
        public const string ManifestPath = "Assets/TacOps/Models/HarborDepot/harbor_kit_manifest.json";

        public const float DefaultCameraFarClip = 720f;
        public const float HighBayHeightMeters = 0.564f;
        public const float HighBayEmitOffsetY = 0.015f;
        public const float HescoExactVaultHeight = 1.15f;
        public const float ContainerHeightMeters = 2.592f;
        public const float GuardTowerDeckY = 4.00f;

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

        public static bool HasManifest()
        {
            return File.Exists(Path.GetFullPath(ManifestPath));
        }

        /// <summary>
        /// Configures all 1K PBR &amp; RGBA decal texture importers under <see cref="TexturesFolder"/>,
        /// creates/updates all URP Lit + Decal materials under <see cref="MaterialsFolder"/>,
        /// and remaps embedded material slots on all 14 <c>HD_*.fbx</c> models.
        /// </summary>
        public static bool EnsureMaterialsAndRemapModels(
            out Dictionary<string, Material> hdMaterials,
            out Dictionary<string, Material> decalMaterials,
            out int texturesConfigured,
            out int materialsBuilt,
            out int modelsRemapped)
        {
            hdMaterials = new Dictionary<string, Material>(StringComparer.Ordinal);
            decalMaterials = new Dictionary<string, Material>(StringComparer.Ordinal);
            texturesConfigured = 0;
            materialsBuilt = 0;
            modelsRemapped = 0;

            if (!HasManifest())
            {
                return false;
            }

            EnsureFolder("Assets/TacOps/Materials");
            EnsureFolder(MaterialsFolder);
            EnsureFolder(DecalsMaterialsFolder);

            texturesConfigured = ConfigureTextures();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Dictionary<string, object> manifest = LoadJsonObject(ManifestPath);
            var matsDict = GetDict(manifest, "materials");
            if (matsDict != null)
            {
                foreach (var kvp in matsDict)
                {
                    string matName = kvp.Key;
                    var spec = kvp.Value as Dictionary<string, object>;
                    if (spec == null) continue;

                    string shaderName = GetString(spec, "shader", "Universal Render Pipeline/Lit");
                    Material mat = LoadOrCreateMaterial($"{MaterialsFolder}/{matName}.mat", shaderName);

                    var textures = GetDict(spec, "textures");
                    Texture2D albedo = LoadTex(GetString(textures, "albedo"));
                    Texture2D normal = LoadTex(GetString(textures, "normal"));
                    Texture2D metalSmooth = LoadTex(GetString(textures, "metallic_smoothness"));
                    Texture2D ao = LoadTex(GetString(textures, "ao"));
                    Texture2D emissionTex = LoadTex(GetString(textures, "emission"));

                    Color baseColor = ParseHex(GetString(spec, "base_color_hex", "#FFFFFF"), Color.white);
                    float metallic = GetFloat(spec, "metallic", metalSmooth != null ? 1f : 0f);
                    float smoothness = GetFloat(spec, "smoothness", metalSmooth != null ? 1f : 0.4f);
                    float normalScale = GetFloat(spec, "normal_scale", 1f);
                    float occStrength = GetFloat(spec, "occlusion_strength", 0.80f);

                    // Physically energy-conserving golden-afternoon PBR tints (<= 1.0) so sunlit faces stay crisp
                    // while 3-bounce GPU baked GI and cool-azure skybox SH fill shadows naturally.
                    if (string.Equals(matName, "Mat_HD_DarkSteel", StringComparison.Ordinal))
                    {
                        baseColor = new Color(0.96f, 0.98f, 1.00f, 1f);
                        occStrength = 0.70f;
                    }
                    else if (string.Equals(matName, "Mat_HD_SlateSteel", StringComparison.Ordinal))
                    {
                        baseColor = new Color(0.96f, 0.98f, 1.00f, 1f);
                        occStrength = 0.72f;
                    }
                    else if (string.Equals(matName, "Mat_HD_TireRubber", StringComparison.Ordinal))
                    {
                        baseColor = new Color(0.94f, 0.95f, 0.97f, 1f);
                        occStrength = 0.72f;
                    }
                    else if (string.Equals(matName, "Mat_HD_Concrete", StringComparison.Ordinal))
                    {
                        baseColor = new Color(0.94f, 0.95f, 0.96f, 1f);
                        smoothness = 0.72f;
                        occStrength = 0.74f;
                    }
                    else if (string.Equals(matName, "Mat_HD_OlivePaint", StringComparison.Ordinal))
                    {
                        baseColor = new Color(0.96f, 0.97f, 0.94f, 1f);
                        occStrength = 0.74f;
                    }
                    else if (string.Equals(matName, "Mat_HD_Container_Navy", StringComparison.Ordinal) ||
                             string.Equals(matName, "Mat_HD_Container_Olive", StringComparison.Ordinal) ||
                             string.Equals(matName, "Mat_HD_Container_OxideRed", StringComparison.Ordinal))
                    {
                        baseColor = new Color(0.96f, 0.96f, 0.96f, 1f);
                        occStrength = 0.74f;
                    }
                    else if (string.Equals(matName, "Mat_HD_Container_Tan", StringComparison.Ordinal))
                    {
                        baseColor = new Color(0.92f, 0.91f, 0.89f, 1f);
                        occStrength = 0.74f;
                    }
                    else if (string.Equals(matName, "Mat_HD_HescoFabric", StringComparison.Ordinal))
                    {
                        baseColor = new Color(0.90f, 0.89f, 0.86f, 1f);
                        occStrength = 0.76f;
                    }
                    else if (string.Equals(matName, "Mat_HD_SteelGrating", StringComparison.Ordinal))
                    {
                        baseColor = new Color(0.96f, 0.98f, 1.00f, 1f);
                        occStrength = 0.70f;
                    }
                    else if (string.Equals(matName, "Mat_HD_MountainRidge", StringComparison.Ordinal))
                    {
                        // Rayleigh blue-slate coastal horizon integration (<= 1.0, matte, unshadowed distant ridge)
                        baseColor = new Color(0.76f, 0.84f, 0.96f, 1f);
                        smoothness = 0.14f;
                        normalScale = 1.35f;
                        occStrength = 0.55f;
                    }
                    else if (string.Equals(matName, "Mat_HD_OffWhite", StringComparison.Ordinal))
                    {
                        baseColor = new Color(0.88f, 0.88f, 0.86f, 1f);
                        occStrength = 0.74f;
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
                        metalSmooth,
                        ao,
                        baseColor,
                        metallic,
                        smoothness,
                        normalScale,
                        occStrength,
                        Vector2.one);

                    if (string.Equals(matName, "Mat_HD_MountainRidge", StringComparison.Ordinal))
                    {
                        if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
                        mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                        if (mat.HasProperty("_ReceiveShadows")) mat.SetFloat("_ReceiveShadows", 0f);
                        mat.EnableKeyword("_RECEIVE_SHADOWS_OFF");
                    }

                    if (emissionTex != null || spec.ContainsKey("emission_strength"))
                    {
                        float strength = GetFloat(spec, "emission_strength", 1.5f);
                        // Gentle HDR glow calibrated for URP ACES + Bloom (threshold 1.32) — never washes out indoor rooms
                        if (string.Equals(matName, "Mat_HD_LightEmissive", StringComparison.Ordinal))
                        {
                            strength = 2.65f;
                        }
                        else if (string.Equals(matName, "Mat_HD_AmberBeacon", StringComparison.Ordinal))
                        {
                            strength = 2.25f;
                        }
                        else if (string.Equals(matName, "Mat_HD_RedTailLight", StringComparison.Ordinal))
                        {
                            strength = 1.85f;
                        }
                        else if (string.Equals(matName, "Mat_HD_ControlPanel", StringComparison.Ordinal))
                        {
                            strength = 1.05f;
                        }

                        Color emRgb = GetColor3(spec, "emission_color_rgb", new Color(1.0f, 0.955f, 0.865f, 1f));
                        mat.SetTexture(EmissionMapId, emissionTex);
                        mat.SetColor(EmissionColorId, new Color(emRgb.r * strength, emRgb.g * strength, emRgb.b * strength, 1f));
                        mat.EnableKeyword("_EMISSION");
                        mat.globalIlluminationFlags = string.Equals(matName, "Mat_HD_LightEmissive", StringComparison.Ordinal)
                            ? MaterialGlobalIlluminationFlags.BakedEmissive
                            : MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    }
                    else
                    {
                        mat.SetTexture(EmissionMapId, null);
                        mat.SetColor(EmissionColorId, Color.black);
                        mat.DisableKeyword("_EMISSION");
                    }

                    EditorUtility.SetDirty(mat);
                    hdMaterials[matName] = mat;
                    materialsBuilt++;
                }
            }

            // Build supplemental tiled architectural, ground-lane, quay-apron & harbor-water materials
            materialsBuilt += BuildSupplementalMaterials(hdMaterials);

            // Build URP Decal materials for the 4 RGBA ground weathering overlays
            var decalsDict = GetDict(manifest, "decals");
            if (decalsDict != null)
            {
                Shader decalShader = ResolveDecalShader();
                foreach (var kvp in decalsDict)
                {
                    string decalName = kvp.Key;
                    var spec = kvp.Value as Dictionary<string, object>;
                    if (spec == null) continue;

                    Texture2D tex = LoadTex(GetString(spec, "path"));
                    string matPath = $"{DecalsMaterialsFolder}/Mat_HD_{decalName}.mat";
                    Material dMat = LoadOrCreateMaterial(matPath, decalShader);

                    if (dMat.HasProperty("Base_Map")) dMat.SetTexture("Base_Map", tex);
                    if (dMat.HasProperty("_BaseMap")) dMat.SetTexture("_BaseMap", tex);
                    dMat.mainTexture = tex;
                    if (dMat.HasProperty("Normal_Blend")) dMat.SetFloat("Normal_Blend", 0.0f);

                    EditorUtility.SetDirty(dMat);
                    decalMaterials[decalName] = dMat;
                    materialsBuilt++;
                }
            }

            AssetDatabase.SaveAssets();

            // Remap all 14 HD_*.fbx ModelImporter embedded material slots
            var assetsDict = GetDict(manifest, "assets");
            if (assetsDict != null)
            {
                foreach (var kvp in assetsDict)
                {
                    var spec = kvp.Value as Dictionary<string, object>;
                    if (spec == null) continue;

                    string fbxPath = GetString(spec, "fbx");
                    var slots = GetList(spec, "materials");
                    if (string.IsNullOrEmpty(fbxPath) || slots == null) continue;

                    ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                    if (importer == null) continue;

                    bool changed = false;
                    var existingMap = importer.GetExternalObjectMap();

                    for (int i = 0; i < slots.Count; i++)
                    {
                        string slotName = slots[i] as string;
                        if (string.IsNullOrEmpty(slotName) || !hdMaterials.TryGetValue(slotName, out Material mat) || mat == null)
                        {
                            continue;
                        }

                        var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), slotName);
                        if (!existingMap.TryGetValue(id, out UnityEngine.Object cur) || cur != mat)
                        {
                            importer.AddRemap(id, mat);
                            changed = true;
                        }
                    }

                    UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
                    if (subAssets != null)
                    {
                        for (int s = 0; s < subAssets.Length; s++)
                        {
                            Material embedded = subAssets[s] as Material;
                            if (embedded == null || string.IsNullOrEmpty(embedded.name)) continue;

                            Material target = ResolveMaterialByName(embedded.name, hdMaterials);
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
                        modelsRemapped++;
                    }
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return true;
        }

        public static Dictionary<string, Material> ReloadFreshMaterials()
        {
            var dict = new Dictionary<string, Material>(StringComparer.Ordinal);
            if (!AssetDatabase.IsValidFolder(MaterialsFolder)) return dict;

            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { MaterialsFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (path.IndexOf("/Decals/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m != null)
                {
                    dict[m.name] = m;
                }
            }
            return dict;
        }

        public static Dictionary<string, Material> ReloadFreshDecalMaterials()
        {
            var dict = new Dictionary<string, Material>(StringComparer.Ordinal);
            if (!AssetDatabase.IsValidFolder(DecalsMaterialsFolder)) return dict;

            string[] names =
            {
                "Decal_AsphaltCrack_01",
                "Decal_OilStain_01",
                "Decal_LaneStencil_01",
                "Decal_TireMarks_01"
            };
            for (int i = 0; i < names.Length; i++)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>($"{DecalsMaterialsFolder}/Mat_HD_{names[i]}.mat");
                if (m != null)
                {
                    dict[names[i]] = m;
                }
            }
            return dict;
        }

        public static int ConfigureTextures()
        {
            if (!AssetDatabase.IsValidFolder(TexturesFolder)) return 0;

            int updated = 0;
            string[] guids = AssetDatabase.FindAssets("t:Texture", new[] { TexturesFolder });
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

                    if (fileName.StartsWith("Decal_", StringComparison.OrdinalIgnoreCase))
                    {
                        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                        if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
                        if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
                        if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
                        if (importer.maxTextureSize != 1024) { importer.maxTextureSize = 1024; dirty = true; }
                    }
                    else if (fileName.IndexOf("_Normal", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (importer.textureType != TextureImporterType.NormalMap) { importer.textureType = TextureImporterType.NormalMap; dirty = true; }
                        if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                        if (importer.maxTextureSize != 1024) { importer.maxTextureSize = 1024; dirty = true; }
                    }
                    else if (fileName.IndexOf("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fileName.IndexOf("_AO", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                        if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                        if (importer.alphaIsTransparency) { importer.alphaIsTransparency = false; dirty = true; }
                        if (importer.maxTextureSize != 1024) { importer.maxTextureSize = 1024; dirty = true; }
                    }
                    else
                    {
                        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                        if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
                        if (importer.maxTextureSize != 1024) { importer.maxTextureSize = 1024; dirty = true; }
                    }

                    if (dirty)
                    {
                        importer.SaveAndReimport();
                        updated++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            return updated;
        }

        private static int BuildSupplementalMaterials(Dictionary<string, Material> hdMats)
        {
            int count = 0;
            Texture2D concAlb = LoadTex($"{TexturesFolder}/T_HD_Concrete_Albedo.png");
            Texture2D concNrm = LoadTex($"{TexturesFolder}/T_HD_Concrete_Normal.png");
            Texture2D concMs = LoadTex($"{TexturesFolder}/T_HD_Concrete_MetallicSmoothness.png");
            Texture2D concAo = LoadTex($"{TexturesFolder}/T_HD_Concrete_AO.png");

            Texture2D aspAlb = LoadTex("Assets/TacOps/Textures/Arena/T_AsphaltFloor_Albedo.png") ?? concAlb;
            Texture2D aspNrm = LoadTex("Assets/TacOps/Textures/Arena/T_AsphaltFloor_Normal.png") ?? concNrm;
            Texture2D aspMs = LoadTex("Assets/TacOps/Textures/Arena/T_AsphaltFloor_MetallicSmoothness.png") ?? concMs;
            Texture2D aspAo = LoadTex("Assets/TacOps/Textures/Arena/T_AsphaltFloor_AO.png") ?? concAo;

            // 1. Center North/South port concrete apron (36m x 41.25m flush slab, energy-conserving <= 1.0)
            Material portApron = LoadOrCreateMaterial($"{MaterialsFolder}/Mat_HD_PortAsphaltYard.mat", "Universal Render Pipeline/Lit");
            ConfigureUrpLit(portApron, concAlb, concNrm, concMs, concAo,
                new Color(0.90f, 0.91f, 0.93f, 1f), 1f, 0.68f, 0.95f, 0.72f, new Vector2(12f, 14f));
            EditorUtility.SetDirty(portApron);
            hdMats["Mat_HD_PortAsphaltYard"] = portApron;
            count++;

            // 2. Center Warehouse interior finished concrete (36m x 30m flush slab)
            Material whFloor = LoadOrCreateMaterial($"{MaterialsFolder}/Mat_HD_WarehouseFloor.mat", "Universal Render Pipeline/Lit");
            ConfigureUrpLit(whFloor, concAlb, concNrm, concMs, concAo,
                new Color(0.94f, 0.94f, 0.92f, 1f), 1f, 0.78f, 0.78f, 0.68f, new Vector2(12f, 10f));
            EditorUtility.SetDirty(whFloor);
            hdMats["Mat_HD_WarehouseFloor"] = whFloor;
            count++;

            // 3. West Motor Pool weathered dark convoy asphalt lane (38.25m x 112.5m flush slab)
            Material motorLane = LoadOrCreateMaterial($"{MaterialsFolder}/Mat_HD_MotorPoolLane.mat", "Universal Render Pipeline/Lit");
            Color motorTint = aspAlb != concAlb ? new Color(0.98f, 0.99f, 1.00f, 1f) : new Color(0.84f, 0.86f, 0.89f, 1f);
            ConfigureUrpLit(motorLane, aspAlb, aspNrm, aspMs, aspAo,
                motorTint, 1f, 0.62f, 0.96f, 0.72f, new Vector2(10f, 28f));
            EditorUtility.SetDirty(motorLane);
            hdMats["Mat_HD_MotorPoolLane"] = motorLane;
            count++;

            // 4. East Container Yard warm port concrete pad (38.25m x 112.5m flush slab)
            Material contPad = LoadOrCreateMaterial($"{MaterialsFolder}/Mat_HD_ContainerPad.mat", "Universal Render Pipeline/Lit");
            ConfigureUrpLit(contPad, concAlb, concNrm, concMs, concAo,
                new Color(0.92f, 0.90f, 0.86f, 1f), 1f, 0.64f, 1.02f, 0.72f, new Vector2(13f, 38f));
            EditorUtility.SetDirty(contPad);
            hdMats["Mat_HD_ContainerPad"] = contPad;
            count++;

            // 5. HarborDepot 8m x 3.6m blast perimeter wall (crisp non-stretched concrete tiling)
            Material perimWall = LoadOrCreateMaterial($"{MaterialsFolder}/Mat_HD_PerimeterWall.mat", "Universal Render Pipeline/Lit");
            ConfigureUrpLit(perimWall, concAlb, concNrm, concMs, concAo,
                new Color(0.92f, 0.92f, 0.91f, 1f), 1f, 0.62f, 1.05f, 0.74f, new Vector2(2.6f, 1.2f));
            EditorUtility.SetDirty(perimWall);
            hdMats["Mat_HD_PerimeterWall"] = perimWall;
            count++;

            // 6. Exterior distant quay apron skirt (non-NavMesh grounding under skyline blocks & cranes)
            Material extApron = LoadOrCreateMaterial($"{MaterialsFolder}/Mat_HD_ExteriorApron.mat", "Universal Render Pipeline/Lit");
            ConfigureUrpLit(extApron, concAlb, concNrm, concMs, concAo,
                new Color(0.86f, 0.88f, 0.90f, 1f), 1f, 0.54f, 0.72f, 0.68f, new Vector2(78f, 54f));
            EditorUtility.SetDirty(extApron);
            hdMats["Mat_HD_ExteriorApron"] = extApron;
            count++;

            // 7. Distant calm coastal harbor bay water plane (+Z sea channel opening)
            Material waterMat = LoadOrCreateMaterial($"{MaterialsFolder}/Mat_HD_HarborWater.mat", "Universal Render Pipeline/Lit");
            ConfigureUrpLit(waterMat, null, concNrm, null, null,
                ParseHex("#2D5066", new Color(0.176f, 0.314f, 0.400f, 1f)), 0.08f, 0.76f, 0.14f, 0.0f, new Vector2(46f, 28f));
            EditorUtility.SetDirty(waterMat);
            hdMats["Mat_HD_HarborWater"] = waterMat;
            count++;

            // 8. Closed port rolling gate corrugated steel (uses navy container normal for realistic ribs)
            Texture2D cNrm = LoadTex($"{TexturesFolder}/T_HD_Container_Normal.png") ?? concNrm;
            Texture2D slateAlb = LoadTex($"{TexturesFolder}/T_HD_SlateSteel_Albedo.png");
            Texture2D slateMs = LoadTex($"{TexturesFolder}/T_HD_SlateSteel_MetallicSmoothness.png");
            Material gateMat = LoadOrCreateMaterial($"{MaterialsFolder}/Mat_HD_DockGateSteel.mat", "Universal Render Pipeline/Lit");
            ConfigureUrpLit(gateMat, slateAlb, cNrm, slateMs, null,
                new Color(0.94f, 0.96f, 0.99f, 1f), 1f, 0.70f, 0.92f, 0.68f, new Vector2(3.0f, 1.2f));
            EditorUtility.SetDirty(gateMat);
            hdMats["Mat_HD_DockGateSteel"] = gateMat;
            count++;

            // 9. Container door data-plate placard material with U un-mirrored (scale=-1, offset=+1)
            //    Fixes horizontally reversed stencil text on HD_CargoContainer_Weathered.fbx while
            //    leaving HD_GeneratorUnit.fbx's Mat_HD_ControlPanel untouched (already left-to-right).
            Material placardMat = EnsureContainerPlacardMaterial();
            if (placardMat != null)
            {
                hdMats["Mat_HD_ContainerPlacard"] = placardMat;
                count++;
            }

            return count;
        }

        public static Material EnsureContainerPlacardMaterial()
        {
            Texture2D cpAlb = LoadTex($"{TexturesFolder}/T_HD_ControlPanel_Albedo.png");
            Texture2D cpNrm = LoadTex($"{TexturesFolder}/T_HD_ControlPanel_Normal.png");
            Texture2D cpMs = LoadTex($"{TexturesFolder}/T_HD_ControlPanel_MetallicSmoothness.png");
            Texture2D cpAo = LoadTex($"{TexturesFolder}/T_HD_ControlPanel_AO.png");

            Material placardMat = LoadOrCreateMaterial($"{MaterialsFolder}/Mat_HD_ContainerPlacard.mat", "Universal Render Pipeline/Lit");
            Vector2 flipScale = new Vector2(-1f, 1f);
            Vector2 flipOffset = new Vector2(1f, 0f);
            ConfigureUrpLit(placardMat, cpAlb, cpNrm, cpMs, cpAo,
                Color.white, 1f, 0.72f, 0.18f, 0.70f, flipScale);

            placardMat.SetTextureScale(BaseMapId, flipScale);
            placardMat.SetTextureOffset(BaseMapId, flipOffset);
            if (placardMat.HasProperty("_MainTex"))
            {
                placardMat.SetTextureScale("_MainTex", flipScale);
                placardMat.SetTextureOffset("_MainTex", flipOffset);
            }
            if (cpNrm != null)
            {
                placardMat.SetTextureScale(BumpMapId, flipScale);
                placardMat.SetTextureOffset(BumpMapId, flipOffset);
            }
            if (cpMs != null)
            {
                placardMat.SetTextureScale(MetallicGlossMapId, flipScale);
                placardMat.SetTextureOffset(MetallicGlossMapId, flipOffset);
            }
            if (cpAo != null)
            {
                placardMat.SetTextureScale(OcclusionMapId, flipScale);
                placardMat.SetTextureOffset(OcclusionMapId, flipOffset);
            }
            placardMat.SetTexture(EmissionMapId, null);
            placardMat.SetColor(EmissionColorId, Color.black);
            placardMat.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(placardMat);
            return placardMat;
        }

        public static GameObject LoadHdFbx(string assetBaseName)
        {
            string path = $"{ModelsFolder}/{assetBaseName}.fbx";
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null)
            {
                throw new InvalidOperationException($"Missing HarborDepot FBX asset: {path}");
            }
            return go;
        }

        public static GameObject TryLoadHdFbx(string assetBaseName)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsFolder}/{assetBaseName}.fbx");
        }

        public static string GetContainerMaterialName(HarborContainerVariant variant)
        {
            switch (variant)
            {
                case HarborContainerVariant.Olive: return "Mat_HD_Container_Olive";
                case HarborContainerVariant.OxideRed: return "Mat_HD_Container_OxideRed";
                case HarborContainerVariant.Tan: return "Mat_HD_Container_Tan";
                default: return "Mat_HD_Container_Navy";
            }
        }

        public static GameObject PlaceHdContainer(
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            HarborContainerVariant variant,
            Dictionary<string, Material> hdMats,
            bool addCollider = true,
            int layer = TacOpsLayers.Environment)
        {
            GameObject fbx = LoadHdFbx("HD_CargoContainer_Weathered");
            GameObject go = InstantiateHdBase(fbx, name, parent, pos, yawDeg, hdMats, layer);

            string targetMatName = GetContainerMaterialName(variant);
            if (variant != HarborContainerVariant.Navy &&
                hdMats.TryGetValue(targetMatName, out Material variantMat) &&
                variantMat != null)
            {
                SwapMaterialByName(go, "Mat_HD_Container_Navy", variantMat);
            }

            // Apply U-unmirrored placard material so ISO container door markings read left-to-right cleanly.
            Material placardMat = null;
            if (hdMats != null)
            {
                hdMats.TryGetValue("Mat_HD_ContainerPlacard", out placardMat);
            }
            if (placardMat == null)
            {
                placardMat = EnsureContainerPlacardMaterial();
                if (hdMats != null && placardMat != null)
                {
                    hdMats["Mat_HD_ContainerPlacard"] = placardMat;
                }
            }
            if (placardMat != null)
            {
                SwapMaterialByName(go, "Mat_HD_ControlPanel", placardMat);
            }

            if (addCollider)
            {
                AddSnugBoxColliderChild(go, "Col_Container", new Vector3(0f, 1.295f, 0f), new Vector3(6.06f, 2.59f, 2.44f), layer);
            }
            return go;
        }

        public static GameObject PlaceHdTacticalTruck(
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            Dictionary<string, Material> hdMats)
        {
            GameObject fbx = LoadHdFbx("HD_TacticalTruck");
            GameObject go = InstantiateHdBase(fbx, name, parent, pos, yawDeg, hdMats, TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Cab", new Vector3(0f, 1.42f, 2.02f), new Vector3(2.30f, 2.68f, 2.38f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Flatbed", new Vector3(0f, 1.18f, -1.25f), new Vector3(2.44f, 2.28f, 4.02f), TacOpsLayers.Environment);
            return go;
        }

        public static GameObject PlaceHdForklift(
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            Dictionary<string, Material> hdMats)
        {
            GameObject fbx = LoadHdFbx("HD_Forklift");
            GameObject go = InstantiateHdBase(fbx, name, parent, pos, yawDeg, hdMats, TacOpsLayers.Environment);
            TacOpsPropCollisions.Forklift(go);
            return go;
        }

        /// <summary>
        /// Places a 3-cell military gabion blast barrier with an exact <c>1.15m</c> flat-top BoxCollider
        /// on Layer 10 (<see cref="TacOpsLayers.Environment"/>) for smooth Vault/Mantle traversal.
        /// </summary>
        public static GameObject PlaceHdHescoBarrier(
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            Dictionary<string, Material> hdMats)
        {
            GameObject fbx = LoadHdFbx("HD_HescoBarrier");
            GameObject go = InstantiateHdBase(fbx, name, parent, pos, yawDeg, hdMats, TacOpsLayers.Environment);
            AddSnugBoxColliderChild(
                go,
                "Col_Barrier",
                new Vector3(0f, HescoExactVaultHeight * 0.5f, 0f),
                new Vector3(4.00f, HescoExactVaultHeight, 1.10f),
                TacOpsLayers.Environment);
            return go;
        }

        public static GameObject PlaceHdGeneratorUnit(
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            Dictionary<string, Material> hdMats)
        {
            GameObject fbx = LoadHdFbx("HD_GeneratorUnit");
            GameObject go = InstantiateHdBase(fbx, name, parent, pos, yawDeg, hdMats, TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Generator", new Vector3(0f, 0.78f, 0f), new Vector3(2.80f, 1.56f, 1.25f), TacOpsLayers.Environment);
            return go;
        }

        public static GameObject PlaceHdCableSpoolStack(
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            Dictionary<string, Material> hdMats)
        {
            GameObject fbx = LoadHdFbx("HD_CableSpool_Stack");
            GameObject go = InstantiateHdBase(fbx, name, parent, pos, yawDeg, hdMats, TacOpsLayers.Environment);
            TacOpsPropCollisions.CableReels(go);
            return go;
        }

        public static GameObject PlaceHdCeilingTruss(
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            Dictionary<string, Material> hdMats,
            bool castShadows = true)
        {
            GameObject fbx = LoadHdFbx("HD_CeilingTruss_8m");
            GameObject go = InstantiateHdBase(fbx, name, parent, pos, yawDeg, hdMats, TacOpsLayers.Default);
            if (!castShadows) SetShadowCasting(go, ShadowCastingMode.Off);
            return go;
        }

        public static GameObject PlaceHdVentDuct(
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            Dictionary<string, Material> hdMats)
        {
            GameObject fbx = LoadHdFbx("HD_VentDuct_8m");
            GameObject go = InstantiateHdBase(fbx, name, parent, pos, yawDeg, hdMats, TacOpsLayers.Default);
            SetShadowCasting(go, ShadowCastingMode.Off);
            return go;
        }

        /// <summary>
        /// Hangs an <c>HD_HighBayLight</c> so its <c>Socket_CeilingMount</c> sits flush against <paramref name="ceilingY"/>,
        /// and optionally creates a non-shadow practical <see cref="Light"/> directly beneath <c>Socket_LightEmit</c>.
        /// </summary>
        public static GameObject PlaceHdHighBayLight(
            string name,
            Transform fixtureParent,
            Transform lightParent,
            float worldX,
            float ceilingY,
            float worldZ,
            float yawDeg,
            Dictionary<string, Material> hdMats,
            bool addPracticalLight = false,
            Color lightColor = default,
            float lightIntensity = 13.0f,
            float lightRange = 14.0f,
            float emitDropY = 0.24f,
            bool castSoftShadows = false)
        {
            GameObject fbx = LoadHdFbx("HD_HighBayLight");
            Vector3 fixturePos = new Vector3(worldX, ceilingY - HighBayHeightMeters, worldZ);
            GameObject go = InstantiateHdBase(fbx, name, fixtureParent, fixturePos, yawDeg, hdMats, TacOpsLayers.Default);
            SetShadowCasting(go, ShadowCastingMode.Off);

            if (addPracticalLight && lightParent != null)
            {
                Transform emitSocket = FindDeepChild(go.transform, "Socket_LightEmit");
                Vector3 lightPos = emitSocket != null
                    ? emitSocket.position - new Vector3(0f, emitDropY, 0f)
                    : fixturePos + new Vector3(0f, HighBayEmitOffsetY - emitDropY, 0f);

                GameObject lGo = new GameObject($"Pool_{name}");
                lGo.transform.SetParent(lightParent, false);
                lGo.transform.position = lightPos;
                Light l = lGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.lightmapBakeType = LightmapBakeType.Baked;
                l.color = lightColor.a > 0.01f ? lightColor : new Color(1.0f, 0.949f, 0.867f, 1f);
                l.intensity = lightIntensity;
                l.bounceIntensity = 2.05f;
                l.range = lightRange;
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

            return go;
        }

        /// <summary>
        /// Places a walkable <c>HD_GuardTower</c> (<c>Y = 4.00m</c> grating deck) with all 11 snug manifest colliders
        /// PLUS a smooth <c>32.0 deg</c> industrial steel staircase extending along local <c>+Z</c>
        /// (<c>z = +1.84m</c> at <c>Y = 4.00m</c> down to <c>z = +8.24m</c> at <c>Y = 0.00m</c>) and a bidirectional
        /// <see cref="NavMeshLink"/> for guaranteed continuous AI &amp; player traversal.
        /// </summary>
        public static GameObject PlaceHdGuardTowerWithStairs(
            string name,
            Transform archParent,
            Transform tacticalParent,
            Vector3 pos,
            float yawDeg,
            Dictionary<string, Material> hdMats)
        {
            GameObject fbx = LoadHdFbx("HD_GuardTower");
            GameObject go = InstantiateHdBase(fbx, name, archParent, pos, yawDeg, hdMats, TacOpsLayers.Environment);

            // Exact manifest colliders matching HD_GuardTower bounds (deck top Y = 4.00m, open 1.60m +Z stair gap)
            AddSnugBoxColliderChild(go, "Col_MetalDeck", new Vector3(0f, 3.90f, 0f), new Vector3(3.68f, 0.20f, 3.68f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Parapet_N", new Vector3(0f, 4.55f, -1.66f), new Vector3(3.32f, 1.10f, 0.16f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Parapet_E", new Vector3(1.66f, 4.55f, 0f), new Vector3(0.16f, 1.10f, 3.32f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Parapet_W", new Vector3(-1.66f, 4.55f, 0f), new Vector3(0.16f, 1.10f, 3.32f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Parapet_SL", new Vector3(-1.28f, 4.55f, 1.66f), new Vector3(0.96f, 1.10f, 0.16f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Parapet_SR", new Vector3(1.28f, 4.55f, 1.66f), new Vector3(0.96f, 1.10f, 0.16f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Roof", new Vector3(0f, 7.12f, 0f), new Vector3(3.90f, 0.18f, 4.02f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Leg_FL", new Vector3(-1.62f, 2.00f, 1.62f), new Vector3(0.32f, 4.00f, 0.32f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Leg_FR", new Vector3(1.62f, 2.00f, 1.62f), new Vector3(0.32f, 4.00f, 0.32f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Leg_BL", new Vector3(-1.62f, 2.00f, -1.62f), new Vector3(0.32f, 4.00f, 0.32f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(go, "Col_Leg_BR", new Vector3(1.62f, 2.00f, -1.62f), new Vector3(0.32f, 4.00f, 0.32f), TacOpsLayers.Environment);

            // Build attached industrial steel staircase: local z = +8.24 (Y=0.00) -> z = +1.84 (Y=4.00), slope = 32.005 deg (< 42 deg NavMesh limit)
            const float rise = GuardTowerDeckY;
            const float run = 6.40f;
            const float topZ = 1.84f;
            const float bottomZ = topZ + run; // 8.24m
            const float midZ = (topZ + bottomZ) * 0.5f; // 5.04m
            const float midY = rise * 0.5f; // 2.00m
            float slopeDeg = Mathf.Atan2(rise, run) * Mathf.Rad2Deg; // 32.0054 deg
            float slopeRad = slopeDeg * Mathf.Deg2Rad;
            float hypLen = Mathf.Sqrt(rise * rise + run * run); // 7.5472m

            Material darkSteel = GetMatOrFallback(hdMats, "Mat_HD_DarkSteel");
            Material galvSteel = GetMatOrFallback(hdMats, "Mat_HD_GalvSteel");
            Material gratingMat = GetMatOrFallback(hdMats, "Mat_HD_SteelGrating");
            Material hazardMat = GetMatOrFallback(hdMats, "Mat_HD_HazardStripe");
            Material concreteMat = GetMatOrFallback(hdMats, "Mat_HD_Concrete");

            GameObject stairRoot = new GameObject("Tower_AccessStaircase_32deg");
            stairRoot.layer = TacOpsLayers.Environment;
            stairRoot.isStatic = true;
            stairRoot.transform.SetParent(go.transform, false);

            // Dual tilted steel side stringers (no colliders — visual only)
            for (int side = -1; side <= 1; side += 2)
            {
                string tag = side < 0 ? "L" : "R";
                CreateVisualBox($"Stringer_{tag}", stairRoot.transform,
                    new Vector3(side * 0.78f, midY - 0.14f, midZ),
                    Quaternion.Euler(slopeDeg, 0f, 0f),
                    new Vector3(0.09f, 0.28f, hypLen + 0.16f),
                    darkSteel);

                // Parallel galvanized top & mid handrails
                CreateVisualBox($"Handrail_Top_{tag}", stairRoot.transform,
                    new Vector3(side * 0.79f, midY + 0.94f, midZ),
                    Quaternion.Euler(slopeDeg, 0f, 0f),
                    new Vector3(0.055f, 0.055f, hypLen + 0.12f),
                    galvSteel);
                CreateVisualBox($"Handrail_Mid_{tag}", stairRoot.transform,
                    new Vector3(side * 0.79f, midY + 0.50f, midZ),
                    Quaternion.Euler(slopeDeg, 0f, 0f),
                    new Vector3(0.038f, 0.038f, hypLen + 0.06f),
                    galvSteel);

                // Vertical handrail stanchion posts
                for (int p = 0; p < 5; p++)
                {
                    float t = p / 4.0f;
                    float pz = Mathf.Lerp(topZ + 0.10f, bottomZ - 0.10f, t);
                    float py = Mathf.Lerp(rise, 0.0f, t);
                    CreateVisualBox($"RailPost_{tag}_{p + 1}", stairRoot.transform,
                        new Vector3(side * 0.79f, py + 0.48f, pz),
                        Quaternion.identity,
                        new Vector3(0.05f, 1.00f, 0.05f),
                        darkSteel);
                }

                // Mid-span structural steel support column + concrete footing
                CreateVisualBox($"SupportCol_{tag}", stairRoot.transform,
                    new Vector3(side * 0.76f, midY * 0.5f, midZ),
                    Quaternion.identity,
                    new Vector3(0.14f, midY, 0.14f),
                    darkSteel);
                CreateVisualBox($"SupportFoot_{tag}", stairRoot.transform,
                    new Vector3(side * 0.76f, 0.08f, midZ),
                    Quaternion.identity,
                    new Vector3(0.32f, 0.16f, 0.32f),
                    concreteMat);
            }

            // Cross-brace tie bar between mid-span support columns
            CreateVisualBox("SupportCrossBar", stairRoot.transform,
                new Vector3(0f, 1.05f, midZ),
                Quaternion.identity,
                new Vector3(1.52f, 0.09f, 0.09f),
                darkSteel);

            // 16 industrial steel grating stair treads
            const int treadCount = 16;
            for (int i = 0; i < treadCount; i++)
            {
                float frac = (i + 0.5f) / treadCount;
                float tz = Mathf.Lerp(bottomZ, topZ, frac);
                float ty = Mathf.Lerp(0.0f, rise, (i + 1f) / treadCount) - 0.025f;
                CreateVisualBox($"Tread_{i + 1:00}", stairRoot.transform,
                    new Vector3(0f, ty, tz),
                    Quaternion.identity,
                    new Vector3(1.50f, 0.05f, 0.42f),
                    i == 0 || i == treadCount - 1 ? hazardMat : gratingMat);
            }

            // Top flush transition lip visual & bottom threshold pad
            CreateVisualBox("TopLandingBridge_Visual", stairRoot.transform,
                new Vector3(0f, rise - 0.06f, topZ - 0.04f),
                Quaternion.identity,
                new Vector3(1.56f, 0.12f, 0.46f),
                hazardMat);
            CreateVisualBox("BottomEntryPad_Visual", stairRoot.transform,
                new Vector3(0f, 0.025f, bottomZ + 0.16f),
                Quaternion.identity,
                new Vector3(1.58f, 0.05f, 0.36f),
                hazardMat);

            // Single smooth walkable Layer-10 BoxCollider ramp (top face passes strictly through (0,4.00,1.84) and (0,0.00,8.24))
            const float rampThickness = 0.22f;
            float halfThick = rampThickness * 0.5f;
            Vector3 rampNormal = new Vector3(0f, Mathf.Cos(slopeRad), Mathf.Sin(slopeRad));
            Vector3 rampCenter = new Vector3(0f, midY, midZ) - rampNormal * halfThick;

            GameObject rampColGo = new GameObject("Col_StairRamp_Walkable");
            rampColGo.layer = TacOpsLayers.Environment;
            rampColGo.isStatic = true;
            rampColGo.transform.SetParent(stairRoot.transform, false);
            rampColGo.transform.localPosition = rampCenter;
            rampColGo.transform.localRotation = Quaternion.Euler(slopeDeg, 0f, 0f);
            BoxCollider rampBox = rampColGo.AddComponent<BoxCollider>();
            rampBox.size = new Vector3(1.56f, rampThickness, hypLen + 0.24f);

            // Flush top seam bridge & bottom threshold collider for zero NavMesh voxel or CharacterController snag
            AddSnugBoxColliderChild(stairRoot, "Col_StairTopBridge", new Vector3(0f, rise - 0.08f, topZ - 0.06f), new Vector3(1.56f, 0.16f, 0.56f), TacOpsLayers.Environment);
            AddSnugBoxColliderChild(stairRoot, "Col_StairBottomLip", new Vector3(0f, -0.06f, bottomZ + 0.12f), new Vector3(1.56f, 0.12f, 0.48f), TacOpsLayers.Environment);

            // Side handrail containment colliders (outside the 1.56m walkable width)
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject railCol = new GameObject(side < 0 ? "Col_StairRail_L" : "Col_StairRail_R");
                railCol.layer = TacOpsLayers.Environment;
                railCol.isStatic = true;
                railCol.transform.SetParent(stairRoot.transform, false);
                railCol.transform.localPosition = new Vector3(side * 0.82f, midY + 0.52f, midZ);
                railCol.transform.localRotation = Quaternion.Euler(slopeDeg, 0f, 0f);
                BoxCollider rb = railCol.AddComponent<BoxCollider>();
                rb.size = new Vector3(0.08f, 1.06f, hypLen + 0.08f);
            }

            // Bidirectional NavMeshLink guarantee from ground approach onto the Y=4.00m deck
            if (tacticalParent != null)
            {
                GameObject linkGo = new GameObject($"{name}_NavMeshLink");
                linkGo.transform.SetParent(tacticalParent, false);
                linkGo.transform.position = Vector3.zero;
                NavMeshLink link = linkGo.AddComponent<NavMeshLink>();
                link.agentTypeID = 0;
                link.startPoint = go.transform.TransformPoint(new Vector3(0f, 0f, bottomZ + 0.55f));
                link.endPoint = go.transform.TransformPoint(new Vector3(0f, rise, 0.85f));
                link.width = 1.40f;
                link.bidirectional = true;
                link.autoUpdate = false;
            }

            return go;
        }

        public static void PlaceWeatheringDecal(
            string name,
            Transform parent,
            Vector3 worldPos,
            float yawDeg,
            float widthMeters,
            float lengthMeters,
            Material decalMat,
            float fadeFactor = 0.82f,
            float drawDistance = 95f)
        {
            if (decalMat == null) return;
            GameObject go = new GameObject(name);
            go.layer = TacOpsLayers.Default;
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos + new Vector3(0f, 0.08f, 0f);
            go.transform.rotation = Quaternion.Euler(90f, yawDeg, 0f);

            DecalProjector proj = go.AddComponent<DecalProjector>();
            proj.material = decalMat;
            proj.size = new Vector3(widthMeters, lengthMeters, 0.50f);
            proj.pivot = new Vector3(0f, 0f, 0.25f);
            proj.fadeFactor = fadeFactor;
            proj.drawDistance = drawDistance;
        }

        /// <summary>
        /// Places a non-NavMesh exterior horizon skyline ring (coastal mountain ring, layered mid-ground foothills,
        /// perimeter concrete ring road &amp; security fencing, exterior watchtowers, distant logistics yard props,
        /// optional <c>+Z</c> harbor water channel, gantry cranes, transit warehouse blocks, and silo clusters)
        /// on Layer 0 (<see cref="TacOpsLayers.Default"/>) with zero colliders so reflection probes capture the
        /// skyline while Layer-10 NavMesh baking stays fast and restricted strictly to the playable compound.
        /// </summary>
        public static void PlaceExteriorSkylineRing(
            Transform parent,
            Dictionary<string, Material> hdMats,
            bool includeHarborWater,
            (string name, Vector3 pos, float yaw)[] cranes,
            (string name, Vector3 pos, float yaw)[] warehouses,
            (string name, Vector3 pos, float yaw)[] silos,
            float apronY = -0.26f,
            float compoundHalfX = 56f,
            float compoundHalfZ = 56f)
        {
            Transform grp = CreateGroup(parent, "Exterior_Skyline_Ring_NoNav");
            grp.gameObject.layer = TacOpsLayers.Default;

            Material darkSteelMat = GetMatOrFallback(hdMats, "Mat_HD_DarkSteel");
            Material slateSteelMat = GetMatOrFallback(hdMats, "Mat_HD_SlateSteel") ?? darkSteelMat;
            Material rubberShadowMat = GetMatOrFallback(hdMats, "Mat_HD_TireRubber");
            Material hazardMatRef = GetMatOrFallback(hdMats, "Mat_HD_HazardStripe");
            Material concMatRef = GetMatOrFallback(hdMats, "Mat_HD_Concrete");
            Material motorLaneMat = GetMatOrFallback(hdMats, "Mat_HD_MotorPoolLane") ?? rubberShadowMat ?? darkSteelMat;
            Material ridgeMat = GetMatOrFallback(hdMats, "Mat_HD_MountainRidge");
            Material yellowMat = GetMatOrFallback(hdMats, "Mat_HD_SafetyYellow") ?? hazardMatRef;

            // Grounding concrete quay apron skirt outside the playable perimeter (placed below Y=0 so zero z-fighting)
            Material extApronMat = GetMatOrFallback(hdMats, "Mat_HD_ExteriorApron");
            if (extApronMat != null)
            {
                float apronZCenter = includeHarborWater ? -92f : 0f;
                float apronDepth = includeHarborWater ? 368f : 720f;
                CreateVisualBox("Skyline_PortQuayApron", grp,
                    new Vector3(0f, apronY - 0.5f, apronZCenter),
                    Quaternion.identity,
                    new Vector3(760f, 1.0f, apronDepth),
                    extApronMat,
                    castShadows: false);

                // Layered 4-sided perimeter asphalt ring road + raised concrete curbing + yellow lane dashes
                float roadOffset = 8.5f;
                float roadWidth = 9.0f;
                float roadX = compoundHalfX + roadOffset;
                float roadZ = compoundHalfZ + roadOffset;
                float roadSpanX = (roadX + roadWidth * 0.5f) * 2f;
                float roadSpanZ = (roadZ + roadWidth * 0.5f) * 2f;

                if (motorLaneMat != null)
                {
                    CreateVisualBox("Skyline_PerimeterRoad_West", grp,
                        new Vector3(-roadX, apronY + 0.03f, 0f), Quaternion.identity,
                        new Vector3(roadWidth, 0.06f, roadSpanZ), motorLaneMat, castShadows: false);
                    CreateVisualBox("Skyline_PerimeterRoad_East", grp,
                        new Vector3(+roadX, apronY + 0.03f, 0f), Quaternion.identity,
                        new Vector3(roadWidth, 0.06f, roadSpanZ), motorLaneMat, castShadows: false);
                    CreateVisualBox("Skyline_PerimeterRoad_South", grp,
                        new Vector3(0f, apronY + 0.03f, -roadZ), Quaternion.identity,
                        new Vector3(roadSpanX, 0.06f, roadWidth), motorLaneMat, castShadows: false);
                    if (!includeHarborWater || roadZ < 80f)
                    {
                        CreateVisualBox("Skyline_PerimeterRoad_North", grp,
                            new Vector3(0f, apronY + 0.03f, +roadZ), Quaternion.identity,
                            new Vector3(roadSpanX, 0.06f, roadWidth), motorLaneMat, castShadows: false);
                    }

                    // Approach arterial spurs connecting ring road toward outer warehouses & foothills
                    CreateVisualBox("Skyline_ApproachRoad_SouthAxis", grp,
                        new Vector3(0f, apronY + 0.028f, -roadZ - 75f), Quaternion.identity,
                        new Vector3(11.0f, 0.056f, 150f), motorLaneMat, castShadows: false);
                    CreateVisualBox("Skyline_ApproachRoad_WestAxis", grp,
                        new Vector3(-roadX - 75f, apronY + 0.028f, 0f), Quaternion.identity,
                        new Vector3(150f, 0.056f, 10.0f), motorLaneMat, castShadows: false);
                    CreateVisualBox("Skyline_ApproachRoad_EastAxis", grp,
                        new Vector3(+roadX + 75f, apronY + 0.028f, 0f), Quaternion.identity,
                        new Vector3(150f, 0.056f, 10.0f), motorLaneMat, castShadows: false);
                }

                // Concrete road curbs + outer security jersey boundary + chain-link steel fence posts & top rails
                float outerCurbX = roadX + roadWidth * 0.5f + 1.2f;
                float outerCurbZ = roadZ + roadWidth * 0.5f + 1.2f;
                if (concMatRef != null)
                {
                    CreateVisualBox("Skyline_RoadCurb_West", grp,
                        new Vector3(-outerCurbX, apronY + 0.22f, 0f), Quaternion.identity,
                        new Vector3(0.65f, 0.44f, outerCurbZ * 2f), concMatRef, castShadows: false);
                    CreateVisualBox("Skyline_RoadCurb_East", grp,
                        new Vector3(+outerCurbX, apronY + 0.22f, 0f), Quaternion.identity,
                        new Vector3(0.65f, 0.44f, outerCurbZ * 2f), concMatRef, castShadows: false);
                    CreateVisualBox("Skyline_RoadCurb_South", grp,
                        new Vector3(0f, apronY + 0.22f, -outerCurbZ), Quaternion.identity,
                        new Vector3(outerCurbX * 2f, 0.44f, 0.65f), concMatRef, castShadows: false);
                }

                if (darkSteelMat != null)
                {
                    // Outer steel security fence rails & corner/mid posts (crisp industrial compound silhouette)
                    float fenceX = outerCurbX + 0.4f;
                    float fenceZ = outerCurbZ + 0.4f;
                    CreateVisualBox("Skyline_OuterFenceRailTop_W", grp,
                        new Vector3(-fenceX, apronY + 2.45f, 0f), Quaternion.identity, new Vector3(0.14f, 0.14f, fenceZ * 2f), darkSteelMat, castShadows: false);
                    CreateVisualBox("Skyline_OuterFenceRailMid_W", grp,
                        new Vector3(-fenceX, apronY + 1.35f, 0f), Quaternion.identity, new Vector3(0.12f, 0.10f, fenceZ * 2f), darkSteelMat, castShadows: false);
                    CreateVisualBox("Skyline_OuterFenceRailTop_E", grp,
                        new Vector3(+fenceX, apronY + 2.45f, 0f), Quaternion.identity, new Vector3(0.14f, 0.14f, fenceZ * 2f), darkSteelMat, castShadows: false);
                    CreateVisualBox("Skyline_OuterFenceRailMid_E", grp,
                        new Vector3(+fenceX, apronY + 1.35f, 0f), Quaternion.identity, new Vector3(0.12f, 0.10f, fenceZ * 2f), darkSteelMat, castShadows: false);
                    CreateVisualBox("Skyline_OuterFenceRailTop_S", grp,
                        new Vector3(0f, apronY + 2.45f, -fenceZ), Quaternion.identity, new Vector3(fenceX * 2f, 0.14f, 0.14f), darkSteelMat, castShadows: false);
                    CreateVisualBox("Skyline_OuterFenceRailMid_S", grp,
                        new Vector3(0f, apronY + 1.35f, -fenceZ), Quaternion.identity, new Vector3(fenceX * 2f, 0.10f, 0.12f), darkSteelMat, castShadows: false);

                    // Perimeter yard light masts along West/East/South perimeter road
                    float mastOffset = 18f;
                    for (float z = -fenceZ + 12f; z <= fenceZ - 12f; z += mastOffset)
                    {
                        CreateVisualBox($"Skyline_FencePost_W_{z:F0}", grp,
                            new Vector3(-fenceX, apronY + 1.45f, z), Quaternion.identity, new Vector3(0.18f, 2.9f, 0.18f), darkSteelMat, castShadows: false);
                        CreateVisualBox($"Skyline_FencePost_E_{z:F0}", grp,
                            new Vector3(+fenceX, apronY + 1.45f, z), Quaternion.identity, new Vector3(0.18f, 2.9f, 0.18f), darkSteelMat, castShadows: false);
                    }
                    for (float x = -fenceX + 12f; x <= fenceX - 12f; x += mastOffset)
                    {
                        CreateVisualBox($"Skyline_FencePost_S_{x:F0}", grp,
                            new Vector3(x, apronY + 1.45f, -fenceZ), Quaternion.identity, new Vector3(0.18f, 2.9f, 0.18f), darkSteelMat, castShadows: false);
                    }

                    // Tall industrial perimeter light poles with twin floodhead bars
                    Vector3[] poleCoords =
                    {
                        new Vector3(-fenceX - 1.5f, apronY, -fenceZ * 0.55f),
                        new Vector3(-fenceX - 1.5f, apronY, +fenceZ * 0.55f),
                        new Vector3(+fenceX + 1.5f, apronY, -fenceZ * 0.55f),
                        new Vector3(+fenceX + 1.5f, apronY, +fenceZ * 0.55f),
                        new Vector3(-fenceX * 0.55f, apronY, -fenceZ - 1.5f),
                        new Vector3(+fenceX * 0.55f, apronY, -fenceZ - 1.5f)
                    };
                    for (int i = 0; i < poleCoords.Length; i++)
                    {
                        Vector3 pc = poleCoords[i];
                        CreateVisualBox($"Skyline_LightMast_{i + 1:00}", grp,
                            new Vector3(pc.x, pc.y + 6.5f, pc.z), Quaternion.identity, new Vector3(0.28f, 13.0f, 0.28f), slateSteelMat, castShadows: false);
                        CreateVisualBox($"Skyline_LightMastHead_{i + 1:00}", grp,
                            new Vector3(pc.x, pc.y + 13.1f, pc.z), Quaternion.identity, new Vector3(1.8f, 0.35f, 0.55f), darkSteelMat, castShadows: false);
                    }

                    if (includeHarborWater)
                    {
                        CreateVisualBox("Skyline_QuayCraneRail_Inner", grp,
                            new Vector3(0f, apronY + 0.04f, 64f), Quaternion.identity, new Vector3(340f, 0.08f, 0.55f), darkSteelMat, castShadows: false);
                        CreateVisualBox("Skyline_QuayCraneRail_Outer", grp,
                            new Vector3(0f, apronY + 0.04f, 78f), Quaternion.identity, new Vector3(340f, 0.08f, 0.55f), darkSteelMat, castShadows: false);
                    }
                }

                if (yellowMat != null)
                {
                    // Subtle perimeter road center/shoulder tactical markings
                    CreateVisualBox("Skyline_RoadStripe_W", grp,
                        new Vector3(-roadX, apronY + 0.065f, 0f), Quaternion.identity, new Vector3(0.22f, 0.01f, roadSpanZ * 0.86f), yellowMat, castShadows: false);
                    CreateVisualBox("Skyline_RoadStripe_E", grp,
                        new Vector3(+roadX, apronY + 0.065f, 0f), Quaternion.identity, new Vector3(0.22f, 0.01f, roadSpanZ * 0.86f), yellowMat, castShadows: false);
                    CreateVisualBox("Skyline_RoadStripe_S", grp,
                        new Vector3(0f, apronY + 0.065f, -roadZ), Quaternion.identity, new Vector3(roadSpanX * 0.86f, 0.01f, 0.22f), yellowMat, castShadows: false);
                }

                // 4 Exterior Corner Security Watchtowers (HD_GuardTower, non-collider L0 dressing)
                GameObject towerFbx = TryLoadHdFbx("HD_GuardTower");
                if (towerFbx != null)
                {
                    float tx = outerCurbX + 5.5f;
                    float tz = outerCurbZ + 5.5f;
                    (string name, Vector3 pos, float yaw)[] watchtowers =
                    {
                        ("Skyline_Watchtower_SW", new Vector3(-tx, apronY, -tz),  45f),
                        ("Skyline_Watchtower_SE", new Vector3(+tx, apronY, -tz), -45f),
                        ("Skyline_Watchtower_NW", new Vector3(-tx, apronY, +tz), 135f),
                        ("Skyline_Watchtower_NE", new Vector3(+tx, apronY, +tz), -135f)
                    };
                    for (int i = 0; i < watchtowers.Length; i++)
                    {
                        var wt = watchtowers[i];
                        if (includeHarborWater && wt.pos.z > 86f) continue;
                        GameObject tw = InstantiateHdBase(towerFbx, wt.name, grp, wt.pos, wt.yaw, hdMats, TacOpsLayers.Default);
                        SetShadowCasting(tw, ShadowCastingMode.Off);
                    }
                }

                // Exterior logistics yard props (weathered ISO containers + parked convoy trucks outside perimeter road)
                float yardX = outerCurbX + 10.5f;
                float yardZ = outerCurbZ + 10.5f;
                float contH = ContainerHeightMeters;
                (string name, Vector3 pos, float yaw, HarborContainerVariant v)[] outerYardConts =
                {
                    ("Skyline_OuterCont_W1", new Vector3(-yardX, apronY,         -compoundHalfZ * 0.45f), 90f, HarborContainerVariant.Olive),
                    ("Skyline_OuterCont_W2", new Vector3(-yardX, apronY + contH, -compoundHalfZ * 0.45f), 90f, HarborContainerVariant.Tan),
                    ("Skyline_OuterCont_W3", new Vector3(-yardX, apronY,         +compoundHalfZ * 0.40f), 88f, HarborContainerVariant.Navy),
                    ("Skyline_OuterCont_E1", new Vector3(+yardX, apronY,         -compoundHalfZ * 0.40f), 92f, HarborContainerVariant.OxideRed),
                    ("Skyline_OuterCont_E2", new Vector3(+yardX, apronY + contH, -compoundHalfZ * 0.40f), 92f, HarborContainerVariant.Navy),
                    ("Skyline_OuterCont_E3", new Vector3(+yardX, apronY,         +compoundHalfZ * 0.42f), 90f, HarborContainerVariant.Olive),
                    ("Skyline_OuterCont_S1", new Vector3(-compoundHalfX * 0.48f, apronY, -yardZ),          2f, HarborContainerVariant.Tan),
                    ("Skyline_OuterCont_S2", new Vector3(+compoundHalfX * 0.48f, apronY, -yardZ),         -3f, HarborContainerVariant.OxideRed)
                };
                for (int i = 0; i < outerYardConts.Length; i++)
                {
                    var oc = outerYardConts[i];
                    GameObject cgo = PlaceHdContainer(oc.name, grp, oc.pos, oc.yaw, oc.v, hdMats, addCollider: false, layer: TacOpsLayers.Default);
                    SetShadowCasting(cgo, ShadowCastingMode.Off);
                }

                GameObject truckFbx = TryLoadHdFbx("HD_TacticalTruck");
                if (truckFbx != null)
                {
                    (string name, Vector3 pos, float yaw)[] outerTrucks =
                    {
                        ("Skyline_OuterTruck_W", new Vector3(-roadX - 0.8f, apronY, +compoundHalfZ * 0.12f), 180f),
                        ("Skyline_OuterTruck_S", new Vector3(+compoundHalfX * 0.22f, apronY, -roadZ - 0.8f), -90f)
                    };
                    for (int i = 0; i < outerTrucks.Length; i++)
                    {
                        var ot = outerTrucks[i];
                        GameObject tr = InstantiateHdBase(truckFbx, ot.name, grp, ot.pos, ot.yaw, hdMats, TacOpsLayers.Default);
                        SetShadowCasting(tr, ShadowCastingMode.Off);
                    }
                }

                // Layered Mid-Ground Terrain Foothill Berms / Ridges (breaks up flat outer horizon between 120m and 240m!)
                if (ridgeMat != null)
                {
                    (string name, Vector3 pos, Vector3 rotEuler, Vector3 scale)[] foothills =
                    {
                        ("Skyline_FoothillBerm_W1",  new Vector3(-165f, apronY + 3.5f,  -58f), new Vector3( 6f,  14f, -12f), new Vector3(68f, 18f, 145f)),
                        ("Skyline_FoothillBerm_W2",  new Vector3(-172f, apronY + 5.5f,  +52f), new Vector3(-5f, -12f, -14f), new Vector3(72f, 22f, 138f)),
                        ("Skyline_FoothillBerm_SW",  new Vector3(-132f, apronY + 6.5f, -148f), new Vector3(11f,  38f,  -8f), new Vector3(118f, 24f, 76f)),
                        ("Skyline_FoothillBerm_S1",  new Vector3( -32f, apronY + 4.0f, -172f), new Vector3(12f,   8f,   4f), new Vector3(135f, 19f, 68f)),
                        ("Skyline_FoothillBerm_S2",  new Vector3( +68f, apronY + 5.5f, -168f), new Vector3(11f, -14f,  -5f), new Vector3(128f, 22f, 72f)),
                        ("Skyline_FoothillBerm_SE",  new Vector3(+145f, apronY + 6.0f, -138f), new Vector3( 9f, -42f,   9f), new Vector3(115f, 23f, 74f)),
                        ("Skyline_FoothillBerm_E1",  new Vector3(+168f, apronY + 4.5f,  -36f), new Vector3(-6f, -10f,  13f), new Vector3(70f, 20f, 140f)),
                        ("Skyline_FoothillBerm_E2",  new Vector3(+170f, apronY + 5.0f,  +64f), new Vector3( 5f,  16f,  12f), new Vector3(68f, 21f, 128f))
                    };
                    for (int i = 0; i < foothills.Length; i++)
                    {
                        var fh = foothills[i];
                        CreateVisualBox(fh.name, grp, fh.pos, Quaternion.Euler(fh.rotEuler), fh.scale, ridgeMat, castShadows: false);
                    }

                    // For inland maps (Killhouse_Main without +Z sea channel), close the North mid-ground foothills too
                    if (!includeHarborWater)
                    {
                        CreateVisualBox("Skyline_FoothillBerm_NW", grp,
                            new Vector3(-86f, apronY + 5.5f, +162f), Quaternion.Euler(-11f, -18f, -6f), new Vector3(135f, 22f, 70f), ridgeMat, castShadows: false);
                        CreateVisualBox("Skyline_FoothillBerm_NE", grp,
                            new Vector3(+82f, apronY + 5.0f, +166f), Quaternion.Euler(-10f, +16f, +6f), new Vector3(138f, 20f, 72f), ridgeMat, castShadows: false);
                    }
                }
            }

            // Harbor sea-channel water plane opening toward Unity +Z (matches HD_Skyline_MountainRing bay opening!)
            if (includeHarborWater)
            {
                Material waterMat = GetMatOrFallback(hdMats, "Mat_HD_HarborWater");
                Material concMat = GetMatOrFallback(hdMats, "Mat_HD_Concrete");
                Material hazardMat = hazardMatRef;

                // Quay seawall concrete bulkhead along Z = +92m where gantry cranes stand
                CreateVisualBox("Skyline_QuaySeawall_Bulkhead", grp,
                    new Vector3(0f, -1.6f, 92.2f),
                    Quaternion.identity,
                    new Vector3(620f, 2.8f, 1.6f),
                    concMat,
                    castShadows: false);
                CreateVisualBox("Skyline_QuaySeawall_Curb", grp,
                    new Vector3(0f, apronY + 0.16f, 91.6f),
                    Quaternion.identity,
                    new Vector3(240f, 0.32f, 0.65f),
                    hazardMat,
                    castShadows: false);

                if (waterMat != null)
                {
                    CreateVisualBox("Skyline_HarborSeaChannel_Water", grp,
                        new Vector3(0f, -2.55f, 305f),
                        Quaternion.identity,
                        new Vector3(920f, 0.5f, 430f),
                        waterMat,
                        castShadows: false);
                }
            }

            // Helper: solid dark foundation plinth + directional ground-shadow footprint so skyline structures NEVER appear floating!
            void AddSkylineGroundingPad(string tag, Vector3 basePos, float yaw, float plinthW, float plinthH, float plinthD, float shadowW, float shadowD)
            {
                Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
                if (darkSteelMat != null)
                {
                    CreateVisualBox($"{tag}_FoundationPlinth", grp,
                        new Vector3(basePos.x, apronY + plinthH * 0.42f, basePos.z),
                        rot,
                        new Vector3(plinthW, plinthH, plinthD),
                        darkSteelMat,
                        castShadows: false);
                }
                if (rubberShadowMat != null)
                {
                    // Offset slightly along sun shadow vector (+X, +Z) for crisp grounded contact & cast shadow silhouette
                    CreateVisualBox($"{tag}_GroundShadowPad", grp,
                        new Vector3(basePos.x + 1.8f, apronY + 0.025f, basePos.z + 2.0f),
                        rot,
                        new Vector3(shadowW, 0.05f, shadowD),
                        rubberShadowMat,
                        castShadows: false);
                }
            }

            // 320m crest radius coastal mountain horizon ring (sea-channel opening facing Unity +Z)
            GameObject mountainFbx = TryLoadHdFbx("HD_Skyline_MountainRing");
            if (mountainFbx != null)
            {
                GameObject mRing = InstantiateHdBase(mountainFbx, "HD_Skyline_MountainRing", grp, new Vector3(0f, -2.2f, 0f), 0f, hdMats, TacOpsLayers.Default);
                SetShadowCasting(mRing, ShadowCastingMode.Off);
            }

            // Towering 29m STS port gantry cranes — sunk slightly into dark steel bogie plinths + grounded shadow pads
            if (cranes != null && cranes.Length > 0)
            {
                GameObject craneFbx = TryLoadHdFbx("HD_Skyline_GantryCrane");
                if (craneFbx != null)
                {
                    for (int i = 0; i < cranes.Length; i++)
                    {
                        Vector3 p = new Vector3(cranes[i].pos.x, apronY - 0.14f, cranes[i].pos.z);
                        GameObject c = InstantiateHdBase(craneFbx, cranes[i].name, grp, p, cranes[i].yaw, hdMats, TacOpsLayers.Default);
                        bool nearPerimeter = p.magnitude <= 125f;
                        SetShadowCasting(c, nearPerimeter ? ShadowCastingMode.On : ShadowCastingMode.Off);
                        AddSkylineGroundingPad(cranes[i].name, p, cranes[i].yaw, 18.0f, 1.05f, 16.0f, 22.0f, 20.0f);
                    }
                }
            }

            // Distant harbor transit warehouse silhouette blocks — anchored on dark concrete plinths + shadow pads
            if (warehouses != null && warehouses.Length > 0)
            {
                GameObject whFbx = TryLoadHdFbx("HD_Skyline_WarehouseBlock");
                if (whFbx != null)
                {
                    for (int i = 0; i < warehouses.Length; i++)
                    {
                        Vector3 p = new Vector3(warehouses[i].pos.x, apronY - 0.16f, warehouses[i].pos.z);
                        GameObject w = InstantiateHdBase(whFbx, warehouses[i].name, grp, p, warehouses[i].yaw, hdMats, TacOpsLayers.Default);
                        bool nearPerimeter = p.magnitude <= 120f;
                        SetShadowCasting(w, nearPerimeter ? ShadowCastingMode.On : ShadowCastingMode.Off);
                        AddSkylineGroundingPad(warehouses[i].name, p, warehouses[i].yaw, 34.0f, 0.85f, 20.0f, 38.0f, 24.5f);
                    }
                }
            }

            // Distant 4-silo industrial port storage clusters — heavy dark plinth hides camouflaged grey base!
            if (silos != null && silos.Length > 0)
            {
                GameObject siloFbx = TryLoadHdFbx("HD_Skyline_SiloCluster");
                if (siloFbx != null)
                {
                    for (int i = 0; i < silos.Length; i++)
                    {
                        Vector3 p = new Vector3(silos[i].pos.x, apronY - 0.16f, silos[i].pos.z);
                        GameObject s = InstantiateHdBase(siloFbx, silos[i].name, grp, p, silos[i].yaw, hdMats, TacOpsLayers.Default);
                        bool nearPerimeter = p.magnitude <= 120f;
                        SetShadowCasting(s, nearPerimeter ? ShadowCastingMode.On : ShadowCastingMode.Off);
                        AddSkylineGroundingPad(silos[i].name, p, silos[i].yaw, 19.0f, 1.35f, 19.0f, 23.0f, 23.0f);
                    }
                }
            }
        }

        /// <summary>
        /// Idempotently writes <c>ProjectSettings/EditorBuildSettings.asset</c> keeping every built TacOps map
        /// in canonical <see cref="TacOpsMapCatalog"/> order:
        /// <c>[BreachHouse.unity, HarborDepot.unity, Killhouse_Main.unity]</c>.
        /// </summary>
        public static void RegisterAllBuildSettingsScenes(string guaranteedScenePath)
        {
            string[] canonicalOrder =
            {
                TacOpsBreachHouseBuilder.ScenePath,
                TacOpsHarborDepotBuilder.ScenePath,
                TacOpsSceneBuilder.ScenePath
            };

            var list = new List<EditorBuildSettingsScene>(canonicalOrder.Length);
            for (int i = 0; i < canonicalOrder.Length; i++)
            {
                string sp = canonicalOrder[i];
                bool isGuaranteed = !string.IsNullOrEmpty(guaranteedScenePath) &&
                                    string.Equals(sp, guaranteedScenePath, StringComparison.OrdinalIgnoreCase);
                if (isGuaranteed || File.Exists(Path.GetFullPath(sp)))
                {
                    list.Add(new EditorBuildSettingsScene(sp, true));
                }
            }

            EditorBuildSettings.scenes = list.ToArray();
        }

        /// <summary>
        /// Instantiates an HD FBX cleanly, removes any auto-generated FBX colliders (we add exact snug boxes),
        /// applies all URP materials by slot name, and sets layer + static flag recursively.
        /// </summary>
        public static GameObject InstantiateHdBase(
            GameObject fbx,
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            Dictionary<string, Material> hdMats,
            int layer)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(fbx, parent);
            go.name = name;
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            go.transform.localScale = Vector3.one;

            ApplyMaterialsByName(go, hdMats);
            TacOpsLayers.SetLayerRecursively(go, layer);

            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.isStatic = true;
            }
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
            {
                UnityEngine.Object.DestroyImmediate(c);
            }

            return go;
        }

        public static void AddSnugBoxColliderChild(GameObject parent, string childName, Vector3 localCenter, Vector3 size, int layer)
        {
            GameObject colGo = new GameObject(childName);
            colGo.layer = layer;
            colGo.isStatic = true;
            colGo.transform.SetParent(parent.transform, false);
            colGo.transform.localPosition = localCenter;
            colGo.transform.localRotation = Quaternion.identity;
            BoxCollider box = colGo.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = size;
        }

        public static GameObject CreateVisualBox(
            string name,
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 scale,
            Material mat,
            bool castShadows = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = parent != null ? parent.gameObject.layer : TacOpsLayers.Default;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = scale;

            Collider col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (mat != null) mr.sharedMaterial = mat;
                mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }

            return go;
        }

        public static void SetShadowCasting(GameObject root, ShadowCastingMode mode)
        {
            if (root == null) return;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = mode;
            }
        }

        public static void ApplyMaterialsByName(GameObject root, Dictionary<string, Material> materials)
        {
            if (root == null || materials == null) return;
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

        public static void SwapMaterialByName(GameObject root, string oldMaterialName, Material newMaterial)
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

        public static Material ResolveMaterialByName(string rawName, Dictionary<string, Material> materials)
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

        internal static Material GetMatOrFallback(Dictionary<string, Material> hdMats, string key)
        {
            if (hdMats != null && hdMats.TryGetValue(key, out Material m) && m != null) return m;
            if (hdMats != null && hdMats.TryGetValue("Mat_HD_Concrete", out Material c) && c != null) return c;
            return null;
        }

        private static Shader ResolveDecalShader()
        {
            Shader s = Shader.Find("Shader Graphs/Decal");
            if (s != null) return s;

            Material refDecal = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacOps/Materials/Arena/Decals/Decal_ScorchMark.mat");
            if (refDecal != null && refDecal.shader != null) return refDecal.shader;

            Shader urpFallback = Shader.Find("Universal Render Pipeline/Lit");
            if (urpFallback == null) throw new InvalidOperationException("Unable to resolve Shader Graphs/Decal or URP Lit shader.");
            return urpFallback;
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
            Vector2 tiling)
        {
            mat.SetColor(BaseColorId, baseColor);
            mat.SetTexture(BaseMapId, baseMap);
            mat.SetTextureScale(BaseMapId, tiling);

            if (normalMap != null && bumpScale > 0.001f)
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

            if (occlusionMap != null && occlusionStrength > 0.001f)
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
            mat.SetFloat("_Cull", 2f);
            mat.enableInstancing = true;
        }

        private static Material LoadOrCreateMaterial(string assetPath, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException($"Shader not found: {shaderName}");
            return LoadOrCreateMaterial(assetPath, shader);
        }

        private static Material LoadOrCreateMaterial(string assetPath, Shader shader)
        {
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

        public static void EnsureFolder(string assetFolderPath)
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

        public static Transform CreateGroup(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            if (parent != null) go.layer = parent.gameObject.layer;
            return go.transform;
        }

        public static Transform FindDeepChild(Transform root, string exactName)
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

        public static Color ParseHex(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color c)) return c;
            return fallback;
        }

        private static Texture2D LoadTex(string path)
        {
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Dictionary<string, object> LoadJsonObject(string assetPath)
        {
            string fullPath = Path.GetFullPath(assetPath);
            if (!File.Exists(fullPath)) throw new FileNotFoundException($"Missing manifest: {assetPath}", fullPath);
            string raw = File.ReadAllText(fullPath, Encoding.UTF8);
            return SimpleJson.Parse(raw) as Dictionary<string, object>
                ?? throw new InvalidOperationException($"Manifest root is not a JSON object: {assetPath}");
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key) =>
            (d != null && d.TryGetValue(key, out object v)) ? v as Dictionary<string, object> : null;

        private static List<object> GetList(Dictionary<string, object> d, string key) =>
            (d != null && d.TryGetValue(key, out object v)) ? v as List<object> : null;

        private static string GetString(Dictionary<string, object> d, string key, string fallback = null) =>
            (d != null && d.TryGetValue(key, out object v) && v != null) ? (v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture)) : fallback;

        private static float GetFloat(Dictionary<string, object> d, string key, float fallback = 0f)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            if (v is double dbl) return (float)dbl;
            if (v is long l) return l;
            return fallback;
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

        private sealed class SimpleJson
        {
            private readonly string _src;
            private int _pos;
            private SimpleJson(string src) { _src = src; }
            public static object Parse(string json) => new SimpleJson(json).ParseValue();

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

    /// <summary>
    /// Idempotent Phase 17 Editor builder for the brand-new 112m x 112m Classic 3-Lane Military Port FFA Hero Map
    /// <c>Assets/TacOps/Scenes/HarborDepot.unity</c> ("7号港务货场 / HARBOR DEPOT").
    /// <list type="bullet">
    ///   <item>Center Lane: 36m x 30m 2-Story Transit Sorting Warehouse with open-web overhead steel trusses,
    ///     galvanized HVAC ducts, high-bay LED lamps, sunlit double-height atriums, 4 wide steel staircases,
    ///     central 2F skybridge, panoramic anti-glare glass dispatch office, and 25 breachable soft walls.</item>
    ///   <item>West Lane: Motor Pool &amp; Loading Apron with 4 angled tactical flatbed trucks, single-story
    ///     breachable checkpoint shed (+3 soft walls = 28 total), walkable <c>HD_GuardTower</c> (<c>Y=4.0m</c>),
    ///     diesel generators, forklifts, and waist-high vaultable <c>HD_HescoBarrier</c> lines (<c>1.15m</c>).</item>
    ///   <item>East Lane: ISO Container Maze &amp; Crane Yard mixing all 4 weathered paint variants
    ///     (<c>Navy</c>, <c>Olive</c>, <c>OxideRed</c>, <c>Tan</c>) across multi-tier stacks, pass-through
    ///     tunnels, elevated 2nd-tier steel overpass catwalk (<c>Y=3.2m</c>), and NE <c>HD_GuardTower</c> (<c>Y=4.0m</c>).</item>
    ///   <item>North &amp; South Approach Courtyards: 30 gunfire-aware FFA spawns (22 ground + 8 elevated),
    ///     60 <see cref="TacOpsCoverPoint"/> nodes, 6 <c>PF_ResupplyStation</c> armory crates, 50 URP ground
    ///     weathering decals, and a full exterior skyline ring (4 port gantry cranes, 5 warehouse blocks,
    ///     3 silo clusters, 320m coastal mountain ridge opening onto a <c>+Z</c> harbor water channel).</item>
    /// </list>
    /// Batchmode entrypoint: <c>-executeMethod TacOps.Editor.TacOpsHarborDepotBuilder.BuildAll</c>
    /// Menu: <c>TacOps/Build HarborDepot Scene (112m 3-Lane)</c>
    /// </summary>
    public static class TacOpsHarborDepotBuilder
    {
        public const string ScenePath = "Assets/TacOps/Scenes/HarborDepot.unity";
        public const string NavMeshAssetPath = "Assets/TacOps/Scenes/HarborDepot_NavMesh.asset";

        private const float MapHalfExtent = 56.0f;
        private const float PerimeterWallHeight = 3.60f;
        private const float SecondFloorY = 3.30f;
        private const float RoofTrussY = 6.60f;
        private const float WindowSillOffsetY = 0.90f;
        private const float EastCatwalkY = 3.20f;
        private const float EastCatwalkX = 36.0f;

        private sealed class HarborBuildStats
        {
            public int TexturesConfigured;
            public int MaterialsBuilt;
            public int ModelsRemapped;
            public int SoftWallsDrywall;
            public int SoftWallsWood;
            public int DestructibleDoors;
            public int BreakableGlass;
            public int TacticalTrucks;
            public int Forklifts;
            public int HescoBarriers;
            public int Generators;
            public int CableSpools;
            public int WeatheredContainers;
            public int GuardTowers;
            public int HighBayLights;
            public int CeilingTrusses;
            public int VentDucts;
            public int WeatheringDecals;
            public int ExplosiveBarrels;
            public int PropaneTanks;
            public int FireExtinguishers;
            public int WoodCrates;
            public int OfficeDesks;
            public int SteelShelves;
            public int ArmoryStations;
            public int SpawnsGround;
            public int SpawnsElevated;
            public int CoverPoints;
            public int BreachAudioClipsBound;
            public int BreachAudioClipsNull;
            public bool NavMeshValid;
            public int NavPathsVerified;
            public int NavPathsTotal;
            public int AudioListeners;
            public int DefaultMaterials;
            public int PinkShaders;
            public int MissingScripts;
            public readonly List<string> Notes = new List<string>();
        }

        [MenuItem("TacOps/Build HarborDepot Scene (112m 3-Lane)")]
        public static void BuildAll()
        {
            string report = BuildAllAndReturnReport();
            Debug.Log(report);
        }

        public static string BuildAllAndReturnReport()
        {
            HarborBuildStats stats = new HarborBuildStats();

            HarborDepotMaterialLibrary.EnsureFolder("Assets/TacOps/Scenes");

            // 1. Build/refresh all HarborDepot 1K PBR materials, 4 container paint variants, 4 RGBA decals & remap 14 FBXs
            bool kitOk = HarborDepotMaterialLibrary.EnsureMaterialsAndRemapModels(
                out _,
                out _,
                out stats.TexturesConfigured,
                out stats.MaterialsBuilt,
                out stats.ModelsRemapped);
            if (!kitOk)
            {
                throw new InvalidOperationException($"Missing HarborDepot asset manifest at {HarborDepotMaterialLibrary.ManifestPath}");
            }

            // 2. Ensure shared modular BreachHouse destructible & arch prefabs exist (works even if run standalone!)
            Dictionary<string, GameObject> bhPrefabs = TacOpsBreachHouseBuilder.EnsureSharedPrefabs();

            // 3. Assemble 112m x 112m 3-Lane HarborDepot.unity + Bake Continuous Layer-10 NavMesh
            AssembleHarborDepotScene(bhPrefabs, stats);

            // 4. Register [BreachHouse.unity, HarborDepot.unity, Killhouse_Main.unity] in EditorBuildSettings.asset
            HarborDepotMaterialLibrary.RegisterAllBuildSettingsScenes(ScenePath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            return FormatReport(stats);
        }

        private static void AssembleHarborDepotScene(
            Dictionary<string, GameObject> bhPrefabsInput,
            HarborBuildStats stats)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Re-acquire fresh live AssetDatabase references immediately after NewScene()
            Dictionary<string, Material> hdMats = HarborDepotMaterialLibrary.ReloadFreshMaterials();
            Dictionary<string, Material> decalMats = HarborDepotMaterialLibrary.ReloadFreshDecalMaterials();
            Dictionary<string, Material> arenaMats = LoadArenaMaterialLookup();

            TacOpsUiAssetsSO uiAssets = AssetDatabase.LoadAssetAtPath<TacOpsUiAssetsSO>(TacOpsUiAssetsSO.DefaultAssetPath)
                ?? TacOpsUiAssembler.EnsureUiAssetsSO();
            TacOpsAudioLibrarySO audioLibrary = AssetDatabase.LoadAssetAtPath<TacOpsAudioLibrarySO>(TacOpsSceneBuilder.AudioLibraryPath);
            Material skyboxMat = AssetDatabase.LoadAssetAtPath<Material>(TacOpsSceneBuilder.SkyboxMatPath);

            Material decalBulletConcrete = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacOps/Materials/Arena/Decals/Decal_BulletConcrete.mat");
            Material decalBulletMetal = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacOps/Materials/Arena/Decals/Decal_BulletMetal.mat");
            Material decalScorch = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacOps/Materials/Arena/Decals/Decal_ScorchMark.mat");

            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Player/TacOps_Player.prefab");
            GameObject resupplyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Props/PF_ResupplyStation.prefab");

            if (playerPrefab == null || resupplyPrefab == null || audioLibrary == null || skyboxMat == null)
            {
                throw new InvalidOperationException("Prerequisite core assets missing! Run 'TacOps/Build Iron Killhouse Scene' first.");
            }

            // Reload fresh BreachHouse prefab handles
            var pf = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            foreach (string k in new List<string>(bhPrefabsInput.Keys))
            {
                string path = AssetDatabase.GetAssetPath(bhPrefabsInput[k]);
                pf[k] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }

            GameObject fbxPassThrough = LoadFbx("Assets/TacOps/Models/Arena/ShippingContainer_PassThrough.fbx");
            GameObject fbxJersey = LoadFbx("Assets/TacOps/Models/Arena/JerseyBarrier_Concrete.fbx");
            GameObject fbxSandbag = LoadFbx("Assets/TacOps/Models/Arena/SandbagWall_Curved.fbx");
            GameObject fbxMilCrates = LoadFbx("Assets/TacOps/Models/Arena/MilitaryCrate_Stack.fbx");
            GameObject fbxCatwalkPlat = LoadFbx("Assets/TacOps/Models/Arena/SteelCatwalk_Platform.fbx");
            GameObject fbxCatwalkStairs = LoadFbx("Assets/TacOps/Models/Arena/SteelCatwalk_Stairs.fbx");
            GameObject fbxFloodlight = LoadFbx("Assets/TacOps/Models/Arena/FloodlightTower.fbx");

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

            // Root organizational hierarchy
            GameObject archRoot = new GameObject("Architecture_Static_L10");
            archRoot.layer = TacOpsLayers.Environment;
            GameObject destructRoot = new GameObject("Destructibles_Breachables_L11");
            destructRoot.layer = TacOpsLayers.Destructible;
            GameObject propsRoot = new GameObject("Physics_Sandbox_Props_L11");
            propsRoot.layer = TacOpsLayers.Destructible;
            GameObject decorRoot = new GameObject("Overhead_Fixtures_And_Decals_L0");
            decorRoot.layer = TacOpsLayers.Default;
            GameObject skylineRoot = new GameObject("Skyline_Distant_Horizon_L0");
            skylineRoot.layer = TacOpsLayers.Default;
            GameObject lightingRoot = new GameObject("Lighting_And_Atmosphere");
            GameObject tacticalRoot = new GameObject("Tactical_Navigation");
            GameObject managersRoot = new GameObject("TacOps_Managers");

            Transform groundGrp = HarborDepotMaterialLibrary.CreateGroup(archRoot.transform, "Ground_Slabs_112x112");
            Transform perimeterGrp = HarborDepotMaterialLibrary.CreateGroup(archRoot.transform, "Compound_Perimeter_112x112");
            Transform center1FGrp = HarborDepotMaterialLibrary.CreateGroup(archRoot.transform, "CenterLane_Warehouse_1F");
            Transform center2FGrp = HarborDepotMaterialLibrary.CreateGroup(archRoot.transform, "CenterLane_Warehouse_2F");
            Transform centerRoofGrp = HarborDepotMaterialLibrary.CreateGroup(archRoot.transform, "CenterLane_Roof_Skylights");
            Transform pillarsGrp = HarborDepotMaterialLibrary.CreateGroup(archRoot.transform, "Structural_Pillars");
            Transform westLaneGrp = HarborDepotMaterialLibrary.CreateGroup(archRoot.transform, "WestLane_MotorPool_Apron");
            Transform eastLaneGrp = HarborDepotMaterialLibrary.CreateGroup(archRoot.transform, "EastLane_ContainerMaze_CraneYard");
            Transform southYardGrp = HarborDepotMaterialLibrary.CreateGroup(archRoot.transform, "South_Approach_Courtyard");
            Transform northYardGrp = HarborDepotMaterialLibrary.CreateGroup(archRoot.transform, "North_Quay_Courtyard");

            Transform softWallsGrp = HarborDepotMaterialLibrary.CreateGroup(destructRoot.transform, "SoftWalls_28");
            Transform doorsGrp = HarborDepotMaterialLibrary.CreateGroup(destructRoot.transform, "KickableDoors_10");
            Transform glassGrp = HarborDepotMaterialLibrary.CreateGroup(destructRoot.transform, "BreakableGlass_17");
            Transform fixturesGrp = HarborDepotMaterialLibrary.CreateGroup(decorRoot.transform, "Overhead_Trusses_Ducts_HighBayLights");
            Transform decalsGrp = HarborDepotMaterialLibrary.CreateGroup(decorRoot.transform, "Ground_Weathering_Decals_50");
            Transform practicalLightsGrp = HarborDepotMaterialLibrary.CreateGroup(lightingRoot.transform, "Practical_Interior_LightPools");

            // -----------------------------------------------------------------
            // A. Seamless Segmented Flush Ground Slabs (112m x 112m, top Y = 0.000m, zero z-fighting!)
            // -----------------------------------------------------------------
            BuildGroundSlabs(groundGrp, hdMats);

            // -----------------------------------------------------------------
            // B. Industrial Concrete Blast Perimeter Walls (+/-56m, 3.60m tall) + North/South Port Gates
            // -----------------------------------------------------------------
            BuildPerimeterWallsAndGates(perimeterGrp, hdMats, fbxFloodlight, arenaMats);

            // -----------------------------------------------------------------
            // C. CENTER LANE — 36m x 30m 2-Story Transit Sorting Warehouse (X: -18..+18, Z: -15..+15)
            //    4 Wide Staircases, 2 Double-Height Sunlit Atriums, Central Skybridge, Glass Dispatch Office,
            //    Overhead HD_CeilingTruss_8m + HD_VentDuct_8m + HD_HighBayLight Fixtures, 23 Breachable Soft Walls
            // -----------------------------------------------------------------
            BuildCenterWarehouse(
                pf,
                center1FGrp,
                center2FGrp,
                centerRoofGrp,
                pillarsGrp,
                softWallsGrp,
                doorsGrp,
                glassGrp,
                fixturesGrp,
                practicalLightsGrp,
                hdMats,
                fbxJersey,
                arenaMats,
                stats);

            // -----------------------------------------------------------------
            // D. WEST LANE — Motor Pool & Loading Apron (X: -56..-18, Z: -40..+40)
            //    4 Angled Tactical Flatbed Trucks, Breachable Checkpoint Shed (+3 Soft Walls),
            //    Walkable HD_GuardTower (Y=4.0m w/ 32 deg Steel Staircase), Hesco Vault Lines, Generators
            // -----------------------------------------------------------------
            BuildWestMotorPoolLane(
                pf,
                westLaneGrp,
                pillarsGrp,
                softWallsGrp,
                doorsGrp,
                glassGrp,
                fixturesGrp,
                practicalLightsGrp,
                tacticalRoot.transform,
                hdMats,
                fbxJersey,
                fbxSandbag,
                fbxMilCrates,
                arenaMats,
                stats);

            // -----------------------------------------------------------------
            // E. EAST LANE — ISO Container Maze & Crane Yard (X: +18..+56, Z: -40..+40)
            //    All 4 Paint Variants (Navy/Olive/OxideRed/Tan), Multi-Tier Stacks, Pass-Through Tunnels,
            //    Elevated 2nd-Tier Steel Sniper Overpass (Y=3.20m), NE HD_GuardTower (Y=4.0m w/ Stairs)
            // -----------------------------------------------------------------
            BuildEastContainerLane(
                eastLaneGrp,
                practicalLightsGrp,
                tacticalRoot.transform,
                hdMats,
                fbxPassThrough,
                fbxCatwalkPlat,
                fbxCatwalkStairs,
                fbxJersey,
                fbxSandbag,
                fbxMilCrates,
                arenaMats,
                stats);

            // -----------------------------------------------------------------
            // F. SOUTH & NORTH APPROACH COURTYARDS (Z: -56..-15 & +15..+56)
            // -----------------------------------------------------------------
            BuildSouthAndNorthCourtyards(
                southYardGrp,
                northYardGrp,
                practicalLightsGrp,
                hdMats,
                fbxPassThrough,
                fbxJersey,
                fbxSandbag,
                fbxMilCrates,
                arenaMats,
                stats);

            // -----------------------------------------------------------------
            // G. 6 Widely Distributed Armory Resupply Stations (2 Indoor, 2 West/East, 2 South/North)
            // -----------------------------------------------------------------
            Transform[] armoryStations = PlaceArmoryStations(propsRoot.transform, resupplyPrefab, stats);

            // -----------------------------------------------------------------
            // H. Interactive Physics Sandbox Toys (16 Barrels, 14 Propane, 12 Extinguishers, 24 Crates, 6 Desks, 6 Shelves)
            // -----------------------------------------------------------------
            PlacePhysicsSandboxProps(pf, propsRoot.transform, stats);

            // -----------------------------------------------------------------
            // I. 50 URP DecalProjector Ground Weathering Storytelling Decals
            // -----------------------------------------------------------------
            PlaceGroundWeatheringDecals(decalsGrp, decalMats, stats);

            // -----------------------------------------------------------------
            // J. Epic Exterior Distant Skyline Ring (Zero Empty Void!)
            //    Coastal Mountain Ring + Harbor +Z Bay Water + 4 Gantry Cranes + 5 Warehouses + 3 Silo Clusters
            // -----------------------------------------------------------------
            BuildExteriorHarborSkyline(skylineRoot.transform, hdMats);

            // -----------------------------------------------------------------
            // K. Cinematic Golden-Afternoon Daylight Lighting, Atmospheric Fog, ACES Volume & Baked Probes
            // -----------------------------------------------------------------
            ConfigureHarborLighting(lightingRoot.transform, skyboxMat);

            // -----------------------------------------------------------------
            // L. Player Spawn (Hero Framing), Player Prefab Instance & Title Orbit Camera
            // -----------------------------------------------------------------
            GameObject playerSpawnGo = new GameObject("PlayerSpawnPoint");
            playerSpawnGo.transform.SetParent(tacticalRoot.transform, false);
            playerSpawnGo.transform.position = new Vector3(0f, 0.10f, -40.5f);
            playerSpawnGo.transform.rotation = Quaternion.identity; // Faces +Z North straight down BAY 07 hero sightline!

            GameObject playerInstance = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerInstance.name = "TacOps_Player";
            playerInstance.transform.SetPositionAndRotation(playerSpawnGo.transform.position, playerSpawnGo.transform.rotation);

            Camera mainCamera = HarborDepotMaterialLibrary.FindDeepChild(playerInstance.transform, "MainCamera").GetComponent<Camera>();
            Camera viewmodelCamera = HarborDepotMaterialLibrary.FindDeepChild(playerInstance.transform, "ViewmodelCamera").GetComponent<Camera>();
            Camera uiCamera = HarborDepotMaterialLibrary.FindDeepChild(playerInstance.transform, "UICamera").GetComponent<Camera>();
            Transform cameraEffectsHolder = HarborDepotMaterialLibrary.FindDeepChild(playerInstance.transform, "CameraEffectsHolder");
            CinemachineBrain mainCameraBrain = mainCamera.GetComponent<CinemachineBrain>();

            // Raise far clip plane to 720m so the 320m-crest (418m outer) coastal mountain ring never clips from any corner
            mainCamera.farClipPlane = HarborDepotMaterialLibrary.DefaultCameraFarClip;

            UniversalAdditionalCameraData mainUacd = mainCamera.GetUniversalAdditionalCameraData();
            mainUacd.renderPostProcessing = true;
            mainUacd.cameraStack.Clear();
            mainUacd.cameraStack.Add(viewmodelCamera);
            mainUacd.cameraStack.Add(uiCamera);

            if (mainCamera.GetComponent<TacOps.Audio.TacOpsAudioLimiter>() == null)
            {
                mainCamera.gameObject.AddComponent<TacOps.Audio.TacOpsAudioLimiter>();
            }

            // Title Orbit Camera sweeping cinematically across the 112m x 112m 3-lane port + gantry cranes + sea channel
            GameObject orbitCenterGo = new GameObject("OrbitCenterPoint");
            orbitCenterGo.transform.SetParent(tacticalRoot.transform, false);
            orbitCenterGo.transform.position = new Vector3(0f, 4.4f, 0f);

            GameObject orbitCamGo = new GameObject("TitleOrbitCam");
            orbitCamGo.transform.SetParent(tacticalRoot.transform, false);
            float startRad = -114f * Mathf.Deg2Rad;
            orbitCamGo.transform.position = orbitCenterGo.transform.position + new Vector3(Mathf.Cos(startRad) * 56.0f, 24.5f, Mathf.Sin(startRad) * 56.0f);
            orbitCamGo.transform.LookAt(orbitCenterGo.transform.position + Vector3.up * 0.6f, Vector3.up);
            CinemachineCamera titleOrbitCam = orbitCamGo.AddComponent<CinemachineCamera>();
            LensSettings orbitLens = titleOrbitCam.Lens;
            orbitLens.FieldOfView = 56f;
            orbitLens.NearClipPlane = 0.12f;
            orbitLens.FarClipPlane = HarborDepotMaterialLibrary.DefaultCameraFarClip;
            titleOrbitCam.Lens = orbitLens;
            titleOrbitCam.Priority = 20;

            // -----------------------------------------------------------------
            // M. 60 Tactical CoverPoints + 30 Gunfire-Aware FFA Spawn Points (22 Ground + 8 Elevated)
            // -----------------------------------------------------------------
            List<TacOpsCoverPoint> coverPoints = PlaceCoverPoints(tacticalRoot.transform, stats);
            TacOpsHarborRoutes.Populate(coverPoints);
            stats.CoverPoints = coverPoints.Count;
            CreateFfaSpawnPoints(tacticalRoot.transform, out Transform[] primarySpawns, out Transform[] flankSpawns, stats);

            // -----------------------------------------------------------------
            // N. Complete UI Root, WorldDamagePopup & Core Gameplay Managers
            // -----------------------------------------------------------------
            TacOpsUiAssembler.BuildResult uiResult = TacOpsUiAssembler.BuildCompleteUi(uiAssets, uiCamera, parent: null, ensureEventSystem: true);
            if (uiResult.HudCanvas != null && uiResult.HudCanvas.GetComponent<TacOpsWorldDamagePopup>() == null)
            {
                TacOpsWorldDamagePopup popup = uiResult.HudCanvas.gameObject.AddComponent<TacOpsWorldDamagePopup>();
                popup.Configure(uiResult.HudCanvas, uiAssets);
            }

            GameObject debrisPoolGo = new GameObject("TacOps_DebrisPool");
            debrisPoolGo.transform.SetParent(managersRoot.transform, false);
            debrisPoolGo.AddComponent<TacOpsDebrisPool>();

            GameObject audioGo = new GameObject("TacOps_AudioManager");
            audioGo.transform.SetParent(managersRoot.transform, false);
            TacOpsAudioManager audioMgr = audioGo.AddComponent<TacOpsAudioManager>();
            SerializedObject audioSo = new SerializedObject(audioMgr);
            audioSo.FindProperty("library").objectReferenceValue = audioLibrary;
            audioSo.ApplyModifiedPropertiesWithoutUndo();
            stats.BreachAudioClipsBound = TacOpsSceneBuilder.BindBreachAudioClips(audioMgr, out stats.BreachAudioClipsNull);

            GameObject vfxGo = new GameObject("TacOps_VfxManager");
            vfxGo.transform.SetParent(managersRoot.transform, false);
            TacOpsVfxManager vfxMgr = vfxGo.AddComponent<TacOpsVfxManager>();
            vfxMgr.SetDecalMaterials(decalBulletConcrete, decalBulletMetal, decalScorch);
            SerializedObject vfxSo = new SerializedObject(vfxMgr);
            SerializedProperty tracerProp = vfxSo.FindProperty("tracerSpeed");
            if (tracerProp != null) tracerProp.floatValue = 560f;
            vfxSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(vfxMgr);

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

            GameObject enemyContainerGo = new GameObject("Enemies_Runtime");
            enemyContainerGo.transform.SetParent(managersRoot.transform, false);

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

            GameObject loopGo = new GameObject("TacOps_GameLoop");
            loopGo.transform.SetParent(managersRoot.transform, false);
            loopGo.AddComponent<TacOpsArmoryShop>();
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
            loopSo.FindProperty("orbitRadius").floatValue = 56.0f;
            loopSo.FindProperty("orbitHeight").floatValue = 24.5f;
            loopSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(gameLoop);

            // -----------------------------------------------------------------
            // O. Bake & Verify Continuous Layer-10 NavMesh (112x112m + 4 Stairs + 2F + East Catwalk + 2 GuardTowers)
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

        // =====================================================================
        // A. Ground Slabs & B. Perimeter Security Walls
        // =====================================================================

        private static void BuildGroundSlabs(Transform parent, Dictionary<string, Material> hdMats)
        {
            // Single seamless master BoxCollider on Layer 10 (top strictly at Y = 0.000m, zero physics seam edges!)
            GameObject masterCol = new GameObject("HarborDepot_GroundMasterCollider_112x112");
            masterCol.layer = TacOpsLayers.Environment;
            masterCol.isStatic = true;
            masterCol.transform.SetParent(parent, false);
            masterCol.transform.position = new Vector3(0f, -0.5f, 0f);
            BoxCollider mb = masterCol.AddComponent<BoxCollider>();
            mb.size = new Vector3(112.5f, 1.0f, 112.5f);

            // 5 non-overlapping flush visual slabs differentiating all 3 lanes & indoor sorting hall
            HarborDepotMaterialLibrary.CreateVisualBox(
                "Slab_WestLane_MotorPoolAsphalt", parent,
                new Vector3(-37.125f, -0.5f, 0f), Quaternion.identity,
                new Vector3(38.25f, 1.0f, 112.5f), hdMats["Mat_HD_MotorPoolLane"], castShadows: false);

            HarborDepotMaterialLibrary.CreateVisualBox(
                "Slab_EastLane_ContainerPad", parent,
                new Vector3(+37.125f, -0.5f, 0f), Quaternion.identity,
                new Vector3(38.25f, 1.0f, 112.5f), hdMats["Mat_HD_ContainerPad"], castShadows: false);

            HarborDepotMaterialLibrary.CreateVisualBox(
                "Slab_Center_WarehouseFloor", parent,
                new Vector3(0f, -0.5f, 0f), Quaternion.identity,
                new Vector3(36.0f, 1.0f, 30.0f), hdMats["Mat_HD_WarehouseFloor"], castShadows: false);

            HarborDepotMaterialLibrary.CreateVisualBox(
                "Slab_South_CourtyardApron", parent,
                new Vector3(0f, -0.5f, -35.625f), Quaternion.identity,
                new Vector3(36.0f, 1.0f, 41.25f), hdMats["Mat_HD_PortAsphaltYard"], castShadows: false);

            HarborDepotMaterialLibrary.CreateVisualBox(
                "Slab_North_QuayApron", parent,
                new Vector3(0f, -0.5f, +35.625f), Quaternion.identity,
                new Vector3(36.0f, 1.0f, 41.25f), hdMats["Mat_HD_PortAsphaltYard"], castShadows: false);
        }

        private static void BuildPerimeterWallsAndGates(
            Transform parent,
            Dictionary<string, Material> hdMats,
            GameObject fbxFloodlight,
            Dictionary<string, Material> arenaMats)
        {
            Material wallMat = hdMats["Mat_HD_PerimeterWall"];
            Material concMat = hdMats["Mat_HD_Concrete"];
            Material darkSteel = hdMats["Mat_HD_DarkSteel"];
            Material hazardMat = hdMats["Mat_HD_HazardStripe"];
            Material gateMat = hdMats["Mat_HD_DockGateSteel"];

            const float wallThick = 0.56f;
            const int segsPerSide = 14; // 14 * 8.0m = exact 112.0m!

            for (int i = 0; i < segsPerSide; i++)
            {
                float c = -52.0f + i * 8.0f;

                // South (Z = -56) & North (Z = +56)
                CreatePerimeterPanel($"Perim_South_{i + 1:00}", parent, new Vector3(c, 0f, -MapHalfExtent), 0f, 8.0f, PerimeterWallHeight, wallThick, wallMat, darkSteel, concMat);
                CreatePerimeterPanel($"Perim_North_{i + 1:00}", parent, new Vector3(c, 0f, +MapHalfExtent), 180f, 8.0f, PerimeterWallHeight, wallThick, wallMat, darkSteel, concMat);

                // West (X = -56) & East (X = +56)
                CreatePerimeterPanel($"Perim_West_{i + 1:00}", parent, new Vector3(-MapHalfExtent, 0f, c), 90f, 8.0f, PerimeterWallHeight, wallThick, wallMat, darkSteel, concMat);
                CreatePerimeterPanel($"Perim_East_{i + 1:00}", parent, new Vector3(+MapHalfExtent, 0f, c), -90f, 8.0f, PerimeterWallHeight, wallThick, wallMat, darkSteel, concMat);
            }

            // Reinforced structural concrete pilasters every 16m + 4 corners
            for (int k = 0; k <= 7; k++)
            {
                float p = -56.0f + k * 16.0f;
                HarborDepotMaterialLibrary.CreateVisualBox($"Perim_Pilaster_S_{k:00}", parent, new Vector3(p, PerimeterWallHeight * 0.5f + 0.12f, -MapHalfExtent), Quaternion.identity, new Vector3(0.88f, PerimeterWallHeight + 0.24f, 0.88f), concMat);
                HarborDepotMaterialLibrary.CreateVisualBox($"Perim_Pilaster_N_{k:00}", parent, new Vector3(p, PerimeterWallHeight * 0.5f + 0.12f, +MapHalfExtent), Quaternion.identity, new Vector3(0.88f, PerimeterWallHeight + 0.24f, 0.88f), concMat);
                if (k > 0 && k < 7)
                {
                    HarborDepotMaterialLibrary.CreateVisualBox($"Perim_Pilaster_W_{k:00}", parent, new Vector3(-MapHalfExtent, PerimeterWallHeight * 0.5f + 0.12f, p), Quaternion.identity, new Vector3(0.88f, PerimeterWallHeight + 0.24f, 0.88f), concMat);
                    HarborDepotMaterialLibrary.CreateVisualBox($"Perim_Pilaster_E_{k:00}", parent, new Vector3(+MapHalfExtent, PerimeterWallHeight * 0.5f + 0.12f, p), Quaternion.identity, new Vector3(0.88f, PerimeterWallHeight + 0.24f, 0.88f), concMat);
                }
            }

            // Iconic closed port freight gates embedded into North (Quay Gate) and South (Staging Gate) walls
            BuildDecorativePortGate("PortGate_NorthQuay", parent, new Vector3(0f, 0f, +MapHalfExtent - 0.36f), 180f, gateMat, darkSteel, hazardMat);
            BuildDecorativePortGate("PortGate_SouthEntry", parent, new Vector3(0f, 0f, -MapHalfExtent + 0.36f), 0f, gateMat, darkSteel, hazardMat);
            BuildDecorativePortGate("PortGate_WestMotorEntry", parent, new Vector3(-36f, 0f, -MapHalfExtent + 0.36f), 0f, gateMat, darkSteel, hazardMat);
            BuildDecorativePortGate("PortGate_EastCraneGate", parent, new Vector3(+36f, 0f, +MapHalfExtent - 0.36f), 180f, gateMat, darkSteel, hazardMat);

            // Perimeter security floodlight towers (daytime silhouette framing, corners + lane flanks)
            (string name, Vector3 pos, float yaw)[] floodlights =
            {
                ("Floodlight_SW_Corner", new Vector3(-53.2f, 0f, -53.2f),   45f),
                ("Floodlight_SE_Corner", new Vector3(+53.2f, 0f, -53.2f),  -45f),
                ("Floodlight_NW_Corner", new Vector3(-53.2f, 0f, +53.2f),  135f),
                ("Floodlight_NE_Corner", new Vector3(+53.2f, 0f, +53.2f), -135f),
                ("Floodlight_SouthMid",  new Vector3(-16.5f, 0f, -53.6f),   12f),
                ("Floodlight_NorthMid",  new Vector3(+16.5f, 0f, +53.6f), -168f)
            };
            for (int i = 0; i < floodlights.Length; i++)
            {
                PlaceArenaStaticProp(fbxFloodlight, floodlights[i].name, parent, floodlights[i].pos, floodlights[i].yaw, arenaMats);
            }
        }

        private static void CreatePerimeterPanel(
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            float width,
            float height,
            float thickness,
            Material wallMat,
            Material steelMat,
            Material baseMat)
        {
            GameObject go = new GameObject(name);
            go.layer = TacOpsLayers.Environment;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            // Main concrete blast wall + crisp coping cap + jersey plinth base
            HarborDepotMaterialLibrary.CreateVisualBox("WallBody", go.transform,
                new Vector3(0f, height * 0.5f, 0f), Quaternion.identity,
                new Vector3(width, height, thickness), wallMat);
            HarborDepotMaterialLibrary.CreateVisualBox("BasePlinth", go.transform,
                new Vector3(0f, 0.22f, 0f), Quaternion.identity,
                new Vector3(width, 0.44f, thickness + 0.20f), baseMat, castShadows: false);
            HarborDepotMaterialLibrary.CreateVisualBox("TopCoping", go.transform,
                new Vector3(0f, height + 0.08f, 0f), Quaternion.identity,
                new Vector3(width, 0.16f, thickness + 0.14f), steelMat, castShadows: false);

            BoxCollider col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, height * 0.5f + 0.35f, 0f);
            col.size = new Vector3(width, height + 0.70f, thickness + 0.16f);
        }

        private static void BuildDecorativePortGate(
            string name,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            Material gateMat,
            Material darkSteel,
            Material hazardMat)
        {
            GameObject go = new GameObject(name);
            go.layer = TacOpsLayers.Default;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            HarborDepotMaterialLibrary.CreateVisualBox("GateShutter", go.transform,
                new Vector3(0f, 1.80f, 0f), Quaternion.identity, new Vector3(9.6f, 3.55f, 0.16f), gateMat);
            HarborDepotMaterialLibrary.CreateVisualBox("GateLintelBeam", go.transform,
                new Vector3(0f, 3.85f, 0.12f), Quaternion.identity, new Vector3(11.2f, 0.52f, 0.50f), darkSteel);
            HarborDepotMaterialLibrary.CreateVisualBox("GateHazardBar", go.transform,
                new Vector3(0f, 3.52f, 0.16f), Quaternion.identity, new Vector3(10.0f, 0.20f, 0.18f), hazardMat, castShadows: false);
            HarborDepotMaterialLibrary.CreateVisualBox("GateJamb_L", go.transform,
                new Vector3(-5.05f, 1.95f, 0.10f), Quaternion.identity, new Vector3(0.55f, 3.90f, 0.44f), hazardMat);
            HarborDepotMaterialLibrary.CreateVisualBox("GateJamb_R", go.transform,
                new Vector3(+5.05f, 1.95f, 0.10f), Quaternion.identity, new Vector3(0.55f, 3.90f, 0.44f), hazardMat);
        }

        // =====================================================================
        // C. CENTER LANE — Open-Sided PIER 07 Port Cargo Inspection Canopy & Steel Gantry Overpass
        //    (Distinct maritime architecture: open sunlit steel frame portals, double-deck steel gantry,
        //     maritime container inspection maze, and 2 compact breachable Customs booths — NOT BreachHouse!)
        // =====================================================================

        private static void BuildCenterWarehouse(
            Dictionary<string, GameObject> pf,
            Transform f1Grp,
            Transform f2Grp,
            Transform roofGrp,
            Transform pillarsGrp,
            Transform softWallsGrp,
            Transform doorsGrp,
            Transform glassGrp,
            Transform fixturesGrp,
            Transform lightsGrp,
            Dictionary<string, Material> hdMats,
            GameObject fbxJersey,
            Dictionary<string, Material> arenaMats,
            HarborBuildStats stats)
        {
            Material darkSteelMat = HarborDepotMaterialLibrary.GetMatOrFallback(hdMats, "Mat_HD_DarkSteel");
            Material hazardMat = HarborDepotMaterialLibrary.GetMatOrFallback(hdMats, "Mat_HD_HazardStripe");
            Material navyMat = HarborDepotMaterialLibrary.GetMatOrFallback(hdMats, "Mat_HD_Container_Navy");

            // 1. Open-Sided 1F Maritime Canopy Perimeter: wide sunlit steel drive-through portals with
            //    targeted breachable customs checkpoints & safety bollards (zero claustrophobic BreachHouse walls!)
            //    South Canopy Edge (Z = -15.0): open portals + SW & SE Customs Inspection Checkpoints
            PlaceWindowWithGlass(pf, f1Grp, glassGrp, "PIER_1F_South_BoothWin_W", new Vector3(-13.5f, 0f, -15.0f), 0f, stats);
            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_South_Breach_Wood_W", new Vector3(-10.5f, 0f, -15.0f), 0f, isWood: true, stats);
            PlaceDoorWithFrame(pf, f1Grp, doorsGrp, "PIER_1F_South_CustomsDoor_W", new Vector3(-7.5f, 0f, -15.0f), 0f, stats);
            // X = -4.5 .. +4.5 WIDE 12m OPEN SUNLIT PORT DRIVE-THROUGH!
            PlaceWindowWithGlass(pf, f1Grp, glassGrp, "PIER_1F_South_BoothWin_E", new Vector3(+4.5f, 0f, -15.0f), 0f, stats);
            PlaceDoorWithFrame(pf, f1Grp, doorsGrp, "PIER_1F_South_CustomsDoor_E", new Vector3(+7.5f, 0f, -15.0f), 0f, stats);
            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_South_Breach_Drywall_E", new Vector3(+10.5f, 0f, -15.0f), 0f, isWood: false, stats);

            //    North Quay Canopy Edge (Z = +15.0): wide sunlit harbor crane vista + NW/NE breach screens
            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_North_Breach_Wood_W", new Vector3(-10.5f, 0f, +15.0f), 180f, isWood: true, stats);
            PlaceWindowWithGlass(pf, f1Grp, glassGrp, "PIER_1F_North_BoothWin_W", new Vector3(-7.5f, 0f, +15.0f), 180f, stats);
            PlaceDoorWithFrame(pf, f1Grp, doorsGrp, "PIER_1F_North_CustomsDoor_W", new Vector3(-4.5f, 0f, +15.0f), 180f, stats);
            // X = -1.5 .. +4.5 WIDE 9m OPEN QUAY CRANE VISTA!
            PlaceDoorWithFrame(pf, f1Grp, doorsGrp, "PIER_1F_North_CustomsDoor_E", new Vector3(+7.5f, 0f, +15.0f), 180f, stats);
            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_North_Breach_Wood_E", new Vector3(+10.5f, 0f, +15.0f), 180f, isWood: true, stats);

            //    West & East Canopy Sides (X = -18.0 & +18.0): open steel loading aprons with flanking breach panels
            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_West_Breach_Drywall_S", new Vector3(-18.0f, 0f, -10.5f), 90f, isWood: false, stats);
            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_West_Breach_Wood_N", new Vector3(-18.0f, 0f, +10.5f), 90f, isWood: true, stats);
            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_East_Breach_Wood_S", new Vector3(+18.0f, 0f, -10.5f), -90f, isWood: true, stats);
            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_East_Breach_Drywall_N", new Vector3(+18.0f, 0f, +10.5f), -90f, isWood: false, stats);

            //    Maritime Steel Canopy Fascia & Yellow-Black Hazard Gate Bollards (instant port identity!)
            if (darkSteelMat != null && hazardMat != null)
            {
                float[] gateBeamZs = { -15.0f, +15.0f };
                for (int i = 0; i < gateBeamZs.Length; i++)
                {
                    HarborDepotMaterialLibrary.CreateVisualBox($"PIER_CanopyHeaderBeam_{i}", fixturesGrp,
                        new Vector3(0f, 6.45f, gateBeamZs[i]), Quaternion.identity, new Vector3(36.4f, 0.72f, 0.55f), navyMat ?? darkSteelMat, castShadows: true);
                    HarborDepotMaterialLibrary.CreateVisualBox($"PIER_CanopyHazardTrim_{i}", fixturesGrp,
                        new Vector3(0f, 6.02f, gateBeamZs[i]), Quaternion.identity, new Vector3(36.4f, 0.22f, 0.62f), hazardMat, castShadows: false);
                }
                float[] gateBeamXs = { -18.0f, +18.0f };
                for (int i = 0; i < gateBeamXs.Length; i++)
                {
                    HarborDepotMaterialLibrary.CreateVisualBox($"PIER_SideCanopyBeam_{i}", fixturesGrp,
                        new Vector3(gateBeamXs[i], 6.45f, 0f), Quaternion.identity, new Vector3(0.55f, 0.72f, 30.4f), navyMat ?? darkSteelMat, castShadows: true);
                    HarborDepotMaterialLibrary.CreateVisualBox($"PIER_SideHazardTrim_{i}", fixturesGrp,
                        new Vector3(gateBeamXs[i], 6.02f, 0f), Quaternion.identity, new Vector3(0.62f, 0.22f, 30.4f), hazardMat, castShadows: false);
                }
            }

            // 2. Interior 1F Breachable Customs Inspection Dividers (compact & open-air, NOT office walls!)
            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_CustomsDivW_S", new Vector3(-3.0f, 0f, -10.5f), 90f, isWood: false, stats);
            PlaceDoorWithFrame(pf, f1Grp, doorsGrp, "PIER_1F_CustomsDoorW_S", new Vector3(-3.0f, 0f, -7.5f), 90f, stats);
            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_CustomsDivW_N", new Vector3(-3.0f, 0f, +10.5f), 90f, isWood: true, stats);

            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_CustomsDivE_S", new Vector3(+3.0f, 0f, -10.5f), -90f, isWood: true, stats);
            PlaceDoorWithFrame(pf, f1Grp, doorsGrp, "PIER_1F_CustomsDoorE_N", new Vector3(+3.0f, 0f, +7.5f), -90f, stats);
            PlaceSoftWall(pf, softWallsGrp, "PIER_1F_CustomsDivE_N", new Vector3(+3.0f, 0f, +10.5f), -90f, isWood: false, stats);

            // 3. 4 Wide Industrial Steel Staircases (1F Y=0.00 -> 2F Gantry Deck Y=3.30m)
            PlacePrefab(pf["Arch_Staircase"], "WH_Stair_NW_1F_To_2F", f1Grp, new Vector3(-16.2f, 0f, +6.60f), 0f);
            PlacePrefab(pf["Arch_Staircase"], "WH_Stair_NE_1F_To_2F", f1Grp, new Vector3(+16.2f, 0f, +6.60f), 0f);
            PlacePrefab(pf["Arch_Staircase"], "WH_Stair_SW_1F_To_2F", f1Grp, new Vector3(-16.2f, 0f, -6.60f), 180f);
            PlacePrefab(pf["Arch_Staircase"], "WH_Stair_SE_1F_To_2F", f1Grp, new Vector3(+16.2f, 0f, -6.60f), 180f);

            // 4. 2F Steel Gantry Deck Slabs (Y = 3.30m — Open-Air Maritime Control Overpass & Central Skybridge)
            float[] rowXs = { -15f, -9f, -3f, +3f, +9f, +15f };
            int slabIdx = 0;
            for (int i = 0; i < rowXs.Length; i++)
            {
                slabIdx++;
                PlacePrefab(pf["Arch_FloorSlab"], $"WH_2F_Slab_North_{slabIdx:00}", f2Grp, new Vector3(rowXs[i], SecondFloorY, +12f), 0f);
                slabIdx++;
                PlacePrefab(pf["Arch_FloorSlab"], $"WH_2F_Slab_South_{slabIdx:00}", f2Grp, new Vector3(rowXs[i], SecondFloorY, -12f), 0f);
            }
            float[] bridgeZs = { -6f, 0f, +6f };
            for (int i = 0; i < bridgeZs.Length; i++)
            {
                slabIdx++;
                PlacePrefab(pf["Arch_FloorSlab"], $"WH_2F_Slab_Skybridge_{i + 1:00}", f2Grp, new Vector3(0f, SecondFloorY, bridgeZs[i]), 0f);
            }

            // 5. 2F Open-Air Industrial Guardrails (replaces closed BreachHouse concrete walls with 360° maritime sightlines!)
            float[] railInnerXs = { -13.5f, -10.5f, -7.5f, -4.5f, +4.5f, +7.5f, +10.5f, +13.5f };
            for (int i = 0; i < railInnerXs.Length; i++)
            {
                PlacePrefab(pf["Arch_Railing"], $"WH_2F_NorthCatwalk_Rail_{i + 1:00}", f2Grp, new Vector3(railInnerXs[i], SecondFloorY, +9.0f), 0f);
            }
            float[] bridgeRailZs = { -7.5f, -4.5f, -1.5f, +1.5f, +4.5f, +7.5f };
            for (int i = 0; i < bridgeRailZs.Length; i++)
            {
                PlacePrefab(pf["Arch_Railing"], $"WH_2F_Skybridge_RailW_{i + 1:00}", f2Grp, new Vector3(-3.0f, SecondFloorY, bridgeRailZs[i]), 90f);
                PlacePrefab(pf["Arch_Railing"], $"WH_2F_Skybridge_RailE_{i + 1:00}", f2Grp, new Vector3(+3.0f, SecondFloorY, bridgeRailZs[i]), -90f);
            }

            //    2F South Control Gantry — panoramic glass booth center + open steel railings on wings
            PlacePrefab(pf["Arch_Railing"], "WH_2F_SouthBalc_RailW_1", f2Grp, new Vector3(-13.5f, SecondFloorY, -9.0f), 180f);
            PlacePrefab(pf["Arch_Railing"], "WH_2F_SouthBalc_RailW_2", f2Grp, new Vector3(-10.5f, SecondFloorY, -9.0f), 180f);
            PlaceWindowWithGlass(pf, f2Grp, glassGrp, "WH_2F_Office_InnerWin_W", new Vector3(-7.5f, SecondFloorY, -9.0f), 0f, stats);
            PlaceSoftWall(pf, softWallsGrp, "WH_2F_Office_InnerBreach_W", new Vector3(-4.5f, SecondFloorY, -9.0f), 0f, isWood: true, stats);
            PlaceDoorWithFrame(pf, f2Grp, doorsGrp, "WH_2F_Office_BridgeDoor", new Vector3(-1.5f, SecondFloorY, -9.0f), 0f, stats);
            PlaceSoftWall(pf, softWallsGrp, "WH_2F_Office_InnerBreach_E", new Vector3(+4.5f, SecondFloorY, -9.0f), 0f, isWood: true, stats);
            PlaceWindowWithGlass(pf, f2Grp, glassGrp, "WH_2F_Office_InnerWin_E", new Vector3(+7.5f, SecondFloorY, -9.0f), 0f, stats);
            PlacePrefab(pf["Arch_Railing"], "WH_2F_SouthBalc_RailE_1", f2Grp, new Vector3(+10.5f, SecondFloorY, -9.0f), 180f);
            PlacePrefab(pf["Arch_Railing"], "WH_2F_SouthBalc_RailE_2", f2Grp, new Vector3(+13.5f, SecondFloorY, -9.0f), 180f);

            //    2F South & North Outer Edges: open-air industrial railings + targeted glass sniper ports (NOT solid concrete walls!)
            float[] all12Xs = { -16.5f, -13.5f, -10.5f, -7.5f, -4.5f, -1.5f, +1.5f, +4.5f, +7.5f, +10.5f, +13.5f, +16.5f };
            for (int i = 0; i < all12Xs.Length; i++)
            {
                float x = all12Xs[i];
                if (Mathf.Abs(x) == 7.5f || Mathf.Abs(x) == 1.5f)
                {
                    PlaceWindowWithGlass(pf, f2Grp, glassGrp, $"PIER_2F_SouthPort_{i + 1:00}", new Vector3(x, SecondFloorY, -15.0f), 0f, stats);
                    PlaceWindowWithGlass(pf, f2Grp, glassGrp, $"PIER_2F_NorthPort_{i + 1:00}", new Vector3(x, SecondFloorY, +15.0f), 180f, stats);
                }
                else
                {
                    PlacePrefab(pf["Arch_Railing"], $"PIER_2F_SouthRail_{i + 1:00}", f2Grp, new Vector3(x, SecondFloorY, -15.0f), 0f);
                    PlacePrefab(pf["Arch_Railing"], $"PIER_2F_NorthRail_{i + 1:00}", f2Grp, new Vector3(x, SecondFloorY, +15.0f), 180f);
                }
            }

            //    2F West & East Outer Overlook Railings (open views to Motor Pool & Container Maze!)
            PlacePrefab(pf["Arch_Railing"], "WH_2F_WestExt_Balc_S1", f2Grp, new Vector3(-18.0f, SecondFloorY, -13.5f), 90f);
            PlacePrefab(pf["Arch_Railing"], "WH_2F_WestExt_Balc_S2", f2Grp, new Vector3(-18.0f, SecondFloorY, -10.5f), 90f);
            PlacePrefab(pf["Arch_Railing"], "WH_2F_WestExt_Balc_N1", f2Grp, new Vector3(-18.0f, SecondFloorY, +10.5f), 90f);
            PlacePrefab(pf["Arch_Railing"], "WH_2F_WestExt_Balc_N2", f2Grp, new Vector3(-18.0f, SecondFloorY, +13.5f), 90f);
            PlacePrefab(pf["Arch_Railing"], "WH_2F_EastExt_Balc_S1", f2Grp, new Vector3(+18.0f, SecondFloorY, -13.5f), -90f);
            PlacePrefab(pf["Arch_Railing"], "WH_2F_EastExt_Balc_S2", f2Grp, new Vector3(+18.0f, SecondFloorY, -10.5f), -90f);
            PlacePrefab(pf["Arch_Railing"], "WH_2F_EastExt_Balc_N1", f2Grp, new Vector3(+18.0f, SecondFloorY, +10.5f), -90f);
            PlacePrefab(pf["Arch_Railing"], "WH_2F_EastExt_Balc_N2", f2Grp, new Vector3(+18.0f, SecondFloorY, +13.5f), -90f);

            // 6. Heavy Industrial Steel Gantry Columns (supports the elevated port canopy cleanly)
            float[] pilXs = { -18f, -12f, -9f, -3f, +3f, +9f, +12f, +18f };
            float[] pilZs = { -15f, -9f, +9f, +15f };
            int pIdx = 0;
            for (int xi = 0; xi < pilXs.Length; xi++)
            {
                for (int zi = 0; zi < pilZs.Length; zi++)
                {
                    pIdx++;
                    Vector3 p1Pos = new Vector3(pilXs[xi], 0f, pilZs[zi]);
                    GameObject p1 = PlacePrefab(pf["Arch_Pillar"], $"WH_Pillar_1F_{pIdx:00}", pillarsGrp, p1Pos, 0f);
                    p1.transform.localScale = new Vector3(1f, 0.99f, 1f);
                    PlacePrefab(pf["Arch_Pillar"], $"WH_Pillar_2F_{pIdx:00}", pillarsGrp, new Vector3(pilXs[xi], SecondFloorY, pilZs[zi]), 0f);
                }
            }
            float[] midPilZs = { -3f, +3f };
            float[] midPilXs = { -18f, -3f, +3f, +18f };
            for (int xi = 0; xi < midPilXs.Length; xi++)
            {
                for (int zi = 0; zi < midPilZs.Length; zi++)
                {
                    pIdx++;
                    GameObject p1 = PlacePrefab(pf["Arch_Pillar"], $"WH_MidPillar_1F_{pIdx:00}", pillarsGrp, new Vector3(midPilXs[xi], 0f, midPilZs[zi]), 0f);
                    p1.transform.localScale = new Vector3(1f, 0.99f, 1f);
                    PlacePrefab(pf["Arch_Pillar"], $"WH_MidPillar_2F_{pIdx:00}", pillarsGrp, new Vector3(midPilXs[xi], SecondFloorY, midPilZs[zi]), 0f);
                }
            }

            // 7. Open-Air Maritime Canopy Steel Roof Grid (wide sunlit skylight strips across the entire central hub!)
            float[] roofZs = { -12f, 0f, +12f };
            int rIdx = 0;
            for (int xi = 0; xi < rowXs.Length; xi++)
            {
                for (int zi = 0; zi < roofZs.Length; zi++)
                {
                    if (Mathf.Abs(rowXs[xi]) > 8.5f && Mathf.Abs(rowXs[xi]) < 9.5f && Mathf.Abs(roofZs[zi]) < 1f) continue;
                    rIdx++;
                    PlacePrefab(pf["Arch_RoofTruss"], $"WH_RoofSkylight_{rIdx:00}", roofGrp, new Vector3(rowXs[xi], RoofTrussY, roofZs[zi]), 0f);
                }
            }

            // 8. Overhead Steel Crane Trusses, Vent Ducts & Practical Maritime Sodium High-Bay Lights
            float[] trussSpanXs = { -12f, -4f, +4f, +12f };
            float[] trussRowZs = { -12f, -6f, 0f, +6f, +12f };
            for (int zi = 0; zi < trussRowZs.Length; zi++)
            {
                for (int xi = 0; xi < trussSpanXs.Length; xi++)
                {
                    HarborDepotMaterialLibrary.PlaceHdCeilingTruss(
                        $"WH_Truss_Z{zi + 1}_X{xi + 1}",
                        fixturesGrp,
                        new Vector3(trussSpanXs[xi], RoofTrussY - 0.78f, trussRowZs[zi]),
                        0f,
                        hdMats,
                        castShadows: zi == 1 || zi == 3);
                    stats.CeilingTrusses++;
                }
            }

            float[] ductRowZs = { -9.0f, +9.0f };
            for (int zi = 0; zi < ductRowZs.Length; zi++)
            {
                for (int xi = 0; xi < trussSpanXs.Length; xi++)
                {
                    HarborDepotMaterialLibrary.PlaceHdVentDuct(
                        $"WH_VentDuct_{zi + 1}_X{xi + 1}",
                        fixturesGrp,
                        new Vector3(trussSpanXs[xi], RoofTrussY - 0.85f, ductRowZs[zi]),
                        0f,
                        hdMats);
                    stats.VentDucts++;
                }
            }

            Color warmLed = HarborDepotMaterialLibrary.ParseHex("#FFE6BC", new Color(1.000f, 0.902f, 0.737f, 1f));
            Color coolLed = HarborDepotMaterialLibrary.ParseHex("#D6ECFF", new Color(0.839f, 0.925f, 1.000f, 1f));

            (string name, float x, float z, bool warm, float intensity, float range, bool heroShadow)[] lamps1F =
            {
                ("WH_Lamp_1F_SW",      -10.5f, -12.0f, true,  10.5f, 12.0f, false),
                ("WH_Lamp_1F_SC",        0.0f, -12.0f, false, 10.5f, 12.0f, false),
                ("WH_Lamp_1F_SE",      +10.5f, -12.0f, true,  10.5f, 12.0f, false),
                ("WH_Lamp_1F_BridgeS",   0.0f,  -5.5f, false, 10.5f, 12.0f, false),
                ("WH_Lamp_1F_Center",    0.0f,   0.0f, true,  16.0f, 15.0f, true),
                ("WH_Lamp_1F_BridgeN",   0.0f,  +5.5f, false, 10.5f, 12.0f, false),
                ("WH_Lamp_1F_NW",      -10.5f, +12.0f, false, 10.5f, 12.0f, false),
                ("WH_Lamp_1F_NC",        0.0f, +12.0f, true,  10.5f, 12.0f, false),
                ("WH_Lamp_1F_NE",      +10.5f, +12.0f, false, 10.5f, 12.0f, false)
            };
            for (int i = 0; i < lamps1F.Length; i++)
            {
                var l = lamps1F[i];
                HarborDepotMaterialLibrary.PlaceHdHighBayLight(
                    l.name, fixturesGrp, lightsGrp,
                    l.x, SecondFloorY - 0.28f, l.z, 0f, hdMats,
                    addPracticalLight: true,
                    lightColor: l.warm ? warmLed : coolLed,
                    lightIntensity: l.intensity,
                    lightRange: l.range,
                    emitDropY: 0.28f,
                    castSoftShadows: l.heroShadow);
                stats.HighBayLights++;
            }

            (string name, float x, float z, bool warm, float intensity, float range, bool heroShadow)[] lamps2F =
            {
                ("WH_Lamp_2F_OfficeW",  -6.0f, -12.0f, true,  10.0f, 12.5f, false),
                ("WH_Lamp_2F_OfficeE",  +6.0f, -12.0f, false, 10.0f, 12.5f, false),
                ("WH_Lamp_2F_BalcW",   -14.0f, -12.0f, false, 10.0f, 12.5f, false),
                ("WH_Lamp_2F_BalcE",   +14.0f, -12.0f, true,  10.0f, 12.5f, false),
                ("WH_Lamp_2F_AtriumWS", -9.5f,  -3.5f, true,  16.5f, 15.0f, true),
                ("WH_Lamp_2F_AtriumWN", -9.5f,  +3.5f, false, 11.0f, 13.5f, false),
                ("WH_Lamp_2F_BridgeC",   0.0f,   0.0f, false, 10.0f, 12.5f, false),
                ("WH_Lamp_2F_AtriumES", +9.5f,  -3.5f, false, 16.5f, 15.0f, true),
                ("WH_Lamp_2F_AtriumEN", +9.5f,  +3.5f, true,  11.0f, 13.5f, false),
                ("WH_Lamp_2F_CatW",     -9.5f, +12.0f, true,  10.0f, 12.5f, false),
                ("WH_Lamp_2F_CatC",      0.0f, +12.0f, false, 10.0f, 12.5f, false),
                ("WH_Lamp_2F_CatE",     +9.5f, +12.0f, true,  10.0f, 12.5f, false)
            };
            for (int i = 0; i < lamps2F.Length; i++)
            {
                var l = lamps2F[i];
                HarborDepotMaterialLibrary.PlaceHdHighBayLight(
                    l.name, fixturesGrp, lightsGrp,
                    l.x, RoofTrussY - 0.74f, l.z, 0f, hdMats,
                    addPracticalLight: true,
                    lightColor: l.warm ? warmLed : coolLed,
                    lightIntensity: l.intensity,
                    lightRange: l.range,
                    emitDropY: 0.30f,
                    castSoftShadows: l.heroShadow);
                stats.HighBayLights++;
            }

            // 9. PIER 07 Ground Cargo Inspection Hub: 3 angled shipping containers + forklifts + Hesco inspection lanes!
            HarborDepotMaterialLibrary.PlaceHdContainer("WH_1F_AtriumContainer_Tan", f1Grp, new Vector3(+9.2f, 0f, +2.8f), 10f, HarborContainerVariant.Tan, hdMats);
            HarborDepotMaterialLibrary.PlaceHdContainer("PIER_1F_CanopyContainer_Navy", f1Grp, new Vector3(-9.2f, 0f, +2.6f), -12f, HarborContainerVariant.Navy, hdMats);
            HarborDepotMaterialLibrary.PlaceHdContainer("PIER_1F_CanopyContainer_Oxide", f1Grp, new Vector3(+8.8f, 0f, -9.8f), 84f, HarborContainerVariant.OxideRed, hdMats);
            stats.WeatheredContainers += 3;

            HarborDepotMaterialLibrary.PlaceHdForklift("WH_1F_Forklift_WestAtrium", f1Grp, new Vector3(-8.4f, 0f, -2.6f), 42f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdForklift("WH_1F_Forklift_EastFreight", f1Grp, new Vector3(+10.8f, 0f, -5.2f), -138f, hdMats);
            stats.Forklifts += 2;

            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("WH_1F_CableSpool_NW", f1Grp, new Vector3(-12.6f, 0f, +6.6f), 28f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("WH_1F_CableSpool_SW", f1Grp, new Vector3(-5.8f, 0f, -12.6f), -16f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("WH_1F_CableSpool_NE", f1Grp, new Vector3(+11.8f, 0f, +11.8f), 112f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("WH_1F_CableSpool_SE", f1Grp, new Vector3(+5.6f, 0f, -12.4f), 64f, hdMats);
            stats.CableSpools += 4;

            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("WH_1F_Hesco_WestAtrium", f1Grp, new Vector3(-8.8f, 0f, +6.4f), -14f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("WH_1F_Hesco_CenterMid", f1Grp, new Vector3(0.0f, 0f, -2.8f), 0f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("PIER_1F_Hesco_NorthCrossing", f1Grp, new Vector3(0.0f, 0f, +6.2f), 8f, hdMats);
            stats.HescoBarriers += 3;

            // Extra mid-yard tactical cover breaking up the widest open stretches of West & East yards
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("West_Hesco_MidStretch", f1Grp, new Vector3(-26.8f, 0f, -23.5f), 22f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("East_Hesco_SouthStretch", f1Grp, new Vector3(+26.5f, 0f, -27.2f), -18f, hdMats);
            stats.HescoBarriers += 2;

            // 2F Gantry Skybridge & Overlook micro-cover barriers
            PlaceArenaStaticProp(fbxJersey, "WH_2F_BridgeBarrier_S", f2Grp, new Vector3(-0.6f, SecondFloorY, -2.6f), 10f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "WH_2F_BridgeBarrier_N", f2Grp, new Vector3(+0.6f, SecondFloorY, +2.6f), -10f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "WH_2F_NorthCatBarrier_W", f2Grp, new Vector3(-7.2f, SecondFloorY, +11.8f), 78f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "WH_2F_NorthCatBarrier_E", f2Grp, new Vector3(+7.2f, SecondFloorY, +11.8f), -78f, arenaMats);
        }

        // =====================================================================
        // D. WEST LANE — Motor Pool & Loading Apron (X: -56..-18, Z: -40..+40)
        // =====================================================================

        private static void BuildWestMotorPoolLane(
            Dictionary<string, GameObject> pf,
            Transform grp,
            Transform pillarsGrp,
            Transform softWallsGrp,
            Transform doorsGrp,
            Transform glassGrp,
            Transform fixturesGrp,
            Transform lightsGrp,
            Transform tacticalRoot,
            Dictionary<string, Material> hdMats,
            GameObject fbxJersey,
            GameObject fbxSandbag,
            GameObject fbxMilCrates,
            Dictionary<string, Material> arenaMats,
            HarborBuildStats stats)
        {
            // 4 Hero Angled Military Flatbed Trucks down the convoy corridor
            HarborDepotMaterialLibrary.PlaceHdTacticalTruck("West_Truck_SouthConvoy", grp, new Vector3(-35.5f, 0f, -24.5f), +16f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdTacticalTruck("West_Truck_MidWest", grp, new Vector3(-41.0f, 0f, -2.5f), -14f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdTacticalTruck("West_Truck_MidEast", grp, new Vector3(-28.0f, 0f, +8.5f), +154f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdTacticalTruck("West_Truck_NorthBay", grp, new Vector3(-36.5f, 0f, +28.5f), -26f, hdMats);
            stats.TacticalTrucks += 4;

            // Flankable West HD_GuardTower (Y = 4.00m walkable grating deck + 32 deg staircase climbing from Z=-5.76 -> -12.16)
            HarborDepotMaterialLibrary.PlaceHdGuardTowerWithStairs(
                "West_HD_GuardTower", grp, tacticalRoot, new Vector3(-49.0f, 0f, -14.0f), 0f, hdMats);
            stats.GuardTowers++;

            // Single-Story Breachable Motor Pool Checkpoint Shed (X: -50..-41, Z: +12..+21 -> 9m x 9m, +3 Soft Walls!)
            Transform shedGrp = HarborDepotMaterialLibrary.CreateGroup(grp, "West_Checkpoint_BreachShed");
            // East face (X = -41, facing convoy lane): SoftWall, Door, Open 3m
            PlaceSoftWall(pf, softWallsGrp, "WestShed_East_Drywall", new Vector3(-41.0f, 0f, +13.5f), -90f, isWood: false, stats);
            PlaceDoorWithFrame(pf, shedGrp, doorsGrp, "WestShed_East_Door", new Vector3(-41.0f, 0f, +16.5f), -90f, stats);
            // Z = +19.5 OPEN East entry
            // South face (Z = +12, facing West GuardTower sightline): Concrete, Glass, SoftWall
            PlacePrefab(pf["Arch_Wall"], "WestShed_South_Conc", shedGrp, new Vector3(-48.5f, 0f, +12.0f), 0f);
            PlaceWindowWithGlass(pf, shedGrp, glassGrp, "WestShed_South_Glass", new Vector3(-45.5f, 0f, +12.0f), 0f, stats);
            PlaceSoftWall(pf, softWallsGrp, "WestShed_South_Wood", new Vector3(-42.5f, 0f, +12.0f), 0f, isWood: true, stats);
            // North face (Z = +21): Open, SoftWall, Concrete
            // X = -48.5 OPEN NW flank exit
            PlaceSoftWall(pf, softWallsGrp, "WestShed_North_Drywall", new Vector3(-45.5f, 0f, +21.0f), 180f, isWood: false, stats);
            PlacePrefab(pf["Arch_Wall"], "WestShed_North_Conc", shedGrp, new Vector3(-42.5f, 0f, +21.0f), 180f);
            // West face (X = -50): Concrete, Open, Concrete
            PlacePrefab(pf["Arch_Wall"], "WestShed_West_ConcS", shedGrp, new Vector3(-50.0f, 0f, +13.5f), 90f);
            // Z = +16.5 OPEN West perimeter lane exit
            PlacePrefab(pf["Arch_Wall"], "WestShed_West_ConcN", shedGrp, new Vector3(-50.0f, 0f, +19.5f), 90f);
            // Corner pillars + skylight overhang + single practical high-bay lamp
            Vector2[] shedPillars = { new Vector2(-50f, +12f), new Vector2(-41f, +12f), new Vector2(-50f, +21f), new Vector2(-41f, +21f) };
            for (int i = 0; i < shedPillars.Length; i++)
            {
                PlacePrefab(pf["Arch_Pillar"], $"WestShed_Pillar_{i + 1}", pillarsGrp, new Vector3(shedPillars[i].x, 0f, shedPillars[i].y), 0f);
            }
            PlacePrefab(pf["Arch_RoofTruss"], "WestShed_RoofSkylight", shedGrp, new Vector3(-45.5f, SecondFloorY, +16.5f), 0f);
            HarborDepotMaterialLibrary.PlaceHdHighBayLight(
                "WestShed_HighBayLamp", fixturesGrp, lightsGrp,
                -45.5f, SecondFloorY, +16.5f, 0f, hdMats,
                addPracticalLight: true,
                lightColor: HarborDepotMaterialLibrary.ParseHex("#FFF2DD", Color.white),
                lightIntensity: 9.8f, lightRange: 11.5f, emitDropY: 0.25f);
            stats.HighBayLights++;

            // 6 Waist-High Vaultable HD_HescoBarrier Lines (exact 1.15m height!)
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("West_Hesco_SouthChoke", grp, new Vector3(-28.5f, 0f, -15.0f), +10f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("West_Hesco_OuterSW", grp, new Vector3(-44.0f, 0f, -25.5f), +84f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("West_Hesco_MidLane", grp, new Vector3(-32.5f, 0f, -1.5f), +90f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("West_Hesco_OuterMid", grp, new Vector3(-48.5f, 0f, +3.0f), +8f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("West_Hesco_NorthPush", grp, new Vector3(-24.0f, 0f, +19.5f), -14f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("West_Hesco_NorthApron", grp, new Vector3(-30.0f, 0f, +34.5f), +6f, hdMats);
            stats.HescoBarriers += 6;

            // Diesel Generator Skids, Forklifts, Cable Spools & Framing Weathered Containers
            HarborDepotMaterialLibrary.PlaceHdGeneratorUnit("West_Generator_South", grp, new Vector3(-24.5f, 0f, -29.0f), +90f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdGeneratorUnit("West_Generator_Mid", grp, new Vector3(-51.8f, 0f, +7.8f), +90f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdGeneratorUnit("West_Generator_North", grp, new Vector3(-24.2f, 0f, +29.5f), -90f, hdMats);
            stats.Generators += 3;

            HarborDepotMaterialLibrary.PlaceHdForklift("West_Forklift_SouthDock", grp, new Vector3(-23.2f, 0f, -8.5f), -58f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdForklift("West_Forklift_NorthDock", grp, new Vector3(-22.8f, 0f, +9.8f), +122f, hdMats);
            stats.Forklifts += 2;

            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("West_Spool_SW", grp, new Vector3(-38.0f, 0f, -35.5f), 22f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("West_Spool_Mid", grp, new Vector3(-25.8f, 0f, -0.5f), -35f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("West_Spool_NW", grp, new Vector3(-46.5f, 0f, +31.0f), 74f, hdMats);
            stats.CableSpools += 3;

            // Framing ISO containers along far-west logistics apron
            HarborDepotMaterialLibrary.PlaceHdContainer("West_Container_SW_Olive", grp, new Vector3(-50.8f, 0f, -34.5f), 90f, HarborContainerVariant.Olive, hdMats);
            HarborDepotMaterialLibrary.PlaceHdContainer("West_Container_NW_Tan", grp, new Vector3(-50.8f, 0f, +34.5f), 90f, HarborContainerVariant.Tan, hdMats);
            HarborDepotMaterialLibrary.PlaceHdContainer("West_Container_MidBuffer_Navy", grp, new Vector3(-34.2f, 0f, +16.5f), 4f, HarborContainerVariant.Navy, hdMats);
            stats.WeatheredContainers += 3;

            // Micro-cover jersey barriers, sandbags & crates
            PlaceArenaStaticProp(fbxJersey, "West_Barrier_S1", grp, new Vector3(-21.6f, 0f, -18.5f), 14f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "West_Barrier_Mid1", grp, new Vector3(-35.2f, 0f, -11.5f), -18f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "West_Barrier_Mid2", grp, new Vector3(-21.8f, 0f, +14.8f), -12f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "West_Barrier_N1", grp, new Vector3(-42.5f, 0f, +37.5f), 16f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "West_Sandbag_TowerWatch", grp, new Vector3(-44.0f, 0f, -15.5f), 85f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "West_Sandbag_ShedFlank", grp, new Vector3(-35.8f, 0f, +6.2f), -110f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "West_MilCrates_SW", grp, new Vector3(-52.2f, 0f, -24.5f), 18f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "West_MilCrates_NW", grp, new Vector3(-52.2f, 0f, +26.0f), -22f, arenaMats);
        }

        // =====================================================================
        // E. EAST LANE — ISO Container Maze & Crane Yard (X: +18..+56, Z: -40..+40)
        // =====================================================================

        private static void BuildEastContainerLane(
            Transform grp,
            Transform lightsGrp,
            Transform tacticalRoot,
            Dictionary<string, Material> hdMats,
            GameObject fbxPassThrough,
            GameObject fbxCatwalkPlat,
            GameObject fbxCatwalkStairs,
            GameObject fbxJersey,
            GameObject fbxSandbag,
            GameObject fbxMilCrates,
            Dictionary<string, Material> arenaMats,
            HarborBuildStats stats)
        {
            float tier2Y = HarborDepotMaterialLibrary.ContainerHeightMeters;
            Color warmFill = HarborDepotMaterialLibrary.ParseHex("#FFF1DC", Color.white);
            Color neutralFill = HarborDepotMaterialLibrary.ParseHex("#EEF5FC", Color.white);

            // Multi-tier weathered ISO container maze mixing all 4 paint variants (all alleys >= 3.2m clear!)
            // Keep strip X = +33.0..+39.0, Z = -14.5..+14.5 clear for the elevated steel sniper overpass!
            // Keep strip X = +46.5..+51.5, Z = +15.0..+29.0 clear for the NE GuardTower + staircase!
            (string name, Vector3 pos, float yaw, HarborContainerVariant variant)[] containers =
            {
                // South-East Zone (Z = -34..-15)
                ("East_Cont_SE_Navy_1F",      new Vector3(+28.5f, 0f,     -29.5f),  0f,  HarborContainerVariant.Navy),
                ("East_Cont_SE_Oxide_2F",     new Vector3(+28.5f, tier2Y, -29.5f),  2f,  HarborContainerVariant.OxideRed),
                ("East_Cont_SE_Tan_Flank",    new Vector3(+42.5f, 0f,     -29.0f), 18f,  HarborContainerVariant.Tan),
                ("East_Cont_SE_Olive_Outer",  new Vector3(+50.5f, 0f,     -36.0f), 90f,  HarborContainerVariant.Olive),
                ("East_Cont_SMid_Oxide_1F",   new Vector3(+27.0f, 0f,     -20.0f), -12f, HarborContainerVariant.OxideRed),
                ("East_Cont_SMid_Navy_Outer", new Vector3(+45.5f, 0f,     -18.5f), 86f,  HarborContainerVariant.Navy),

                // Mid-East West Corridor (X = +22..+32, flanking Warehouse & Overpass)
                ("East_Cont_MidW_Olive_1F",   new Vector3(+26.5f, 0f,     -10.0f), 90f,  HarborContainerVariant.Olive),
                ("East_Cont_MidW_Tan_2F",     new Vector3(+26.5f, tier2Y, -10.0f), 88f,  HarborContainerVariant.Tan),
                ("East_Cont_MidW_Navy_1F",    new Vector3(+26.5f, 0f,      +9.5f), 90f,  HarborContainerVariant.Navy),
                ("East_Cont_MidW_Oxide_2F",   new Vector3(+26.5f, tier2Y,  +9.5f), 92f,  HarborContainerVariant.OxideRed),

                // Mid-East Outer Corridor (X = +41..+52, flanking East Perimeter)
                ("East_Cont_MidE_Oxide_1F",   new Vector3(+45.5f, 0f,      -6.5f), 90f,  HarborContainerVariant.OxideRed),
                ("East_Cont_MidE_Olive_2F",   new Vector3(+45.5f, tier2Y,  -6.5f), 90f,  HarborContainerVariant.Olive),
                ("East_Cont_MidE_Tan_1F",     new Vector3(+45.0f, 0f,      +6.0f), 82f,  HarborContainerVariant.Tan),

                // North-East Zone (Z = +16..+36)
                ("East_Cont_NE_Tan_1F",       new Vector3(+28.5f, 0f,     +21.5f), +10f, HarborContainerVariant.Tan),
                ("East_Cont_NE_Navy_2F",      new Vector3(+28.5f, tier2Y, +21.5f),  +8f, HarborContainerVariant.Navy),
                ("East_Cont_NE_Olive_1F",     new Vector3(+38.5f, 0f,     +29.5f), -14f, HarborContainerVariant.Olive),
                ("East_Cont_NE_Oxide_North",  new Vector3(+29.0f, 0f,     +34.5f),  0f,  HarborContainerVariant.OxideRed),
                ("East_Cont_NE_Navy_Far",     new Vector3(+48.5f, 0f,     +38.5f),  4f,  HarborContainerVariant.Navy)
            };
            for (int i = 0; i < containers.Length; i++)
            {
                var c = containers[i];
                HarborDepotMaterialLibrary.PlaceHdContainer(c.name, grp, c.pos, c.yaw, c.variant, hdMats);
                stats.WeatheredContainers++;
            }

            // 2 Walk-Through CQB Shipping Container Tunnels + Mixed Interior Bounce Lights
            PlaceArenaStaticProp(fbxPassThrough, "East_Tunnel_MidWest", grp, new Vector3(+27.0f, 0f, 0.0f), 0f, arenaMats);
            CreatePointLight("Pool_East_Tunnel_MidWest", lightsGrp, new Vector3(+27.0f, 1.95f, 0.0f), warmFill, 12.0f, 11.0f);

            PlaceArenaStaticProp(fbxPassThrough, "East_Tunnel_NorthMid", grp, new Vector3(+39.0f, 0f, +19.5f), 90f, arenaMats);
            CreatePointLight("Pool_East_Tunnel_NorthMid", lightsGrp, new Vector3(+39.0f, 1.95f, +19.5f), warmFill, 12.0f, 11.0f);

            // Elevated 2nd-Tier Steel Sniper Overpass / Catwalk (X = +36.0, Z = -8.0..+8.0, Y = 3.20m)
            float[] catwalkZs = { -6.0f, -2.0f, +2.0f, +6.0f };
            for (int i = 0; i < catwalkZs.Length; i++)
            {
                // Yaw = 90 rotates Guardrail_East/West onto +Z/-Z ends so disabling them opens a clean N-S walkway!
                GameObject plat = PlaceArenaStaticProp(fbxCatwalkPlat, $"East_Overpass_Platform_{i + 1}", grp, new Vector3(EastCatwalkX, 0f, catwalkZs[i]), 90f, arenaMats);
                DisableChildByName(plat, "Guardrail_East");
                DisableChildByName(plat, "Guardrail_West");
            }
            GameObject southStair = PlaceArenaStaticProp(fbxCatwalkStairs, "East_Overpass_Stairs_South", grp, new Vector3(EastCatwalkX, 0f, -10.20f), 180f, arenaMats, addMeshColliders: false);
            AddSmoothCatwalkStairRampCollider(southStair);
            GameObject northStair = PlaceArenaStaticProp(fbxCatwalkStairs, "East_Overpass_Stairs_North", grp, new Vector3(EastCatwalkX, 0f, +10.20f), 0f, arenaMats, addMeshColliders: false);
            AddSmoothCatwalkStairRampCollider(northStair);

            CreateNavMeshLink("EastOverpass_NavMeshLink_South", tacticalRoot, new Vector3(EastCatwalkX, 0f, -12.8f), new Vector3(EastCatwalkX, EastCatwalkY, -7.2f));
            CreateNavMeshLink("EastOverpass_NavMeshLink_North", tacticalRoot, new Vector3(EastCatwalkX, 0f, +12.8f), new Vector3(EastCatwalkX, EastCatwalkY, +7.2f));

            // Under-overpass subtle Mixed bounce pools (3-bounce GI + skybox SH provide cool natural shade fill)
            CreatePointLight("Pool_East_UnderOverpass_S", lightsGrp, new Vector3(EastCatwalkX, 2.35f, -4.5f), neutralFill, 8.5f, 12.0f);
            CreatePointLight("Pool_East_UnderOverpass_N", lightsGrp, new Vector3(EastCatwalkX, 2.35f, +4.5f), warmFill, 8.5f, 12.0f);

            // North-East HD_GuardTower (Y = 4.00m walkable grating deck + 32 deg staircase climbing North from Z=+17.76 -> +24.16)
            HarborDepotMaterialLibrary.PlaceHdGuardTowerWithStairs(
                "East_NE_HD_GuardTower", grp, tacticalRoot, new Vector3(+49.0f, 0f, +26.0f), 180f, hdMats);
            stats.GuardTowers++;

            // 5 Waist-High Vaultable HD_HescoBarrier Lines (exact 1.15m height!)
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("East_Hesco_SouthChoke", grp, new Vector3(+35.5f, 0f, -21.0f), -8f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("East_Hesco_OuterMid", grp, new Vector3(+51.2f, 0f, -1.0f), +6f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("East_Hesco_WareFlankS", grp, new Vector3(+21.5f, 0f, -15.5f), +86f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("East_Hesco_WareFlankN", grp, new Vector3(+21.5f, 0f, +15.5f), -86f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("East_Hesco_NorthPush", grp, new Vector3(+42.0f, 0f, +36.5f), +16f, hdMats);
            stats.HescoBarriers += 5;

            // Industrial Yard Props (Forklifts, Generators, Cable Spools, Micro-Cover)
            HarborDepotMaterialLibrary.PlaceHdForklift("East_Forklift_SouthAlley", grp, new Vector3(+35.2f, 0f, -35.5f), +36f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdForklift("East_Forklift_MidEast", grp, new Vector3(+51.5f, 0f, +11.2f), -160f, hdMats);
            stats.Forklifts += 2;

            HarborDepotMaterialLibrary.PlaceHdGeneratorUnit("East_Generator_SE", grp, new Vector3(+51.8f, 0f, -13.5f), -90f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdGeneratorUnit("East_Generator_NE", grp, new Vector3(+22.2f, 0f, +28.5f), +90f, hdMats);
            stats.Generators += 2;

            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("East_Spool_SE", grp, new Vector3(+22.0f, 0f, -27.0f), 40f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("East_Spool_Mid", grp, new Vector3(+31.5f, 0f, -6.5f), 15f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdCableSpoolStack("East_Spool_NE", grp, new Vector3(+44.5f, 0f, +12.8f), -52f, hdMats);
            stats.CableSpools += 3;

            PlaceArenaStaticProp(fbxJersey, "East_Barrier_MidS", grp, new Vector3(+31.6f, 0f, -15.2f), 12f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "East_Barrier_MidN", grp, new Vector3(+31.6f, 0f, +15.2f), -12f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "East_Sandbag_SE", grp, new Vector3(+40.2f, 0f, -22.8f), -135f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "East_Sandbag_NE", grp, new Vector3(+34.5f, 0f, +25.0f), 145f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "East_MilCrates_SE", grp, new Vector3(+52.2f, 0f, -29.0f), -14f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "East_MilCrates_NE", grp, new Vector3(+52.4f, 0f, +33.0f), 20f, arenaMats);
        }

        // =====================================================================
        // F. SOUTH & NORTH APPROACH COURTYARDS (Z: -56..-15 & +15..+56)
        // =====================================================================

        private static void BuildSouthAndNorthCourtyards(
            Transform southGrp,
            Transform northGrp,
            Transform lightsGrp,
            Dictionary<string, Material> hdMats,
            GameObject fbxPassThrough,
            GameObject fbxJersey,
            GameObject fbxSandbag,
            GameObject fbxMilCrates,
            Dictionary<string, Material> arenaMats,
            HarborBuildStats stats)
        {
            float tier2Y = HarborDepotMaterialLibrary.ContainerHeightMeters;
            Color warmFill = HarborDepotMaterialLibrary.ParseHex("#FFF1DC", Color.white);

            // --- SOUTH APPROACH COURTYARD (Hero Player Spawn Framing at (0, 0.1, -40.5) facing +Z!) ---
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("South_Hesco_HeroSpawnVault", southGrp, new Vector3(0.0f, 0f, -33.2f), 0f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("South_Hesco_MidWest", southGrp, new Vector3(-9.8f, 0f, -25.0f), +16f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("South_Hesco_MidEast", southGrp, new Vector3(+9.8f, 0f, -25.0f), -16f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("South_Hesco_FarSW", southGrp, new Vector3(-28.0f, 0f, -45.5f), +10f, hdMats);
            stats.HescoBarriers += 4;

            // Angled staging flatbed truck left of center & vibrant stacked ISO containers right of center
            HarborDepotMaterialLibrary.PlaceHdTacticalTruck("South_Truck_HeroStaging", southGrp, new Vector3(-15.2f, 0f, -33.0f), +34f, hdMats);
            stats.TacticalTrucks++;

            HarborDepotMaterialLibrary.PlaceHdContainer("South_Cont_HeroEast_Oxide", southGrp, new Vector3(+16.2f, 0f, -32.2f), -24f, HarborContainerVariant.OxideRed, hdMats);
            HarborDepotMaterialLibrary.PlaceHdContainer("South_Cont_SE_Navy_1F", southGrp, new Vector3(+22.5f, 0f, -45.5f), +8f, HarborContainerVariant.Navy, hdMats);
            HarborDepotMaterialLibrary.PlaceHdContainer("South_Cont_SE_Tan_2F", southGrp, new Vector3(+22.5f, tier2Y, -45.5f), +6f, HarborContainerVariant.Tan, hdMats);
            HarborDepotMaterialLibrary.PlaceHdContainer("South_Cont_SW_Olive", southGrp, new Vector3(-22.0f, 0f, -48.5f), -6f, HarborContainerVariant.Olive, hdMats);
            stats.WeatheredContainers += 4;

            HarborDepotMaterialLibrary.PlaceHdGeneratorUnit("South_Generator_East", southGrp, new Vector3(+13.5f, 0f, -44.0f), 180f, hdMats);
            stats.Generators++;
            HarborDepotMaterialLibrary.PlaceHdForklift("South_Forklift_Gate", southGrp, new Vector3(+8.5f, 0f, -36.0f), -42f, hdMats);
            stats.Forklifts++;

            PlaceArenaStaticProp(fbxJersey, "South_Barrier_DockW", southGrp, new Vector3(-4.2f, 0f, -20.5f), +8f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "South_Barrier_DockE", southGrp, new Vector3(+4.2f, 0f, -20.5f), -8f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "South_Barrier_SpawnBackW", southGrp, new Vector3(-8.2f, 0f, -48.5f), +12f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "South_Barrier_SpawnBackE", southGrp, new Vector3(+8.2f, 0f, -48.5f), -12f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "South_Sandbag_PortalW", southGrp, new Vector3(-13.8f, 0f, -19.2f), 158f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "South_Sandbag_PortalE", southGrp, new Vector3(+13.8f, 0f, -19.2f), -158f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "South_MilCrates_SW", southGrp, new Vector3(-43.5f, 0f, -46.5f), 25f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "South_MilCrates_SE", southGrp, new Vector3(+43.5f, 0f, -46.5f), -25f, arenaMats);

            // --- NORTH QUAY COURTYARD (Faces 4 Towering Orange/White Gantry Cranes & Bay Water!) ---
            PlaceArenaStaticProp(fbxPassThrough, "North_Tunnel_CenterQuay", northGrp, new Vector3(0.0f, 0f, +27.5f), 0f, arenaMats);
            CreatePointLight("Pool_North_Tunnel_CenterQuay", lightsGrp, new Vector3(0.0f, 1.95f, +27.5f), warmFill, 18.0f, 10.5f);

            HarborDepotMaterialLibrary.PlaceHdTacticalTruck("North_Truck_QuayCargo", northGrp, new Vector3(+15.0f, 0f, +33.5f), -144f, hdMats);
            stats.TacticalTrucks++;

            HarborDepotMaterialLibrary.PlaceHdContainer("North_Cont_NW_Navy_1F", northGrp, new Vector3(-15.5f, 0f, +34.5f), +16f, HarborContainerVariant.Navy, hdMats);
            HarborDepotMaterialLibrary.PlaceHdContainer("North_Cont_NW_Tan_2F", northGrp, new Vector3(-15.5f, tier2Y, +34.5f), +14f, HarborContainerVariant.Tan, hdMats);
            HarborDepotMaterialLibrary.PlaceHdContainer("North_Cont_FarNW_Oxide", northGrp, new Vector3(-30.5f, 0f, +46.5f), -8f, HarborContainerVariant.OxideRed, hdMats);
            HarborDepotMaterialLibrary.PlaceHdContainer("North_Cont_FarNE_Olive", northGrp, new Vector3(+28.5f, 0f, +46.5f), +10f, HarborContainerVariant.Olive, hdMats);
            stats.WeatheredContainers += 4;

            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("North_Hesco_QuayCenter", northGrp, new Vector3(0.0f, 0f, +41.5f), 0f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("North_Hesco_MidWest", northGrp, new Vector3(-9.5f, 0f, +23.5f), -12f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdHescoBarrier("North_Hesco_MidEast", northGrp, new Vector3(+9.5f, 0f, +23.5f), +12f, hdMats);
            stats.HescoBarriers += 3;

            HarborDepotMaterialLibrary.PlaceHdGeneratorUnit("North_Generator_QuayW", northGrp, new Vector3(-12.8f, 0f, +46.5f), 0f, hdMats);
            HarborDepotMaterialLibrary.PlaceHdGeneratorUnit("North_Generator_QuayE", northGrp, new Vector3(+19.5f, 0f, +48.5f), 0f, hdMats);
            stats.Generators += 2;

            PlaceArenaStaticProp(fbxJersey, "North_Barrier_DockW", northGrp, new Vector3(-5.2f, 0f, +19.6f), -8f, arenaMats);
            PlaceArenaStaticProp(fbxJersey, "North_Barrier_DockE", northGrp, new Vector3(+5.2f, 0f, +19.6f), +8f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "North_Sandbag_QuayW", northGrp, new Vector3(-20.2f, 0f, +44.5f), 20f, arenaMats);
            PlaceArenaStaticProp(fbxSandbag, "North_Sandbag_QuayE", northGrp, new Vector3(+6.5f, 0f, +36.2f), -15f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "North_MilCrates_NW", northGrp, new Vector3(-44.5f, 0f, +47.5f), -18f, arenaMats);
            PlaceArenaStaticProp(fbxMilCrates, "North_MilCrates_NE", northGrp, new Vector3(+44.5f, 0f, +47.5f), +18f, arenaMats);
        }

        // =====================================================================
        // G. 6 Armory Resupply Stations & H. Interactive Physics Sandbox Toys
        // =====================================================================

        private static Transform[] PlaceArmoryStations(Transform propsRoot, GameObject resupplyPrefab, HarborBuildStats stats)
        {
            Transform grp = HarborDepotMaterialLibrary.CreateGroup(propsRoot, "ArmorySupplyStations_06");
            (string name, Vector3 pos, float yaw)[] specs =
            {
                // 2 Indoor (Center Warehouse 1F SW + 2F North Catwalk Overlook)
                ("PF_ResupplyStation_WH_1F_SW",    new Vector3(-12.2f, 0f,           -12.8f),   35f),
                ("PF_ResupplyStation_WH_2F_North", new Vector3(  0.0f, SecondFloorY, +13.4f),  180f),
                // 2 Flanking Lanes (West Motor Pool Checkpoint + East Crane Yard)
                ("PF_ResupplyStation_WestMotor",   new Vector3(-45.5f, 0f,           +18.2f),  145f),
                ("PF_ResupplyStation_EastYard",    new Vector3(+50.2f, 0f,           -23.5f),  -55f),
                // 2 Approach Courtyards (South Spawn Apron + North Quay Gate)
                ("PF_ResupplyStation_SouthYard",   new Vector3( -8.8f, 0f,           -37.5f),   42f),
                ("PF_ResupplyStation_NorthQuay",   new Vector3(+10.5f, 0f,           +45.0f),  195f)
            };

            Transform[] result = new Transform[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                GameObject st = (GameObject)PrefabUtility.InstantiatePrefab(resupplyPrefab, grp);
                st.name = specs[i].name;
                st.transform.position = specs[i].pos;
                st.transform.rotation = Quaternion.Euler(0f, specs[i].yaw, 0f);
                result[i] = st.transform;
                stats.ArmoryStations++;
            }
            return result;
        }

        private static void PlacePhysicsSandboxProps(
            Dictionary<string, GameObject> pf,
            Transform propsRoot,
            HarborBuildStats stats)
        {
            // 16 Explosive Barrels (strategic chain-reaction pairs across all 3 lanes!)
            Transform barrelGrp = HarborDepotMaterialLibrary.CreateGroup(propsRoot, "ExplosiveBarrels_16");
            Vector3[] barrelPositions =
            {
                // South Courtyard
                new Vector3( -6.2f, 0.02f, -29.5f),
                new Vector3( +6.5f, 0.02f, -29.2f),
                // North Quay Chain Cluster
                new Vector3( -1.8f, 0.02f, +36.2f),
                new Vector3( +0.4f, 0.02f, +36.6f),
                new Vector3( +2.4f, 0.02f, +35.8f),
                // West Motor Pool Convoy Hazards
                new Vector3(-31.5f, 0.02f, -22.2f),
                new Vector3(-37.8f, 0.02f,  -4.8f),
                new Vector3(-31.8f, 0.02f,  +8.8f),
                new Vector3(-39.2f, 0.02f, +14.8f),
                new Vector3(-33.0f, 0.02f, +26.8f),
                // East Container Maze Choke Hazards
                new Vector3(+31.8f, 0.02f, -23.5f),
                new Vector3(+31.2f, 0.02f,  +2.8f),
                new Vector3(+42.0f, 0.02f,  -1.8f),
                new Vector3(+33.8f, 0.02f, +19.5f),
                // Center Warehouse 1F
                new Vector3( -5.2f, 0.02f,  +1.2f),
                new Vector3( +5.6f, 0.02f,  -2.2f)
            };
            for (int i = 0; i < barrelPositions.Length; i++)
            {
                PlacePrefab(pf["ExplosiveBarrel"], $"PF_HD_ExplosiveBarrel_{i + 1:00}", barrelGrp, barrelPositions[i], i * 41f);
                stats.ExplosiveBarrels++;
            }

            // 14 Rocket Propane Tanks
            Transform propaneGrp = HarborDepotMaterialLibrary.CreateGroup(propsRoot, "PropaneTanks_14");
            Vector3[] propanePositions =
            {
                new Vector3( -2.8f, 0.02f, -31.0f),
                new Vector3( +2.9f, 0.02f, -31.2f),
                new Vector3(-39.0f, 0.02f, -18.5f),
                new Vector3(-34.8f, 0.02f,  +1.5f),
                new Vector3(-43.8f, 0.02f, +15.0f),
                new Vector3(+23.5f, 0.02f, -22.0f),
                new Vector3(+41.8f, 0.02f, -11.5f),
                new Vector3(+42.5f, 0.02f, +24.5f),
                new Vector3( -7.8f, 0.02f, +32.0f),
                new Vector3( +8.5f, 0.02f, +31.8f),
                new Vector3(-11.0f, 0.02f,  -6.5f),
                new Vector3( +6.5f, 0.02f,  +7.2f),
                new Vector3( -4.8f, SecondFloorY + 0.02f, -11.6f),
                new Vector3(+12.8f, SecondFloorY + 0.02f, -11.5f)
            };
            for (int i = 0; i < propanePositions.Length; i++)
            {
                PlacePrefab(pf["PropaneTank"], $"PF_HD_PropaneTank_{i + 1:00}", propaneGrp, propanePositions[i], i * 29f);
                stats.PropaneTanks++;
            }

            // 12 Smoke Fire Extinguishers
            Transform extGrp = HarborDepotMaterialLibrary.CreateGroup(propsRoot, "FireExtinguishers_12");
            Vector3[] extPositions =
            {
                new Vector3(-14.2f, 0.02f, -13.2f),
                new Vector3( -4.2f, 0.02f,  -5.5f),
                new Vector3( +4.2f, 0.02f,  +5.5f),
                new Vector3(+14.2f, 0.02f, +13.2f),
                new Vector3( -8.2f, SecondFloorY + 0.02f, +11.2f),
                new Vector3( +8.2f, SecondFloorY + 0.02f, +11.2f),
                new Vector3( -1.8f, SecondFloorY + 0.02f, -11.0f),
                new Vector3(-47.8f, 0.02f, +13.8f),
                new Vector3(-26.5f, 0.02f, -27.5f),
                new Vector3(+49.5f, 0.02f, -11.5f),
                new Vector3(-10.8f, 0.02f, +44.8f),
                new Vector3(+11.2f, 0.02f, -42.5f)
            };
            for (int i = 0; i < extPositions.Length; i++)
            {
                PlacePrefab(pf["FireExtinguisher"], $"PF_HD_FireExtinguisher_{i + 1:00}", extGrp, extPositions[i], i * 37f);
                stats.FireExtinguishers++;
            }

            // 24 Breakable Wood Crates
            Transform crateGrp = HarborDepotMaterialLibrary.CreateGroup(propsRoot, "WoodCrates_24");
            (Vector3 pos, float yaw)[] crateSpecs =
            {
                // South Courtyard (4)
                (new Vector3( -6.8f, 0.02f, -35.8f),  14f),
                (new Vector3( +5.2f, 0.02f, -34.2f), -18f),
                (new Vector3(+12.4f, 0.02f, -29.2f),  24f),
                (new Vector3(-19.8f, 0.02f, -25.8f), -12f),
                // North Quay (4)
                (new Vector3( -8.8f, 0.02f, +29.5f),  10f),
                (new Vector3( +8.8f, 0.02f, +29.5f), -16f),
                (new Vector3(-21.2f, 0.02f, +38.5f),  22f),
                (new Vector3(+21.5f, 0.02f, +39.2f), -20f),
                // West Motor Pool (6)
                (new Vector3(-29.5f, 0.02f, -31.5f),  12f),
                (new Vector3(-46.0f, 0.02f, -30.5f), -22f),
                (new Vector3(-45.5f, 0.02f,  -4.2f),  18f),
                (new Vector3(-25.0f, 0.02f, +14.2f), -15f),
                (new Vector3(-47.5f, 0.02f, +18.2f),  28f),
                (new Vector3(-41.2f, 0.02f, +32.5f),  -9f),
                // East Container Maze (6)
                (new Vector3(+23.8f, 0.02f, -33.8f),  16f),
                (new Vector3(+38.8f, 0.02f, -26.5f), -19f),
                (new Vector3(+32.0f, 0.02f,  -1.5f),  11f),
                (new Vector3(+40.6f, 0.02f,  +3.8f), -24f),
                (new Vector3(+23.0f, 0.02f, +22.5f),  21f),
                (new Vector3(+43.8f, 0.02f, +30.5f), -13f),
                // Center Warehouse 1F (4)
                (new Vector3( -6.2f, 0.02f,  -5.6f),  15f),
                (new Vector3( -5.2f, 0.02f,  -5.4f), -18f),
                (new Vector3( +6.8f, 0.02f, +10.4f),  12f),
                (new Vector3( +7.8f, 0.02f, +10.2f), -20f)
            };
            for (int i = 0; i < crateSpecs.Length; i++)
            {
                PlacePrefab(pf["WoodCrate"], $"PF_HD_WoodCrate_{i + 1:00}", crateGrp, crateSpecs[i].pos, crateSpecs[i].yaw);
                stats.WoodCrates++;
            }

            // 6 Office Desks (Warehouse 1F Reception + 2F Panoramic Glass Dispatch Office + West Shed)
            Transform deskGrp = HarborDepotMaterialLibrary.CreateGroup(propsRoot, "OfficeDesks_06");
            (Vector3 pos, float yaw)[] deskSpecs =
            {
                (new Vector3( -9.5f, 0.02f, -11.4f),   0f),
                (new Vector3( -9.5f, 0.02f, +11.4f), 180f),
                (new Vector3( -5.5f, SecondFloorY + 0.02f, -12.4f),   8f),
                (new Vector3(  0.0f, SecondFloorY + 0.02f, -12.6f),   0f),
                (new Vector3( +5.5f, SecondFloorY + 0.02f, -12.4f),  -8f),
                (new Vector3(-44.0f, 0.02f, +18.0f),  90f)
            };
            for (int i = 0; i < deskSpecs.Length; i++)
            {
                PlacePrefab(pf["OfficeDesk"], $"PF_HD_OfficeDesk_{i + 1:00}", deskGrp, deskSpecs[i].pos, deskSpecs[i].yaw);
                stats.OfficeDesks++;
            }

            // 6 Industrial Steel Shelves
            Transform shelfGrp = HarborDepotMaterialLibrary.CreateGroup(propsRoot, "SteelShelves_06");
            (Vector3 pos, float yaw)[] shelfSpecs =
            {
                (new Vector3(+13.5f, 0.02f, -13.6f),   0f),
                (new Vector3( +5.2f, 0.02f, +13.6f), 180f),
                (new Vector3( -5.2f, 0.02f, +13.6f), 180f),
                (new Vector3(-13.8f, 0.02f,  +1.5f),  90f),
                (new Vector3(+13.8f, 0.02f,  -1.5f), -90f),
                (new Vector3(-48.6f, 0.02f, +14.8f),  90f)
            };
            for (int i = 0; i < shelfSpecs.Length; i++)
            {
                PlacePrefab(pf["SteelShelf"], $"PF_HD_SteelShelf_{i + 1:00}", shelfGrp, shelfSpecs[i].pos, shelfSpecs[i].yaw);
                stats.SteelShelves++;
            }
        }

        // =====================================================================
        // I. 50 URP Ground Weathering Storytelling Decals
        // =====================================================================

        private static void PlaceGroundWeatheringDecals(
            Transform grp,
            Dictionary<string, Material> decalMats,
            HarborBuildStats stats)
        {
            decalMats.TryGetValue("Decal_AsphaltCrack_01", out Material crackMat);
            decalMats.TryGetValue("Decal_OilStain_01", out Material oilMat);
            decalMats.TryGetValue("Decal_LaneStencil_01", out Material stencilMat);
            decalMats.TryGetValue("Decal_TireMarks_01", out Material tireMat);

            // Distinct PIER 07 Maritime Port Lane Markings (eliminates BreachHouse BAY 07 copy-paste decals!)
            Material hazardLaneMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacOps/Art/HarborDepot/Materials/Mat_HD_HazardStripe.mat");
            if (hazardLaneMat != null)
            {
                (string name, Vector3 p, float yaw, Vector3 scale)[] portStripes =
                {
                    ("PIER07_Crosswalk_SouthSpawn", new Vector3(  0.0f, 0.015f, -36.5f),  0f, new Vector3(11.5f, 0.02f, 1.15f)),
                    ("PIER07_LaneBar_SouthPortal",  new Vector3(  0.0f, 0.015f, -17.5f),  0f, new Vector3(12.0f, 0.02f, 0.85f)),
                    ("PIER07_LaneBar_NorthPortal",  new Vector3(  0.0f, 0.015f, +17.5f),  0f, new Vector3(12.0f, 0.02f, 0.85f)),
                    ("PIER07_Crosswalk_NorthQuay",  new Vector3(  0.0f, 0.015f, +45.5f),  0f, new Vector3(13.0f, 0.02f, 1.15f)),
                    ("PIER07_LaneBar_WestEntry",    new Vector3(-20.5f, 0.015f,   0.0f), 90f, new Vector3( 9.0f, 0.02f, 0.85f)),
                    ("PIER07_LaneBar_EastEntry",    new Vector3(+20.5f, 0.015f,   0.0f), 90f, new Vector3( 9.0f, 0.02f, 0.85f))
                };
                for (int i = 0; i < portStripes.Length; i++)
                {
                    var s = portStripes[i];
                    HarborDepotMaterialLibrary.CreateVisualBox(s.name, grp, s.p, Quaternion.Euler(0f, s.yaw, 0f), s.scale, hazardLaneMat, castShadows: false);
                    stats.WeatheringDecals++;
                }
            }
            _ = stencilMat;

            // 14 Heavy Truck & Forklift Treaded Tire Marks along West convoy lane, courtyards & warehouse bays
            (Vector3 p, float yaw, float w, float h, float fade)[] tires =
            {
                (new Vector3(-36.0f, 0f, -34.0f),   8f, 2.8f, 9.0f, 0.72f),
                (new Vector3(-37.2f, 0f, -16.5f),  -6f, 2.8f, 9.0f, 0.70f),
                (new Vector3(-39.5f, 0f,  +6.5f), -12f, 2.8f, 8.8f, 0.70f),
                (new Vector3(-33.5f, 0f, +20.5f), +14f, 2.8f, 8.6f, 0.72f),
                (new Vector3(-35.5f, 0f, +38.5f),  -8f, 2.8f, 9.0f, 0.70f),
                (new Vector3(-18.5f, 0f, -38.5f), +28f, 2.6f, 8.5f, 0.68f),
                (new Vector3( -7.5f, 0f, -30.5f), +18f, 2.4f, 7.6f, 0.64f),
                (new Vector3( +8.2f, 0f, -42.5f), -22f, 2.6f, 8.0f, 0.66f),
                (new Vector3(+16.2f, 0f, +26.5f), -32f, 2.6f, 8.2f, 0.68f),
                (new Vector3( -9.5f, 0f, +39.5f), +16f, 2.6f, 8.0f, 0.64f),
                (new Vector3(+34.5f, 0f, -42.0f),  +6f, 2.6f, 8.5f, 0.68f),
                (new Vector3(+36.0f, 0f,   0.0f),   0f, 2.4f, 9.0f, 0.66f),
                (new Vector3( -9.0f, 0f,  -0.2f), +42f, 2.0f, 6.2f, 0.62f),
                (new Vector3(+10.5f, 0f,  -8.2f), -38f, 2.0f, 6.2f, 0.62f)
            };
            for (int i = 0; i < tires.Length; i++)
            {
                var d = tires[i];
                HarborDepotMaterialLibrary.PlaceWeatheringDecal($"Decal_TireMarks_{i + 1:00}", grp, d.p, d.yaw, d.w, d.h, tireMat, d.fade, 95f);
                stats.WeatheringDecals++;
            }

            // 14 Diesel / Hydraulic Oil Stains directly beneath trucks, forklifts & generator skids
            (Vector3 p, float yaw, float w, float h, float fade)[] oils =
            {
                (new Vector3(-35.5f, 0f, -24.5f),  18f, 3.2f, 2.8f, 0.80f),
                (new Vector3(-41.0f, 0f,  -2.5f), -22f, 3.4f, 2.6f, 0.78f),
                (new Vector3(-28.0f, 0f,  +8.5f),  64f, 3.0f, 2.5f, 0.76f),
                (new Vector3(-36.5f, 0f, +28.5f), 112f, 3.2f, 2.8f, 0.78f),
                (new Vector3(-15.2f, 0f, -33.0f),  35f, 3.2f, 2.6f, 0.78f),
                (new Vector3(+15.0f, 0f, +33.5f), -44f, 3.1f, 2.6f, 0.76f),
                (new Vector3(-24.5f, 0f, -29.0f),  90f, 2.9f, 2.4f, 0.82f),
                (new Vector3(-51.4f, 0f,  +7.8f),  12f, 2.6f, 2.2f, 0.80f),
                (new Vector3(-24.2f, 0f, +29.5f), -75f, 2.8f, 2.4f, 0.80f),
                (new Vector3(+51.2f, 0f, -13.5f),  48f, 2.8f, 2.4f, 0.80f),
                (new Vector3(+22.2f, 0f, +28.5f), 140f, 2.8f, 2.3f, 0.78f),
                (new Vector3( -8.4f, 0f,  -2.6f),  32f, 2.4f, 2.2f, 0.74f),
                (new Vector3(+10.8f, 0f,  -5.2f), -18f, 2.4f, 2.2f, 0.74f),
                (new Vector3(+35.2f, 0f, -35.5f),  82f, 2.5f, 2.2f, 0.74f)
            };
            for (int i = 0; i < oils.Length; i++)
            {
                var d = oils[i];
                HarborDepotMaterialLibrary.PlaceWeatheringDecal($"Decal_OilStain_{i + 1:00}", grp, d.p, d.yaw, d.w, d.h, oilMat, d.fade, 85f);
                stats.WeatheringDecals++;
            }

            // 14 Branching Asphalt & Concrete Surface Fracture Cracks breaking up repetition
            (Vector3 p, float yaw, float w, float h, float fade)[] cracks =
            {
                (new Vector3( -5.2f, 0f, -44.2f),  24f, 5.2f, 5.2f, 0.72f),
                (new Vector3(+11.8f, 0f, -22.5f), 118f, 4.8f, 4.8f, 0.70f),
                (new Vector3(-12.5f, 0f, -21.8f),  66f, 4.6f, 4.6f, 0.68f),
                (new Vector3(  0.0f, 0f,  -7.5f),  12f, 4.2f, 4.2f, 0.62f),
                (new Vector3(  0.0f, 0f,  +7.8f), 142f, 4.4f, 4.4f, 0.62f),
                (new Vector3( -6.8f, 0f, +21.5f),  88f, 5.0f, 5.0f, 0.70f),
                (new Vector3( +7.5f, 0f, +38.8f), -34f, 5.2f, 5.2f, 0.72f),
                (new Vector3(-44.5f, 0f, -38.5f),  52f, 5.4f, 5.4f, 0.74f),
                (new Vector3(-28.5f, 0f,  -8.2f), 164f, 4.8f, 4.8f, 0.70f),
                (new Vector3(-46.5f, 0f,  +6.5f), -68f, 4.6f, 4.6f, 0.68f),
                (new Vector3(-22.5f, 0f, +41.5f),  38f, 5.0f, 5.0f, 0.72f),
                (new Vector3(+32.5f, 0f, -24.8f), 104f, 4.8f, 4.8f, 0.70f),
                (new Vector3(+42.0f, 0f,  -1.0f), -22f, 4.6f, 4.6f, 0.68f),
                (new Vector3(+34.5f, 0f, +27.2f),  76f, 5.2f, 5.2f, 0.72f)
            };
            for (int i = 0; i < cracks.Length; i++)
            {
                var d = cracks[i];
                HarborDepotMaterialLibrary.PlaceWeatheringDecal($"Decal_AsphaltCrack_{i + 1:00}", grp, d.p, d.yaw, d.w, d.h, crackMat, d.fade, 90f);
                stats.WeatheringDecals++;
            }
        }

        // =====================================================================
        // J. Epic Exterior Distant Skyline Ring
        // =====================================================================

        private static void BuildExteriorHarborSkyline(Transform parent, Dictionary<string, Material> hdMats)
        {
            // 4 Towering 29m Maritime Orange/White STS Gantry Cranes along the North & NE harbor quay
            (string name, Vector3 pos, float yaw)[] cranes =
            {
                ("Skyline_GantryCrane_NW",    new Vector3(-52f, 0f, +80f),  0f),
                ("Skyline_GantryCrane_MidW",  new Vector3(-14f, 0f, +82f), +3f),
                ("Skyline_GantryCrane_MidE",  new Vector3(+28f, 0f, +82f), -4f),
                ("Skyline_GantryCrane_East",  new Vector3(+76f, 0f, +64f), +22f)
            };

            // 5 Harbor Transit Shed / Warehouse Backdrop Blocks ringing West, East & South
            (string name, Vector3 pos, float yaw)[] warehouses =
            {
                ("Skyline_Warehouse_WestS",   new Vector3(-96f, 0f, -22f),  90f),
                ("Skyline_Warehouse_WestN",   new Vector3(-94f, 0f, +36f),  90f),
                ("Skyline_Warehouse_EastS",   new Vector3(+98f, 0f, -18f), -90f),
                ("Skyline_Warehouse_SouthW",  new Vector3(-38f, 0f, -96f),   0f),
                ("Skyline_Warehouse_SouthE",  new Vector3(+42f, 0f, -94f),   4f)
            };

            // 3 Industrial 4-Silo Storage Clusters for dramatic vertical skyline rhythm
            (string name, Vector3 pos, float yaw)[] silos =
            {
                ("Skyline_SiloCluster_SW",    new Vector3(-86f, 0f, -72f),  24f),
                ("Skyline_SiloCluster_SE",    new Vector3(+94f, 0f, -66f), -32f),
                ("Skyline_SiloCluster_East",  new Vector3(+98f, 0f, +26f),  90f)
            };

            const float apronY = -0.26f;
            HarborDepotMaterialLibrary.PlaceExteriorSkylineRing(
                parent, hdMats, includeHarborWater: true, cranes, warehouses, silos, apronY, compoundHalfX: 56f, compoundHalfZ: 56f);

            // Distant background quay container stacks tying the +56m perimeter smoothly into the +82m gantry cranes (no colliders)
            Transform quayProps = HarborDepotMaterialLibrary.CreateGroup(parent, "Skyline_Quay_Containers_NoNav");
            float t2 = HarborDepotMaterialLibrary.ContainerHeightMeters;
            (string name, Vector3 pos, float yaw, HarborContainerVariant v)[] bgContainers =
            {
                ("Skyline_Cont_NW_1", new Vector3(-34f, apronY,      +68f), 0f, HarborContainerVariant.Navy),
                ("Skyline_Cont_NW_2", new Vector3(-34f, apronY + t2, +68f), 0f, HarborContainerVariant.OxideRed),
                ("Skyline_Cont_NC_1", new Vector3( +6f, apronY,      +69f), 2f, HarborContainerVariant.Olive),
                ("Skyline_Cont_NC_2", new Vector3( +6f, apronY + t2, +69f), 0f, HarborContainerVariant.Tan),
                ("Skyline_Cont_NE_1", new Vector3(+46f, apronY,      +68f), -2f, HarborContainerVariant.OxideRed),
                ("Skyline_Cont_NE_2", new Vector3(+46f, apronY + t2, +68f), 0f, HarborContainerVariant.Navy)
            };
            for (int i = 0; i < bgContainers.Length; i++)
            {
                var c = bgContainers[i];
                GameObject go = HarborDepotMaterialLibrary.PlaceHdContainer(c.name, quayProps, c.pos, c.yaw, c.v, hdMats, addCollider: false, layer: TacOpsLayers.Default);
                HarborDepotMaterialLibrary.SetShadowCasting(go, ShadowCastingMode.Off);
            }
        }

        // =====================================================================
        // K. Cinematic Golden-Afternoon Daylight Lighting & Baked Probes
        // =====================================================================

        private static void ConfigureHarborLighting(Transform lightingRoot, Material skyboxMat)
        {
            RenderSettings.skybox = skyboxMat;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = TacOpsLightingOverhaulV14.AmbientIntensity;
            RenderSettings.subtractiveShadowColor = HarborDepotMaterialLibrary.ParseHex(TacOpsLightingOverhaulV14.SubtractiveShadowHex, new Color(0.353f, 0.439f, 0.565f, 1f));
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = TacOpsLightingOverhaulV14.ReflectionIntensity;

            // ExponentialSquared Rayleigh aerial perspective: <2% haze at 50m, 4.3% at 75m, ~55% at 320m mountain crest
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = HarborDepotMaterialLibrary.ParseHex(TacOpsLightingOverhaulV14.HorizonFogHex, new Color(0.753f, 0.796f, 0.878f, 1f));
            RenderSettings.fogDensity = TacOpsLightingOverhaulV14.HorizonFogDensity;

            // Physical Mixed Directional Key Sun aligned 0.0 deg to Sky_DaylightTactical.hdr (47.74 pitch, 40.32 yaw)
            // Opposite-angle shadowless DirectionalFillLight_SkyBounce intentionally removed; real GPU GI + sky SH fill shade.
            GameObject sunGo = new GameObject("DirectionalKeyLight_DaySun");
            sunGo.transform.SetParent(lightingRoot, false);
            sunGo.transform.position = new Vector3(0f, 44f, 0f);
            sunGo.transform.rotation = Quaternion.Euler(TacOpsLightingOverhaulV14.SunPitchDeg, TacOpsLightingOverhaulV14.SunYawDeg, 0f);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.lightmapBakeType = LightmapBakeType.Mixed;
            sun.color = HarborDepotMaterialLibrary.ParseHex(TacOpsLightingOverhaulV14.SunColorHex, new Color(1.0f, 0.933f, 0.831f, 1f));
            sun.intensity = TacOpsLightingOverhaulV14.SunIntensity;
            sun.bounceIntensity = TacOpsLightingOverhaulV14.SunBounceIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = TacOpsLightingOverhaulV14.SunShadowStrength;
            sun.shadowBias = TacOpsLightingOverhaulV14.SunShadowBias;
            sun.shadowNormalBias = TacOpsLightingOverhaulV14.SunShadowNormalBias;
            RenderSettings.sun = sun;

            // Shared Daylight ACES Post-Processing Volume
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

            // 6 Baked HDR Box-Projected ReflectionProbes spanning all 3 lanes, courtyards & 2-story warehouse
            (string name, Vector3 pos, Vector3 size)[] probeSpecs =
            {
                ("ReflectionProbe_HD_SouthYard",  new Vector3(  0f, 4.0f, -35f), new Vector3(112f, 18f, 42f)),
                ("ReflectionProbe_HD_NorthQuay",  new Vector3(  0f, 4.0f, +35f), new Vector3(112f, 18f, 42f)),
                ("ReflectionProbe_HD_WestMotor",  new Vector3(-37f, 3.8f,   0f), new Vector3( 40f, 18f, 74f)),
                ("ReflectionProbe_HD_EastYard",   new Vector3(+37f, 3.8f,   0f), new Vector3( 40f, 18f, 74f)),
                ("ReflectionProbe_HD_WH_1F",      new Vector3(  0f, 1.8f,   0f), new Vector3( 36.5f, 3.4f, 30.5f)),
                ("ReflectionProbe_HD_WH_2F",      new Vector3(  0f, 5.0f,   0f), new Vector3( 36.5f, 3.8f, 30.5f))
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

            // LightProbeGroup spanning the 112m x 112m arena (ground, eye, elevated decks & skylight atrium)
            GameObject lpGo = new GameObject("HarborDepot_LightProbeGroup");
            lpGo.transform.SetParent(lightingRoot, false);
            LightProbeGroup lpg = lpGo.AddComponent<LightProbeGroup>();
            var probes = new List<Vector3>(420);
            float[] ys = { 0.75f, 2.30f, 4.45f, 5.85f };
            for (int yi = 0; yi < ys.Length; yi++)
            {
                for (float x = -48f; x <= 48f; x += 16.0f)
                {
                    for (float z = -48f; z <= 48f; z += 16.0f)
                    {
                        if (yi == 3 && (Mathf.Abs(x) > 20f || Mathf.Abs(z) > 20f)) continue;
                        probes.Add(new Vector3(x, ys[yi], z));
                    }
                }
            }
            lpg.probePositions = probes.ToArray();
        }

        // =====================================================================
        // M. 60 Tactical CoverPoints & 30 Gunfire-Aware FFA Spawn Points
        // =====================================================================

        private static List<TacOpsCoverPoint> PlaceCoverPoints(Transform parent, HarborBuildStats stats)
        {
            Transform grp = HarborDepotMaterialLibrary.CreateGroup(parent, "CoverPoints_60");
            var list = new List<TacOpsCoverPoint>(60);

            (string name, Vector3 pos, Vector3 facing, CoverType type, bool flank)[] nodes =
            {
                // South Approach Courtyard (10)
                ("CP_South_HeroHesco_S",    new Vector3(  0.0f, 0f, -34.5f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   false),
                ("CP_South_HeroHesco_N",    new Vector3(  0.0f, 0f, -31.8f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_South_HescoMidW",      new Vector3( -9.8f, 0f, -26.3f), new Vector3( 0.2f,0f,+1f), CoverType.Crouch,   false),
                ("CP_South_HescoMidE",      new Vector3( +9.8f, 0f, -26.3f), new Vector3(-0.2f,0f,+1f), CoverType.Crouch,   false),
                ("CP_South_DockBarrierW",   new Vector3( -4.2f, 0f, -19.2f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_South_DockBarrierE",   new Vector3( +4.2f, 0f, -19.2f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_South_SandbagW",       new Vector3(-13.8f, 0f, -18.0f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_South_SandbagE",       new Vector3(+13.8f, 0f, -18.0f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_South_HescoFarSW",     new Vector3(-28.0f, 0f, -44.2f), new Vector3( 0.2f,0f,+1f), CoverType.Crouch,   true),
                ("CP_South_TruckCab",       new Vector3(-13.2f, 0f, -36.5f), new Vector3( 0.6f,0f,+0.8f),CoverType.Standing,true),

                // North Quay Courtyard (10)
                ("CP_North_HescoQuay",      new Vector3(  0.0f, 0f, +42.8f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_North_HescoMidW",      new Vector3( -9.5f, 0f, +24.8f), new Vector3( 0.2f,0f,-1f), CoverType.Crouch,   false),
                ("CP_North_HescoMidE",      new Vector3( +9.5f, 0f, +24.8f), new Vector3(-0.2f,0f,-1f), CoverType.Crouch,   false),
                ("CP_North_DockBarrierW",   new Vector3( -5.2f, 0f, +20.9f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_North_DockBarrierE",   new Vector3( +5.2f, 0f, +20.9f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_North_TunnelWestEnd",  new Vector3( -4.2f, 0f, +27.5f), new Vector3(-1f, 0f,  0f), CoverType.Standing, true),
                ("CP_North_TunnelEastEnd",  new Vector3( +4.2f, 0f, +27.5f), new Vector3(+1f, 0f,  0f), CoverType.Standing, true),
                ("CP_North_SandbagW",       new Vector3(-20.2f, 0f, +43.2f), new Vector3( 0.4f,0f,-0.9f),CoverType.Crouch,  true),
                ("CP_North_SandbagE",       new Vector3( +6.5f, 0f, +37.5f), new Vector3(-0.2f,0f,-1f), CoverType.Crouch,   true),
                ("CP_North_TruckFlank",     new Vector3(+12.8f, 0f, +37.0f), new Vector3(-0.5f,0f,-0.8f),CoverType.Standing,true),

                // West Motor Pool Lane + West GuardTower (13)
                ("CP_West_HescoSouthChoke", new Vector3(-28.5f, 0f, -16.4f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   true),
                ("CP_West_HescoOuterSW",    new Vector3(-42.6f, 0f, -25.5f), new Vector3(+1f, 0f,  0f), CoverType.Crouch,   true),
                ("CP_West_TruckSouth",      new Vector3(-33.2f, 0f, -24.5f), new Vector3(+1f, 0f, +0.3f),CoverType.Standing,true),
                ("CP_West_BarrierS1",       new Vector3(-21.6f, 0f, -17.2f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_West_BarrierMid1",     new Vector3(-35.2f, 0f, -10.2f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_West_SandbagTower",    new Vector3(-42.8f, 0f, -15.5f), new Vector3(+1f, 0f,  0f), CoverType.Crouch,   true),
                ("CP_West_HescoMidLane",    new Vector3(-31.1f, 0f,  -1.5f), new Vector3(+1f, 0f,  0f), CoverType.Crouch,   true),
                ("CP_West_HescoOuterMid",   new Vector3(-48.5f, 0f,  +4.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_West_SandbagShed",     new Vector3(-34.5f, 0f,  +6.2f), new Vector3(+0.8f,0f,+0.5f),CoverType.Crouch,  true),
                ("CP_West_ShedInterior",    new Vector3(-44.5f, 0f, +14.8f), new Vector3( 0.4f,0f,-0.9f),CoverType.Crouch,  true),
                ("CP_West_HescoNorthPush",  new Vector3(-24.0f, 0f, +20.9f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_West_HescoNorthApron", new Vector3(-30.0f, 0f, +35.8f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_West_GuardTowerDeck",  new Vector3(-49.0f, HarborDepotMaterialLibrary.GuardTowerDeckY, -14.6f), new Vector3(+0.8f, 0f, +0.6f), CoverType.Crouch, true),

                // East Container Maze + Elevated Overpass + NE GuardTower (13)
                ("CP_East_HescoSouthChoke", new Vector3(+35.5f, 0f, -22.4f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   true),
                ("CP_East_SandbagSE",       new Vector3(+41.8f, 0f, -24.2f), new Vector3(-0.7f,0f,+0.7f),CoverType.Crouch,  true),
                ("CP_East_HescoWareS",      new Vector3(+20.1f, 0f, -15.5f), new Vector3(-1f, 0f,  0f), CoverType.Crouch,   true),
                ("CP_East_BarrierMidS",     new Vector3(+31.6f, 0f, -13.9f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_East_TunnelMidW",      new Vector3(+23.0f, 0f,   0.0f), new Vector3(-1f, 0f,  0f), CoverType.Standing, true),
                ("CP_East_HescoOuterMid",   new Vector3(+51.2f, 0f,  +0.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_East_BarrierMidN",     new Vector3(+31.6f, 0f, +13.9f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   true),
                ("CP_East_HescoWareN",      new Vector3(+20.1f, 0f, +15.5f), new Vector3(-1f, 0f,  0f), CoverType.Crouch,   true),
                ("CP_East_SandbagNE",       new Vector3(+34.5f, 0f, +26.4f), new Vector3(-0.3f,0f,-1f), CoverType.Crouch,   true),
                ("CP_East_HescoNorthPush",  new Vector3(+42.0f, 0f, +37.9f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   true),
                ("CP_East_Overpass_South",  new Vector3(EastCatwalkX, EastCatwalkY, -4.5f), new Vector3(-1f, 0f,  0f), CoverType.Crouch, true),
                ("CP_East_Overpass_North",  new Vector3(EastCatwalkX, EastCatwalkY, +4.5f), new Vector3(-1f, 0f,  0f), CoverType.Crouch, true),
                ("CP_East_GuardTowerDeck",  new Vector3(+49.0f, HarborDepotMaterialLibrary.GuardTowerDeckY, +26.6f), new Vector3(-0.8f, 0f, -0.6f), CoverType.Crouch, true),

                // Center Transit Warehouse 1F (8)
                ("CP_WH_1F_SouthWinW",      new Vector3(-13.5f, 0f, -13.2f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_WH_1F_SouthWinE",      new Vector3( +4.5f, 0f, -13.2f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_WH_1F_CenterHesco",    new Vector3(  0.0f, 0f,  -1.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch,   false),
                ("CP_WH_1F_WestAtriumHesco",new Vector3( -8.8f, 0f,  +5.8f), new Vector3( 0.2f,0f,-1f), CoverType.Crouch,   false),
                ("CP_WH_1F_EastAtriumCont", new Vector3( +5.6f, 0f,  +2.8f), new Vector3(-1f, 0f,  0f), CoverType.Standing, false),
                ("CP_WH_1F_NorthWinW",      new Vector3( -7.5f, 0f, +13.2f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   false),
                ("CP_WH_1F_NorthDoorE",     new Vector3( +7.5f, 0f, +13.2f), new Vector3( 0f, 0f, +1f), CoverType.Crouch,   false),
                ("CP_WH_1F_WestForklift",   new Vector3(-10.2f, 0f,  -2.6f), new Vector3(+1f, 0f,  0f), CoverType.Standing, false),

                // Center Transit Warehouse 2F (6)
                ("CP_WH_2F_OfficeSouthW",   new Vector3( -7.5f, SecondFloorY, -13.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch, true),
                ("CP_WH_2F_OfficeSouthE",   new Vector3( +7.5f, SecondFloorY, -13.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch, true),
                ("CP_WH_2F_SkybridgeS",     new Vector3( -0.6f, SecondFloorY,  -1.4f), new Vector3( 0f, 0f, -1f), CoverType.Crouch, true),
                ("CP_WH_2F_SkybridgeN",     new Vector3( +0.6f, SecondFloorY,  +1.4f), new Vector3( 0f, 0f, +1f), CoverType.Crouch, true),
                ("CP_WH_2F_NorthCatW",      new Vector3( -8.5f, SecondFloorY, +11.8f), new Vector3( 0f, 0f, -1f), CoverType.Crouch, true),
                ("CP_WH_2F_NorthCatE",      new Vector3( +8.5f, SecondFloorY, +11.8f), new Vector3( 0f, 0f, -1f), CoverType.Crouch, true)
            };

            for (int i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                GameObject go = new GameObject(n.name);
                go.tag = TacOpsLayers.TagCoverPoint;
                go.transform.SetParent(grp, false);
                go.transform.position = n.pos;
                go.transform.rotation = Quaternion.LookRotation(n.facing.normalized, Vector3.up);

                TacOpsCoverPoint cp = go.AddComponent<TacOpsCoverPoint>();
                cp.Configure(n.type, n.flank, peekLeft: true, peekRight: true, peekTop: n.type == CoverType.Crouch);
                list.Add(cp);
                stats.CoverPoints++;
            }

            return list;
        }

        private static void CreateFfaSpawnPoints(
            Transform parent,
            out Transform[] primarySpawns,
            out Transform[] flankSpawns,
            HarborBuildStats stats)
        {
            Transform grp = HarborDepotMaterialLibrary.CreateGroup(parent, "FFA_Spawns_30");

            // 22 Widely Distributed Ground / 1F FFA Safe Spawn Points across all 3 Lanes & Courtyards
            (string name, Vector3 pos, float yaw)[] groundSpecs =
            {
                // South Courtyard (5)
                ("Spawn_South_FarSW",      new Vector3(-48.5f, 0f, -49.0f),   45f),
                ("Spawn_South_MidW",       new Vector3(-16.0f, 0f, -50.5f),   10f),
                ("Spawn_South_MidE",       new Vector3(+15.5f, 0f, -50.5f),  -12f),
                ("Spawn_South_FarSE",      new Vector3(+48.5f, 0f, -49.0f),  -45f),
                ("Spawn_South_ApronE",     new Vector3(+34.5f, 0f, -49.5f),  -20f),
                // West Motor Pool Lane (5)
                ("Spawn_West_ConvoyS",     new Vector3(-42.5f, 0f, -35.5f),   25f),
                ("Spawn_West_OuterLaneS",  new Vector3(-53.2f, 0f,  -8.0f),   75f),
                ("Spawn_West_MidApron",    new Vector3(-22.5f, 0f,  -3.5f),   90f),
                ("Spawn_West_ShedInt",     new Vector3(-46.0f, 0f, +16.5f),  110f),
                ("Spawn_West_NorthYard",   new Vector3(-48.5f, 0f, +48.5f),  135f),
                // Center Transit Warehouse 1F (4)
                ("Spawn_WH_1F_WestAtrium", new Vector3(-11.5f, 0f,  -4.0f),   65f),
                ("Spawn_WH_1F_CenterMid",  new Vector3(  0.0f, 0f,  +2.8f),  180f),
                ("Spawn_WH_1F_EastAtrium", new Vector3(+12.2f, 0f,  -8.0f), -120f),
                ("Spawn_WH_1F_NorthBayW",  new Vector3(-11.8f, 0f, +12.2f),  150f),
                // East Container Maze & Crane Yard (4)
                ("Spawn_East_AlleySE",     new Vector3(+45.0f, 0f, -38.0f),  -35f),
                ("Spawn_East_OuterMid",    new Vector3(+52.8f, 0f,  -6.5f),  -90f),
                ("Spawn_East_WareCorridor",new Vector3(+21.5f, 0f,  +4.5f),  -90f),
                ("Spawn_East_AlleyNE",     new Vector3(+35.0f, 0f, +41.5f), -160f),
                // North Quay Courtyard (4)
                ("Spawn_North_MidW",       new Vector3(-19.5f, 0f, +50.5f),  165f),
                ("Spawn_North_CenterGate", new Vector3( -3.5f, 0f, +50.5f),  180f),
                ("Spawn_North_MidE",       new Vector3(+20.5f, 0f, +51.5f), -165f),
                ("Spawn_North_FarNE",      new Vector3(+49.5f, 0f, +49.5f), -135f)
            };
            primarySpawns = new Transform[groundSpecs.Length];
            for (int i = 0; i < groundSpecs.Length; i++)
            {
                GameObject go = new GameObject(groundSpecs[i].name);
                go.transform.SetParent(grp, false);
                go.transform.position = groundSpecs[i].pos;
                go.transform.rotation = Quaternion.Euler(0f, groundSpecs[i].yaw, 0f);
                primarySpawns[i] = go.transform;
                stats.SpawnsGround++;
            }

            // 8 Elevated Tactical Spawns (2 GuardTowers Y=4.0m, 2 East Overpass Y=3.2m, 4 Warehouse 2F Y=3.3m)
            (string name, Vector3 pos, float yaw)[] elevSpecs =
            {
                ("Spawn_Elev_WestGuardTower", new Vector3(-49.0f, HarborDepotMaterialLibrary.GuardTowerDeckY, -14.0f),   55f),
                ("Spawn_Elev_EastGuardTower", new Vector3(+49.0f, HarborDepotMaterialLibrary.GuardTowerDeckY, +26.0f), -125f),
                ("Spawn_Elev_EastOverpassS",  new Vector3(EastCatwalkX, EastCatwalkY, -5.0f), -85f),
                ("Spawn_Elev_EastOverpassN",  new Vector3(EastCatwalkX, EastCatwalkY, +5.0f), -95f),
                ("Spawn_Elev_WH_2F_BalcW",    new Vector3(-13.5f, SecondFloorY, -12.0f),  135f),
                ("Spawn_Elev_WH_2F_BalcE",    new Vector3(+13.5f, SecondFloorY, -12.0f), -135f),
                ("Spawn_Elev_WH_2F_CatW",     new Vector3(-11.5f, SecondFloorY, +12.0f),  180f),
                ("Spawn_Elev_WH_2F_CatE",     new Vector3(+11.5f, SecondFloorY, +12.0f),  180f)
            };
            flankSpawns = new Transform[elevSpecs.Length];
            for (int i = 0; i < elevSpecs.Length; i++)
            {
                GameObject go = new GameObject(elevSpecs[i].name);
                go.transform.SetParent(grp, false);
                go.transform.position = elevSpecs[i].pos;
                go.transform.rotation = Quaternion.Euler(0f, elevSpecs[i].yaw, 0f);
                flankSpawns[i] = go.transform;
                stats.SpawnsElevated++;
            }
        }

        // =====================================================================
        // O. Continuous Layer-10 NavMesh Baking & Full Reachability Audit
        // =====================================================================

        private static void BakeAndVerifyContinuousNavMesh(
            Transform tacticalRoot,
            Transform playerSpawn,
            Transform[] primarySpawns,
            Transform[] flankSpawns,
            Transform[] armoryStations,
            List<TacOpsCoverPoint> coverPoints,
            HarborBuildStats stats)
        {
            // Humanoid (agentTypeID 0): slope=42 deg (> 34.51 deg warehouse stairs & 32.0 deg guard-tower stairs!)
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

            GameObject navGo = new GameObject("HarborDepot_NavMeshSurface");
            navGo.transform.SetParent(tacticalRoot, false);

            NavMeshSurface surface = navGo.AddComponent<NavMeshSurface>();
            surface.agentTypeID = 0;
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = TacOpsLayers.NavigationMask;
            surface.ignoreNavMeshAgent = true;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.18f;
            surface.overrideTileSize = true;
            surface.tileSize = 128;

            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath) != null)
            {
                AssetDatabase.DeleteAsset(NavMeshAssetPath);
            }

            surface.BuildNavMesh();
            if (surface.navMeshData == null)
            {
                throw new InvalidOperationException("HarborDepot NavMeshSurface.BuildNavMesh() produced null navMeshData!");
            }

            NavMeshData bakedCopy = UnityEngine.Object.Instantiate(surface.navMeshData);
            bakedCopy.name = "HarborDepot_NavMesh";
            AssetDatabase.CreateAsset(bakedCopy, NavMeshAssetPath);
            AssetDatabase.SaveAssets();

            surface.RemoveData();
            surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath);
            surface.AddData();
            EditorUtility.SetDirty(surface);

            // Register all NavMeshLinks (East Sniper Overpass + both HD_GuardTower staircases)
            NavMeshLink[] links = UnityEngine.Object.FindObjectsByType<NavMeshLink>(FindObjectsInactive.Include);
            for (int i = 0; i < links.Length; i++)
            {
                links[i].UpdateLink();
            }

            stats.NavMeshValid = surface.navMeshData != null;

            // Snap CoverPoints cleanly onto the baked NavMesh
            for (int i = 0; i < coverPoints.Count; i++)
            {
                TacOpsCoverPoint cp = coverPoints[i];
                if (NavMesh.SamplePosition(cp.transform.position, out NavMeshHit hit, 2.2f, NavMesh.AllAreas))
                {
                    cp.transform.position = hit.position;
                }
                else
                {
                    stats.Notes.Add($"WARN: CoverPoint {cp.name} at {cp.transform.position} could not sample NavMesh.");
                }
            }

            Vector3 originPos = playerSpawn.position;
            if (NavMesh.SamplePosition(originPos, out NavMeshHit pHit, 2.0f, NavMesh.AllAreas))
            {
                originPos = pHit.position;
            }

            // Key cross-map tactical landmarks including BOTH Y=4.0m GuardTower decks & East Y=3.2m Overpass!
            (string label, Vector3 target)[] landmarks =
            {
                ("WH_1F_Center",        new Vector3(  0.0f, 0f,  0.0f)),
                ("WH_1F_WestAtrium",    new Vector3(-11.0f, 0f, -4.0f)),
                ("WH_1F_EastAtrium",    new Vector3(+12.0f, 0f, -8.0f)),
                ("WH_2F_NW_StairTop",   new Vector3(-15.5f, SecondFloorY, +11.0f)),
                ("WH_2F_NE_StairTop",   new Vector3(+15.5f, SecondFloorY, +11.0f)),
                ("WH_2F_SW_StairTop",   new Vector3(-15.5f, SecondFloorY, -11.0f)),
                ("WH_2F_SE_StairTop",   new Vector3(+15.5f, SecondFloorY, -11.0f)),
                ("WH_2F_Skybridge",     new Vector3(  0.0f, SecondFloorY,   0.0f)),
                ("WH_2F_DispatchOffice",new Vector3(  0.0f, SecondFloorY, -11.2f)),
                ("West_MotorPoolMid",   new Vector3(-34.0f, 0f,  -8.0f)),
                ("West_CheckpointShed", new Vector3(-45.5f, 0f, +16.5f)),
                ("West_GuardTowerDeck", new Vector3(-49.0f, HarborDepotMaterialLibrary.GuardTowerDeckY, -14.0f)),
                ("East_ContainerMaze",  new Vector3(+32.0f, 0f,  -2.0f)),
                ("East_OverpassDeck",   new Vector3(EastCatwalkX, EastCatwalkY, 0.0f)),
                ("East_GuardTowerDeck", new Vector3(+49.0f, HarborDepotMaterialLibrary.GuardTowerDeckY, +26.0f)),
                ("North_QuayApron",     new Vector3(  0.0f, 0f, +46.0f))
            };
            for (int i = 0; i < landmarks.Length; i++)
            {
                VerifySingleNavPath(originPos, landmarks[i].target, $"PlayerSpawn->{landmarks[i].label}", stats);
            }

            // Verify ALL 6 Armory Supply Stations
            for (int i = 0; i < armoryStations.Length; i++)
            {
                Transform st = armoryStations[i];
                VerifySingleNavPath(originPos, st.position + st.forward * 1.35f, $"PlayerSpawn->{st.name}", stats);
            }

            // Verify ALL 30 FFA Spawns <-> PlayerSpawn
            var allSpawns = new List<Transform>(primarySpawns.Length + flankSpawns.Length);
            allSpawns.AddRange(primarySpawns);
            allSpawns.AddRange(flankSpawns);
            for (int i = 0; i < allSpawns.Count; i++)
            {
                Transform sp = allSpawns[i];
                if (NavMesh.SamplePosition(sp.position, out NavMeshHit spHit, 2.2f, NavMesh.AllAreas))
                {
                    sp.position = spHit.position;
                }
                VerifySingleNavPath(sp.position, originPos, $"{sp.name}->PlayerSpawn", stats);
            }
        }

        private static void VerifySingleNavPath(Vector3 fromPos, Vector3 toPos, string label, HarborBuildStats stats)
        {
            stats.NavPathsTotal++;
            Vector3 a = fromPos;
            Vector3 b = toPos;
            if (NavMesh.SamplePosition(a, out NavMeshHit ha, 2.2f, NavMesh.AllAreas)) a = ha.position;
            if (NavMesh.SamplePosition(b, out NavMeshHit hb, 2.2f, NavMesh.AllAreas)) b = hb.position;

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
        // P. Scene Integrity Audit & Utility Helpers
        // =====================================================================

        private static void AuditSceneIntegrity(Scene scene, HarborBuildStats stats)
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

        private static Dictionary<string, Material> LoadArenaMaterialLookup()
        {
            string[] names =
            {
                "M_WeatheredConcrete", "M_OliveSteel", "M_RustSteel", "M_DarkGunmetal",
                "M_SteelGrating", "M_SandbagBurlap", "M_CratePolymer", "M_WoodPlanks",
                "M_HazardStripe", "M_FloodlightLens", "M_WarningBeacon"
            };
            var dict = new Dictionary<string, Material>(StringComparer.Ordinal);
            for (int i = 0; i < names.Length; i++)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/TacOps/Materials/Arena/{names[i]}.mat");
                if (m != null) dict[names[i]] = m;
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

            HarborDepotMaterialLibrary.ApplyMaterialsByName(go, arenaMats);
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

        private static void CreateNavMeshLink(string name, Transform parent, Vector3 startWorld, Vector3 endWorld)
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

        private static void CreatePointLight(string name, Transform parent, Vector3 pos, Color color, float intensity, float range)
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
            l.shadows = LightShadows.None;
        }

        private static void DisableChildByName(GameObject root, string childName)
        {
            Transform found = HarborDepotMaterialLibrary.FindDeepChild(root.transform, childName);
            if (found != null) found.gameObject.SetActive(false);
        }

        private static void PlaceSoftWall(
            Dictionary<string, GameObject> pf,
            Transform parent,
            string name,
            Vector3 pos,
            float yaw,
            bool isWood,
            HarborBuildStats stats)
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
            HarborBuildStats stats)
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
            HarborBuildStats stats)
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

        private static GameObject LoadFbx(string path)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) throw new InvalidOperationException($"Missing required FBX asset: {path}");
            return go;
        }

        private static string FormatReport(HarborBuildStats s)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TacOpsHarborDepotBuilder: HarborDepot.unity (112x112m 3-Lane Military Port FFA) Complete ===");
            sb.AppendLine($"HarborKit: TexturesConfigured={s.TexturesConfigured}, MaterialsBuilt={s.MaterialsBuilt}, ModelsRemapped={s.ModelsRemapped}");
            sb.AppendLine($"Props: Trucks={s.TacticalTrucks}, Forklifts={s.Forklifts}, HescoBarriers={s.HescoBarriers} (1.15m), Generators={s.Generators}, CableSpools={s.CableSpools}, Containers={s.WeatheredContainers}, GuardTowers={s.GuardTowers} (Y=4.0m)");
            sb.AppendLine($"ArchDecor: HighBayLights={s.HighBayLights}, CeilingTrusses={s.CeilingTrusses}, VentDucts={s.VentDucts}, WeatheringDecals={s.WeatheringDecals}");
            sb.AppendLine($"Destructibles: SoftWalls={s.SoftWallsDrywall + s.SoftWallsWood} (Drywall={s.SoftWallsDrywall}, Wood={s.SoftWallsWood}), Doors={s.DestructibleDoors}, Glass={s.BreakableGlass}");
            sb.AppendLine($"PhysicsToys: Barrels={s.ExplosiveBarrels}, Propane={s.PropaneTanks}, Extinguishers={s.FireExtinguishers}, Crates={s.WoodCrates}, Desks={s.OfficeDesks}, Shelves={s.SteelShelves}, ArmoryStations={s.ArmoryStations}/6");
            sb.AppendLine($"Tactical: FfaSpawns={s.SpawnsGround + s.SpawnsElevated} (Ground={s.SpawnsGround}, Elevated={s.SpawnsElevated}), CoverPoints={s.CoverPoints}, BreachAudio={s.BreachAudioClipsBound}/30 (Null={s.BreachAudioClipsNull})");
            sb.AppendLine($"NavMesh: Valid={s.NavMeshValid}, PathComplete={s.NavPathsVerified}/{s.NavPathsTotal}");
            sb.AppendLine($"Audit: AudioListeners={s.AudioListeners}, DefaultMaterials={s.DefaultMaterials}, PinkShaders={s.PinkShaders}, MissingScripts={s.MissingScripts}");
            if (s.Notes.Count > 0)
            {
                sb.AppendLine("Notes:");
                for (int i = 0; i < s.Notes.Count; i++) sb.AppendLine("  - " + s.Notes[i]);
            }
            return sb.ToString();
        }
    }
}
