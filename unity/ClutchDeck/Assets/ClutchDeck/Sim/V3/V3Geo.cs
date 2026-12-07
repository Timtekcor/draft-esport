// Engine v3 map: walkable grid, sight lines and walking fields. Port of packages/sim/src/v3/geo.ts (keep in exact parity).
using System;
using System.Collections.Generic;

namespace ClutchDeck.Sim.V3
{
    public enum Site { A, B }
    public enum Util { smoke, flash, molly }

    public readonly struct Vec
    {
        public readonly double X, Y;
        public Vec(double x, double y) { X = x; Y = y; }
        public override string ToString() => $"{X},{Y}";
    }
    public readonly struct Rect
    {
        public readonly int X, Y, W, H;
        public Rect(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
        public bool Contains(Vec p) => p.X >= X && p.X < X + W && p.Y >= Y && p.Y < Y + H;
    }
    public sealed class Area { public readonly string Name; public readonly Rect R; public Area(string n, Rect r) { Name = n; R = r; } }

    public static class Geo
    {
        public const int W = 100, H = 100;
        public const double GU = 40; // game units per map unit
        static readonly byte[] open = Build();
        static byte[] Build()
        {
            var o = new byte[W * H];
            foreach (var a in Data.Areas) Fill(o, a.R, 1);
            foreach (var w in Data.Walls) Fill(o, w, 0);
            foreach (var b in Data.Boxes) Fill(o, b, 0);
            return o;
        }
        static void Fill(byte[] o, Rect r, byte v)
        {
            for (int y = r.Y; y < r.Y + r.H; y++) for (int x = r.X; x < r.X + r.W; x++) if (x >= 0 && y >= 0 && x < W && y < H) o[y * W + x] = v;
        }
        public static bool IsOpen(double x, double y) => x >= 0 && y >= 0 && x < W && y < H && open[(int)Math.Floor(y) * W + (int)Math.Floor(x)] == 1;
        public static bool IsOpenCell(int c) => open[c] == 1;

        public static double Dist(Vec a, Vec b) { double dx = a.X - b.X, dy = a.Y - b.Y; return Math.Sqrt(dx * dx + dy * dy); }
        public static string AreaOf(Vec p) { foreach (var a in Data.Areas) if (a.R.Contains(p)) return a.Name; return ""; }

        static readonly Dictionary<long, bool> losCache = new Dictionary<long, bool>();
        /// <summary>Static line of sight (walls and boxes), sampled every 0.4 units, cached per cell pair.</summary>
        public static bool LosStatic(Vec a, Vec b)
        {
            long ca = (long)Math.Floor(a.Y) * W + (long)Math.Floor(a.X), cb = (long)Math.Floor(b.Y) * W + (long)Math.Floor(b.X);
            long key = ca < cb ? ca * 10007 + cb : cb * 10007 + ca;
            if (losCache.TryGetValue(key, out var hit)) return hit;
            double ax = Math.Floor(a.X) + 0.5, ay = Math.Floor(a.Y) + 0.5, bx = Math.Floor(b.X) + 0.5, by = Math.Floor(b.Y) + 0.5;
            double d = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
            int n = (int)Math.Ceiling(d / 0.4);
            bool ok = true;
            for (int i = 1; i < n; i++)
            {
                double x = ax + ((bx - ax) * i) / n, y = ay + ((by - ay) * i) / n;
                if (!IsOpen(x, y)) { ok = false; break; }
            }
            losCache[key] = ok;
            return ok;
        }
        /// <summary>Does the segment a-b cross a smoke of radius r centred on c?</summary>
        public static bool SegBlockedBy(Vec a, Vec b, Vec c, double r)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double l2 = dx * dx + dy * dy;
            double t = l2 > 0 ? ((c.X - a.X) * dx + (c.Y - a.Y) * dy) / l2 : 0;
            t = Math.Max(0, Math.Min(1, t));
            double px = a.X + dx * t - c.X, py = a.Y + dy * t - c.Y;
            return px * px + py * py < r * r;
        }

        static readonly Dictionary<int, double[]> fields = new Dictionary<int, double[]>();
        static readonly double SQ2 = Math.Sqrt(2);
        /// <summary>Walking distance from every cell to a target cell (Dijkstra, 8 neighbours, no corner cutting). Same heap as the TS reference.</summary>
        public static double[] Field(Vec target)
        {
            int tc = (int)Math.Floor(target.Y) * W + (int)Math.Floor(target.X);
            if (fields.TryGetValue(tc, out var hit)) return hit;
            var d = new double[W * H];
            for (int i = 0; i < d.Length; i++) d[i] = double.PositiveInfinity;
            d[tc] = 0;
            var heap = new List<int> { tc };
            void Push(int c)
            {
                heap.Add(c); int i = heap.Count - 1;
                while (i > 0) { int p = (i - 1) >> 1; if (d[heap[p]] <= d[heap[i]]) break; (heap[p], heap[i]) = (heap[i], heap[p]); i = p; }
            }
            int Pop()
            {
                int top = heap[0]; int last = heap[heap.Count - 1]; heap.RemoveAt(heap.Count - 1);
                if (heap.Count > 0)
                {
                    heap[0] = last; int i = 0;
                    for (; ; )
                    {
                        int l = 2 * i + 1, r = l + 1, m = i;
                        if (l < heap.Count && d[heap[l]] < d[heap[m]]) m = l;
                        if (r < heap.Count && d[heap[r]] < d[heap[m]]) m = r;
                        if (m == i) break;
                        (heap[m], heap[i]) = (heap[i], heap[m]); i = m;
                    }
                }
                return top;
            }
            var seen = new byte[W * H];
            while (heap.Count > 0)
            {
                int c = Pop();
                if (seen[c] == 1) continue;
                seen[c] = 1;
                int x = c % W, y = (c - x) / W;
                for (int oy = -1; oy <= 1; oy++) for (int ox = -1; ox <= 1; ox++)
                {
                    if (ox == 0 && oy == 0) continue;
                    int nx = x + ox, ny = y + oy;
                    if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                    int n = ny * W + nx;
                    if (open[n] == 0) continue;
                    if (ox != 0 && oy != 0 && (open[y * W + nx] == 0 || open[ny * W + x] == 0)) continue;
                    double nd = d[c] + (ox != 0 && oy != 0 ? SQ2 : 1);
                    if (nd < d[n]) { d[n] = nd; Push(n); }
                }
            }
            fields[tc] = d;
            return d;
        }
        public static double WalkDist(Vec from, Vec to) => Field(to)[(int)Math.Floor(from.Y) * W + (int)Math.Floor(from.X)];

        /// <summary>Next point to walk toward: follow the distance field downhill, then the farthest cell still in clear sight.</summary>
        public static Vec Steer(Vec pos, Vec to)
        {
            var f = Field(to);
            int c = (int)Math.Floor(pos.Y) * W + (int)Math.Floor(pos.X);
            if (double.IsInfinity(f[c]) || double.IsNaN(f[c])) return to;
            Vec best = to;
            for (int k = 0; k < 14; k++)
            {
                if (f[c] == 0) return to;
                int x = c % W, y = (c - x) / W;
                int nb = c;
                for (int oy = -1; oy <= 1; oy++) for (int ox = -1; ox <= 1; ox++)
                {
                    int nx = x + ox, ny = y + oy;
                    if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                    int n = ny * W + nx;
                    if (f[n] < f[nb]) nb = n;
                }
                if (nb == c) break;
                c = nb;
                var p = new Vec((c % W) + 0.5, Math.Floor((double)c / W) + 0.5);
                if (k == 0 || LosStatic(pos, p)) best = p; else break;
            }
            return f[c] == 0 && LosStatic(pos, to) ? to : best;
        }
    }
}
