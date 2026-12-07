// Batchmode look-dev bench: renders both characters with their weapons in a few poses, without running the game.
//   Unity.exe -batchmode -quit -projectPath <ClutchDeck> -executeMethod ClutchDeck.Game.Editor.ClutchDeckDiag.Render -out <png>
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ClutchDeck.Game.Editor
{
    public static class ClutchDeckDiag
    {
        public static void Render()
        {
            var args = Environment.GetCommandLineArgs();
            int ai = Array.IndexOf(args, "-out");
            var outPath = ai >= 0 && ai + 1 < args.Length ? args[ai + 1] : Path.GetFullPath("lookdev.png");
            bool useAO = !args.Contains("-litonly");
            string[] poses = { "Rifle_Idle_Aim", "Rifle_Walk_Aim", "Crouch_Aim_Rifle", "Grenade_Throw", "Bomb_Plant", "Death01" };

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.localScale = Vector3.one * 4;
            ground.GetComponent<Renderer>().sharedMaterial = Look.Lit(new Color(0.55f, 0.5f, 0.44f));
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.color = new Color(1f, 0.93f, 0.82f);
            sun.intensity = 1.35f; sun.shadows = LightShadows.Soft; sun.transform.rotation = Quaternion.Euler(48f, 150f, 0);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.7f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.53f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.29f, 0.26f);

            for (int team = 0; team < 2; team++)
            {
                var res = team == 0 ? "ClutchDeck/Characters/corsaires" : "ClutchDeck/Characters/sentinelles";
                var prefab = Resources.Load<GameObject>(res);
                var clips = Resources.LoadAll<AnimationClip>(res);
                for (int p = 0; p < poses.Length; p++)
                {
                    var go = new GameObject("actor");
                    var model = UnityEngine.Object.Instantiate(prefab, go.transform, false); model.transform.localRotation = Quaternion.Euler(0, Actor.ModelYaw, 0);
                    go.transform.position = new Vector3((p - (poses.Length - 1) / 2f) * 1.5f, 0, team == 0 ? 1.2f : -1.2f);
                    go.transform.rotation = Quaternion.Euler(0, 160, 0);
                    if (useAO) Actor.ApplyCharacterShader(go, team == 0 ? Look.TeamCorsaires : Look.TeamSentinelles);
                    var w = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "weapon_r");
                    var wp = Props.Weapon(p == 3 ? Sim.Weapon.pistol : p == 2 ? Sim.Weapon.awp : p == 1 ? Sim.Weapon.smg : Sim.Weapon.rifle);
                    if (w != null && wp != null) { var wg = UnityEngine.Object.Instantiate(wp, w, false); wg.transform.localPosition = Vector3.zero; wg.transform.localRotation = Props.WeaponGripRotation; }
                    var clip = clips.FirstOrDefault(c => c.name.EndsWith("|" + poses[p]) || c.name == poses[p]);
                    if (clip != null) clip.SampleAnimation(model, clip.length * (p == 4 ? 0.6f : p == 5 ? 0.99f : 0.3f));
                    else Debug.Log("@@ missing clip " + poses[p]);
                }
            }

            var cam = new GameObject("Cam").AddComponent<Camera>();
            int vi = Array.IndexOf(args, "-view"); var view = vi >= 0 && vi + 1 < args.Length ? args[vi + 1] : "front";
            cam.fieldOfView = 30;
            if (view == "close") { cam.fieldOfView = 22; cam.transform.position = new Vector3(-3.75f + 2.2f, 1.7f, -1.2f - 4.2f); cam.transform.LookAt(new Vector3(-3.75f, 1.15f, -0.2f)); }
            else if (view == "side") { cam.fieldOfView = 26; cam.transform.position = new Vector3(-3.75f - 5.5f, 1.5f, 0); cam.transform.LookAt(new Vector3(-1.5f, 0.9f, 0)); }
            else if (view == "top") { cam.fieldOfView = 42; cam.transform.position = new Vector3(0, 16f, -12f); cam.transform.LookAt(new Vector3(0, 0.5f, 0)); }
            else { cam.transform.position = new Vector3(0, 3.2f, -13.5f); cam.transform.LookAt(new Vector3(0, 0.9f, 0)); }
            cam.backgroundColor = new Color(0.2f, 0.22f, 0.25f); cam.clearFlags = CameraClearFlags.SolidColor;
            var rt = new RenderTexture(2400, 1200, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render(); cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Debug.Log("@@ lookdev -> " + outPath);
        }
    }
}
