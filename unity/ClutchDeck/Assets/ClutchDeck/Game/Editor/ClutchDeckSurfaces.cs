// Imports the CC0 Poly Haven scans (clutchdeck-assets/cc0, see CREDITS.md there) into Resources:
//   Surfaces/<key>_albedo.jpg, <key>_normal.jpg, <key>_mask.png (G = occlusion, A = smoothness = 1 - roughness) and a URP Lit material Surf_<key>.mat
//   Sky/sky.hdr (equirect) and Sky.mat (Skybox/Panoramic).
// Missing source folder = nothing done: the game falls back to ProcTex.
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ClutchDeck.Game.Editor
{
    public static class ClutchDeckSurfaces
    {
        const string Res = "Assets/ClutchDeck/Resources/ClutchDeck";
        // key used by ProcTex -> Poly Haven id, metres covered by one texture tile
        static readonly (string key, string id, float metres)[] Set =
        {
            ("plaster", "beige_wall_001", 3f), ("claywall", "clay_plaster", 2f), ("paving", "cobblestone_large_01", 4f),
            ("sitepave", "brick_pavement_02", 2f), ("brick", "castle_brick_07", 2.5f), ("concrete", "concrete_floor_02", 2f),
            ("planks", "brown_planks_07", 1f), ("tiles", "clay_roof_tiles_02", 2.5f),
        };
        const string Hdri = "kloofendal_48d_partly_cloudy_puresky";

        static string Src => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../../clutchdeck-assets/cc0"));

        public static void Setup()
        {
            if (!Directory.Exists(Src)) { Debug.LogWarning("[ClutchDeck] no CC0 folder: procedural surfaces only"); return; }
            Directory.CreateDirectory(Res + "/Surfaces"); Directory.CreateDirectory(Res + "/Sky");
            foreach (var (key, id, _) in Set)
            {
                var d = Path.Combine(Src, "textures", id);
                if (!Directory.Exists(d)) continue;
                CopyIfMissing(Path.Combine(d, id + "_diff_2k.jpg"), $"{Res}/Surfaces/{key}_albedo.jpg");
                CopyIfMissing(Path.Combine(d, id + "_nor_gl_2k.jpg"), $"{Res}/Surfaces/{key}_normal.jpg");
                var mask = $"{Res}/Surfaces/{key}_mask.png";
                if (!File.Exists(mask)) File.WriteAllBytes(mask, Mask(Path.Combine(d, id + "_ao_2k.jpg"), Path.Combine(d, id + "_rough_2k.jpg")));
            }
            CopyIfMissing(Path.Combine(Src, "hdri", Hdri + "_2k.hdr"), $"{Res}/Sky/sky.hdr");
            AssetDatabase.Refresh();

            foreach (var (key, _, metres) in Set)
            {
                var a = Tex($"{Res}/Surfaces/{key}_albedo.jpg", true, false);
                var n = Tex($"{Res}/Surfaces/{key}_normal.jpg", false, true);
                var m = Tex($"{Res}/Surfaces/{key}_mask.png", false, false);
                if (a == null || n == null || m == null) continue;
                var path = $"{Res}/Surfaces/Surf_{key}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
                var tiling = new Vector2(2f / metres, 2f / metres);   // map UVs: 1 unit = 2 m
                mat.SetTexture("_BaseMap", a); mat.SetTextureScale("_BaseMap", tiling); mat.SetColor("_BaseColor", Color.white);
                mat.SetTexture("_BumpMap", n); mat.SetFloat("_BumpScale", 1f);
                mat.SetTexture("_MetallicGlossMap", m); mat.SetFloat("_Metallic", 0); mat.SetFloat("_Smoothness", 0.9f); mat.SetFloat("_SmoothnessTextureChannel", 0);
                mat.SetTexture("_OcclusionMap", m); mat.SetFloat("_OcclusionStrength", 1f);
                mat.EnableKeyword("_NORMALMAP"); mat.EnableKeyword("_METALLICSPECGLOSSMAP"); mat.EnableKeyword("_OCCLUSIONMAP");
                EditorUtility.SetDirty(mat);
            }

            var skyPath = $"{Res}/Sky/sky.hdr";
            if (AssetImporter.GetAtPath(skyPath) is TextureImporter si)
            {
                si.textureShape = TextureImporterShape.Texture2D; si.mipmapEnabled = false; si.wrapModeU = TextureWrapMode.Repeat; si.wrapModeV = TextureWrapMode.Clamp;
                si.sRGBTexture = false; si.maxTextureSize = 2048; si.textureCompression = TextureImporterCompression.CompressedHQ; si.SaveAndReimport();
                var sky = AssetDatabase.LoadAssetAtPath<Texture2D>(skyPath);
                var sm = AssetDatabase.LoadAssetAtPath<Material>($"{Res}/Sky.mat");
                if (sm == null) { sm = new Material(Shader.Find("Skybox/Panoramic")); AssetDatabase.CreateAsset(sm, $"{Res}/Sky.mat"); }
                sm.SetTexture("_MainTex", sky); sm.SetFloat("_Mapping", 1); sm.SetFloat("_ImageType", 0); sm.SetFloat("_Exposure", 1f);
                sm.EnableKeyword("_MAPPING_LATITUDE_LONGITUDE_LAYOUT");
                EditorUtility.SetDirty(sm);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[ClutchDeck] CC0 surfaces and sky imported");
        }

        static void CopyIfMissing(string from, string to) { if (File.Exists(from) && !File.Exists(to)) File.Copy(from, to); }

        static Texture2D Tex(string path, bool srgb, bool normal)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return null;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type || ti.sRGBTexture != srgb || ti.anisoLevel != 8 || ti.maxTextureSize != 2048)
            {
                ti.textureType = type; ti.sRGBTexture = srgb; ti.anisoLevel = 8; ti.maxTextureSize = 2048; ti.mipmapEnabled = true;
                ti.wrapMode = TextureWrapMode.Repeat; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /** 1024 RGBA mask: R = 0 (not metal), G = ambient occlusion, A = 1 - roughness. */
        static byte[] Mask(string aoPath, string roughPath)
        {
            Texture2D Load(string p) { var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(p)); return t; }
            var ao = Load(aoPath); var ro = Load(roughPath);
            const int N = 1024; var outT = new Texture2D(N, N, TextureFormat.RGBA32, false, true); var px = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N, v = (y + 0.5f) / N;
                byte g = (byte)(ao.GetPixelBilinear(u, v).r * 255), s = (byte)((1f - ro.GetPixelBilinear(u, v).r) * 255);
                px[y * N + x] = new Color32(0, g, 0, s);
            }
            outT.SetPixels32(px); outT.Apply();
            var png = outT.EncodeToPNG();
            Object.DestroyImmediate(ao); Object.DestroyImmediate(ro); Object.DestroyImmediate(outT);
            return png;
        }
    }
}
