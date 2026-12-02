using System.Collections.Generic;
using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// Generates tileable grime textures (RGB albedo, A height) procedurally so the
    /// project needs no painted texture assets. Results are cached per grime type.
    /// </summary>
    public static class GrimeTextureFactory
    {
        const int Size = 256;
        static readonly Dictionary<GrimeType, Texture2D> Cache = new Dictionary<GrimeType, Texture2D>();

        public static Texture2D Get(GrimeType type)
        {
            if (Cache.TryGetValue(type, out var tex) && tex != null) return tex;
            tex = Build(type);
            Cache[type] = tex;
            return tex;
        }

        /// <summary>Neutral grey-blue wear/grunge texture for the hangar environment shader.</summary>
        public static Texture2D BuildWear(int size = 256)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "HangarWear", wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size;
                float n = Fbm(u, v, 4, 51);
                float streak = Fbm(u * 0.25f, v, 3, 53);       // vertical run-off streaks
                float speck = Value(u, v, 128, 57);
                float h = Mathf.Clamp01(n * 0.6f + streak * 0.3f + speck * 0.1f);
                float g = Mathf.Lerp(0.42f, 0.68f, h);
                var c = new Color(g * 0.95f, g, g * 1.06f, h);
                px[y * size + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        static Texture2D Build(GrimeType type)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
            {
                name = "Grime_" + type,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = (float)x / Size, v = (float)y / Size;
                Color c;
                float h;
                switch (type)
                {
                    case GrimeType.Rust: Rust(u, v, out c, out h); break;
                    case GrimeType.Mud: Mud(u, v, out c, out h); break;
                    case GrimeType.Vines: Vines(u, v, out c, out h); break;
                    default: Dirt(u, v, out c, out h); break;
                }
                c.a = Mathf.Clamp01(h);
                px[y * Size + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        // ---------------------------------------------------------------- looks
        static void Rust(float u, float v, out Color c, out float h)
        {
            float n = Fbm(u, v, 4, 5);
            float pits = Worley(u, v, 18, 7);
            float speck = Value(u, v, 64, 9);
            var dark = new Color(0.20f, 0.08f, 0.04f);
            var mid = new Color(0.47f, 0.19f, 0.07f);
            var bright = new Color(0.78f, 0.38f, 0.12f);
            c = Color.Lerp(dark, mid, Smooth(0.25f, 0.65f, n));
            c = Color.Lerp(c, bright, Smooth(0.72f, 0.95f, speck) * 0.6f);
            c *= Mathf.Lerp(0.7f, 1f, Smooth(0.05f, 0.25f, pits));
            h = n * 0.7f + (1f - pits) * 0.15f + speck * 0.15f;
        }

        static void Mud(float u, float v, out Color c, out float h)
        {
            float n = Fbm(u, v, 3, 11);
            float clumps = 1f - Worley(u, v, 10, 13);
            float fine = Fbm(u, v, 24, 17);
            var wet = new Color(0.17f, 0.12f, 0.07f);
            var dry = new Color(0.42f, 0.32f, 0.21f);
            c = Color.Lerp(wet, dry, Smooth(0.35f, 0.75f, n * 0.6f + fine * 0.4f));
            // dried cracks
            float crack = Smooth(0.03f, 0.0f, Worley(u, v, 7, 19) - 0.02f);
            c *= 1f - crack * 0.35f;
            h = n * 0.55f + clumps * 0.35f + fine * 0.1f;
        }

        static void Vines(float u, float v, out Color c, out float h)
        {
            // dense foliage mosaic: each Worley cell is a leaf, shaded by its own random tone,
            // with dark gaps between leaves and twisting stems on top.
            WorleyCell(u, v, 22, 23, out float f1, out float f2, out float id);
            WorleyCell(u + 0.31f, v + 0.17f, 34, 29, out float g1, out float g2, out float id2);
            float leafA = Smooth(0.0f, 0.22f, f2 - f1);          // 0 at leaf borders
            float leafB = Smooth(0.0f, 0.18f, g2 - g1);
            float useB = Value(u, v, 6, 41) > 0.5f ? 1f : 0f;    // patches of smaller leaves
            float leaf = Mathf.Lerp(leafA, leafB, useB);
            float tone = Mathf.Lerp(id, id2, useB);
            var deep = new Color(0.03f, 0.08f, 0.03f);
            var dark = new Color(0.10f, 0.24f, 0.07f);
            var mid = new Color(0.20f, 0.40f, 0.10f);
            var young = new Color(0.42f, 0.56f, 0.16f);
            Color leafCol = tone < 0.5f ? Color.Lerp(dark, mid, tone * 2f) : Color.Lerp(mid, young, (tone - 0.5f) * 2f);
            // light falls off toward each leaf's edge
            leafCol *= Mathf.Lerp(0.55f, 1.05f, leaf);
            c = Color.Lerp(deep, leafCol, Smooth(0.05f, 0.35f, leaf));
            // stems: thin winding lines from two noise fields
            float stem1 = Smooth(0.025f, 0f, Mathf.Abs(Fbm(u, v, 3, 37) - 0.5f));
            float stem2 = Smooth(0.018f, 0f, Mathf.Abs(Fbm(u + 0.5f, v, 4, 39) - 0.5f));
            float stem = Mathf.Max(stem1, stem2 * 0.8f);
            c = Color.Lerp(c, new Color(0.22f, 0.16f, 0.08f), stem * 0.85f);
            h = Mathf.Clamp01(leaf * 0.7f + Fbm(u, v, 5, 31) * 0.3f + stem * 0.2f);
        }

        static void WorleyCell(float u, float v, int period, int seed, out float f1, out float f2, out float id)
        {
            float x = u * period, y = v * period;
            int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
            f1 = 10f; f2 = 10f; id = 0f;
            for (int oy = -1; oy <= 1; oy++)
            for (int ox = -1; ox <= 1; ox++)
            {
                int gx = cx + ox, gy = cy + oy;
                int wx = ((gx % period) + period) % period, wy = ((gy % period) + period) % period;
                float px = gx + Hash(wx, wy, seed), py = gy + Hash(wx, wy, seed + 7);
                // stretch so cells read as elongated leaves
                float dx = (px - x) * 1.0f, dy = (py - y) * 1.6f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d < f1) { f2 = f1; f1 = d; id = Hash(wx, wy, seed + 13); }
                else if (d < f2) f2 = d;
            }
        }

        static void Dirt(float u, float v, out Color c, out float h)
        {
            float n = Fbm(u, v, 4, 41);
            float fine = Value(u, v, 96, 43);
            var a = new Color(0.40f, 0.35f, 0.26f);
            var b = new Color(0.66f, 0.59f, 0.45f);
            c = Color.Lerp(a, b, n * 0.8f + fine * 0.2f);
            h = n * 0.85f + fine * 0.15f;
        }

        // ---------------------------------------------------------------- tileable noise
        static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        /// <summary>Value noise that tiles every 1 unit of (u, v) with 'period' lattice cells.</summary>
        static float Value(float u, float v, int period, int seed)
        {
            float x = u * period, y = v * period;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            int Wrap(int i) => ((i % period) + period) % period;
            float a = Hash(Wrap(x0), Wrap(y0), seed);
            float b = Hash(Wrap(x0 + 1), Wrap(y0), seed);
            float c = Hash(Wrap(x0), Wrap(y0 + 1), seed);
            float d = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Fbm(float u, float v, int basePeriod, int seed)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            int p = basePeriod;
            for (int o = 0; o < 5; o++)
            {
                sum += Value(u, v, p, seed + o * 101) * amp;
                norm += amp;
                amp *= 0.5f;
                p *= 2;
            }
            return sum / norm;
        }

        /// <summary>Tileable distance-to-nearest-feature-point (0 at a point, ~0.7 at cell edges).</summary>
        static float Worley(float u, float v, int period, int seed)
        {
            float x = u * period, y = v * period;
            int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
            float best = 10f;
            for (int oy = -1; oy <= 1; oy++)
            for (int ox = -1; ox <= 1; ox++)
            {
                int gx = cx + ox, gy = cy + oy;
                int wx = ((gx % period) + period) % period, wy = ((gy % period) + period) % period;
                float px = gx + Hash(wx, wy, seed);
                float py = gy + Hash(wx, wy, seed + 7);
                float d = Mathf.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                if (d < best) best = d;
            }
            return best;
        }
    }
}
