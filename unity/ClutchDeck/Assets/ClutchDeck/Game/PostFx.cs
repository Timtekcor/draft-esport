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
                // Realism: filmic ACES, restrained bloom, slightly warm daylight balance, soft lift-gamma-gain, a hint of grain
                var bl = profile.Add<Bloom>(true); bl.intensity.Override(0.22f); bl.threshold.Override(1.2f); bl.scatter.Override(0.65f);
                var vg = profile.Add<Vignette>(true); vg.intensity.Override(0.2f); vg.smoothness.Override(0.45f);
                var ca = profile.Add<ColorAdjustments>(true); ca.postExposure.Override(0.55f); ca.contrast.Override(8f); ca.saturation.Override(-4f);
                var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(6f); wb.tint.Override(1f);
                var lgg = profile.Add<LiftGammaGain>(true); lgg.lift.Override(new Vector4(0.98f, 0.99f, 1.02f, -0.02f)); lgg.gain.Override(new Vector4(1.02f, 1f, 0.97f, 0f));
                var fg = profile.Add<FilmGrain>(true); fg.type.Override(FilmGrainLookup.Thin1); fg.intensity.Override(0.12f); fg.response.Override(0.85f);
            }
            vol.sharedProfile = profile;
#endif
        }
    }
}
