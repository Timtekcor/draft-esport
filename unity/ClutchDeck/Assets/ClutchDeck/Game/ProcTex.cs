// Procedural tiling surface textures (albedo detail + normal map) for the Blender map materials, generated at boot.
// They multiply the material's own colour, so the palette stays as authored. Real scanned textures can replace them later.
using System.Collections.Generic;
using UnityEngine;

namespace ClutchDeck.Game
{
    public static class ProcTex
    {
        const int N = 512;
        static readonly Dictionary<string, (Texture2D albedo, Texture2D normal)> cache = new Dictionary<string, (Texture2D, Texture2D)>();

        static float Hash(int x, int y, int s) { unchecked { int h = x * 374761393 + y * 668265263 + s * 982451653; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; } }
        static float Noise(float x, float y, int s, int period)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y); float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int X0 = ((x0 % period) + period) % period, Y0 = ((y0 % period) + period) % period, X1 = (X0 + 1) % period, Y1 = (Y0 + 1) % period;
            return Mathf.Lerp(Mathf.Lerp(Hash(X0, Y0, s), Hash(X1, Y0, s), fx), Mathf.Lerp(Hash(X0, Y1, s), Hash(X1, Y1, s), fx), fy);
        }
        static float Fbm(float u, float v, int s, int baseP = 4)
        {
            float a = 0, amp = 0.5f; int p = baseP;
            for (int o = 0; o < 5; o++) { a += amp * Noise(u * p, v * p, s + o, p); amp *= 0.5f; p *= 2; }
            return a;
        }

        public delegate (float shade, float height) Pattern(float u, float v);

        static (Texture2D, Texture2D) Make(string key, Pattern f, float bump)
        {
            if (cache.TryGetValue(key, out var t)) return t;
            var h = new float[N * N]; var a = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                var (shade, height) = f((float)x / N, (float)y / N);
                h[y * N + x] = height;
                byte g = (byte)Mathf.Clamp(shade * 255f, 0, 255); a[y * N + x] = new Color32(g, g, g, 255);
            }
            var nrm = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float hl = h[y * N + (x + N - 1) % N], hr = h[y * N + (x + 1) % N], hd = h[((y + N - 1) % N) * N + x], hu = h[((y + 1) % N) * N + x];
                var n = new Vector3((hl - hr) * bump, (hd - hu) * bump, 1).normalized;
                nrm[y * N + x] = new Color32((byte)((n.x * 0.5f + 0.5f) * 255), (byte)((n.y * 0.5f + 0.5f) * 255), (byte)((n.z * 0.5f + 0.5f) * 255), 255);
            }
            var at = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, name = key };
            at.SetPixels32(a); at.Apply(true);
            var nt = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, name = key + "_n" };
            nt.SetPixels32(nrm); nt.Apply(true);
            return cache[key] = (at, nt);
        }

        // ---- patterns (u, v in 0..1 over one tile = 2 m of world)
        static (float, float) Plaster(float u, float v) { float n = Fbm(u, v, 11, 4), d = Fbm(u, v, 29, 16); return (0.86f + 0.12f * n + 0.06f * d, n * 0.6f + d * 0.4f); }
        static (float, float) Concrete(float u, float v) { float n = Fbm(u, v, 3, 8); float seam = Mathf.Min(Frac(u * 2), Frac(v * 2)); float g = seam < 0.01f ? 0.7f : 1f; return (g * (0.8f + 0.2f * n), (seam < 0.01f ? 0 : 1) * 0.6f + n * 0.4f); }
        static (float, float) Paving(float u, float v)
        {
            float rows = 4; float row = Mathf.Floor(v * rows); float uu = u * 4 + (row % 2) * 0.5f; float cu = Frac(uu), cv = Frac(v * rows);
            float edge = Mathf.Min(Mathf.Min(cu, 1 - cu), Mathf.Min(cv, 1 - cv)) * 8f; float grout = Mathf.Clamp01(edge * 6);
            float stone = Hash((int)Mathf.Floor(uu) & 15, (int)row, 7) * 0.18f; float n = Fbm(u, v, 5, 8);
            return ((0.66f + stone + 0.16f * n) * Mathf.Lerp(0.55f, 1f, grout), grout * (0.8f + 0.2f * n));
        }
        static (float, float) Brick(float u, float v)
        {
            float rows = 12; float row = Mathf.Floor(v * rows); float uu = u * 6 + (row % 2) * 0.5f; float cu = Frac(uu), cv = Frac(v * rows);
            bool mortar = cu < 0.04f || cv < 0.08f; float b = Hash((int)Mathf.Floor(uu) % 6, (int)row, 13) * 0.25f; float n = Fbm(u, v, 17, 16);
            return (mortar ? 0.6f : 0.75f + b + 0.1f * n, mortar ? 0f : 0.8f + 0.2f * n);
        }
        static (float, float) Planks(float u, float v)
        {
            float boards = 8; float bi = Mathf.Floor(v * boards); float cv = Frac(v * boards);
            float grain = Fbm(u * 0.25f, v * 6, 21 + (int)bi, 4); float gap = cv < 0.05f ? 0.5f : 1f;
            return (gap * (0.75f + 0.25f * grain + Hash((int)bi, 1, 3) * 0.12f), gap < 1 ? 0 : 0.5f + 0.5f * grain);
        }
        static (float, float) Tiles(float u, float v)
        {
            float cv = Frac(v * 10), cu = Frac(u * 8 + Mathf.Floor(v * 10) * 0.5f);
            float s = 0.6f + 0.4f * cv; float n = Fbm(u, v, 41, 8);
            return (s * (0.8f + 0.2f * n) * (cu < 0.05f ? 0.7f : 1f), cv + n * 0.2f);
        }
        static float Frac(float x) => x - Mathf.Floor(x);

        /** Picks a pattern from a Blender material name (MAT_Citadelle_*). Null = leave as is. */
        public static (Texture2D albedo, Texture2D normal)? For(string matName)
        {
            var n = matName.ToLowerInvariant();
            if (n.Contains("glass") || n.Contains("lamp") || n.Contains("plant") || n.Contains("metal") || n.Contains("awning")) return null;
            if (n.Contains("tunnelstone")) return Make("brick", Brick, 3f);
            if (n.Contains("sand") || n.Contains("stonewarm") || n.Contains("stonecool") || n.Contains("sitea") || n.Contains("siteb") || n.Contains("tunnel")) return Make("paving", Paving, 4f);
            if (n.Contains("plaster") || n.Contains("building")) return Make("plaster", Plaster, 1.5f);
            if (n.Contains("concrete") || n.Contains("trim") || n.Contains("ground")) return Make("concrete", Concrete, 2f);
            if (n.Contains("wood") || n.Contains("frame")) return Make("planks", Planks, 3f);
            if (n.Contains("roof")) return Make("tiles", Tiles, 3f);
            return null;
        }

        /** Applies the detail textures to every map material (shared materials, done once). */
        public static void Apply(GameObject root)
        {
            ApplyScanned(root);
            var done = new HashSet<Material>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !done.Add(m) || m.name.EndsWith("_scan")) continue;
                    if (m.name.ToLowerInvariant().Contains("plant"))
                    {   // bomb-site zone: painted paving instead of a flat saturated block of colour
                        var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
                        float g = c.grayscale; var soft = Color.Lerp(new Color(g, g, g), c, 0.3f) * 0.9f; soft.a = 1;
                        m.SetColor("_BaseColor", soft); m.SetColor("_Color", soft);
                        var pv = Make("paving", Paving, 4f); m.SetTexture("_BaseMap", pv.Item1); m.SetTexture("_MainTex", pv.Item1);
                        continue;
                    }
                    var t = For(m.name);
                    if (t == null) continue;
                    m.SetTexture("_BaseMap", t.Value.albedo); m.SetTexture("_MainTex", t.Value.albedo);
                    m.SetTexture("_BumpMap", t.Value.normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
                    m.SetFloat("_Smoothness", m.name.ToLowerInvariant().Contains("site") ? 0.25f : 0.12f);
                }
            Weather(root);
        }

        /** Scanned CC0 surface key for a Blender material name (see Editor/ClutchDeckSurfaces.cs). */
        static string ScanKey(string matName)
        {
            var n = matName.ToLowerInvariant();
            if (n.Contains("glass") || n.Contains("lamp") || n.Contains("metal") || n.Contains("awning")) return null;
            if (n.Contains("plant") || n.Contains("sitea") || n.Contains("siteb")) return "sitepave";
            if (n.Contains("tunnelstone")) return "brick";
            if (n.Contains("sand") || n.Contains("stonewarm") || n.Contains("stonecool") || n.Contains("tunnel")) return "paving";
            if (n.Contains("plaster")) return "plaster";
            if (n.Contains("building")) return "claywall";
            if (n.Contains("concrete") || n.Contains("trim") || n.Contains("ground")) return "concrete";
            if (n.Contains("wood") || n.Contains("frame")) return "planks";
            if (n.Contains("roof")) return "tiles";
            return null;
        }

        /** Swaps map materials for the scanned PBR ones (albedo, normal, occlusion, roughness), keeping a soft hint of the authored colour.
         *  Materials with no scanned surface are left to the procedural path below. */
        static void ApplyScanned(GameObject root)
        {
            var swap = new Dictionary<Material, Material>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i]; if (m == null) continue;
                    if (!swap.TryGetValue(m, out var nm))
                    {
                        var key = ScanKey(m.name);
                        var surf = key != null ? Resources.Load<Material>("ClutchDeck/Surfaces/Surf_" + key) : null;
                        if (surf != null)
                        {
                            var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                            var hue = c / Mathf.Max(0.05f, c.maxColorComponent);
                            float keep = key == "claywall" ? 0.1f : key == "sitepave" ? 0.4f : 0.2f;   // sites stay readable
                            var tint = Color.Lerp(Color.white, hue, keep) * Mathf.Clamp(0.7f + 0.4f * c.maxColorComponent, 0.9f, 1.1f); tint.a = 1;
                            nm = new Material(surf) { name = m.name + "_scan" }; nm.SetColor("_BaseColor", tint);
                        }
                        swap[m] = nm;
                    }
                    if (nm != null) { mats[i] = nm; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        /** Small per-object tint drift (sun-faded plaster, older stone) so identical blocks stop reading as copies. */
        static void Weather(GameObject root)
        {
            var mpb = new MaterialPropertyBlock();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.sharedMaterials.Length != 1 || r.sharedMaterial == null) continue;
                var n = r.sharedMaterial.name.ToLowerInvariant();
                if (!(n.Contains("plaster") || n.Contains("building") || n.Contains("stone") || n.Contains("concrete") || n.Contains("wood") || n.Contains("roof"))) continue;
                var p = r.transform.position; int s = Mathf.RoundToInt(p.x * 7.3f) * 31 + Mathf.RoundToInt(p.z * 5.1f) * 17 + Mathf.RoundToInt(p.y * 3f);
                float k = 0.9f + 0.14f * Hash(s, 3, 91), warm = (Hash(s, 5, 92) - 0.5f) * 0.06f;
                var c = r.sharedMaterial.HasProperty("_BaseColor") ? r.sharedMaterial.GetColor("_BaseColor") : Color.white;
                var t = new Color(c.r * k * (1 + warm), c.g * k, c.b * k * (1 - warm), 1);
                r.GetPropertyBlock(mpb); mpb.SetColor("_BaseColor", t); r.SetPropertyBlock(mpb);
            }
        }
    }
}
