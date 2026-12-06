using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using TacOps.Contracts;
using TacOps.UI;

namespace TacOps.Editor
{
    /// <summary>
    /// Deterministic V13 UI sprite importer and asset binder.
    /// Configures crisp uncompressed single-Sprite TextureImporter settings for the 4 new bespoke
    /// weapon silhouettes (HC50, KR76, MG55, SR7), verifies existing weapon silhouettes, ensures
    /// UI_ShotgunSpreadRing.png exists on disk, and binds every reference into
    /// Assets/TacOps/UI/Sprites/TacOpsUiAssets.asset.
    ///
    /// Safe to run via MenuItem, Wave 3 C# integration scripts, or batchmode:
    ///   -executeMethod TacOps.Editor.TacOpsUiSpriteBinderV13.BindAllUiSprites
    /// </summary>
    public static class TacOpsUiSpriteBinderV13
    {
        private static readonly string[] RequiredSimpleSprites =
        {
            "UI_Weapon_M1911.png",
            "UI_Weapon_HC50.png",
            "UI_Weapon_MP7.png",
            "UI_Weapon_M870.png",
            "UI_Weapon_M4A1.png",
            "UI_Weapon_KR76.png",
            "UI_Weapon_MG55.png",
            "UI_Weapon_SR7.png",
            "UI_ShotgunSpreadRing.png"
        };

        private static readonly WeaponId[] EightGunIds =
        {
            WeaponId.M1911,
            WeaponId.HC50,
            WeaponId.MP7,
            WeaponId.M870,
            WeaponId.M4A1,
            WeaponId.KR76,
            WeaponId.MG55,
            WeaponId.SR7
        };

        [MenuItem("TacOps/UI/Bind V13 UI Sprites & 8-Gun Silhouettes")]
        public static void BindAllUiSprites()
        {
            BindAndReturnAssets(TacOpsUiAssetsSO.DefaultAssetPath, throwIfIncomplete: Application.isBatchMode);
        }

        /// <summary>
        /// Configures Sprite importers for all V13 weapon silhouettes + ShotgunSpreadRing and refreshes
        /// TacOpsUiAssets.asset so all 8 firearms map 1:1 to unique sprites with zero cross-weapon fallback.
        /// </summary>
        public static TacOpsUiAssetsSO BindAndReturnAssets(
            string assetPath = TacOpsUiAssetsSO.DefaultAssetPath,
            bool throwIfIncomplete = true)
        {
            EnsureShotgunSpreadRingPngOnDisk();

            // First sync refresh so newly written PNG files have TextureImporters available.
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            int reimportedCount = 0;
            for (int i = 0; i < RequiredSimpleSprites.Length; i++)
            {
                string spriteAssetPath = $"{TacOpsUiAssetsSO.DefaultSpritesFolder}/{RequiredSimpleSprites[i]}";
                if (ConfigureSingleSpriteImporter(spriteAssetPath))
                {
                    reimportedCount++;
                }
            }

            if (reimportedCount > 0)
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            TacOpsUiAssetsSO assets = AssetDatabase.LoadAssetAtPath<TacOpsUiAssetsSO>(assetPath);
            if (assets == null)
            {
                assets = ScriptableObject.CreateInstance<TacOpsUiAssetsSO>();
                AssetDatabase.CreateAsset(assets, assetPath);
            }

            bool complete = assets.PopulateFromProjectAssets();
            EditorUtility.SetDirty(assets);
            AssetDatabase.SaveAssets();

            // Verify all 8 firearms resolve to distinct non-null Sprite references.
            int uniqueCount = 0;
            System.Collections.Generic.HashSet<Sprite> seen = new System.Collections.Generic.HashSet<Sprite>();
            for (int i = 0; i < EightGunIds.Length; i++)
            {
                Sprite s = assets.GetWeaponSprite(EightGunIds[i]);
                if (s != null && seen.Add(s))
                {
                    uniqueCount++;
                }
            }

            if (!complete || uniqueCount != EightGunIds.Length)
            {
                string msg =
                    $"[TacOpsUiSpriteBinderV13] TacOpsUiAssets incomplete at '{assetPath}'. " +
                    $"UniqueWeaponSprites={uniqueCount}/{EightGunIds.Length}, Missing=[{assets.DescribeMissingAssets()}].";
                if (throwIfIncomplete)
                {
                    throw new InvalidOperationException(msg);
                }
                Debug.LogError(msg);
                return assets;
            }

            Debug.Log(
                $"[TacOpsUiSpriteBinderV13] Bound & verified '{assetPath}' " +
                $"(Reimported={reimportedCount}, UniqueWeaponSprites={uniqueCount}/8, ShotgunSpreadRing=OK, IsComplete=true).");
            return assets;
        }

        private static bool ConfigureSingleSpriteImporter(string assetPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[TacOpsUiSpriteBinderV13] TextureImporter not found for '{assetPath}'.");
                return false;
            }

            bool changed = false;
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                changed = true;
            }
            if (importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                changed = true;
            }
            if (importer.mipmapEnabled)
            {
                importer.mipmapEnabled = false;
                changed = true;
            }
            if (!importer.sRGBTexture)
            {
                importer.sRGBTexture = true;
                changed = true;
            }
            if (!importer.alphaIsTransparency)
            {
                importer.alphaIsTransparency = true;
                changed = true;
            }
            if (importer.filterMode != FilterMode.Bilinear)
            {
                importer.filterMode = FilterMode.Bilinear;
                changed = true;
            }
            if (importer.wrapMode != TextureWrapMode.Clamp)
            {
                importer.wrapMode = TextureWrapMode.Clamp;
                changed = true;
            }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                changed = true;
            }
            if (Mathf.Abs(importer.spritePixelsPerUnit - 100f) > 0.01f)
            {
                importer.spritePixelsPerUnit = 100f;
                changed = true;
            }
            if (importer.spriteBorder.sqrMagnitude > 0.001f)
            {
                importer.spriteBorder = Vector4.zero;
                changed = true;
            }

            // Read AFTER updating TextureImporter properties so SetTextureSettings preserves all changes above.
            TextureImporterSettings settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (settings.spriteMeshType != SpriteMeshType.FullRect)
            {
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }

            return changed;
        }

        /// <summary>
        /// Safety net: if UI_ShotgunSpreadRing.png was ever removed from disk, synthesizes the exact
        /// 256x256 daylight-hardened hairline spread ring matching TacOpsHudController.GetOrCreateShotgunRingSprite().
        /// </summary>
        private static void EnsureShotgunSpreadRingPngOnDisk()
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
            string diskPath = Path.Combine(projectRoot, "Assets", "TacOps", "UI", "Sprites", "UI_ShotgunSpreadRing.png");
            if (File.Exists(diskPath))
            {
                return;
            }

            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            try
            {
                Color[] pixels = new Color[size * size];
                const float center = (size - 1) * 0.5f;
                const float invRadius = 1f / center;
                const float ringR = 0.80f;
                const float ringHalfThick = 0.0125f;
                const float outlineOuter = ringHalfThick + 0.0115f;
                const float aaWidth = 0.0085f;

                for (int y = 0; y < size; y++)
                {
                    float dy = (y - center) * invRadius;
                    int row = y * size;
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - center) * invRadius;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float distFromRing = Mathf.Abs(r - ringR);

                        float whiteRing = 1f - SmoothStep(ringHalfThick - aaWidth * 0.5f, ringHalfThick + aaWidth * 0.5f, distFromRing);
                        float darkOutline = 1f - SmoothStep(outlineOuter - aaWidth * 0.6f, outlineOuter + aaWidth * 0.6f, distFromRing);

                        float ax = Mathf.Abs(dx);
                        float ay = Mathf.Abs(dy);
                        float notchWhite = 0f;
                        float notchOutline = 0f;
                        if (r >= (ringR + ringHalfThick * 0.6f) && r <= (ringR + 0.088f))
                        {
                            float minAxis = Mathf.Min(ax, ay);
                            float tipFade = 1f - SmoothStep(ringR + 0.068f, ringR + 0.088f, r);
                            notchWhite = (1f - SmoothStep(0.0065f, 0.0135f, minAxis)) * tipFade;
                            notchOutline = (1f - SmoothStep(0.0145f, 0.0235f, minAxis)) * tipFade;
                        }

                        float w = Mathf.Clamp01(Mathf.Max(whiteRing, notchWhite));
                        float o = Mathf.Clamp01(Mathf.Max(darkOutline, notchOutline));
                        float finalAlpha = Mathf.Clamp01(Mathf.Max(w * 0.94f, o * 0.56f));
                        if (finalAlpha <= 0.002f)
                        {
                            pixels[row + x] = Color.clear;
                        }
                        else
                        {
                            float coreMix = Mathf.Clamp01((w * 0.94f) / Mathf.Max(0.001f, finalAlpha));
                            pixels[row + x] = new Color(
                                Mathf.Lerp(0.043f, 1.0f, coreMix),
                                Mathf.Lerp(0.063f, 1.0f, coreMix),
                                Mathf.Lerp(0.094f, 1.0f, coreMix),
                                finalAlpha);
                        }
                    }
                }

                tex.SetPixels(pixels);
                tex.Apply(false, false);

                string dir = Path.GetDirectoryName(diskPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllBytes(diskPath, tex.EncodeToPNG());
                Debug.Log("[TacOpsUiSpriteBinderV13] Generated missing UI_ShotgunSpreadRing.png on disk.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.00001f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
