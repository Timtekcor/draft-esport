// One player on the map: character model (Corsaires = attackers, Sentinelles = defenders), held weapon on the weapon_r bone,
// animation through a small Playables mixer (no AnimatorController asset needed), team ring under the feet.
using System.Collections.Generic;
using ClutchDeck.Sim;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ClutchDeck.Game
{
    public enum Anim { Idle, Walk, Run, Crouch, Fire, Reload, Throw, Plant, Defuse, Death }

    public sealed class Actor : MonoBehaviour
    {
        public Side Team; public int Idx; public bool Attacker; public string Nick; public Weapon Weapon; public bool Alive = true;
        public Color TeamColor;
        public Transform Muzzle, Head;
        public Vector3 Face = Vector3.forward;
        public float Speed;

        Animator animator; PlayableGraph graph; AnimationMixerPlayable mixer;
        readonly Dictionary<Anim, int> port = new Dictionary<Anim, int>();
        readonly Dictionary<Anim, AnimationClip> clipOf = new Dictionary<Anim, AnimationClip>();
        float[] weight, target; int locomotion = -1; Anim oneShot; float oneShotEnd = -1; float fade = 0.15f;
        Anim held = Anim.Idle; float heldUntil = -1;
        GameObject ring;

        static readonly Dictionary<Anim, string[]> Names = new Dictionary<Anim, string[]>
        {
            [Anim.Idle] = new[] { "Rifle_Idle_Aim", "Idle" },
            [Anim.Walk] = new[] { "Rifle_Walk_Aim", "Walk" },
            [Anim.Run] = new[] { "Rifle_Run", "Run", "Jog", "Sprint" },
            [Anim.Crouch] = new[] { "Crouch_Aim_Rifle", "Crouch" },
            [Anim.Fire] = new[] { "Rifle_Fire", "Shoot", "Fire" },
            [Anim.Reload] = new[] { "Rifle_Reload", "Reload" },
            [Anim.Throw] = new[] { "Grenade_Throw", "Throw" },
            [Anim.Plant] = new[] { "Bomb_Plant", "Interact" },
            [Anim.Defuse] = new[] { "Bomb_Defuse", "Interact" },
            [Anim.Death] = new[] { "Death", "Die" },
        };

        /** Yaw applied to the character FBX so it faces the actor's forward (+Z). */
        public const float ModelYaw = 180f;

        static AnimationClip Find(AnimationClip[] clips, string[] keys)
        {
            foreach (var k in keys)
            {
                foreach (var c in clips) if (c != null && Base(c.name).Equals(k, System.StringComparison.OrdinalIgnoreCase)) return c;
                foreach (var c in clips) if (c != null && Base(c.name).IndexOf(k, System.StringComparison.OrdinalIgnoreCase) >= 0) return c;
            }
            return null;
        }
        static string Base(string n) { int i = n.LastIndexOf('|'); return i >= 0 ? n.Substring(i + 1) : n; }

        public static Actor Spawn(Transform parent, bool attacker, Side team, int idx, string nick, Weapon weapon, Color teamColor)
        {
            string res = attacker ? "ClutchDeck/Characters/corsaires" : "ClutchDeck/Characters/sentinelles";
            var prefab = Resources.Load<GameObject>(res);
            GameObject go;
            if (prefab != null)
            {   // the Blender export faces -Z in Unity: turn the model inside a root that faces +Z like every other object
                go = new GameObject(); go.transform.SetParent(parent, false);
                var model = Instantiate(prefab, go.transform, false); model.transform.localRotation = Quaternion.Euler(0, ModelYaw, 0);
            }
            else
            {   // capsule placeholder if the character FBX is missing
                go = new GameObject(); go.transform.SetParent(parent, false);
                var cap = GameObject.CreatePrimitive(PrimitiveType.Capsule); cap.transform.SetParent(go.transform, false);
                cap.transform.localPosition = Vector3.up; Destroy(cap.GetComponent<Collider>());
                cap.GetComponent<Renderer>().sharedMaterial = Look.Lit(attacker ? Look.TeamCorsaires : Look.TeamSentinelles);
            }
            go.name = $"{(attacker ? "T" : "CT")}_{nick}";
            var a = go.AddComponent<Actor>();
            a.Team = team; a.Idx = idx; a.Attacker = attacker; a.Nick = nick; a.Weapon = weapon; a.TeamColor = teamColor;
            a.Setup(prefab != null ? Resources.LoadAll<AnimationClip>(res) : new AnimationClip[0]);
            return a;
        }

        void Setup(AnimationClip[] all)
        {
            var clips = new List<AnimationClip>();
            foreach (var c in all) if (c != null && !c.name.StartsWith("__preview__")) clips.Add(c);
            var arr = clips.ToArray();

            ApplyCharacterShader();

            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "weapon_r" || t.name.EndsWith("weapon_r")) wBone = t;
                if (Head == null && t.name.ToLowerInvariant().Contains("head")) Head = t;
            }
            AttachWeapon(Weapon);
            BuildRing();

            animator = GetComponentInChildren<Animator>();
            if (animator == null) animator = gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var states = new List<(Anim, AnimationClip)>();
            foreach (var kv in Names) { var c = Find(arr, kv.Value); if (c != null) { states.Add((kv.Key, c)); clipOf[kv.Key] = c; } }
            mixer = AnimationMixerPlayable.Create(graph, states.Count);
            for (int i = 0; i < states.Count; i++)
            {
                var p = AnimationClipPlayable.Create(graph, states[i].Item2);
                p.SetApplyFootIK(false);
                graph.Connect(p, 0, mixer, i);
                port[states[i].Item1] = i;
            }
            weight = new float[states.Count]; target = new float[states.Count];
            var output = AnimationPlayableOutput.Create(graph, "anim", animator);
            output.SetSourcePlayable(mixer);
            if (states.Count > 0) { SetLocomotion(Anim.Idle); for (int i = 0; i < weight.Length; i++) { weight[i] = target[i]; mixer.SetInputWeight(i, weight[i]); } }
            graph.Play();
            if (states.Count == 0) Debug.LogWarning($"[ClutchDeck] no animation clips for {name}");
        }

        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

        Transform wBone; GameObject weaponGo;
        public void AttachWeapon(Weapon w)
        {
            Weapon = w;
            if (weaponGo != null) Destroy(weaponGo);
            var prefab = Props.Weapon(w);
            if (prefab == null) return;
            var parent = wBone != null ? wBone : transform;
            weaponGo = Instantiate(prefab, parent, false);
            weaponGo.transform.localPosition = Vector3.zero;
            weaponGo.transform.localRotation = Props.WeaponGripRotation;
            if (wBone == null) { weaponGo.transform.localPosition = new Vector3(0.25f, 1.25f, 0.35f); weaponGo.transform.localRotation = Quaternion.identity; }
            Muzzle = null;
            foreach (var t in weaponGo.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("SOCKET_Muzzle")) Muzzle = t;
        }

        void ApplyCharacterShader() => ApplyCharacterShader(gameObject, TeamColor);

        /** Swaps the imported Lit materials for the vertex-AO character shader, keeping each material's texture. */
        public static void ApplyCharacterShader(GameObject root, Color team)
        {
            var tmpl = Look.CharTemplate;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                // no colors32 check here: the mesh is not readable in a player build (every character mesh carries the baked AO layer)
                if (tmpl == null || !(r is SkinnedMeshRenderer smr) || smr.sharedMesh == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = new Material(tmpl);
                    if (mats[i] != null) { var tex = mats[i].mainTexture; if (tex != null) m.SetTexture("_BaseMap", tex); }
                    m.SetColor("_RimColor", team); m.SetFloat("_Rim", 0.5f);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
        }

        void BuildRing()
        {
            ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(ring.GetComponent<Collider>());
            ring.name = "TeamRing";
            ring.transform.SetParent(transform, false);
            ring.transform.localPosition = new Vector3(0, 0.02f, 0);
            ring.transform.localScale = new Vector3(0.9f, 0.005f, 0.9f);
            var c = TeamColor; c.a = 0.55f;
            var r = ring.GetComponent<Renderer>(); r.sharedMaterial = Look.Unlit(c, true); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void SetLocomotion(Anim a)
        {
            if (!port.TryGetValue(a, out var p)) { if (a == Anim.Run && port.ContainsKey(Anim.Walk)) p = port[Anim.Walk]; else if (port.ContainsKey(Anim.Idle)) p = port[Anim.Idle]; else return; }
            locomotion = p;
        }

        /** Plays a one-shot (fire, reload, throw, plant) over the locomotion, then fades back. */
        public void Play(Anim a, float duration = -1)
        {
            if (!Alive && a != Anim.Death) return;
            if (!port.TryGetValue(a, out var p)) return;
            var cp = (AnimationClipPlayable)mixer.GetInput(p);
            cp.SetTime(0); cp.SetSpeed(1);
            float len = clipOf[a].length;
            if (duration > 0 && len > 0 && (a == Anim.Plant)) cp.SetSpeed(len / duration);
            oneShot = a; oneShotEnd = Time.time + (duration > 0 ? duration : len);
            fade = a == Anim.Fire ? 0.06f : 0.15f;
        }

        /** Holds a looping state (defuse) until stopped. */
        public void Hold(Anim a, float seconds) { held = a; heldUntil = Time.time + seconds; }
        public void StopHold() { heldUntil = -1; }

        public void Die()
        {
            if (!Alive) return;
            Alive = false;
            Play(Anim.Death); oneShotEnd = float.MaxValue; fade = 0.1f;
            if (ring != null) ring.SetActive(false);
        }

        public void Pose(Vector3 pos, Vector3 face, float speed, float dt)
        {
            transform.position = pos;
            Speed = speed;
            if (face.sqrMagnitude > 1e-4f)
            {
                Face = face.normalized;
                var want = Quaternion.LookRotation(new Vector3(Face.x, 0, Face.z), Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, want, 1 - Mathf.Exp(-dt * 14f));
            }
        }

        void Update()
        {
            if (!graph.IsValid() || weight == null) return;
            if (Alive)
            {
                var a = Speed < 0.35f ? Anim.Idle : Speed < 3.4f ? Anim.Walk : Anim.Run;
                if (heldUntil > Time.time) a = held;
                SetLocomotion(a);
                if (port.TryGetValue(Anim.Run, out var rp)) ((AnimationClipPlayable)mixer.GetInput(rp)).SetSpeed(Mathf.Clamp(Speed / 5.2f, 0.6f, 1.4f));
            }
            int active = locomotion;
            if (oneShotEnd > Time.time && port.TryGetValue(oneShot, out var op)) active = op;
            for (int i = 0; i < weight.Length; i++)
            {
                target[i] = i == active ? 1 : 0;
                weight[i] = Mathf.MoveTowards(weight[i], target[i], Time.deltaTime / Mathf.Max(0.01f, fade));
            }
            float sum = 0; foreach (var w in weight) sum += w;
            for (int i = 0; i < weight.Length; i++) mixer.SetInputWeight(i, sum > 0 ? weight[i] / sum : 0);
        }

        public Vector3 MuzzlePos => Muzzle != null ? Muzzle.position : transform.position + Vector3.up * 1.4f + transform.forward * 0.6f;
        public Vector3 Chest => transform.position + Vector3.up * 1.25f;
        public Vector3 LabelPos => (Head != null ? Head.position : transform.position + Vector3.up * 1.7f) + Vector3.up * 0.45f;
    }
}
