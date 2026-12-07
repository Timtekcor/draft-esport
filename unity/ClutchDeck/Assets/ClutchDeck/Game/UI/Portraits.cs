// Card portraits: the two character models (Corsaires / Sentinelles) rendered once at boot into textures, rifle in hand.
using System.Collections;
using System.Collections.Generic;
using ClutchDeck.Sim;
using UnityEngine;

namespace ClutchDeck.Game
{
    public static class Portraits
    {
        static readonly Texture2D[] shots = new Texture2D[2];
        public static bool Ready;

        public static Texture For(PlayerCard p)
        {
            int k = (p.Role == Role.Entry || p.Role == Role.Lurker || p.Role == Role.AWPer && p.Id.GetHashCode() % 2 == 0) ? 0 : 1;
            return shots[k];
        }

        public static IEnumerator Build(Transform parent)
        {
            var stage = new GameObject("PortraitStage"); stage.transform.SetParent(parent, false);
            stage.transform.position = new Vector3(0, -500, 0);
            for (int k = 0; k < 2; k++)
            {
                var a = Actor.Spawn(stage.transform, k == 0, Side.A, 0, "portrait", Weapon.rifle, k == 0 ? Look.TeamCorsaires : Look.TeamSentinelles);
                a.transform.localPosition = Vector3.zero; a.transform.rotation = Quaternion.Euler(0, 160, 0);
                var ring = a.transform.Find("TeamRing"); if (ring != null) ring.gameObject.SetActive(false);
                var light = new GameObject("Key").AddComponent<Light>(); light.transform.SetParent(stage.transform, false);
                light.type = LightType.Spot; light.spotAngle = 60; light.range = 10; light.intensity = 18; light.color = new Color(1f, 0.95f, 0.88f);
                light.transform.position = stage.transform.position + new Vector3(1.2f, 3.2f, 2.4f); light.transform.LookAt(stage.transform.position + Vector3.up * 1.4f);
                var camGo = new GameObject("PortraitCam"); camGo.transform.SetParent(stage.transform, false);
                var cam = camGo.AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
                cam.fieldOfView = 24; cam.nearClipPlane = 0.1f; cam.farClipPlane = 20;
                var rt = new RenderTexture(328, 352, 24, RenderTextureFormat.ARGB32); rt.antiAliasing = 4;
                cam.targetTexture = rt;
                for (int f = 0; f < 4; f++) yield return null;      // let the animation graph pose the character
                var head = a.Head != null ? a.Head.position : stage.transform.position + Vector3.up * 1.6f;
                var look = head - Vector3.up * 0.25f;
                cam.transform.position = look + a.transform.forward * 3.2f + Vector3.up * 0.05f;
                cam.transform.LookAt(look);
                yield return null; yield return new WaitForEndOfFrame();
                cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                tex.ReadPixels(new UnityEngine.Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                shots[k] = tex;
                Object.Destroy(camGo); Object.Destroy(light.gameObject); Object.Destroy(a.gameObject); rt.Release();
            }
            Object.Destroy(stage);
            Ready = true;
        }
    }
}
