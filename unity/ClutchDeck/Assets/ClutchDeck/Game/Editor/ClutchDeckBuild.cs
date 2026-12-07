// Batch-mode entry points (Tim never opens the editor):
//   Unity.exe -batchmode -quit -projectPath <ClutchDeck> -executeMethod ClutchDeck.Game.Editor.ClutchDeckBuild.Build -out <dir>\ClutchDeck.exe
// Setup() creates the render pipeline (URP when installed), runtime material templates, the boot scene and build settings.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
#if CLUTCHDECK_URP
using UnityEngine.Rendering.Universal;
#endif

namespace ClutchDeck.Game.Editor
{
    public static class ClutchDeckBuild
    {
        const string Dir = "Assets/ClutchDeck";
        const string Scene = Dir + "/Scenes/Match.unity";

        [MenuItem("ClutchDeck/Setup")]
        public static void Setup()
        {
            Folder(Dir + "/Scenes"); Folder(Dir + "/Settings"); Folder(Dir + "/Resources/ClutchDeck/Mat");
            SetupPipeline();
            Template("Lit", "Universal Render Pipeline/Lit", "Standard");
            Template("Unlit", "Universal Render Pipeline/Unlit", "Unlit/Color");
            Template("CharacterAO", "ClutchDeck/CharacterAO", null);
            Template("SoftFx", "ClutchDeck/SoftFx", null);     // smoke, flames, rings, glows (fixed blend: no variant lost in the build)
            Template("LitNormal", "Universal Render Pipeline/Lit", "Standard");   // keeps the _NORMALMAP variant in the build (ProcTex relief)
            var ln = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/Resources/ClutchDeck/Mat/LitNormal.mat");
            if (ln != null) { ln.EnableKeyword("_NORMALMAP"); EditorUtility.SetDirty(ln); }
            ClutchDeckSurfaces.Setup();   // CC0 scanned surfaces and HDRI sky, when clutchdeck-assets/cc0 is present
            if (!File.Exists(Scene))
            {
                var sc = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(sc, Scene);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
            PlayerSettings.companyName = "Tim"; PlayerSettings.productName = "ClutchDeck";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920; PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.runInBackground = true;
            AssetDatabase.SaveAssets();
            Debug.Log("[ClutchDeck] setup done");
        }

        static void Folder(string path)
        {
            var parts = path.Split('/'); var cur = parts[0];
            for (int i = 1; i < parts.Length; i++) { var next = cur + "/" + parts[i]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]); cur = next; }
        }

        static void Template(string name, string shader, string fallback)
        {
            var path = $"{Dir}/Resources/ClutchDeck/Mat/{name}.mat";
            var sh = Shader.Find(shader) ?? (fallback != null ? Shader.Find(fallback) : null);
            if (sh == null) { Debug.LogWarning($"[ClutchDeck] shader {shader} not found"); return; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else m.shader = sh;
            EditorUtility.SetDirty(m);
        }

        static void SetupPipeline()
        {
#if CLUTCHDECK_URP
            var assetPath = Dir + "/Settings/ClutchDeck_URP.asset";
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
            if (asset == null)
            {
                var rd = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rd, Dir + "/Settings/ClutchDeck_Renderer.asset");
                // Screen-space AO renderer feature (type looked up by name: its visibility differs between URP versions)
                var ssaoType = Type.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion, Unity.RenderPipelines.Universal.Runtime");
                if (ssaoType != null)
                {
                    var f = (ScriptableRendererFeature)ScriptableObject.CreateInstance(ssaoType);
                    f.name = "SSAO";
                    AssetDatabase.AddObjectToAsset(f, rd);
                    rd.rendererFeatures.Add(f);
                    rd.SetDirty();
                }
                asset = UniversalRenderPipelineAsset.Create(rd);
                AssetDatabase.CreateAsset(asset, assetPath);
            }
            // A renderer made by CreateInstance has no PostProcessData: without it URP silently skips tonemapping, bloom and vignette.
            var rdata = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Dir + "/Settings/ClutchDeck_Renderer.asset");
            if (rdata != null && rdata.postProcessData == null)
            {
                var ppd = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset")
                    ?? AssetDatabase.FindAssets("t:PostProcessData", new[] { "Packages/com.unity.render-pipelines.universal" })
                        .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<PostProcessData>).FirstOrDefault(p => p != null);
                if (ppd != null) { rdata.postProcessData = ppd; EditorUtility.SetDirty(rdata); }
                else Debug.LogWarning("[ClutchDeck] PostProcessData not found: no post-processing");
            }
            asset.shadowDistance = 160f; asset.shadowCascadeCount = 4; asset.supportsHDR = true; asset.msaaSampleCount = 4;
            asset.supportsCameraDepthTexture = true;
            EditorUtility.SetDirty(asset);
            // Realism pass: 4096 shadow map, soft high-quality shadows (no public setters: serialized fields)
            var so = new SerializedObject(asset);
            void SetI(string p, int v) { var sp = so.FindProperty(p); if (sp != null) sp.intValue = v; else Debug.LogWarning("[ClutchDeck] no " + p); }
            SetI("m_MainLightShadowmapResolution", 4096); SetI("m_SoftShadowsSupported", 1); SetI("m_SoftShadowQuality", 3);
            var c4 = so.FindProperty("m_Cascade4Split"); if (c4 != null) c4.vector3Value = new Vector3(0.05f, 0.15f, 0.4f);
            so.ApplyModifiedPropertiesWithoutUndo();
            // Stronger, wider ambient occlusion (contact shadows in corners and at the foot of walls)
            if (rdata != null)
                foreach (var f in rdata.rendererFeatures)
                {
                    if (f == null || !f.GetType().Name.Contains("AmbientOcclusion")) continue;
                    var fs = new SerializedObject(f);
                    void SetF(string p, float v) { var sp = fs.FindProperty("m_Settings." + p); if (sp == null) return; if (sp.propertyType == SerializedPropertyType.Float) sp.floatValue = v; else sp.intValue = (int)v; }
                    SetF("Intensity", 4f); SetF("DirectLightingStrength", 0.35f); SetF("Radius", 0.3f); SetF("Samples", 0); // 0 = High
                    fs.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(f);
                }
            GraphicsSettings.defaultRenderPipeline = asset;
            for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = asset; }
            Debug.Log("[ClutchDeck] URP pipeline set");
#else
            Debug.LogWarning("[ClutchDeck] URP not installed: built-in pipeline");
#endif
        }

        public static void Build()
        {
            Setup();
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-out");
            var exe = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("../../ClutchDeckJeu/ClutchDeck.exe");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Scene }, locationPathName = exe, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None,
            });
            Debug.Log($"[ClutchDeck] build {report.summary.result} -> {exe} ({report.summary.totalErrors} errors)");
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
