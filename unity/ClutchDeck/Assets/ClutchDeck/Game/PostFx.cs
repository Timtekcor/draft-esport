// URP post-processing for the broadcast look (ACES tonemapping, light bloom, vignette). No-op without URP.
using UnityEngine;
#if CLUTCHDECK_URP
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#endif

namespace ClutchDeck.Game
{
    public static class PostFx
    {
        public static void Setup(Camera cam, Transform parent)
        {
#if CLUTCHDECK_URP
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            var go = new GameObject("PostFX"); go.transform.SetParent(parent, false);
            var vol = go.AddComponent<Volume>(); vol.isGlobal = true; vol.priority = 1;
            var profile = Resources.Load<VolumeProfile>("ClutchDeck/PostFX");
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                var tm = profile.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
                var bl = profile.Add<Bloom>(true); bl.intensity.Override(0.35f); bl.threshold.Override(1.1f);
                var vg = profile.Add<Vignette>(true); vg.intensity.Override(0.22f);
                var ca = profile.Add<ColorAdjustments>(true); ca.postExposure.Override(0.15f); ca.contrast.Override(12f); ca.saturation.Override(8f);
            }
            vol.sharedProfile = profile;
#endif
        }
    }
}
