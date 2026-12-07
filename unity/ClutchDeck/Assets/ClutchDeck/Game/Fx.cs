// Visual effects synced to the round clock (sim seconds), so they stay correct at x2 / x4 playback.
using System.Collections.Generic;
using ClutchDeck.Sim.V3;
using UnityEngine;

namespace ClutchDeck.Game
{
    public sealed class Fx
    {
        abstract class Item { public float Start, End; public abstract void Tick(float t); public abstract void Kill(); }

        readonly Transform root; readonly List<Item> items = new List<Item>();
        public GameObject BombGo; Light bombLight; Transform bombGlow; float plantT = -1;
        static Material tracerMat, smokeMat, fireMat, flashMat, scorchMat, glowMat, boomMat, bombGlowMat;

        public Fx(Transform parent)
        {
            root = new GameObject("Fx").transform; root.SetParent(parent, false);
            if (tracerMat == null)
            {
                // soft procedural sprites (Shaders/SoftFx.shader): billboards for smoke, flames and flashes, flat quads on the ground
                tracerMat = Look.Fx(Look.FxShape.Beam, new Color(1.6f, 1.2f, 0.6f, 1f), true, false);
                smokeMat = Look.Fx(Look.FxShape.Smoke, new Color(0.74f, 0.76f, 0.79f, 0.92f), false, true);
                fireMat = Look.Fx(Look.FxShape.Flame, new Color(1.6f, 0.85f, 0.35f, 1f), true, true);      // HDR: the flames feed the bloom
                scorchMat = Look.Fx(Look.FxShape.Scorch, new Color(0.12f, 0.07f, 0.04f, 0.85f), false, false); // burnt floor with embers
                glowMat = Look.Fx(Look.FxShape.Glow, new Color(1.2f, 0.45f, 0.1f, 0.6f), true, false);       // fire light pooled on the ground
                flashMat = Look.Fx(Look.FxShape.Glow, new Color(3f, 3f, 3f, 1f), true, true);
                boomMat = Look.Fx(Look.FxShape.Glow, new Color(3f, 1.5f, 0.5f, 1f), true, true);
                bombGlowMat = Look.Fx(Look.FxShape.Glow, new Color(2.5f, 0.15f, 0.08f, 1f), true, true);
            }
        }

        public int Count => items.Count;

        public void Clear()
        {
            foreach (var i in items) i.Kill();
            items.Clear();
            if (BombGo != null) Object.Destroy(BombGo);
            BombGo = null; plantT = -1;
        }

        public void Tick(float t)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var it = items[i];
                if (t >= it.End) { it.Kill(); items.RemoveAt(i); continue; }
                if (t >= it.Start) it.Tick(t);
            }
            if (bombLight != null && plantT >= 0)
            {   // beeps faster as the 40 s timer runs out
                float left = Mathf.Max(0.1f, 40f - (t - plantT));
                float period = Mathf.Lerp(0.15f, 1.0f, left / 40f);
                bool beep = ((t - plantT) % period) < 0.08f;
                bombLight.intensity = beep ? 8f : 0.6f;
                if (bombGlow != null) bombGlow.localScale = Vector3.one * (beep ? 2.6f : 1.1f) / Mathf.Max(0.01f, BombGo.transform.lossyScale.x);
            }
        }

        // ---------- shots
        sealed class Tracer : Item
        {
            public LineRenderer L; public Light Flash; public Vector3 A, B; public MaterialPropertyBlock Mpb = new MaterialPropertyBlock();
            public override void Tick(float t)
            {
                float k = Mathf.InverseLerp(Start, End, t);
                Mpb.SetColor("_Color", new Color(1.6f, 1.2f, 0.6f, 1 - k)); L.SetPropertyBlock(Mpb);
                if (Flash != null) Flash.intensity = k < 0.35f ? 5f : 0f;
            }
            public override void Kill() { if (L != null) Object.Destroy(L.gameObject); }
        }

        public void Shot(Vector3 from, Vector3 to, float t, bool awp = false)
        {
            var go = new GameObject("Tracer"); go.transform.SetParent(root, false);
            var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = tracerMat; l.positionCount = 2; l.SetPosition(0, from); l.SetPosition(1, to);
            l.startWidth = awp ? 0.12f : 0.06f; l.endWidth = 0.02f; l.textureMode = LineTextureMode.Stretch; l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var lg = new GameObject("MuzzleFlash").AddComponent<Light>(); lg.transform.SetParent(go.transform, false); lg.transform.position = from;
            lg.type = LightType.Point; lg.color = new Color(1f, 0.75f, 0.4f); lg.range = 5f; lg.intensity = 5f;
            items.Add(new Tracer { L = l, Flash = lg, A = from, B = to, Start = t, End = t + (awp ? 0.45f : 0.22f) });
        }

        // ---------- grenades
        sealed class Nade : Item
        {
            public GameObject Go; public Vector3 A, B; public float H;
            public override void Tick(float t)
            {
                float k = Mathf.InverseLerp(Start, End, t);
                Go.transform.position = Vector3.Lerp(A, B, k) + Vector3.up * (4 * H * k * (1 - k));
                Go.transform.Rotate(400 * Time.deltaTime, 0, 250 * Time.deltaTime);
            }
            public override void Kill() { if (Go != null) Object.Destroy(Go); }
        }

        sealed class Cloud : Item
        {
            public Transform[] Puffs; public Vector3[] Target, Pos; public float Grow = 1.4f, FadeOut = 3f; public Material Mat;
            public override void Tick(float t)
            {
                float g = Mathf.Clamp01((t - Start) / Grow); g = 1 - (1 - g) * (1 - g) * (1 - g);
                float a = Mathf.Clamp01((End - t) / FadeOut);
                for (int i = 0; i < Puffs.Length; i++)
                {   // puffs billow out from the canister, then churn slowly
                    Puffs[i].localScale = Target[i] * (0.25f + 0.75f * g) * (1 + 0.04f * Mathf.Sin(t * 0.7f + i));
                    Puffs[i].position = Vector3.Lerp(Pos[0], Pos[i], g) + new Vector3(Mathf.Sin(t * 0.3f + i), 0, Mathf.Cos(t * 0.25f + i * 1.3f)) * 0.15f;
                }
                Mat.SetColor("_Color", new Color(0.74f, 0.76f, 0.79f, 0.92f * a * Mathf.Clamp01((t - Start) * 4f)));
            }
            public override void Kill() { foreach (var p in Puffs) if (p != null) Object.Destroy(p.gameObject); }
        }

        sealed class Fire : Item
        {
            public Transform Disc; public Light L; public Transform[] Flames; public float[] Size;
            public override void Tick(float t)
            {
                float a = Mathf.Clamp01((End - t) / 1f) * Mathf.Clamp01((t - Start) / 0.3f);
                L.intensity = a * (3.5f + Mathf.PerlinNoise(t * 9f, 0.3f) * 3f);
                for (int i = 0; i < Flames.Length; i++)
                {
                    float s = a * Size[i] * (0.65f + 0.5f * Mathf.PerlinNoise(t * 4f + i * 1.7f, i));
                    Flames[i].localScale = new Vector3(s * 0.75f, s * 1.5f, 1);
                    var lp = Flames[i].localPosition; lp.y = s * 0.7f; Flames[i].localPosition = lp;
                }
            }
            public override void Kill() { if (Disc != null) Object.Destroy(Disc.parent.gameObject); }
        }

        sealed class Burst : Item
        {
            public Light L; public Transform Ball;
            public override void Tick(float t)
            {
                float k = Mathf.InverseLerp(Start, End, t);
                L.intensity = 40f * (1 - k) * (1 - k);
                Ball.localScale = Vector3.one * Mathf.Lerp(1.5f, 7f, k);
                Ball.GetComponent<Renderer>().sharedMaterial.SetColor("_Color", new Color(3, 3, 3, 1 - k));
            }
            public override void Kill() { if (L != null) Object.Destroy(L.gameObject); }
        }

        /** A thrown utility: flies from the thrower to the landing point, then pops. */
        public void Throw(Util kind, Vector3 from, Vector3 at, float t, float land, P3 P, float cell)
        {
            var prefab = kind == Util.smoke ? Props.Smoke : kind == Util.flash ? Props.Flash : Props.Molly;
            var go = Props.Spawn(prefab, from, root, PrimitiveType.Sphere, kind == Util.molly ? new Color(0.5f, 0.3f, 0.1f) : new Color(0.3f, 0.35f, 0.3f), 0.18f);
            float flight = Mathf.Max(0.2f, land - t);
            items.Add(new Nade { Go = go, A = from, B = at + Vector3.up * 0.1f, H = Mathf.Clamp(Vector3.Distance(from, at) * 0.18f, 1.5f, 7f), Start = t, End = t + flight });
            if (kind == Util.smoke) Smoke(at, land, land + (float)P.SmokeT, (float)P.SmokeR * cell);
            else if (kind == Util.molly) Molly(at, land, land + (float)P.MollyT, (float)P.MollyR * cell);
            else FlashPop(at + Vector3.up * 1.6f, land);
        }

        void Smoke(Vector3 at, float start, float end, float radius)
        {
            var mat = new Material(smokeMat);
            var puffs = new List<Transform>(); var target = new List<Vector3>(); var pos = new List<Vector3>();
            var rnd = new System.Random((int)(at.x * 31 + at.z * 17));
            var mpb = new MaterialPropertyBlock();
            for (int i = 0; i < 30; i++)
            {
                var s = Look.FxQuad("Smoke", root, mat, false);
                float ang = (float)rnd.NextDouble() * Mathf.PI * 2, r = Mathf.Sqrt((float)rnd.NextDouble()) * radius * 0.8f;
                var p = at + new Vector3(Mathf.Cos(ang) * r, 0.6f + (float)rnd.NextDouble() * 2.2f * (1 - 0.4f * r / radius), Mathf.Sin(ang) * r);
                if (i == 0) p = at + Vector3.up * 0.8f;
                s.transform.position = at;
                mpb.SetFloat("_Seed", i * 1.37f + (float)rnd.NextDouble()); s.GetComponent<Renderer>().SetPropertyBlock(mpb);
                float sz = radius * (1.0f + (float)rnd.NextDouble() * 0.6f);
                s.transform.localScale = Vector3.zero; puffs.Add(s.transform); target.Add(new Vector3(sz, sz * 0.85f, 1)); pos.Add(p);
            }
            items.Add(new Cloud { Puffs = puffs.ToArray(), Target = target.ToArray(), Pos = pos.ToArray(), Mat = mat, Start = start, End = end });
        }

        void Molly(Vector3 at, float start, float end, float radius)
        {
            var g = new GameObject("Molotov"); g.transform.SetParent(root, false); g.transform.position = at;
            var disc = Look.FxQuad("Scorch", g.transform, scorchMat, true);
            disc.transform.localPosition = Vector3.up * 0.04f; disc.transform.localScale = new Vector3(radius * 2.3f, radius * 2.3f, 1);
            var glow = Look.FxQuad("FireGlow", g.transform, glowMat, true);
            glow.transform.localPosition = Vector3.up * 0.06f; glow.transform.localScale = new Vector3(radius * 3.2f, radius * 3.2f, 1);
            var flames = new List<Transform>(); var size = new List<float>();
            var mpb = new MaterialPropertyBlock();
            for (int i = 0; i < 22; i++)
            {
                var f = Look.FxQuad("Flame", g.transform, fireMat, false);
                float ang = i * 2.4f, r = radius * Mathf.Sqrt(((i * 37) % 23) / 23f) * 0.85f;
                f.transform.localPosition = new Vector3(Mathf.Cos(ang) * r, 0.5f, Mathf.Sin(ang) * r);
                mpb.SetFloat("_Seed", i * 2.13f); f.GetComponent<Renderer>().SetPropertyBlock(mpb);
                flames.Add(f.transform); size.Add(0.7f + 0.6f * (1 - r / radius));
            }
            var l = new GameObject("FireLight").AddComponent<Light>(); l.transform.SetParent(g.transform, false); l.transform.localPosition = Vector3.up * 1.2f;
            l.type = LightType.Point; l.color = new Color(1f, 0.5f, 0.15f); l.range = radius * 3.5f; l.intensity = 0;
            g.SetActive(true);
            items.Add(new Fire { Disc = disc.transform, L = l, Flames = flames.ToArray(), Size = size.ToArray(), Start = start, End = end });
        }

        void FlashPop(Vector3 at, float t)
        {
            var l = new GameObject("FlashBang").AddComponent<Light>(); l.transform.SetParent(root, false); l.transform.position = at;
            l.type = LightType.Point; l.range = 22f; l.color = Color.white; l.intensity = 0;
            var ball = Look.FxQuad("FlashBall", l.transform, new Material(flashMat), false); ball.transform.localScale = Vector3.zero;
            items.Add(new Burst { L = l, Ball = ball.transform, Start = t, End = t + 0.35f });
        }

        // ---------- bomb
        public void Plant(Vector3 at, float t)
        {
            if (BombGo != null) Object.Destroy(BombGo);
            BombGo = Props.Spawn(Props.Bomb, at + Vector3.up * 0.02f, root, PrimitiveType.Cube, new Color(0.25f, 0.22f, 0.18f), 0.35f);
            bombLight = new GameObject("BombLight").AddComponent<Light>();
            bombLight.transform.SetParent(BombGo.transform, false); bombLight.transform.localPosition = Vector3.up * 0.35f;
            bombLight.type = LightType.Point; bombLight.color = new Color(1f, 0.1f, 0.05f); bombLight.range = 5f;
            bombGlow = Look.FxQuad("BombGlow", BombGo.transform, bombGlowMat, false).transform;
            bombGlow.localPosition = Vector3.up * 0.4f;
            plantT = t;
        }
        public void Defused() { if (bombLight != null) { bombLight.color = new Color(0.2f, 0.6f, 1f); bombLight.intensity = 2f; } if (bombGlow != null) bombGlow.gameObject.SetActive(false); plantT = -1; }
        public void Explode(float t)
        {
            if (BombGo == null) return;
            var at = BombGo.transform.position;
            var l = new GameObject("Explosion").AddComponent<Light>(); l.transform.SetParent(root, false); l.transform.position = at + Vector3.up * 2;
            l.type = LightType.Point; l.range = 40f; l.color = new Color(1f, 0.6f, 0.25f);
            var ball = Look.FxQuad("Fireball", l.transform, new Material(boomMat), false);
            Smoke(at, t + 0.3f, t + 6f, 4f);
            items.Add(new Boom { L = l, Ball = ball.transform, Start = t, End = t + 2.2f });
            plantT = -1; if (bombLight != null) bombLight.intensity = 0; if (bombGlow != null) bombGlow.gameObject.SetActive(false);
        }
        sealed class Boom : Item
        {
            public Light L; public Transform Ball;
            public override void Tick(float t)
            {
                float k = Mathf.InverseLerp(Start, End, t);
                L.intensity = 60f * (1 - k);
                Ball.localScale = Vector3.one * Mathf.Lerp(3f, 30f, Mathf.Sqrt(k));
                Ball.GetComponent<Renderer>().sharedMaterial.SetColor("_Color", new Color(3f, 1.3f + 0.6f * k, 0.4f + 0.5f * k, 1 - k));
            }
            public override void Kill() { if (L != null) Object.Destroy(L.gameObject); }
        }
    }
}
