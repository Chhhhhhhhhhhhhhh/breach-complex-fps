using UnityEngine;

namespace TacOps.Core
{
    // One shared, linear 256 KiB lattice for the weathering, rain and wave
    // octaves. The half-texel offset in SurfaceNoise.hlsl centres cell (0,0).
    internal static class EncoreNoiseTable
    {
        const int Edge = 512;
        static Texture2D table;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bind()
        {
            Shader.SetGlobalFloat("_EncoreNoiseStep", 0);
            if (!SystemInfo.SupportsTextureFormat(TextureFormat.R8)) return;
            if (!table)
            {
                table = new Texture2D(Edge, Edge, TextureFormat.R8, false, true)
                {
                    name = "Surface lattice",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Repeat,
                    anisoLevel = 0,
                    hideFlags = HideFlags.HideAndDontSave
                };
                var texels = table.GetRawTextureData<byte>();
                for (int y = 0; y < Edge; y++)
                {
                    float b = Frac((y - Edge / 2) * .1031f);
                    for (int x = 0; x < Edge; x++)
                    {
                        float a = Frac((x - Edge / 2) * .1031f);
                        float d = a * (b + 33.33f) + b * (a + 33.33f) + a * (a + 33.33f);
                        float u = a + d;
                        float value = Frac((u + (b + d)) * u);
                        texels[y * Edge + x] = (byte)(value * 255f + .5f);
                    }
                }
                table.Apply(false, true);
            }
            Shader.SetGlobalTexture("_EncoreNoiseLattice", table);
            Shader.SetGlobalFloat("_EncoreNoiseStep", 1f / Edge);
        }

        static float Frac(float x) => x - Mathf.Floor(x);
    }
}
