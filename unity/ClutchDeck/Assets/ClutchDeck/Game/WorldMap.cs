// The Citadelle map in the scene, and the mapping from engine grid coordinates (x right, y down, 1 cell = 1.016 m) to world space.
// The map comes from the Blender build (Resources/ClutchDeck/Map/citadelle). Its SPOT_* empties sit on known engine spots,
// so the grid->world mapping is solved from them by least squares (robust to any FBX axis/scale convention).
using System.Collections.Generic;
using ClutchDeck.Sim.V3;
using UnityEngine;

namespace ClutchDeck.Game
{
    public sealed class WorldMap
    {
        public const float Cell = 1.016f;
        public GameObject Root;
        Vector3 origin, ex, ey;   // world = origin + x*ex + y*ey
        public bool FromBlender;
        public Texture2D Radar;

        public Vector3 W(double x, double y) => origin + (float)x * ex + (float)y * ey;
        public Vector3 W(Vec v) => W(v.X, v.Y);
        public Vector3 Center => W(Geo.W / 2.0, Geo.H / 2.0);
        /** Inverse mapping onto the grid (ignores height). */
        public Vector2 G(Vector3 w)
        {
            var d = w - origin;
            float a = Vector3.Dot(ex, ex), b = Vector3.Dot(ex, ey), c = Vector3.Dot(ey, ey);
            float p = Vector3.Dot(d, ex), q = Vector3.Dot(d, ey), det = a * c - b * b;
            return new Vector2((p * c - q * b) / det, (q * a - p * b) / det);
        }

        // ---- camera occlusion: buildings and walls between the camera and the action turn invisible (they keep their shadows)
        readonly List<Renderer> occluders = new List<Renderer>();
        void CollectOccluders()
        {
            foreach (var r in Root.GetComponentsInChildren<Renderer>(true))
            {
                var n = r.gameObject.name;
                if (n.StartsWith("TOWN_") || n.StartsWith("WAL_") || n.StartsWith("DET_") || n.StartsWith("GATE_")) occluders.Add(r);
            }
        }
        public void UpdateOcclusion(Vector3 cam, Vector3 focus)
        {
            var targets = new[] { focus + Vector3.up * 1.2f, focus + Vector3.up * 0.3f };
            foreach (var r in occluders)
            {
                if (r == null) continue;
                var b = r.bounds; b.Expand(0.4f);
                bool hide = false;
                foreach (var t in targets)
                {
                    var d = cam - t; float len = d.magnitude;
                    if (b.Contains(t)) continue;
                    if (b.IntersectRay(new Ray(t, d / len), out float hit) && hit < len) { hide = true; break; }
                }
                var mode = hide ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
                if (r.shadowCastingMode != mode) r.shadowCastingMode = mode;
            }
        }

        public static WorldMap Build(Transform parent)
        {
            var m = new WorldMap();
            var prefab = Resources.Load<GameObject>("ClutchDeck/Map/citadelle");
            if (prefab != null)
            {
                m.Root = Object.Instantiate(prefab, parent);
                m.Root.name = "Citadelle";
                m.FromBlender = m.Calibrate();
                if (!m.FromBlender) { Debug.LogWarning("[ClutchDeck] SPOT_* empties not found in citadelle: using procedural map"); Object.Destroy(m.Root); m.Root = null; }
                else { foreach (var r in m.Root.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.receiveShadows = true; } m.CollectOccluders(); ProcTex.Apply(m.Root); }
            }
            if (m.Root == null) m.BuildProcedural(parent);
            m.Radar = BuildRadar();
            return m;
        }

        bool Calibrate()
        {
            var pts = new List<(Vector2 g, Vector3 w)>();
            foreach (var t in Root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("SPOT_")) continue;
                var key = t.name.Substring(5);
                int dot = key.IndexOf('.'); if (dot >= 0) key = key.Substring(0, dot);
                if (Data.S.TryGetValue(key, out var v)) pts.Add((new Vector2((float)v.X, (float)v.Y), t.position));
            }
            if (pts.Count < 3) return false;
            // Least squares for each world component: w = o + x*ex + y*ey  ->  normal equations on [1, x, y].
            double[,] M = new double[3, 3]; double[,] R = new double[3, 3];
            foreach (var (g, w) in pts)
            {
                double[] f = { 1, g.x, g.y }; double[] ww = { w.x, w.y, w.z };
                for (int i = 0; i < 3; i++) { for (int j = 0; j < 3; j++) M[i, j] += f[i] * f[j]; for (int k = 0; k < 3; k++) R[i, k] += f[i] * ww[k]; }
            }
            var X = Solve3(M, R);
            if (X == null) return false;
            origin = new Vector3((float)X[0, 0], (float)X[0, 1], (float)X[0, 2]);
            ex = new Vector3((float)X[1, 0], (float)X[1, 1], (float)X[1, 2]);
            ey = new Vector3((float)X[2, 0], (float)X[2, 1], (float)X[2, 2]);
            float err = 0; foreach (var (g, w) in pts) err = Mathf.Max(err, (W(g.x, g.y) - w).magnitude);
            Debug.Log($"[ClutchDeck] map calibrated from {pts.Count} spots, max error {err:F3} m, cell {ex.magnitude:F3} m");
            return ex.magnitude > 0.1f && err < 1.5f;
        }

        static double[,] Solve3(double[,] A, double[,] B)
        {
            // Gauss-Jordan on [A | B] (3x3, 3 right-hand sides)
            var m = new double[3, 6];
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) { m[i, j] = A[i, j]; m[i, j + 3] = B[i, j]; }
            for (int c = 0; c < 3; c++)
            {
                int p = c; for (int r = c + 1; r < 3; r++) if (System.Math.Abs(m[r, c]) > System.Math.Abs(m[p, c])) p = r;
                if (System.Math.Abs(m[p, c]) < 1e-9) return null;
                for (int j = 0; j < 6; j++) { var t = m[c, j]; m[c, j] = m[p, j]; m[p, j] = t; }
                double d = m[c, c]; for (int j = 0; j < 6; j++) m[c, j] /= d;
                for (int r = 0; r < 3; r++) if (r != c) { double f = m[r, c]; for (int j = 0; j < 6; j++) m[r, j] -= f * m[c, j]; }
            }
            var x = new double[3, 3];
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) x[i, j] = m[i, j + 3];
            return x;
        }

        /** Greybox from the engine grid when the Blender map is missing (same layout, plain blocks). */
        void BuildProcedural(Transform parent)
        {
            origin = new Vector3(0, 0, Geo.H * Cell); ex = new Vector3(Cell, 0, 0); ey = new Vector3(0, 0, -Cell);
            Root = new GameObject("Citadelle (procedural)"); Root.transform.SetParent(parent, false);
            var floor = Look.Lit(new Color(0.62f, 0.58f, 0.52f)); var wall = Look.Lit(new Color(0.82f, 0.78f, 0.7f)); var crate = Look.Lit(new Color(0.55f, 0.42f, 0.28f));
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); ground.transform.SetParent(Root.transform, false);
            ground.transform.position = Center + Vector3.down * 0.05f; ground.transform.localScale = new Vector3(Geo.W * Cell * 1.3f, 0.1f, Geo.H * Cell * 1.3f);
            ground.GetComponent<Renderer>().sharedMaterial = floor;
            var boxes = new HashSet<int>();
            foreach (var b in Data.Boxes) for (int y = b.Y; y < b.Y + b.H; y++) for (int x = b.X; x < b.X + b.W; x++) boxes.Add(y * Geo.W + x);
            for (int y = 0; y < Geo.H; y++)
            {
                int run = -1;
                for (int x = 0; x <= Geo.W; x++)
                {
                    bool solid = x < Geo.W && !Geo.IsOpen(x, y) && !boxes.Contains(y * Geo.W + x) && NearOpen(x, y);
                    if (solid && run < 0) run = x;
                    if (!solid && run >= 0) { Block(run, y, x - run, 1, 4.5f, wall); run = -1; }
                }
            }
            foreach (var b in Data.Boxes) Block(b.X, b.Y, b.W, b.H, 1.6f, crate);
        }

        static bool NearOpen(int x, int y)
        {
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (Geo.IsOpen(x + dx, y + dy)) return true;
            return false;
        }

        void Block(int x, int y, int w, int h, float height, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.SetParent(Root.transform, false);
            go.transform.position = W(x + w / 2f, y + h / 2f) + Vector3.up * height / 2;
            go.transform.localScale = new Vector3(w * Cell, height, h * Cell);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            Object.Destroy(go.GetComponent<Collider>());
        }

        /** Radar texture (1 px per cell, y flipped so north is up). */
        static Texture2D BuildRadar()
        {
            var t = new Texture2D(Geo.W, Geo.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var open = new Color(0.78f, 0.8f, 0.82f, 0.85f); var none = new Color(0, 0, 0, 0); var edge = new Color(0.12f, 0.14f, 0.17f, 0.9f);
            var siteA = new Color(0.95f, 0.65f, 0.3f, 0.9f); var siteB = new Color(0.45f, 0.7f, 0.95f, 0.9f);
            for (int y = 0; y < Geo.H; y++) for (int x = 0; x < Geo.W; x++)
            {
                Color c;
                if (Geo.IsOpen(x, y)) c = Data.PlantA.Contains(new Vec(x, y)) ? siteA : Data.PlantB.Contains(new Vec(x, y)) ? siteB : open;
                else c = NearOpen(x, y) ? edge : none;
                t.SetPixel(x, Geo.H - 1 - y, c);
            }
            t.Apply();
            return t;
        }
    }
}
