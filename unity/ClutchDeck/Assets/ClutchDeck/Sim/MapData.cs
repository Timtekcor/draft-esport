// Citadelle v2, ported from packages/sim/src/v2/map.ts. Coordinates in a 0..100 square, north = CT spawn.
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClutchDeck.Sim
{
    public enum NodeId { tSpawn, tOutside, longDoors, aLong, aSite, tMid, mid, @short, connector, upperTun, tunnels, bEntrance, bSite, ctSpawn, aRamp, bBack }
    public enum Lane { @long, @short, connector, tunnels }
    public enum CtPos { aAnchor, aLong, mid, bAnchor, bEntrance }
    public enum Site { A, B }

    public struct Pt { public double X, Y; public Pt(double x, double y) { X = x; Y = y; } }

    public sealed class LaneInfo { public NodeId[] Path; public Site Site; public NodeId Contact; }
    public sealed class CtPosInfo { public NodeId Node; public string Label; public Lane[] Lanes; public string Site; public bool LongRange; }
    public sealed class SiteInfo { public double[] Rect, Plant; public double[][] Boxes; }

    public static class MapData
    {
        public static readonly Dictionary<NodeId, (Pt p, string label)> Nodes = new Dictionary<NodeId, (Pt, string)>
        {
            [NodeId.tSpawn] = (new Pt(50, 91), "Spawn T"), [NodeId.tOutside] = (new Pt(24, 82), "Extérieur long"),
            [NodeId.longDoors] = (new Pt(14, 64), "Portes long"), [NodeId.aLong] = (new Pt(14, 40), "Long A"),
            [NodeId.aSite] = (new Pt(26, 20), "Site A"), [NodeId.aRamp] = (new Pt(36, 30), "Rampe A"),
            [NodeId.tMid] = (new Pt(50, 72), "Haut mid"), [NodeId.mid] = (new Pt(50, 52), "Mid"),
            [NodeId.@short] = (new Pt(38, 40), "Court A"), [NodeId.connector] = (new Pt(62, 38), "Connecteur"),
            [NodeId.upperTun] = (new Pt(78, 80), "Tunnels haut"), [NodeId.tunnels] = (new Pt(86, 60), "Tunnels"),
            [NodeId.bEntrance] = (new Pt(80, 42), "Entrée B"), [NodeId.bSite] = (new Pt(76, 22), "Site B"),
            [NodeId.bBack] = (new Pt(88, 14), "Fond B"), [NodeId.ctSpawn] = (new Pt(52, 9), "Spawn CT"),
        };

        public static readonly (NodeId[] path, double w)[] Corridors =
        {
            (new[] { NodeId.tSpawn, NodeId.tOutside, NodeId.longDoors, NodeId.aLong, NodeId.aSite }, 9),
            (new[] { NodeId.tSpawn, NodeId.tMid, NodeId.mid, NodeId.@short, NodeId.aRamp, NodeId.aSite }, 8),
            (new[] { NodeId.mid, NodeId.connector, NodeId.bSite }, 6),
            (new[] { NodeId.tSpawn, NodeId.upperTun, NodeId.tunnels, NodeId.bEntrance, NodeId.bSite }, 8),
            (new[] { NodeId.aSite, NodeId.ctSpawn, NodeId.bSite }, 9),
            (new[] { NodeId.ctSpawn, NodeId.mid }, 6),
            (new[] { NodeId.bSite, NodeId.bBack }, 7),
        };

        public static readonly Dictionary<Site, SiteInfo> Sites = new Dictionary<Site, SiteInfo>
        {
            [Site.A] = new SiteInfo { Rect = new double[] { 12, 10, 26, 18 }, Plant = new double[] { 20, 14, 12, 10 }, Boxes = new[] { new double[] { 16, 12, 4, 4 }, new double[] { 29, 21, 4, 3 }, new double[] { 22, 24, 3, 3 } } },
            [Site.B] = new SiteInfo { Rect = new double[] { 66, 10, 26, 20 }, Plant = new double[] { 70, 14, 12, 10 }, Boxes = new[] { new double[] { 72, 16, 4, 4 }, new double[] { 84, 22, 3, 4 }, new double[] { 68, 26, 4, 3 } } },
        };

        public static readonly Dictionary<Lane, LaneInfo> Lanes = new Dictionary<Lane, LaneInfo>
        {
            [Lane.@long] = new LaneInfo { Path = new[] { NodeId.tSpawn, NodeId.tOutside, NodeId.longDoors, NodeId.aLong, NodeId.aSite }, Site = Site.A, Contact = NodeId.aLong },
            [Lane.@short] = new LaneInfo { Path = new[] { NodeId.tSpawn, NodeId.tMid, NodeId.mid, NodeId.@short, NodeId.aSite }, Site = Site.A, Contact = NodeId.@short },
            [Lane.connector] = new LaneInfo { Path = new[] { NodeId.tSpawn, NodeId.tMid, NodeId.mid, NodeId.connector, NodeId.bSite }, Site = Site.B, Contact = NodeId.connector },
            [Lane.tunnels] = new LaneInfo { Path = new[] { NodeId.tSpawn, NodeId.upperTun, NodeId.tunnels, NodeId.bEntrance, NodeId.bSite }, Site = Site.B, Contact = NodeId.bEntrance },
        };

        public static readonly Dictionary<CtPos, CtPosInfo> CtPositions = new Dictionary<CtPos, CtPosInfo>
        {
            [CtPos.aAnchor] = new CtPosInfo { Node = NodeId.aSite, Label = "Ancre A", Lanes = new Lane[0], Site = "A", LongRange = false },
            [CtPos.aLong] = new CtPosInfo { Node = NodeId.aLong, Label = "Long A", Lanes = new[] { Lane.@long }, Site = "A", LongRange = true },
            [CtPos.mid] = new CtPosInfo { Node = NodeId.mid, Label = "Mid", Lanes = new[] { Lane.@short, Lane.connector }, Site = "mid", LongRange = true },
            [CtPos.bAnchor] = new CtPosInfo { Node = NodeId.bSite, Label = "Ancre B", Lanes = new Lane[0], Site = "B", LongRange = false },
            [CtPos.bEntrance] = new CtPosInfo { Node = NodeId.bEntrance, Label = "Entrée B", Lanes = new[] { Lane.tunnels }, Site = "B", LongRange = false },
        };
        public static readonly CtPos[] CtOrder = { CtPos.aLong, CtPos.aAnchor, CtPos.mid, CtPos.bEntrance, CtPos.bAnchor };

        /** Natural CT positions per role: playing elsewhere costs a small hold malus. */
        public static readonly Dictionary<Role, CtPos[]> NaturalPos = new Dictionary<Role, CtPos[]>
        {
            [Role.Entry] = new[] { CtPos.aLong, CtPos.bEntrance },
            [Role.AWPer] = new[] { CtPos.aLong, CtPos.mid },
            [Role.Support] = new[] { CtPos.aAnchor, CtPos.bAnchor },
            [Role.Lurker] = new[] { CtPos.mid, CtPos.bEntrance },
            [Role.IGL] = new[] { CtPos.aAnchor, CtPos.bAnchor, CtPos.mid },
        };
        public static readonly CtPos[] DefaultCtPos = { CtPos.bEntrance, CtPos.aLong, CtPos.bAnchor, CtPos.mid, CtPos.aAnchor };

        public static Pt P(NodeId n) => Nodes[n].p;
        public static string Label(NodeId n) => Nodes[n].label;
        public static double Dist(Pt a, Pt b) { double dx = a.X - b.X, dy = a.Y - b.Y; return Math.Sqrt(dx * dx + dy * dy); }
        public static NodeId SiteNode(Site s) => s == Site.A ? NodeId.aSite : NodeId.bSite;

        static readonly Dictionary<NodeId, List<(NodeId to, double d)>> Adj = BuildAdj();
        static Dictionary<NodeId, List<(NodeId, double)>> BuildAdj()
        {
            var adj = new Dictionary<NodeId, List<(NodeId, double)>>();
            foreach (var c in Corridors)
                for (int i = 1; i < c.path.Length; i++)
                {
                    NodeId a = c.path[i - 1], b = c.path[i];
                    double d = Dist(P(a), P(b));
                    if (!adj.ContainsKey(a)) adj[a] = new List<(NodeId, double)>();
                    if (!adj.ContainsKey(b)) adj[b] = new List<(NodeId, double)>();
                    adj[a].Add((b, d)); adj[b].Add((a, d));
                }
            return adj;
        }
        static readonly Dictionary<(NodeId, NodeId), NodeId[]> RouteCache = new Dictionary<(NodeId, NodeId), NodeId[]>();

        /** Shortest walkable route (same algorithm and tie-breaking as the TypeScript reference). */
        public static NodeId[] Route(NodeId from, NodeId to)
        {
            lock (RouteCache)
            {
                if (RouteCache.TryGetValue((from, to), out var hit)) return hit;
                var best = new Dictionary<NodeId, double> { [from] = 0 };
                var prev = new Dictionary<NodeId, NodeId>();
                var open = new List<NodeId> { from };
                while (open.Count > 0)
                {
                    open = open.OrderBy(x => best[x]).ToList(); // stable, like Array.prototype.sort
                    var u = open[0]; open.RemoveAt(0);
                    if (u == to) break;
                    if (!Adj.TryGetValue(u, out var edges)) continue;
                    foreach (var (n, d) in edges)
                    {
                        double nd = best[u] + d;
                        if (nd < (best.TryGetValue(n, out var b) ? b : double.PositiveInfinity)) { best[n] = nd; prev[n] = u; open.Add(n); }
                    }
                }
                var outp = new List<NodeId> { to };
                while (outp[0] != from) { if (!prev.TryGetValue(outp[0], out var p)) break; outp.Insert(0, p); }
                var r = outp.ToArray();
                RouteCache[(from, to)] = r;
                return r;
            }
        }
        public static double RouteLen(NodeId[] r)
        {
            double a = 0;
            for (int i = 1; i < r.Length; i++) a += Dist(P(r[i - 1]), P(r[i]));
            return a;
        }
    }
}
