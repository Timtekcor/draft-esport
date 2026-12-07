// Runtime materials. Templates live in Resources/ClutchDeck/Mat (created by the editor setup) so URP shaders are kept in builds.
using UnityEngine;

namespace ClutchDeck.Game
{
    public static class Look
    {
        static Material litT, unlitT, charT;
        static Material Template(ref Material cache, string res, params string[] shaders)
        {
            if (cache != null) return cache;
            cache = Resources.Load<Material>("ClutchDeck/Mat/" + res);
            if (cache == null)
                foreach (var s in shaders) { var sh = Shader.Find(s); if (sh != null && sh.isSupported) { cache = new Material(sh); break; } }
            return cache;
        }
        public static Material LitTemplate => Template(ref litT, "Lit", "Universal Render Pipeline/Lit", "Standard");
        public static Material UnlitTemplate => Template(ref unlitT, "Unlit", "Universal Render Pipeline/Unlit", "Unlit/Color");
        public static Material CharTemplate => Template(ref charT, "CharacterAO", "ClutchDeck/CharacterAO");
        static Material fxT;
        public static Material FxTemplate => Template(ref fxT, "SoftFx", "ClutchDeck/SoftFx");

        public enum FxShape { Smoke = 0, Flame = 1, Ring = 2, Scorch = 3, Glow = 4, Beam = 5 }
        /** Soft transparent effect material (see Shaders/SoftFx.shader). */
        public static Material Fx(FxShape shape, Color c, bool additive, bool billboard)
        {
            if (FxTemplate == null) return Unlit(c, true);
            var m = new Material(FxTemplate);
            m.SetColor("_Color", c); m.SetFloat("_Shape", (float)shape); m.SetFloat("_Billboard", billboard ? 1 : 0);
            m.SetFloat("_SrcBlend", additive ? 1 : 5); m.SetFloat("_DstBlend", additive ? 1 : 10);
            return m;
        }

        static Mesh quad;
        /** A unit quad (XY plane, -0.5..0.5, uv 0..1) for effects; flat on the ground when rotated 90 degrees on X. */
        public static GameObject FxQuad(string name, Transform parent, Material m, bool flat)
        {
            if (quad == null) { var tmp = GameObject.CreatePrimitive(PrimitiveType.Quad); quad = tmp.GetComponent<MeshFilter>().sharedMesh; Object.Destroy(tmp); }
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            if (flat) go.transform.localRotation = Quaternion.Euler(90, 0, 0);
            return go;
        }

        public static Material Lit(Color c, float smooth = 0.15f, float metal = 0f)
        {
            var m = new Material(LitTemplate);
            SetColor(m, c);
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Glossiness", smooth); m.SetFloat("_Metallic", metal);
            return m;
        }

        public static Material Unlit(Color c, bool transparent = false)
        {
            var m = new Material(UnlitTemplate);
            SetColor(m, c);
            if (transparent) MakeTransparent(m);
            return m;
        }

        public static Material Transparent(Color c, float smooth = 0f)
        {
            var m = Lit(c, smooth);
            MakeTransparent(m);
            return m;
        }

        public static Material Emissive(Color c, Color emission)
        {
            var m = Lit(c, 0.3f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return m;
        }

        public static void SetColor(Material m, Color c)
        {
            m.SetColor("_BaseColor", c); m.SetColor("_Color", c);
        }

        public static void MakeTransparent(Material m)
        {
            // URP Lit/Unlit
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHATEST_ON");
            // Built-in Standard (fallback)
            m.SetFloat("_Mode", 2); m.EnableKeyword("_ALPHABLEND_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        public static readonly Color TeamCorsaires = new Color(0.93f, 0.55f, 0.18f);  // attackers (T side) accent
        public static readonly Color TeamSentinelles = new Color(0.25f, 0.6f, 0.95f); // defenders (CT side) accent
        public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
    }
}
