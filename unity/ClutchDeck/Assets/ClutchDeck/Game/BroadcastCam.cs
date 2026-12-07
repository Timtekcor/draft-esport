// Broadcast "director" camera: follows where the fight is (closest T/CT contact, last event, the bomb), smooth like an observer.
using UnityEngine;

namespace ClutchDeck.Game
{
    public enum CamMode { Auto, Overview, Follow }

    public sealed class BroadcastCam : MonoBehaviour
    {
        public CamMode Mode = CamMode.Auto;
        public Vector3 WantFocus; public float WantDist = 26f, WantPitch = 52f, WantYaw;
        public float BaseYaw;
        public Vector3 Focus => focus;
        Vector3 focus, focusVel; float dist = 40f, distVel, pitch = 60f, pitchVel, yaw, yawVel; bool init;
        public Camera Cam;

        public static BroadcastCam Create(Transform parent)
        {
            var go = new GameObject("BroadcastCamera"); go.transform.SetParent(parent, false);
            go.tag = "MainCamera";
            var c = go.AddComponent<Camera>(); c.fieldOfView = 42f; c.nearClipPlane = 0.2f; c.farClipPlane = 600f;
            c.clearFlags = CameraClearFlags.Skybox; c.allowHDR = true; c.allowMSAA = true;
            var b = go.AddComponent<BroadcastCam>(); b.Cam = c;
            go.AddComponent<AudioListener>();
            return b;
        }

        public void Snap() { init = false; }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            if (!init) { focus = WantFocus; dist = WantDist; pitch = WantPitch; yaw = WantYaw; init = true; }
            float smooth = Mode == CamMode.Follow ? 0.25f : 0.7f;
            focus = Vector3.SmoothDamp(focus, WantFocus, ref focusVel, smooth, Mathf.Infinity, dt);
            dist = Mathf.SmoothDamp(dist, WantDist, ref distVel, 0.9f, Mathf.Infinity, dt);
            pitch = Mathf.SmoothDamp(pitch, WantPitch, ref pitchVel, 0.9f, Mathf.Infinity, dt);
            yaw = Mathf.SmoothDampAngle(yaw, WantYaw, ref yawVel, Mode == CamMode.Follow ? 0.5f : 1.2f, Mathf.Infinity, dt);
            var rot = Quaternion.Euler(pitch, yaw, 0);
            transform.position = focus - rot * Vector3.forward * dist;
            transform.rotation = rot;
        }
    }
}
