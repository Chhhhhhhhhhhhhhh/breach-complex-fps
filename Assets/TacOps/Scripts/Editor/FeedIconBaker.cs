using System;
using System.IO;
using TacOps.Contracts;
using TacOps.UI;
using UnityEditor;
using UnityEngine;

namespace TacOps.Editor
{
    public static class FeedIconBaker
    {
        const int Size = FeedIcons.AtlasSize;
        const string Path = "Assets/Resources/" + FeedIcons.Resource + ".png";

        [MenuItem("TacOps/UI/Rebuild kill feed icons")]
        public static void Bake()
        {
            var atlas = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            try
            {
                var pixels = new Color32[Size * Size];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 0);
                for (int i = 0; i <= FeedIcons.Skull; i++)
                {
                    var b = FeedIcons.Bounds(i);
                    if (i == FeedIcons.Skull) Glyph(pixels, b, Skull);
                    else if (i == (int)WeaponId.Melee) Glyph(pixels, b, Blade);
                    else if (i == (int)WeaponId.FragM67) Glyph(pixels, b, Frag);
                    else if (i == (int)WeaponId.None) Glyph(pixels, b, Blast);
                    else Firearm(pixels, b, (WeaponId)i);
                }
                atlas.SetPixels32(pixels);
                atlas.Apply();
                File.WriteAllBytes(Path, atlas.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(atlas); }

            AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(Path);
            importer.textureType = TextureImporterType.Default;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.isReadable = false;
            importer.SaveAndReimport();
        }

        // Sample the original, uncompressed alpha mask. Don't change the loadout art's import settings.
        static void Firearm(Color32[] pixels, RectInt b, WeaponId id)
        {
            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!image.LoadImage(File.ReadAllBytes($"Assets/Resources/Arsenal/{id}.png")))
                    throw new InvalidDataException($"Could not read {id}");
                var a = image.GetPixels32();
                int w = image.width, h = image.height;
                int left = w, right = -1, top = -1, bottom = h;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (a[y * w + x].a < 128) continue;
                    left = Math.Min(x, left); right = Math.Max(x, right);
                    bottom = Math.Min(y, bottom); top = Math.Max(y, top);
                }
                if (right <= left || top <= bottom) throw new InvalidDataException($"Empty profile for {id}");

                // Mirror toward the victim. Reserve a one-pixel outline allowance for narrow barrels.
                float dx = (right + 1 - left) / (float)(b.width - 2);
                float dy = (top + 1 - bottom) / (float)(b.height - 2);
                for (int y = 0; y < b.height; y++)
                for (int x = 0; x < b.width; x++)
                {
                    int x0 = Math.Max(0, Mathf.FloorToInt(right + 1 - x * dx));
                    int x1 = Math.Min(w, Mathf.CeilToInt(right + 1 - (x - 1) * dx));
                    int y0 = Math.Max(0, Mathf.FloorToInt(bottom + (y - 1) * dy));
                    int y1 = Math.Min(h, Mathf.CeilToInt(bottom + y * dy));
                    if (x1 <= x0 || y1 <= y0) continue;
                    int alpha = 0;
                    for (int v = y0; v < y1; v++)
                    for (int u = x0; u < x1; u++) alpha += a[v * w + u].a;
                    byte coverage = (byte)Math.Min(255, alpha * 2 / ((x1 - x0) * (y1 - y0)));
                    int center = (b.y + y) * Size + b.x + x;
                    pixels[center].a = Math.Max(pixels[center].a, coverage);
                    // Light optical compensation for sub-pixel details at small HUD scales.
                    byte edge = (byte)(coverage * .55f);
                    pixels[center-1].a = Math.Max(pixels[center-1].a, edge);
                    pixels[center+1].a = Math.Max(pixels[center+1].a, edge);
                    pixels[center-Size].a = Math.Max(pixels[center-Size].a, edge);
                    pixels[center+Size].a = Math.Max(pixels[center+Size].a, edge);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(image); }
        }

        // The compact symbols use a 32-unit design grid. Holes are transparent at every scale.
        static void Glyph(Color32[] pixels, RectInt b, Func<float, float, bool> inside)
        {
            for (int y = 0; y < b.height; y++)
            for (int x = 0; x < b.width; x++)
            {
                int n = 0;
                for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                    if (inside((x + (i+.5f)/4) * 32 / b.width, (y + (j+.5f)/4) * 32 / b.height)) n++;
                pixels[(b.yMax - 1 - y) * Size + b.x + x].a = (byte)(n * 255 / 16);
            }
        }

        static bool Skull(float x, float y)
        {
            x = Mathf.Abs(x - 16);
            if (y < 12) return x*x / 225 + (12-y)*(12-y) / 132 <= 1;
            if (x > 15 - .25f * (y-12)) return false;
            if (x > 2 && x < 12 && y > 16.5f - x * .38f && y < 21 - Mathf.Abs(x-7) * .37f) return false;
            if (y > 19 && y < 25 && x < (y-19) * .58f) return false;
            if (y < 24) return true;
            if (x > 8.5f && y > 26 - (x-8.5f)*.55f) return false;
            return y <= 32 - x * .18f && !(y > 26 && Mathf.Abs(x-3) < 1.25f);
        }

        static bool Frag(float x, float y)
        {
            float r = (x-7)*(x-7) + (y-6)*(y-6);
            return (r <= 25 && r >= 8) || (x >= 11 && x < 21 && y > 2 && y < 11)
                || (y > 1 && y < 5 && x > 7 && x < 25)
                || (y > 2 && y < 18 && Mathf.Abs(x - 22 - .48f*y) < 1.9f)
                || (x-14)*(x-14) + (y-20)*(y-20) < 134;
        }

        static bool Blade(float x, float y)
        {
            if (x < 11) return y > 10 && y < 22;
            if (x < 13) return y > 3 && y < 29;
            return y > 9 && y < 22 - Mathf.Max(0, x-23) * 1.44f;
        }

        static bool Blast(float x, float y)
        {
            float a = Mathf.Atan2(y-16, x-16);
            float r = Mathf.Sqrt((x-16)*(x-16)+(y-16)*(y-16));
            return r < 8 + 8 * Mathf.Pow(.5f + .5f * Mathf.Cos(a * 8), 3) && r > 3;
        }
    }
}
