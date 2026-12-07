// Round engine v2, ported line by line from packages/sim/src/v2/round.ts (the reference).
// Usage: var r = new RoundRunner(...); var it = r.Run();
//   while (it.MoveNext()) { if (it.Current is Decision d) r.Answer = "..."; else animate((RoundEvent)it.Current); }
//   r.Outcome holds the result. Same seed + same answers = same round as the TypeScript engine.
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClutchDeck.Sim
{
    public sealed class V2Params
    {
        public double Scale = 9, Skill = 54, Hold = 5.5, OffPos = 2, AwpLong = 3, Util = 2, UtilK = 0.06, FamK = 0.7, CtUtil = 2;
        public double Num = 1.2, Trade = 3, Duo = 1.5, PostPlant = 4, Flank = 3, ClutchK = 0.12, Surprise = 2;
        public double FormSd = 1.5, TSpeed = 4.4, CtSpeed = 5.2, TiltK = 0.8, BoostK = 1.5, Gs = 0.04, SiteK = 5;
        public static readonly V2Params Default = new V2Params();
    }

    public delegate string DecisionPolicy(Decision d, MatchState state, TeamSetup[] teams, Rng rng);

    public sealed class Group { public int[] Members; public Lane Lane; public NodeId From; public double Start, Pace; public string Kind; public Site Site; }

    public sealed class RoundRunner
    {
        public const double ROUND_TIME = 115, BOMB_TIME = 40, PLANT_TIME = 3.5;
        static readonly Dictionary<Weapon, double> W = new Dictionary<Weapon, double> { [Weapon.pistol] = 0, [Weapon.smg] = 2.5, [Weapon.rifle] = 5, [Weapon.awp] = 5.5 };

        public static Group[] TGroups(TCall call)
        {
            Group g(int[] m, Lane lane, double start, string kind, double pace = 1) =>
                new Group { Members = m, Lane = lane, From = MapData.Lanes[lane].Path[1], Start = start, Pace = pace, Kind = kind, Site = MapData.Lanes[lane].Site };
            switch (call)
            {
                case TCall.execA: return new[] { g(new[] { 0, 1 }, Lane.@long, 20, "exec"), g(new[] { 2, 4 }, Lane.@short, 22, "exec"), g(new[] { 3 }, Lane.tunnels, 26, "lurk", 0.8) };
                case TCall.execB: return new[] { g(new[] { 0, 1, 2, 4 }, Lane.tunnels, 20, "exec"), g(new[] { 3 }, Lane.connector, 24, "exec") };
                case TCall.splitA: return new[] { g(new[] { 0, 3 }, Lane.@long, 24, "exec"), g(new[] { 1, 2, 4 }, Lane.@short, 24, "exec") };
                case TCall.rushB: return new[] { g(new[] { 0, 1, 2, 3, 4 }, Lane.tunnels, 2, "exec", 1.3) };
                case TCall.@default: return new[] { g(new[] { 1, 3 }, Lane.@long, 18, "info"), g(new[] { 2 }, Lane.@short, 18, "info"), g(new[] { 4 }, Lane.connector, 18, "info"), g(new[] { 0 }, Lane.tunnels, 18, "info") };
                default: return new[] { g(new[] { 3 }, Lane.@long, 14, "fake"), g(new[] { 0, 1, 2, 4 }, Lane.tunnels, 40, "exec") };
            }
        }

        public static CtPos[] CtPositions(CtPos[] basePos, CtSetup setup)
        {
            var pos = (CtPos[])basePos.Clone();
            void swap(CtPos from, CtPos to) { int i = Array.IndexOf(pos, from); if (i >= 0) pos[i] = to; }
            if (setup == CtSetup.stackA) swap(CtPos.bEntrance, CtPos.aAnchor);
            if (setup == CtSetup.stackB) swap(CtPos.aLong, CtPos.bAnchor);
            return pos;
        }

        static Side Other(Side s) => s == Side.A ? Side.B : Side.A;
        static Pt Lerp(Pt a, Pt b, double k) => new Pt(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k);
        static string SiteName(Site s) => s == Site.A ? "A" : "B";

        // ---- context
        readonly MatchState state; readonly TeamSetup[] teams; readonly RoundPlan plan; readonly Rng rng;
        readonly bool[] interactive; readonly DecisionPolicy policy; readonly V2Params P;
        readonly Side C, T;
        readonly PlayerState[][] ps;
        readonly List<int>[] alive = { new List<int> { 0, 1, 2, 3, 4 }, new List<int> { 0, 1, 2, 3, 4 } };
        readonly NodeId[][] node = { Enumerable.Repeat(NodeId.tSpawn, 5).ToArray(), Enumerable.Repeat(NodeId.tSpawn, 5).ToArray() };
        readonly List<RoundEvent> buf = new List<RoundEvent>();
        readonly List<KillRecord> kills = new List<KillRecord>();
        readonly double fam;
        readonly int[] seen = new int[2];
        double tNow;
        CtPos[] cPos;
        readonly double[] avail = new double[5];
        readonly bool[] rotated = new bool[5];
        readonly bool[] decided = new bool[2];
        bool planted; double tPlant;
        List<Group> execGroups; Site tSite;

        /** Answer to the last yielded Decision; set it before the next MoveNext. */
        public string Answer;
        public RoundOutcome Outcome { get; private set; }
        string lastAsk;

        public RoundRunner(MatchState state, TeamSetup[] teams, RoundPlan plan, Rng rng, bool[] interactive, DecisionPolicy policy, V2Params p = null)
        {
            this.state = state; this.teams = teams; this.plan = plan; this.rng = rng; this.interactive = interactive; this.policy = policy; P = p ?? V2Params.Default;
            C = state.CtSide; T = Other(C);
            ps = state.Players;
            fam = Math.Min(3, state.Familiarity[(int)T].TryGetValue(plan.TCall, out var f) ? f : 0);
        }

        bool Alive(Side s, int i) => alive[(int)s].Contains(i);
        int AliveCount(Side s) => alive[(int)s].Count;
        void Emit(RoundEvent e) => buf.Add(e);
        IEnumerable<object> Flush()
        {
            var sorted = buf.OrderBy(e => e.T).ToList(); // stable sort, like the reference
            buf.Clear();
            foreach (var e in sorted) yield return e;
        }
        double Move(Side side, int idx, NodeId to, double t, double speed)
        {
            var r = MapData.Route(node[(int)side][idx], to);
            double t1 = t + MapData.RouteLen(r) / speed;
            if (r.Length > 1) Emit(new RoundEvent { T = t, Type = EvType.move, Team = side, Idx = idx, Path = r.Select(MapData.P).ToArray(), T1 = t1 });
            node[(int)side][idx] = to;
            return t1;
        }

        double R(Side side, int i) => teams[(int)side].BaseR[i] + state.Form[(int)side] - Math.Max(0, state.Tilt[(int)side]) * P.TiltK + (state.Boost[(int)side] > 0 ? P.BoostK : 0);
        double Gear(Side side, int i, PlayerState vs)
        {
            var p = ps[(int)side][i];
            double m = W[p.Weapon] + (p.Armor ? 0 : -2.5);
            if (p.Weapon == Weapon.pistol && vs.Armor) m -= 1;
            return m;
        }
        bool Duos(Side side, int i, List<int> group)
        {
            var me = teams[(int)side].Players[i];
            return group.Any(j => j != i && Alive(side, j) && teams[(int)side].Players[j].Team == me.Team);
        }
        double Clutch(Side side, int i)
        {
            if (AliveCount(side) != 1 || AliveCount(Other(side)) < 2) return 0;
            return (teams[(int)side].Players[i].CLUTCH - 70) * P.ClutchK + teams[(int)side].Mental;
        }

        sealed class FightOpt { public NodeId At; public double T0; public double TBonus, CBonus; public bool CHold, LongRange; public int? FirstT; }

        /** Sequential duels between two groups until one is wiped. Returns end time. */
        double Fight(IEnumerable<int> tg, IEnumerable<int> cg, FightOpt o)
        {
            double t = o.T0;
            Side? lastDeath = null; double lastT = -9;
            var tl = tg.Where(i => Alive(T, i)).ToList();
            var cl = cg.Where(i => Alive(C, i)).ToList();
            bool first = true;
            while (tl.Count > 0 && cl.Count > 0)
            {
                int ti = first && o.FirstT.HasValue && tl.Contains(o.FirstT.Value) ? o.FirstT.Value
                    : rng.PickWeighted(tl, tl.Select(i => i == 0 && tl.Count >= 3 ? 2.5 : 1.0).ToList());
                int ci = rng.PickWeighted(cl, cl.Select(_ => 1.0).ToList());
                double skill = R(T, ti) - R(C, ci);
                double rt = Gear(T, ti, ps[(int)C][ci]) + o.TBonus + Clutch(T, ti);
                double rc = Gear(C, ci, ps[(int)T][ti]) + o.CBonus + Clutch(C, ci);
                if (o.CHold)
                {
                    var pos = cPos[ci];
                    bool natural = MapData.NaturalPos[teams[(int)C].Players[ci].Role].Contains(pos);
                    rc += P.Hold + (teams[(int)C].Players[ci].GAMESENSE - 70) * P.Gs - (natural ? 0 : P.OffPos);
                    if (o.LongRange && ps[(int)C][ci].Weapon == Weapon.awp) rc += P.AwpLong;
                }
                rt += (tl.Count - cl.Count) * P.Num;
                if (lastDeath == T && t - lastT < 4) rt += P.Trade;
                if (lastDeath == C && t - lastT < 4) rc += P.Trade;
                if (Duos(T, ti, tl)) rt += P.Duo * 0.5;
                if (Duos(C, ci, cl)) rc += P.Duo * 0.5;
                t += 0.6 + rng.Next() * 2.4;
                bool trade = lastDeath != null && t - lastT < 4;
                bool tWins = rng.Next() < 1 / (1 + Math.Exp(-(skill / P.Skill + (rt - rc) / P.Scale)));
                Side ks = tWins ? T : C, vs = tWins ? C : T;
                int ki = tWins ? ti : ci, vi = tWins ? ci : ti;
                alive[(int)vs].Remove(vi);
                (vs == T ? tl : cl).Remove(vi);
                ps[(int)vs][vi].Alive = false; ps[(int)vs][vi].Deaths++; ps[(int)ks][ki].Kills++;
                kills.Add(new KillRecord { Killer = ks, Idx = ki, Weapon = ps[(int)ks][ki].Weapon });
                Emit(new RoundEvent { T = t, Type = EvType.kill, KillerTeam = ks, KillerIdx = ki, VictimTeam = vs, VictimIdx = vi, Weapon = ps[(int)ks][ki].Weapon, AtNode = o.At, At = MapData.P(o.At), Trade = trade && lastDeath == ks });
                lastDeath = vs; lastT = t; first = false;
            }
            tNow = Math.Max(tNow, t);
            return t;
        }
        bool Done() => AliveCount(T) == 0 || AliveCount(C) == 0;
        double UtilBonus(List<int> g)
        {
            var live = g.Where(i => Alive(T, i)).ToList();
            int u = live.Sum(i => ps[(int)T][i].Util);
            if (u < 2 || live.Count == 0) return 0;
            foreach (var i in live) ps[(int)T][i].Util = Math.Max(0, ps[(int)T][i].Util - 1);
            int best = live.Max(i => teams[(int)T].Players[i].UTILITY);
            return P.Util + (best - 70) * P.UtilK + fam * P.FamK;
        }
        void Util(UtilKind kind, NodeId n, double t, Side team, NodeId? toward = null)
        {
            var p = toward.HasValue ? Lerp(MapData.P(n), MapData.P(toward.Value), 0.35) : MapData.P(n);
            double x = p.X + (rng.Next() - 0.5) * 3;
            double y = p.Y + (rng.Next() - 0.5) * 3;
            Emit(new RoundEvent { T = t, Type = EvType.util, Kind = kind, At = new Pt(x, y), Team = team });
        }
        NodeId PosNode(int i) => MapData.CtPositions[cPos[i]].Node;
        List<int> Holders(Lane lane, double t) =>
            Enumerable.Range(0, 5).Where(i => Alive(C, i) && !rotated[i] && MapData.CtPositions[cPos[i]].Lanes.Contains(lane) && node[(int)C][i] == PosNode(i) && avail[i] <= t + 3).ToList();

        IEnumerable<object> Ask(Decision d)
        {
            foreach (var e in Flush()) yield return e;
            if (interactive[(int)d.Team])
            {
                Answer = null;
                yield return d;
                lastAsk = Answer != null && d.Options.Contains(Answer) ? Answer : d.Options[0];
            }
            else lastAsk = policy(d, state, teams, rng);
        }

        IEnumerable<object> RotateCheck(Site site, double t, int n, string text)
        {
            if (decided[(int)site] || Done()) yield break;
            decided[(int)site] = true;
            seen[(int)site] += n;
            foreach (var x in Ask(new Decision { Kind = DecisionKind.rotate, Team = C, T = t, Site = site, Seen = seen[(int)site], Prompt = text, Options = new[] { "rotate", "hold" } })) yield return x;
            if (lastAsk != "rotate") { Emit(new RoundEvent { T = t, Type = EvType.info, Text = "Les CT gardent leurs positions" }); yield break; }
            var sn = MapData.SiteNode(site);
            var away = Enumerable.Range(0, 5).Where(i => Alive(C, i) && MapData.CtPositions[cPos[i]].Site != SiteName(site) && node[(int)C][i] != sn).ToList();
            int otherAnchor = away.Where(i => MapData.CtPositions[cPos[i]].Lanes.Length == 0 && MapData.CtPositions[cPos[i]].Site != "mid").DefaultIfEmpty(-1).First();
            foreach (var i in away)
            {
                if (i == otherAnchor && away.Count > 1) continue;
                rotated[i] = true;
                avail[i] = Move(C, i, sn, t + 2, P.CtSpeed);
            }
            Emit(new RoundEvent { T = t, Type = EvType.info, Text = "Rotation CT vers " + SiteName(site) });
        }

        RoundOutcome Finish(Side winner, Reason reason, double t)
        {
            Emit(new RoundEvent { T = t, Type = EvType.end, Winner = winner, Reason = reason });
            return new RoundOutcome
            {
                Winner = winner, Reason = reason, Planted = planted, Site = execGroups.Count > 0 ? tSite : (Site?)null,
                Duration = Math.Min(ROUND_TIME + BOMB_TIME, t), Saved = new[] { alive[0].ToList(), alive[1].ToList() }, Kills = kills,
            };
        }
        RoundOutcome FinishIfDone(double t)
        {
            if (AliveCount(T) == 0) return planted ? null : Finish(C, Reason.elimination, t);
            if (AliveCount(C) == 0) return Finish(T, Reason.elimination, t);
            return null;
        }

        public IEnumerator<object> Run()
        {
            // ---- setup: CT take positions
            cPos = CtPositions(teams[(int)C].CtPos, plan.CtSetup);
            for (int i = 0; i < 5; i++) { node[(int)C][i] = NodeId.ctSpawn; double st = 0.5 + rng.Next(); avail[i] = Move(C, i, PosNode(i), st, P.CtSpeed); }

            // ---- T stage
            var groups = TGroups(plan.TCall);
            foreach (var g in groups) foreach (var i in g.Members) Move(T, i, g.From, 0.5 + rng.Next(), P.TSpeed);

            // ---- phase 1: aggressive CT info plays
            if (plan.CtSetup == CtSetup.aggressive)
            {
                var plays = new (CtPos pos, Lane[] lanes, NodeId at)[] { (CtPos.aLong, new[] { Lane.@long }, NodeId.longDoors), (CtPos.mid, new[] { Lane.@short, Lane.connector }, NodeId.tMid) };
                foreach (var (pos, lanes, at) in plays)
                {
                    int i = Array.IndexOf(cPos, pos);
                    if (i < 0 || !Alive(C, i)) continue;
                    var tg = groups.Where(g => lanes.Contains(g.Lane)).SelectMany(g => g.Members).Where(j => Alive(T, j)).ToList();
                    double t0 = 9 + rng.Next() * 4;
                    Move(C, i, at, avail[i], P.CtSpeed);
                    if (tg.Count > 0 && rng.Next() < 0.75)
                    {
                        bool rushing = plan.TCall == TCall.rushB;
                        Fight(new[] { tg[0] }, new[] { i }, new FightOpt { At = at, T0 = t0 + 2, CBonus = rushing ? -P.Surprise : P.Surprise });
                        if (Alive(C, i)) { seen[(int)MapData.Lanes[lanes[0]].Site] += tg.Count; Emit(new RoundEvent { T = t0 + 3, Type = EvType.info, Text = $"Info : {tg.Count} T vus vers {MapData.Label(at)}" }); }
                    }
                    if (Alive(C, i)) avail[i] = Move(C, i, PosNode(i), t0 + 4, P.CtSpeed);
                    if (Done()) break;
                }
            }

            // ---- phase 2: default spread and site decision
            execGroups = groups.Where(g => g.Kind == "exec").ToList();
            var lurkers = groups.Where(g => g.Kind == "lurk" || g.Kind == "fake").ToList();
            if (plan.TCall == TCall.@default && !Done())
            {
                var cs = new int[2];
                foreach (var g in groups)
                {
                    var contact = MapData.Lanes[g.Lane].Contact;
                    double ta = g.Start + MapData.RouteLen(MapData.Route(g.From, contact)) / P.TSpeed + rng.Next() * 6;
                    var h = Holders(g.Lane, ta);
                    cs[(int)g.Site] += h.Count;
                    if (h.Count > 0 && rng.Next() < 0.5)
                    {
                        foreach (var i in g.Members) Move(T, i, contact, g.Start, P.TSpeed);
                        Fight(g.Members.Take(1), h.Take(1), new FightOpt { At = contact, T0 = ta, CHold = true, LongRange = MapData.CtPositions[cPos[h[0]]].LongRange });
                        if (Done()) break;
                    }
                }
                if (!Done())
                {
                    const double tDec = 48;
                    foreach (var x in Ask(new Decision { Kind = DecisionKind.site, Team = T, T = tDec, Prompt = $"Default : CT repérés {cs[0]} à A, {cs[1]} à B. Quel site attaquer ?", Options = new[] { "A", "B" } })) yield return x;
                    var site = lastAsk == "B" ? Site.B : Site.A;
                    Lane[] lanesOf(Site s) => s == Site.A ? new[] { Lane.@long, Lane.@short } : new[] { Lane.tunnels, Lane.connector };
                    execGroups = new List<Group>();
                    foreach (var g in groups)
                    {
                        var live0 = g.Members.Where(i => Alive(T, i)).ToArray();
                        if (live0.Length == 0) continue;
                        var lane = lanesOf(site).Contains(g.Lane) ? g.Lane : lanesOf(site)[g.Lane == Lane.connector || g.Lane == Lane.@short ? 1 : 0];
                        execGroups.Add(new Group { Members = live0, Lane = lane, From = g.From, Start = tDec + 3, Pace = 1, Kind = "exec", Site = site });
                    }
                }
            }
            tSite = execGroups.Count > 0 ? execGroups[0].Site : Site.A;

            // ---- phase 3: fake noise
            foreach (var g in lurkers.Where(x => x.Kind == "fake"))
            {
                if (Done()) break;
                var n = MapData.Lanes[g.Lane].Contact;
                var sn0 = MapData.SiteNode(g.Site);
                Util(UtilKind.smoke, n, 22, T, sn0); Util(UtilKind.flash, n, 23, T); Util(UtilKind.molly, n, 24, T, sn0);
                foreach (var i in g.Members) Move(T, i, MapData.Lanes[g.Lane].Path[2], 15, P.TSpeed);
                foreach (var x in RotateCheck(g.Site, 25, 3, $"Grenades et bruit sur {MapData.Label(n)} : plusieurs T entendus. Rotation vers {SiteName(g.Site)} ?")) yield return x;
            }

            // ---- phase 4: lane contacts in time order
            var arrivals = new List<(Group g, double t, List<int> live)>();
            var contacts = execGroups.Concat(lurkers.Where(x => x.Kind == "lurk"))
                .Select(g => (g, t: g.Start + MapData.RouteLen(MapData.Route(g.From, MapData.Lanes[g.Lane].Contact)) / (P.TSpeed * g.Pace)))
                .OrderBy(x => x.t).ToList();
            var flankers = new List<int>();
            foreach (var (g, t) in contacts)
            {
                if (Done()) break;
                var live = g.Members.Where(i => Alive(T, i)).ToList();
                if (live.Count == 0) continue;
                var contact = MapData.Lanes[g.Lane].Contact;
                foreach (var i in live) Move(T, i, contact, g.Start, P.TSpeed * g.Pace);
                var h = Holders(g.Lane, t);
                if (g.Kind == "lurk")
                {
                    if (h.Count == 0) { flankers = live; Emit(new RoundEvent { T = t, Type = EvType.info, Text = $"Le lurker passe {MapData.Label(contact)} sans contact" }); continue; }
                    double endL = Fight(live, h.Take(1), new FightOpt { At = contact, T0 = t + 1, CHold = true });
                    if (AliveCount(C) > 0 && live.Any(i => Alive(T, i))) flankers = live.Where(i => Alive(T, i)).ToList();
                    var ls = MapData.Lanes[g.Lane].Site;
                    if (endL != 0 && !Done()) foreach (var x in RotateCheck(ls, endL, 1, $"Contact du lurker à {MapData.Label(contact)}. Rotation vers {SiteName(ls)} ?")) yield return x;
                    continue;
                }
                double tb = 0;
                var gsn = MapData.SiteNode(g.Site);
                if (g.Kind == "exec")
                {
                    tb = UtilBonus(live);
                    if (tb > 0) { Util(UtilKind.smoke, contact, t - 2, T, gsn); Util(UtilKind.flash, contact, t - 0.5, T, gsn); }
                }
                double end = t;
                if (h.Count > 0)
                {
                    if (h.Any(i => ps[(int)C][i].Util > 0) && rng.Next() < 0.6) Util(UtilKind.molly, contact, t - 1, C, NodeId.tSpawn);
                    double ctu = h.Any(i => ps[(int)C][i].Util > 0) ? P.CtUtil : 0;
                    end = Fight(live, h, new FightOpt { At = contact, T0 = t, TBonus = tb, CBonus = ctu, CHold = true, LongRange = h.Any(i => MapData.CtPositions[cPos[i]].LongRange), FirstT = live[0] });
                }
                if (Done()) break;
                var surv = live.Where(i => Alive(T, i)).ToList();
                if (h.Count > 0 || g.Site != tSite || surv.Count >= 2)
                    foreach (var x in RotateCheck(g.Site, end, live.Count, $"Contact {MapData.Label(contact)} : {live.Count} T {(h.Count > 0 ? "engagés" : "passent")}. Rotation vers {SiteName(g.Site)} ?")) yield return x;
                if (surv.Count == 0) continue;
                double siteT = end + MapData.RouteLen(MapData.Route(contact, gsn)) / P.TSpeed;
                foreach (var i in surv) Move(T, i, gsn, end + 0.5, P.TSpeed);
                arrivals.Add((g, siteT, surv));
            }

            {
                var r = FinishIfDone(tNow + 0.5);
                if (r != null) { foreach (var x in Flush()) yield return x; Outcome = r; yield break; }
            }

            // ---- phase 5: site take
            var site5 = tSite; var sn = MapData.SiteNode(site5);
            var liveSite = arrivals.SelectMany(a => a.live).Where(i => Alive(T, i)).ToList();
            if (liveSite.Count == 0)
            {
                var rest = alive[(int)T].ToList();
                double t0 = Math.Max(tNow + 6, 70);
                if (rest.Count == 1 && AliveCount(C) >= 3)
                {
                    foreach (var x in Ask(new Decision { Kind = DecisionKind.save, Team = T, T = t0 - 2, Prompt = $"1 contre {AliveCount(C)} sans la bombe posée. Sauver l'arme ?", Options = new[] { "save", "play" } })) yield return x;
                    if (lastAsk == "save") { Emit(new RoundEvent { T = t0, Type = EvType.info, Text = "Le dernier T sauve son arme" }); Outcome = Finish(C, Reason.temps, ROUND_TIME); foreach (var x in Flush()) yield return x; yield break; }
                }
                var target = node[(int)T][rest[0]];
                foreach (var i in alive[(int)C].ToList()) Move(C, i, target, t0 - 4, P.CtSpeed);
                Fight(rest, alive[(int)C].ToList(), new FightOpt { At = target, T0 = t0, TBonus = P.Flank });
                var r = FinishIfDone(tNow + 0.5) ?? Finish(C, Reason.temps, ROUND_TIME);
                foreach (var x in Flush()) yield return x; Outcome = r; yield break;
            }
            double ts = arrivals.Max(a => a.t);
            if (ts > ROUND_TIME - PLANT_TIME) { Outcome = Finish(C, Reason.temps, ROUND_TIME); foreach (var x in Flush()) yield return x; yield break; }
            var defenders = alive[(int)C].Where(i => (node[(int)C][i] == sn && avail[i] <= ts + 1) || (MapData.CtPositions[cPos[i]].Site == SiteName(site5) && !rotated[i])).ToList();
            foreach (var i in defenders) if (node[(int)C][i] != sn) avail[i] = Move(C, i, sn, ts - 3, P.CtSpeed);
            if (defenders.Count > 0)
            {
                double tb = UtilBonus(liveSite);
                if (tb > 0) { Util(UtilKind.smoke, sn, ts - 2, T, NodeId.ctSpawn); Util(UtilKind.flash, sn, ts - 1, T); }
                Fight(liveSite, defenders, new FightOpt { At = sn, T0 = ts, TBonus = tb, CBonus = P.SiteK, CHold = true });
            }
            else Emit(new RoundEvent { T = ts, Type = EvType.info, Text = $"Site {SiteName(site5)} pris sans combat" });
            {
                var r = FinishIfDone(tNow + 0.5);
                if (r != null) { foreach (var x in Flush()) yield return x; Outcome = r; yield break; }
            }
            if (liveSite.All(i => !Alive(T, i)))
            {
                var rest = alive[(int)T].ToList();
                double t0 = tNow + 6;
                if (rest.Count == 1 && AliveCount(C) >= 3)
                {
                    foreach (var x in Ask(new Decision { Kind = DecisionKind.save, Team = T, T = t0 - 2, Prompt = $"1 contre {AliveCount(C)}, site perdu. Sauver l'arme ?", Options = new[] { "save", "play" } })) yield return x;
                    if (lastAsk == "save") { Outcome = Finish(C, Reason.temps, ROUND_TIME); foreach (var x in Flush()) yield return x; yield break; }
                }
                Fight(rest, alive[(int)C].ToList(), new FightOpt { At = sn, T0 = t0, TBonus = P.Flank });
                var r = FinishIfDone(tNow + 0.5) ?? Finish(C, Reason.temps, ROUND_TIME);
                foreach (var x in Flush()) yield return x; Outcome = r; yield break;
            }

            // ---- phase 6: plant and retake
            tPlant = tNow + PLANT_TIME;
            planted = true;
            var box = MapData.Sites[site5].Plant;
            double px = box[0] + box[2] / 2 + (rng.Next() - 0.5) * 6;
            double py = box[1] + box[3] / 2 + (rng.Next() - 0.5) * 4;
            Emit(new RoundEvent { T = tPlant, Type = EvType.plant, Site = site5, At = new Pt(px, py) });
            var retakers = alive[(int)C].ToList();
            double arrive = 0;
            foreach (var i in retakers)
            {
                if (node[(int)C][i] == sn) arrive = Math.Max(arrive, avail[i]);
                else arrive = Math.Max(arrive, Move(C, i, sn, Math.Max(tPlant, Math.Min(avail[i], tPlant)) + 0.5, P.CtSpeed));
            }
            int tAlive = AliveCount(T);
            if (retakers.Count + 2 <= tAlive || (retakers.Count == 1 && tAlive >= 3))
            {
                foreach (var x in Ask(new Decision { Kind = DecisionKind.save, Team = C, T = tPlant + 1, Prompt = $"Bombe posée à {SiteName(site5)}, {retakers.Count} contre {tAlive}. Sauver les armes ?", Options = new[] { "save", "play" } })) yield return x;
                if (lastAsk == "save")
                {
                    Emit(new RoundEvent { T = tPlant + 2, Type = EvType.info, Text = "Les CT sauvent leurs armes" });
                    Outcome = Finish(T, Reason.bombe, tPlant + BOMB_TIME);
                    foreach (var x in Flush()) yield return x;
                    yield break;
                }
            }
            double tRetake = Math.Max(arrive, tPlant + 4);
            if (tRetake >= tPlant + BOMB_TIME - 5) { Outcome = Finish(T, Reason.bombe, tPlant + BOMB_TIME); foreach (var x in Flush()) yield return x; yield break; }
            if (retakers.Any(i => ps[(int)C][i].Util > 0)) { Util(UtilKind.smoke, sn, tRetake - 1.5, C, NodeId.tSpawn); Util(UtilKind.flash, sn, tRetake - 0.5, C); }
            var all = alive[(int)T].ToList();
            double flankBonus = flankers.Any(i => Alive(T, i)) ? 1 : 0;
            Fight(all, retakers, new FightOpt { At = sn, T0 = tRetake, TBonus = P.PostPlant + flankBonus * P.Flank * 0.5 });
            if (AliveCount(T) > 0) { Outcome = Finish(T, Reason.elimination, tNow + 0.5); foreach (var x in Flush()) yield return x; yield break; }
            bool kit = alive[(int)C].Any(i => ps[(int)C][i].Kit);
            double defuseEnd = tNow + 1 + (kit ? 5 : 10);
            if (defuseEnd <= tPlant + BOMB_TIME)
            {
                Emit(new RoundEvent { T = defuseEnd, Type = EvType.defuse });
                Outcome = Finish(C, Reason.defuse, defuseEnd);
                foreach (var x in Flush()) yield return x;
                yield break;
            }
            Emit(new RoundEvent { T = tNow + 1, Type = EvType.info, Text = "Pas le temps de désamorcer" });
            Outcome = Finish(T, Reason.bombe, tPlant + BOMB_TIME);
            foreach (var x in Flush()) yield return x;
        }
    }
}
