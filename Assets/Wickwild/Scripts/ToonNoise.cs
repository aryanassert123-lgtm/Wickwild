using UnityEngine;

namespace Wickwild
{
    /// <summary>Draws the shaders' tiling patterns into one small texture, so pixels look them up instead of computing them.</summary>
    public static class ToonNoise
    {
        const int Size = 256;
        static readonly int NoiseId = Shader.PropertyToID("_WickNoise");
        static Texture2D texture;

        public static void Ensure()
        {
            if (texture == null) texture = Create();
            Shader.SetGlobalTexture(NoiseId, texture);
        }

        static Texture2D Create()
        {
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = (float)x / Size, v = (float)y / Size;
                float patches = Value(u, v, 8, 1);
                float clouds = Value(u, v, 8, 2) * 0.55f + Value(u, v, 17, 3) * 0.3f + Value(u, v, 34, 4) * 0.15f;
                pixels[y * Size + x] = new Color(patches, clouds, Net(u, v, 6), 1f);
            }
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
            {
                name = "Wickwild Noise", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave,
            };
            t.SetPixels32(pixels);
            t.Apply(true, true);
            return t;
        }

        static float Hash(int x, int y, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + salt * 974634777);
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        static float Value(float u, float v, int cells, int salt)
        {
            float x = u * cells, y = v * cells;
            int ix = (int)x, iy = (int)y, jx = (ix + 1) % cells, jy = (iy + 1) % cells;
            float fx = Mathf.SmoothStep(0, 1, x - ix), fy = Mathf.SmoothStep(0, 1, y - iy);
            return Mathf.Lerp(Mathf.Lerp(Hash(ix, iy, salt), Hash(jx, iy, salt), fx),
                              Mathf.Lerp(Hash(ix, jy, salt), Hash(jx, jy, salt), fx), fy);
        }

        /// <summary>Gap between the two nearest cell centres: zero along the lines of a net.</summary>
        static float Net(float u, float v, int cells)
        {
            float x = u * cells, y = v * cells, a = 9f, b = 9f;
            int ix = (int)x, iy = (int)y;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int cx = (ix + dx + cells) % cells, cy = (iy + dy + cells) % cells;
                float px = ix + dx + 0.15f + 0.7f * Hash(cx, cy, 5) - x, py = iy + dy + 0.15f + 0.7f * Hash(cx, cy, 6) - y;
                float d = Mathf.Sqrt(px * px + py * py);
                if (d < a) { b = a; a = d; } else if (d < b) b = d;
            }
            return Mathf.Clamp01(b - a);
        }
    }
}
