#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TacOps.UI
{
    /// <summary>
    /// Enforces crisp uncompressed Sprite import settings and deterministic 9-slice borders
    /// for all generated PNG sprites under Assets/TacOps/UI/Sprites/.
    /// </summary>
    public sealed class TacOpsUiSpritePostprocessor : AssetPostprocessor
    {
        private const string SpritesPrefix = "Assets/TacOps/UI/Sprites/";

        private void OnPreprocessTexture()
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return;
            }

            string normalized = assetPath.Replace('\\', '/');
            if (!normalized.StartsWith(SpritesPrefix, StringComparison.OrdinalIgnoreCase) ||
                !normalized.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            TextureImporter importer = assetImporter as TextureImporter;
            if (importer == null)
            {
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100f;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 1024;
            importer.sRGBTexture = true;

            string fileName = Path.GetFileName(normalized);
            if (string.Equals(fileName, "UI_PanelChamfer.png", StringComparison.OrdinalIgnoreCase))
            {
                importer.spriteBorder = new Vector4(42f, 42f, 42f, 42f);
            }
            else if (string.Equals(fileName, "UI_ButtonTac.png", StringComparison.OrdinalIgnoreCase))
            {
                importer.spriteBorder = new Vector4(32f, 22f, 32f, 22f);
            }
            else if (string.Equals(fileName, "UI_BarTac.png", StringComparison.OrdinalIgnoreCase))
            {
                importer.spriteBorder = new Vector4(12f, 12f, 12f, 12f);
            }
            else
            {
                importer.spriteBorder = Vector4.zero;
            }
        }
    }
}
#endif
