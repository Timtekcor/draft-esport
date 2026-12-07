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
        public GameObject BombGo; Light bombLight; float plantT = -1;
        static Material tracerMat, smokeMat, fireMat, flashMat, scorchMat;

        public Fx(Transform parent)
        {
            root = new GameObject("Fx").transform; root.SetParent(parent, false);
            if (tracerMat == null)
            {
                tracerMat = Look.Unlit(new Color(1f, 0.85f, 0.45f, 0.9f), true);
                smokeMat = Look.Transparent(new Color(0.78f, 0.8f, 0.83f, 0.9f));
                fireMat = Look.Unlit(new Color(2.2f, 0.75f, 0.12f, 0.85f), true);          // HDR: the flames feed the bloom
                scorchMat = Look.Unlit(new Color(0.75f, 0.22f, 0.03f, 0.22f), true);    // glowing floor under the fire
                flashMat = Look.Unlit(new Color(1f, 1f, 1f, 0.9f), true);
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
                bombLight.intensity = ((t - plantT) % period) < 0.08f ? 6f : 0.4f;
            }
        }

        // ---------- shots
        sealed class Tracer : Item
        {
            public LineRenderer L; public Light Flash; public Vector3 A, B;
            public override void Tick(float t)
            {
                float k = Mathf.InverseLerp(Start, End, t);
                var c = new Color(1f, 0.85f, 0.45f, 1 - k);
                L.startColor = c; L.endColor = new Color(c.r, c.g, c.b, 0);
                if (Flash != null) Flash.intensity = k < 0.35f ? 5f : 0f;
            }
            public override void Kill() { if (L != null) Object.Destroy(L.gameObject); }
        }

        public void Shot(Vector3 from, Vector3 to, float t, bool awp = false)
        {
            var go = new GameObject("Tracer"); go.transform.SetParent(root, false);
            var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = tracerMat; l.positionCount = 2; l.SetPosition(0, from); l.SetPosition(1, to);
            l.startWidth = awp ? 0.07f : 0.035f; l.endWidth = 0.01f; l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
            public Transform[] Puffs; public Vector3[] Target; public float Grow = 1.2f, FadeOut = 2.5f; public Material Mat;
            public override void Tick(float t)
            {
                float g = Mathf.Clamp01((t - Start) / Grow); g = 1 - (1 - g) * (1 - g);
                float a = Mathf.Clamp01((End - t) / FadeOut);
                for (int i = 0; i < Puffs.Length; i++) Puffs[i].localScale = Target[i] * g;
                var c = new Color(0.78f, 0.8f, 0.83f, 0.9f * a); Look.SetColor(Mat, c);
            }
            public override void Kill() { foreach (var p in Puffs) if (p != null) Object.Destroy(p.gameObject); }
        }

        sealed class Fire : Item
        {
            public Transform Disc; public Light L; public Transform[] Flames;
            public override void Tick(float t)
            {
                float a = Mathf.Clamp01((End - t) / 1f) * Mathf.Clamp01((t - Start) / 0.3f);
                Disc.localScale = new Vector3(Disc.localScale.x, 0.01f, Disc.localScale.z);
                L.intensity = a * (3.5f + Mathf.PerlinNoise(t * 9f, 0.3f) * 3f);
                for (int i = 0; i < Flames.Length; i++)
                {
                    float s = a * (0.5f + 0.7f * Mathf.PerlinNoise(t * 6f + i * 1.7f, i));
                    Flames[i].localScale = new Vector3(0.22f, s * 1.2f, 0.22f);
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
                Ball.localScale = Vector3.one * Mathf.Lerp(0.4f, 3f, k);
                Look.SetColor(Ball.GetComponent<Renderer>().sharedMaterial, new Color(1, 1, 1, 0.9f * (1 - k)));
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
            var puffs = new List<Transform>(); var target = new List<Vector3>();
            var rnd = new System.Random((int)(at.x * 31 + at.z * 17));
            for (int i = 0; i < 22; i++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(s.GetComponent<Collider>());
                s.transform.SetParent(root, false);
                float ang = (float)rnd.NextDouble() * Mathf.PI * 2, r = Mathf.Sqrt((float)rnd.NextDouble()) * radius * 0.75f;
                s.transform.position = at + new Vector3(Mathf.Cos(ang) * r, 0.5f + (float)rnd.NextDouble() * 2.1f, Mathf.Sin(ang) * r);
                var rr = s.GetComponent<Renderer>(); rr.sharedMaterial = mat; rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                float sz = radius * (0.55f + (float)rnd.NextDouble() * 0.35f);
                s.transform.localScale = Vector3.zero; puffs.Add(s.transform); target.Add(new Vector3(sz, sz * 0.8f, sz));
            }
            items.Add(new Cloud { Puffs = puffs.ToArray(), Target = target.ToArray(), Mat = mat, Start = start, End = end });
        }

        void Molly(Vector3 at, float start, float end, float radius)
        {
            var g = new GameObject("Molotov"); g.transform.SetParent(root, false); g.transform.position = at;
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(g.transform, false); disc.transform.localPosition = Vector3.up * 0.03f; disc.transform.localScale = new Vector3(radius * 2, 0.01f, radius * 2);
            disc.GetComponent<Renderer>().sharedMaterial = scorchMat; disc.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var flames = new List<Transform>();
            for (int i = 0; i < 16; i++)
            {
                var f = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(f.GetComponent<Collider>());
                f.transform.SetParent(g.transform, false);
                float ang = i * 2.4f, r = radius * (0.1f + 0.8f * ((i * 37) % 10) / 10f);
                f.transform.localPosition = new Vector3(Mathf.Cos(ang) * r, 0.3f, Mathf.Sin(ang) * r); f.transform.localRotation = Quaternion.Euler(0, i * 37f, 0);
                f.GetComponent<Renderer>().sharedMaterial = fireMat; f.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                flames.Add(f.transform);
            }
            var l = new GameObject("FireLight").AddComponent<Light>(); l.transform.SetParent(g.transform, false); l.transform.localPosition = Vector3.up * 1.2f;
            l.type = LightType.Point; l.color = new Color(1f, 0.5f, 0.15f); l.range = radius * 3.5f; l.intensity = 0;
            g.SetActive(true);
            items.Add(new Fire { Disc = disc.transform, L = l, Flames = flames.ToArray(), Start = start, End = end });
        }

        void FlashPop(Vector3 at, float t)
        {
            var l = new GameObject("FlashBang").AddComponent<Light>(); l.transform.SetParent(root, false); l.transform.position = at;
            l.type = LightType.Point; l.range = 22f; l.color = Color.white; l.intensity = 0;
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(ball.GetComponent<Collider>());
            ball.transform.SetParent(l.transform, false); ball.transform.localScale = Vector3.zero;
            ball.GetComponent<Renderer>().sharedMaterial = new Material(flashMat);
            items.Add(new Burst { L = l, Ball = ball.transform, Start = t, End = t + 0.35f });
        }

        // ---------- bomb
        public void Plant(Vector3 at, float t)
        {
            if (BombGo != null) Object.Destroy(BombGo);
            BombGo = Props.Spawn(Props.Bomb, at + Vector3.up * 0.02f, root, PrimitiveType.Cube, new Color(0.25f, 0.22f, 0.18f), 0.35f);
            bombLight = new GameObject("BombLight").AddComponent<Light>();
            bombLight.transform.SetParent(BombGo.transform, false); bombLight.transform.localPosition = Vector3.up * 0.35f;
            bombLight.type = LightType.Point; bombLight.color = new Color(1f, 0.1f, 0.05f); bombLight.range = 3.5f;
            plantT = t;
        }
        public void Defused() { if (bombLight != null) { bombLight.color = new Color(0.2f, 0.6f, 1f); bombLight.intensity = 2f; } plantT = -1; }
        public void Explode(float t)
        {
            if (BombGo == null) return;
            var at = BombGo.transform.position;
            var l = new GameObject("Explosion").AddComponent<Light>(); l.transform.SetParent(root, false); l.transform.position = at + Vector3.up * 2;
            l.type = LightType.Point; l.range = 40f; l.color = new Color(1f, 0.6f, 0.25f);
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(ball.GetComponent<Collider>());
            ball.transform.SetParent(l.transform, false);
            var m = Look.Unlit(new Color(1f, 0.6f, 0.2f, 0.9f), true); ball.GetComponent<Renderer>().sharedMaterial = m;
            items.Add(new Boom { L = l, Ball = ball.transform, Start = t, End = t + 2.2f });
            plantT = -1; if (bombLight != null) bombLight.intensity = 0;
        }
        sealed class Boom : Item
        {
            public Light L; public Transform Ball;
            public override void Tick(float t)
            {
                float k = Mathf.InverseLerp(Start, End, t);
                L.intensity = 60f * (1 - k);
                Ball.localScale = Vector3.one * Mathf.Lerp(1f, 22f, Mathf.Sqrt(k));
                Look.SetColor(Ball.GetComponent<Renderer>().sharedMaterial, new Color(1f, 0.55f + 0.3f * k, 0.2f + 0.5f * k, 0.85f * (1 - k)));
            }
            public override void Kill() { if (L != null) Object.Destroy(L.gameObject); }
        }
    }
}
