// Round engine v3: continuous movement on the Citadelle grid at 8 ticks per second. Port of packages/sim/src/v3/sim.ts.
// Keep in exact parity with the TypeScript reference (tools/parity-dump-v3.ts + unity/sim-tests parity3).
using System;
using System.Collections;
using System.Collections.Generic;

namespace ClutchDeck.Sim.V3
{
    public sealed class P3
    {
        public double Dt = 0.125, BaseReact = 0.2, ReflexK = 0.004, UnawareK = 0.3, MovingK = 0.04, HoldK = 0, FlashBlind = 2.2;
        public double TtkRifle = 0.3, TtkAwp = 0.12, TtkSmg = 0.4, TtkPistol = 0.32;
        public double AimK = 0.012, SkillK = 0.031, Noise = 0.35, ArmorPistol = 1.3, ArmorSmg = 1.15;
        public double SmokeR = 3.6, SmokeT = 18, MollyR = 3, MollyT = 7, FlashR = 22, ClutchK = 0.006, TiltK = 0.012, BoostK = 0.03, TradeK = 0.12;
        public double Ttk(Weapon w) => w == Weapon.rifle ? TtkRifle : w == Weapon.awp ? TtkAwp : w == Weapon.smg ? TtkSmg : TtkPistol;
        public static readonly P3 Default = new P3();
    }

    public sealed class RoundInput3
    {
        public Team3[] Teams = new Team3[2]; public Side CtSide; public string TStrat, CtSetup;
        public Loadout[][] Loadout = new Loadout[2][]; public double[] Form = new double[2], Tilt = new double[2], Boost = new double[2];
        public Rng Rng; public bool[] Interactive = new bool[2]; public Func<Decision3, Rng, string> Policy; public P3 P;
    }

    /// <summary>Plays one round. Iterate Run(): items are Ev3 or Decision3; after a Decision3 set Answer before MoveNext. Outcome is set at the end.</summary>
    public sealed class Round3
    {
        public const double ROUND_TIME = 115, BOMB_TIME = 40, PLANT_TIME = 3.2;
        static double Speed(Weapon w) => w == Weapon.pistol ? 240.0 / 40 : w == Weapon.smg ? 235.0 / 40 : w == Weapon.rifle ? 215.0 / 40 : 200.0 / 40;
        static double Range(Weapon w) => w == Weapon.pistol ? 34 : w == Weapon.smg ? 40 : w == Weapon.rifle ? 58 : 90;
        /// <summary>JavaScript Math.round(x * 100) / 100 (ties toward +infinity).</summary>
        public static double R2(double x) { double v = x * 100, f = Math.Floor(v); return (v - f >= 0.5 ? f + 1 : f) / 100; }
        static double JsRound(double v) { double f = Math.Floor(v); return v - f >= 0.5 ? f + 1 : f; }
        static Side Other(Side s) => s == Side.A ? Side.B : Side.A;
        static Vec Norm(double x, double y) { double l = Math.Sqrt(x * x + y * y); return l > 1e-9 ? new Vec(x / l, y / l) : new Vec(0, 1); }
        /// <summary>Stable sort like Array.prototype.sort with a numeric comparator.</summary>
        static void StableSort<T>(List<T> xs, Func<T, T, double> cmp)
        {
            for (int i = 1; i < xs.Count; i++) { var x = xs[i]; int j = i - 1; while (j >= 0 && cmp(xs[j], x) > 0) { xs[j + 1] = xs[j]; j--; } xs[j + 1] = x; }
        }

        sealed class Agent
        {
            public Side Team; public int Idx; public PlayerCard Card; public Vec Pos, Face; public bool Alive = true; public Loadout Lo;
            public List<Step> Plan; public int StepI; public bool Walking, Moving; public Agent Target; public double ReadyAt, FlashedUntil;
            public Vec? AlertAt; public double AlertUntil, LastFight = -9; public bool Bomb; public string ActKind; public double ActUntil; public string Mode = "script"; public double LastKill = -99;
        }
        sealed class UtilRec { public Util Kind; public Vec At; public double Land, End; public Side Team; }

        readonly RoundInput3 inp; readonly P3 P; readonly Rng rng; readonly Side C, T;
        public string Answer; public Outcome3 Outcome;
        public Round3(RoundInput3 input) { inp = input; P = input.P ?? P3.Default; rng = input.Rng; C = input.CtSide; T = Other(C); }

        public IEnumerator<object> Run()
        {
            TStrat strat = Array.Find(Data.TStrats, s => s.Id == inp.TStrat) ?? Data.TStrats[0];
            CtSetupDef setup = Array.Find(Data.CtSetups, s => s.Id == inp.CtSetup) ?? Data.CtSetups[0];
            var outq = new List<Ev3>();
            void Emit(Ev3 e) => outq.Add(e);
            var kills = new List<KillRec>();
            var utils = new List<UtilRec>();
            var sig = new[] { new Dictionary<string, double> { ["start"] = 0 }, new Dictionary<string, double> { ["start"] = 0 } };
            if (strat.Exec.HasValue) sig[(int)T]["exec"] = strat.Exec.Value;
            if (strat.Id == "fakeAtoB") sig[(int)T]["fake"] = 24;
            Site site = strat.Site;
            double now = 0, tPlant = 0; bool planted = false; Vec? bombPos = null, bombDropped = null;
            bool decA = false, decB = false, decCall = false, decSaveT = false, decSaveC = false;
            var spotted = new[] { new Dictionary<int, double>(), new Dictionary<int, double>() };
            Site? rotTo = null;

            // ---- agents
            var teams = inp.Teams;
            var ctPos = (string[])teams[(int)C].CtPos.Clone();
            Agent Mk(Side team, int i, List<Step> plan, Vec pos) => new Agent
            {
                Team = team, Idx = i, Card = teams[(int)team].Players[i], Pos = new Vec(pos.X + (i - 2) * 1.2, pos.Y), Face = new Vec(0, team == C ? 1 : -1),
                Lo = inp.Loadout[(int)team][i], Plan = plan,
            };
            var tAg = new List<Agent>();
            for (int i = 0; i < 5; i++) { var pl = new List<Step>(); foreach (var s in strat.Plans[i]) pl.Add(s.Copy()); tAg.Add(Mk(T, i, pl, Data.S["tSpawn"])); }
            tAg[2].Bomb = true;
            List<Step> CtPlan(int i)
            {
                string pid = ctPos[i];
                setup.Moves.TryGetValue(pid, out var mv);
                Vec baseSpot = mv != null ? mv.Spot : Data.CtPos[pid].Spot, baseFace = mv != null ? mv.Face : Data.CtPos[pid].Face;
                setup.Push.TryGetValue(pid, out var push);
                var steps = new List<Step>();
                if (push != null)
                {
                    steps.Add(Step.Go(push.To));
                    if (push.Util.HasValue) steps.Add(Step.Throw(Util.flash, push.Util.Value, "start", 0));
                    steps.Add(Step.Hold(baseFace, null, 0, push.Until));
                }
                steps.Add(Step.Go(baseSpot));
                steps.Add(Step.Hold(baseFace, "never"));
                return steps;
            }
            var cAg = new List<Agent>();
            for (int i = 0; i < 5; i++) cAg.Add(Mk(C, i, CtPlan(i), Data.S["ctSpawn"]));
            string SiteOfCt(int i) { string pid = ctPos[i]; return setup.Moves.TryGetValue(pid, out var m) ? m.SiteOf : Data.CtPos[pid].SiteOf; }
            var all = new List<Agent>(); all.AddRange(T == Side.A ? tAg : cAg); all.AddRange(T == Side.A ? cAg : tAg);
            List<Agent> TeamOf(Side s) => s == T ? tAg : cAg;
            List<Agent> AliveOf(Side s) { var r = new List<Agent>(); foreach (var a in TeamOf(s)) if (a.Alive) r.Add(a); return r; }

            // ---- ratings
            double R(Agent a)
            {
                int ti = (int)a.Team;
                double r = teams[ti].BaseR[a.Idx] + inp.Form[ti] - Math.Max(0, inp.Tilt[ti]) * P.TiltK * 60 + (inp.Boost[ti] > 0 ? P.BoostK * 50 : 0);
                if (AliveOf(a.Team).Count == 1 && AliveOf(Other(a.Team)).Count >= 2) r += (a.Card.CLUTCH - 70) * P.ClutchK * 20 + teams[ti].Mental;
                return r;
            }

            // ---- vision
            bool SmokeBlocks(Vec a, Vec b) { foreach (var u in utils) if (u.Kind == Util.smoke && u.Land <= now && u.End > now && Geo.SegBlockedBy(a, b, u.At, P.SmokeR)) return true; return false; }
            bool Sees(Agent a, Agent b)
            {
                double d = Geo.Dist(a.Pos, b.Pos);
                if (d > Range(a.Lo.Weapon)) return false;
                return Geo.LosStatic(a.Pos, b.Pos) && !SmokeBlocks(a.Pos, b.Pos);
            }
            double Facing(Agent a, Vec p) { var v = Norm(p.X - a.Pos.X, p.Y - a.Pos.Y); return v.X * a.Face.X + v.Y * a.Face.Y; }
            double ReactTime(Agent a, Agent e)
            {
                double r = P.BaseReact + (85 - a.Card.REFLEX) * P.ReflexK;
                bool aware = Facing(a, e.Pos) > 0.5 || (a.AlertUntil > now && a.AlertAt.HasValue && Geo.Dist(a.AlertAt.Value, e.Pos) < 8) || now - a.LastFight < 2;
                if (!aware) r += P.UnawareK;
                if (a.Moving) r += P.MovingK; else if (aware) r -= P.HoldK;
                if (now - a.LastFight < 3 && a.AlertAt.HasValue && Geo.Dist(a.AlertAt.Value, e.Pos) < 6) r -= P.TradeK;
                r *= Math.Exp(-(R(a) - 75) * P.SkillK * 0.5);
                return Math.Max(0.08, r);
            }
            double KillTime(Agent a, Agent e)
            {
                var w = a.Lo.Weapon;
                double k = P.Ttk(w);
                if (e.Lo.Armor) k *= w == Weapon.pistol ? P.ArmorPistol : w == Weapon.smg ? P.ArmorSmg : 1;
                k *= 1 + (78 - a.Card.AIM) * P.AimK;
                double d = Geo.Dist(a.Pos, e.Pos);
                k *= 1 + d * (w == Weapon.awp ? 0 : w == Weapon.rifle ? 0.002 : w == Weapon.smg ? 0.006 : 0.009);
                k *= Math.Exp(-(R(a) - 75) * P.SkillK);
                k *= Math.Exp(rng.Gauss(0, P.Noise * (w == Weapon.pistol ? 1.9 : w == Weapon.smg ? 1.3 : 1)));
                return k;
            }
            void Frame()
            {
                var p = new double[all.Count * 5]; int j = 0;
                foreach (var a in all) { p[j++] = R2(a.Pos.X); p[j++] = R2(a.Pos.Y); p[j++] = R2(a.Face.X); p[j++] = R2(a.Face.Y); p[j++] = a.Alive ? 1 : 0; }
                Emit(new Ev3 { T = R2(now), Type = EvType.frame, Frame = p });
            }

            // ---- actions
            var pendingFlashes = new List<UtilRec>();
            void ThrowUtil(Agent a, Util kind, Vec at)
            {
                int have = kind == Util.smoke ? a.Lo.Smoke : kind == Util.flash ? a.Lo.Flash : a.Lo.Molly;
                if (have <= 0) return;
                if (kind == Util.smoke) a.Lo.Smoke--; else if (kind == Util.flash) a.Lo.Flash--; else a.Lo.Molly--;
                double flight = 0.7 + Geo.Dist(a.Pos, at) * 0.025;
                double land = now + flight + (kind == Util.smoke ? 0.8 : 0);
                var u = new UtilRec { Kind = kind, At = at, Land = land, End = land + (kind == Util.smoke ? P.SmokeT : kind == Util.molly ? P.MollyT : 0.1), Team = a.Team };
                utils.Add(u);
                if (kind == Util.flash) pendingFlashes.Add(u);
                Emit(new Ev3 { T = R2(now), Type = EvType.util, Util = kind, From = new Vec(R2(a.Pos.X), R2(a.Pos.Y)), At = at, Land = R2(land), Team = a.Team, By = a.Idx });
            }
            void PopFlashes()
            {
                for (int i = pendingFlashes.Count - 1; i >= 0; i--)
                {
                    var u = pendingFlashes[i];
                    if (u.Land > now) continue;
                    pendingFlashes.RemoveAt(i);
                    foreach (var a in all)
                    {
                        if (!a.Alive || a.Team == u.Team) continue;
                        double d = Geo.Dist(a.Pos, u.At);
                        if (d > P.FlashR || !Geo.LosStatic(a.Pos, u.At) || SmokeBlocks(a.Pos, u.At)) continue;
                        double f = Facing(a, u.At);
                        double dur = P.FlashBlind * (f > 0.3 ? 1 : 0.35) * (1 - d / (P.FlashR * 1.6));
                        if (dur > 0.3) a.FlashedUntil = Math.Max(a.FlashedUntil, now + dur);
                    }
                }
            }
            bool InMolly(Vec p, Side team) { foreach (var u in utils) if (u.Kind == Util.molly && u.Team != team && u.Land <= now && u.End > now && Geo.Dist(p, u.At) < P.MollyR) return true; return false; }
            double SigTime(Side s, string name, double delay) => name == null ? 0 : sig[(int)s].TryGetValue(name, out var v) ? v + delay : double.PositiveInfinity;

            bool MoveToward(Agent a, Vec to, bool walk)
            {
                var target = Geo.Steer(a.Pos, to);
                double vx = target.X - a.Pos.X, vy = target.Y - a.Pos.Y;
                double d = Math.Sqrt(vx * vx + vy * vy);
                double step = Speed(a.Lo.Weapon) * (walk ? 0.52 : 1) * P.Dt;
                a.Moving = true; a.Walking = walk;
                if (d < 1e-6) return true;
                a.Face = Norm(vx, vy);
                if (d <= step) { a.Pos = new Vec(target.X, target.Y); return Geo.Dist(a.Pos, to) < 0.6; }
                double nx = a.Pos.X + (vx / d) * step, ny = a.Pos.Y + (vy / d) * step;
                if (InMolly(new Vec(nx, ny), a.Team) && !InMolly(a.Pos, a.Team)) { a.Moving = false; return false; }
                a.Pos = new Vec(nx, ny);
                return Geo.Dist(a.Pos, to) < 0.6;
            }
            void RunScript(Agent a)
            {
                a.Moving = false;
                for (int guard = 0; guard < 4 && a.StepI < a.Plan.Count; guard++)
                {
                    var s = a.Plan[a.StepI];
                    if (s.K == StepKind.Go) { if (MoveToward(a, s.P, s.Walk)) a.StepI++; return; }
                    if (s.K == StepKind.Hold)
                    {
                        a.Face = Norm(s.P.X - a.Pos.X, s.P.Y - a.Pos.Y);
                        double until = Math.Min(s.Until ?? double.PositiveInfinity, s.Sig == null && s.Until.HasValue ? double.PositiveInfinity : SigTime(a.Team, s.Sig, s.Delay));
                        if (now >= until) { a.StepI++; continue; }
                        for (int j = a.StepI + 1; j < a.Plan.Count && a.Plan[j].K == StepKind.Throw;)
                        {
                            var th = a.Plan[j];
                            if (now >= SigTime(a.Team, th.Sig, th.Delay)) { ThrowUtil(a, th.U, th.P); a.Plan.RemoveAt(j); } else j++;
                        }
                        return;
                    }
                    if (s.K == StepKind.Throw)
                    {
                        if (now < SigTime(a.Team, s.Sig, s.Delay)) return;
                        ThrowUtil(a, s.U, s.P); a.StepI++; continue;
                    }
                    // plant
                    var pr = site == Site.A ? Data.PlantA : Data.PlantB;
                    if (a.Bomb && pr.Contains(a.Pos)) { a.ActKind = "plant"; a.ActUntil = now + PLANT_TIME; a.StepI++; }
                    else if (a.Bomb) a.Plan.Insert(a.StepI, Step.Go(Data.S[site == Site.A ? "plantA" : "plantB"]));
                    else a.StepI++;
                    return;
                }
            }

            // ---- team brains
            void SetPlan(Agent a, List<Step> plan, string mode) { a.Plan = plan; a.StepI = 0; a.Mode = mode; }
            var ppA = new (Vec, Vec)[] { (new Vec(16, 29), Data.S["aCT"]), (new Vec(37.5, 31), Data.S["aCT"]), (new Vec(17, 14), Data.S["aCT"]), (new Vec(33, 26), Data.S["plantA"]), (new Vec(14, 36), Data.S["longTop"]) };
            var ppB = new (Vec, Vec)[] { (new Vec(88, 12), Data.S["bCT"]), (new Vec(85, 33), Data.S["bCT"]), (new Vec(70, 30), Data.S["connT"]), (new Vec(80, 26), Data.S["bCT"]), (new Vec(85, 42), Data.S["bDoorsT"]) };
            void ToPostPlant() { var al = AliveOf(T); for (int k = 0; k < al.Count; k++) { var (spot, face) = (site == Site.A ? ppA : ppB)[k % 5]; SetPlan(al[k], new List<Step> { Step.Go(spot), Step.Hold(face, "never") }, "postplant"); } }
            void ToRetake()
            {
                var g = Data.S[site == Site.A ? "aGather" : "bGather"];
                foreach (var a in AliveOf(C)) SetPlan(a, new List<Step> { Step.Go(g), Step.Hold(Data.S[site == Site.A ? "plantA" : "plantB"], "retake"), Step.Go(bombPos.Value) }, "retake");
            }
            void Rotate(Site s)
            {
                rotTo = s; string ss = s == Site.A ? "A" : "B";
                foreach (var a in AliveOf(C))
                {
                    string pid = ctPos[a.Idx];
                    if (SiteOfCt(a.Idx) == ss) continue;
                    int anchors = 0; foreach (var b in AliveOf(C)) if (SiteOfCt(b.Idx) != ss && SiteOfCt(b.Idx) != "mid") anchors++;
                    if (SiteOfCt(a.Idx) != "mid" && anchors == 1) continue;
                    var to = s == Site.A ? Data.CtPos[pid].RotateA : Data.CtPos[pid].RotateB;
                    SetPlan(a, new List<Step> { Step.Go(to), Step.Hold(Data.S[s == Site.A ? "plantA" : "plantB"], "never") }, "rotate");
                }
            }
            Outcome3 End(Side winner, Reason3 reason, double t)
            {
                Frame();
                Emit(new Ev3 { T = R2(t), Type = EvType.end, Winner = winner, Reason = reason });
                var o = new Outcome3 { Winner = winner, Reason = reason, Planted = planted, Site = planted ? site : (Site?)null, Duration = R2(t), AliveA = new List<int>(), AliveB = new List<int>(), Kills = kills };
                foreach (var a in TeamOf(Side.A)) if (a.Alive) o.AliveA.Add(a.Idx);
                foreach (var a in TeamOf(Side.B)) if (a.Alive) o.AliveB.Add(a.Idx);
                return o;
            }
            string Zone(string area, bool sight)
            {
                if (sight) return area == "Long A" || area == "Fosse" || area == "Site A" || area == "Rampe A" || area == "Court A" ? "A" : area == "Tunnels" || area == "Portes B" || area == "Site B" || area == "Connecteur" ? "B" : null;
                return area == "Long A" || area == "Fosse" || area == "Rampe A" || area == "Court A" ? "A" : area == "Tunnels" || area == "Portes B" || area == "Connecteur" ? "B" : null;
            }

            Emit(new Ev3 { T = 0, Type = EvType.call, Team = T, Text = strat.Label, Tag = "strat" });
            Emit(new Ev3 { T = 0, Type = EvType.call, Team = C, Text = setup.Label, Tag = "setup" });
            double nextFrame = 0;
            Outcome3 outcome = null;

            while (outcome == null)
            {
                now = R2(now + P.Dt);
                PopFlashes();

                foreach (var a in all)
                {
                    if (!a.Alive) continue;
                    if (a.ActKind != null)
                    {
                        a.Moving = false;
                        if (now >= a.ActUntil)
                        {
                            if (a.ActKind == "plant")
                            {
                                planted = true; tPlant = now; bombPos = new Vec(a.Pos.X, a.Pos.Y); a.Bomb = false;
                                Emit(new Ev3 { T = R2(now), Type = EvType.plant, Site = site, At = new Vec(R2(a.Pos.X), R2(a.Pos.Y)), By = a.Idx });
                                ToPostPlant(); ToRetake(); sig[(int)C]["retake"] = now + 4;
                            }
                            else
                            {
                                Emit(new Ev3 { T = R2(now), Type = EvType.defuse, By = a.Idx, Kit = a.Lo.Kit });
                                outcome = End(C, Reason3.defuse, now);
                            }
                            a.ActKind = null;
                        }
                        continue;
                    }
                    bool closing = a.Target != null && a.Team == T && (a.Lo.Weapon == Weapon.pistol || a.Lo.Weapon == Weapon.smg) && Geo.Dist(a.Pos, a.Target.Pos) > 18;
                    if (a.Target != null && !closing) { a.Moving = false; continue; }
                    if (InMolly(a.Pos, a.Team))
                    {
                        var back = a.Team == C ? (SiteOfCt(a.Idx) == "B" ? Data.S["bCT"] : Data.S["aCT"]) : Data.S["tSpawn"];
                        MoveToward(a, back, false); continue;
                    }
                    RunScript(a);
                }
                if (outcome != null) break;

                // bomb carrier and dropped bomb
                bool carried = false; foreach (var a in tAg) if (a.Alive && a.Bomb) carried = true;
                if (!planted && !carried && AliveOf(T).Count > 0)
                {
                    if (!bombDropped.HasValue)
                    {
                        Agent dead = tAg.Find(x => x.Bomb);
                        bombDropped = dead != null ? new Vec(dead.Pos.X, dead.Pos.Y) : (Vec?)null;
                        if (dead != null) dead.Bomb = false;
                    }
                    if (bombDropped.HasValue)
                    {
                        var bd = bombDropped.Value;
                        var al = AliveOf(T); StableSort(al, (x, y) => Geo.Dist(x.Pos, bd) - Geo.Dist(y.Pos, bd));
                        var picker = al[0];
                        if (Geo.Dist(picker.Pos, bd) < 1) { picker.Bomb = true; bombDropped = null; SetPlan(picker, new List<Step> { Step.Go(Data.S[site == Site.A ? "plantA" : "plantB"]), Step.Plant() }, "carrier"); }
                        else if (picker.Mode != "fetch") SetPlan(picker, new List<Step> { Step.Go(bd) }, "fetch");
                    }
                }
                // late round
                if (!planted && now > ROUND_TIME - 22 && !sig[(int)T].ContainsKey("late"))
                {
                    sig[(int)T]["late"] = now;
                    foreach (var a in AliveOf(T))
                        SetPlan(a, a.Bomb ? new List<Step> { Step.Go(Data.S[site == Site.A ? "plantA" : "plantB"]), Step.Plant() } : new List<Step> { Step.Go(Data.S[site == Site.A ? "plantA2" : "plantB2"]), Step.Hold(Data.S[site == Site.A ? "aCT" : "bCT"], "never") }, "late");
                    Emit(new Ev3 { T = R2(now), Type = EvType.call, Team = T, Text = $"Fin de round : tout le monde sur {(site == Site.A ? "A" : "B")}", Tag = "late" });
                }
                // CT defuse when no T can contest
                if (planted && outcome == null)
                {
                    foreach (var a in AliveOf(C))
                    {
                        if (a.ActKind != null || !bombPos.HasValue || Geo.Dist(a.Pos, bombPos.Value) > 1.2) continue;
                        bool contested = false; foreach (var t in AliveOf(T)) if (Sees(t, a)) { contested = true; break; }
                        if (!contested)
                        {
                            a.ActKind = "defuse"; a.ActUntil = now + (a.Lo.Kit ? 5 : 10);
                            Emit(new Ev3 { T = R2(now), Type = EvType.call, Team = C, Text = "Désamorçage en cours", Tag = "defusing" });
                            foreach (var t in AliveOf(T)) if (t.Mode != "contest" && t.Mode != "save") SetPlan(t, new List<Step> { Step.Go(bombPos.Value), Step.Hold(bombPos.Value, "never") }, "contest");
                        }
                    }
                    foreach (var a in AliveOf(C))
                    {
                        if (a.ActKind != "defuse") continue;
                        bool seen = false; foreach (var t in AliveOf(T)) if (Sees(t, a)) { seen = true; break; }
                        if (seen && a.Target != null) a.ActKind = null;
                    }
                }

                // vision, information, targets
                foreach (var a in all)
                {
                    if (!a.Alive) continue;
                    if (a.Target != null && (!a.Target.Alive || !Sees(a, a.Target))) a.Target = null;
                    if (a.Target != null) continue;
                    var vis = new List<Agent>(); foreach (var e in all) if (e.Alive && e.Team != a.Team && Sees(a, e)) vis.Add(e);
                    if (vis.Count == 0) continue;
                    StableSort(vis, (x, y) => Geo.Dist(a.Pos, x.Pos) - Geo.Dist(a.Pos, y.Pos));
                    var en = vis[0];
                    a.Target = en;
                    a.ReadyAt = Math.Max(now, a.FlashedUntil) + ReactTime(a, en) + KillTime(a, en);
                    a.LastFight = now;
                    if (a.Team == C)
                    {
                        string area = Geo.AreaOf(en.Pos);
                        string z = Zone(area, true);
                        if (z != null) spotted[z == "A" ? 0 : 1][en.Idx] = now;
                        Emit(new Ev3 { T = R2(now), Type = EvType.spot, Team = en.Team, Idx = en.Idx, Area = area });
                    }
                }
                // hearing
                foreach (var t in AliveOf(T))
                {
                    if (!t.Moving || t.Walking) continue;
                    string z = Zone(Geo.AreaOf(t.Pos), false);
                    if (z == null) continue;
                    bool near = false; foreach (var c in AliveOf(C)) if (Geo.Dist(c.Pos, t.Pos) < 24) { near = true; break; }
                    if (near) spotted[z == "A" ? 0 : 1][t.Idx] = now;
                }
                // utility noise
                for (int ui = 0; ui < utils.Count; ui++)
                {
                    var u = utils[ui];
                    if (u.Team == T && u.Land <= now && u.Land > now - P.Dt)
                    {
                        int z = u.At.X < 45 ? 0 : u.At.X > 55 ? 1 : -1;
                        if (z >= 0) spotted[z][10 + ui] = now;
                    }
                }

                // shots
                var ready = new List<Agent>(); foreach (var a in all) if (a.Alive && a.Target != null && a.ReadyAt <= now) ready.Add(a);
                StableSort(ready, (x, y) => { double d = x.ReadyAt - y.ReadyAt; if (d != 0) return d; if (x.Team != y.Team) return x.Team < y.Team ? -1 : 1; return x.Idx - y.Idx; });
                foreach (var a in ready)
                {
                    var v = a.Target;
                    if (!a.Alive || !v.Alive) continue;
                    v.Alive = false; v.Target = null; v.ActKind = null;
                    bool trade = now - v.LastKill < 4;
                    a.LastKill = now;
                    kills.Add(new KillRec { Killer = a.Team, Idx = a.Idx, Weapon = a.Lo.Weapon });
                    Emit(new Ev3 { T = R2(a.ReadyAt), Type = EvType.kill, KillerTeam = a.Team, KillerIdx = a.Idx, VictimTeam = v.Team, VictimIdx = v.Idx, Weapon = a.Lo.Weapon, At = new Vec(R2(v.Pos.X), R2(v.Pos.Y)), From = new Vec(R2(a.Pos.X), R2(a.Pos.Y)), Trade = trade, Flashed = v.FlashedUntil > now, Through = Geo.AreaOf(v.Pos) });
                    a.Target = null;
                    foreach (var o in all) if (o.Alive && o.Team != a.Team && Geo.Dist(o.Pos, a.Pos) < 45) { o.AlertAt = new Vec(a.Pos.X, a.Pos.Y); o.AlertUntil = now + 3; o.LastFight = now; }
                }

                // round end
                if (outcome == null)
                {
                    int nT = AliveOf(T).Count, nC = AliveOf(C).Count;
                    if (nT == 0 && !planted) outcome = End(C, Reason3.elimination, now);
                    else if (nC == 0) outcome = End(T, Reason3.elimination, now);
                    else if (nT == 0 && planted)
                    {
                        bool defusing = false; foreach (var a in AliveOf(C)) if (a.ActKind == "defuse") defusing = true;
                        if (!defusing)
                        {
                            var bp = bombPos.Value;
                            var al = AliveOf(C); StableSort(al, (x, y) => Geo.Dist(x.Pos, bp) - Geo.Dist(y.Pos, bp));
                            var c = al[0];
                            if (c.Mode != "defuser") SetPlan(c, new List<Step> { Step.Go(bp), Step.Hold(bp, "never") }, "defuser");
                        }
                    }
                    if (outcome == null && planted && now >= tPlant + BOMB_TIME) outcome = End(T, Reason3.bombe, tPlant + BOMB_TIME);
                    if (outcome == null && !planted && now >= ROUND_TIME) outcome = End(C, Reason3.temps, ROUND_TIME);
                }
                if (outcome != null) break;

                if (now >= nextFrame) { Frame(); nextFrame = now + 0.25; }

                // ---- decisions
                if (strat.CallAt.HasValue && !decCall && now >= strat.CallAt.Value)
                {
                    decCall = true;
                    int sA = 0, sB = 0;
                    foreach (var c in AliveOf(C)) { if (c.Mode != "script") continue; var so = SiteOfCt(c.Idx); if (so == "A") sA++; else if (so == "B") sB++; }
                    var d = new Decision3 { Kind = DecisionKind3.site, Team = T, T = R2(now), Prompt = $"Default : {sA} CT repérés côté A, {sB} côté B. Quel site attaquer ?", Options = new[] { "A", "B" }, SeenA = sA, SeenB = sB };
                    foreach (var e in outq) yield return e; outq.Clear();
                    string ans;
                    if (inp.Interactive[(int)d.Team]) { Answer = null; yield return d; ans = Array.IndexOf(d.Options, Answer) >= 0 ? Answer : d.Options[0]; }
                    else ans = inp.Policy(d, rng);
                    site = ans == "A" ? Site.A : Site.B;
                    sig[(int)T]["exec"] = R2(now + 6);
                    Emit(new Ev3 { T = R2(now), Type = EvType.call, Team = T, Text = $"L'IGL appelle {ans}", Tag = "call" });
                    var ord = AliveOf(T);
                    for (int k = 0; k < ord.Count; k++)
                    {
                        var a = ord[k]; var plan = new List<Step>();
                        if (site == Site.A)
                        {
                            if (Geo.Dist(a.Pos, Data.S["longDoorsT"]) < Geo.Dist(a.Pos, Data.S["midDoorsT"]))
                            {
                                plan.Add(Step.Go(Data.S["longDoorsT"])); plan.Add(Step.Hold(Data.S["longTop"], "exec", k * 0.8));
                                if (a.Lo.Flash != 0) plan.Add(Step.Throw(Util.flash, new Vec(17, 24), "exec", k * 0.8 - 0.3));
                                plan.Add(Step.Go(Data.S["longTop"])); plan.Add(Step.Go(Data.S[k % 2 != 0 ? "plantA" : "plantA2"]));
                            }
                            else
                            {
                                if (a.Lo.Smoke != 0 && k == 1) plan.Add(Step.Throw(Util.smoke, new Vec(50, 27), "exec", -6));
                                plan.Add(Step.Go(Data.S["midDoorsT"])); plan.Add(Step.Go(Data.S["shortT"])); plan.Add(Step.Hold(Data.S["rampBottom"], "exec", k * 0.8));
                                if (a.Lo.Smoke != 0) plan.Add(Step.Throw(Util.smoke, new Vec(40, 13), "exec", -1));
                                plan.Add(Step.Go(Data.S["rampBottom"])); plan.Add(Step.Go(Data.S[k % 2 != 0 ? "plantA" : "plantA2"]));
                            }
                        }
                        else
                        {
                            if (Geo.Dist(a.Pos, Data.S["bDoorsT"]) < 30 || a.Pos.X > 55)
                            {
                                plan.Add(Step.Go(Data.S["bDoorsT"])); plan.Add(Step.Hold(Data.S["bDoorsClose"], "exec", k * 0.8));
                                if (a.Lo.Flash != 0) plan.Add(Step.Throw(Util.flash, new Vec(85, 30), "exec", k * 0.8 - 0.3));
                                plan.Add(Step.Go(Data.S[k % 2 != 0 ? "plantB" : "plantB2"]));
                            }
                            else
                            {
                                plan.Add(Step.Go(Data.S["midDoorsT"])); plan.Add(Step.Go(Data.S["connT"])); plan.Add(Step.Hold(Data.S["bConnHold"], "exec", k * 0.8));
                                if (a.Lo.Smoke != 0) plan.Add(Step.Throw(Util.smoke, new Vec(66, 12), "exec", -1));
                                plan.Add(Step.Go(Data.S[k % 2 != 0 ? "plantB" : "plantB2"]));
                            }
                        }
                        if (a.Bomb) plan.Add(Step.Plant());
                        SetPlan(a, plan, "exec");
                    }
                }
                if (!planted && !rotTo.HasValue)
                {
                    for (int zi = 0; zi < 2; zi++)
                    {
                        if (zi == 0 ? decA : decB) continue;
                        int recent = 0; foreach (var tv in spotted[zi].Values) if (now - tv < 6) recent++;
                        if (recent >= 2)
                        {
                            if (zi == 0) decA = true; else decB = true;
                            string zn = zi == 0 ? "A" : "B";
                            var d = new Decision3 { Kind = DecisionKind3.rotate, Team = C, T = R2(now), Site = zi == 0 ? Site.A : Site.B, Seen = recent, Prompt = $"{recent} contacts côté {zn} (vus, entendus ou grenades). Faire tourner vers {zn} ?", Options = new[] { "rotate", "hold" } };
                            foreach (var e in outq) yield return e; outq.Clear();
                            string ans;
                            if (inp.Interactive[(int)d.Team]) { Answer = null; yield return d; ans = Array.IndexOf(d.Options, Answer) >= 0 ? Answer : d.Options[0]; }
                            else ans = inp.Policy(d, rng);
                            if (ans == "rotate") { Rotate(d.Site); Emit(new Ev3 { T = R2(now), Type = EvType.call, Team = C, Text = $"Rotation vers {zn}", Tag = "rotate" }); }
                            else Emit(new Ev3 { T = R2(now), Type = EvType.call, Team = C, Text = "On tient les positions", Tag = "hold" });
                            break;
                        }
                    }
                }
                if (planted && !decSaveC)
                {
                    int nc = AliveOf(C).Count, nt = AliveOf(T).Count;
                    double left = tPlant + BOMB_TIME - now;
                    bool anyKit = false; foreach (var a in AliveOf(C)) if (a.Lo.Kit) anyKit = true;
                    if ((nc + 2 <= nt) || (nc == 1 && nt >= 3) || (left < 12 && !anyKit && nt >= 1 && nc <= nt))
                    {
                        decSaveC = true;
                        var d = new Decision3 { Kind = DecisionKind3.save, Team = C, T = R2(now), Prompt = $"Bombe posée, {nc} contre {nt}, {Math.Max(0, JsRound(left))} s restantes. Sauver les armes ?", Options = new[] { "save", "play" } };
                        foreach (var e in outq) yield return e; outq.Clear();
                        string ans;
                        if (inp.Interactive[(int)d.Team]) { Answer = null; yield return d; ans = Array.IndexOf(d.Options, Answer) >= 0 ? Answer : d.Options[0]; }
                        else ans = inp.Policy(d, rng);
                        if (ans == "save")
                        {
                            foreach (var c in AliveOf(C)) SetPlan(c, new List<Step> { Step.Go(Data.S["ctSpawn"]), Step.Hold(Data.S["ctSpawn"], "never") }, "save");
                            Emit(new Ev3 { T = R2(now), Type = EvType.call, Team = C, Text = "Les CT sauvent leurs armes", Tag = "save" });
                        }
                    }
                }
                if (!planted && !decSaveT && AliveOf(T).Count == 1 && AliveOf(C).Count >= 3 && now > 40)
                {
                    decSaveT = true;
                    var d = new Decision3 { Kind = DecisionKind3.save, Team = T, T = R2(now), Prompt = $"1 contre {AliveOf(C).Count} sans la bombe posée. Sauver l'arme ?", Options = new[] { "save", "play" } };
                    foreach (var e in outq) yield return e; outq.Clear();
                    string ans;
                    if (inp.Interactive[(int)d.Team]) { Answer = null; yield return d; ans = Array.IndexOf(d.Options, Answer) >= 0 ? Answer : d.Options[0]; }
                    else ans = inp.Policy(d, rng);
                    if (ans == "save")
                    {
                        var last = AliveOf(T)[0];
                        SetPlan(last, new List<Step> { Step.Go(Data.S["tSpawn"]), Step.Hold(Data.S["tSpawn"], "never") }, "save");
                        sig[(int)T]["late"] = now;
                        Emit(new Ev3 { T = R2(now), Type = EvType.call, Team = T, Text = "Le dernier T sauve son arme", Tag = "save" });
                    }
                }
                foreach (var e in outq) yield return e; outq.Clear();
            }
            foreach (var e in outq) yield return e; outq.Clear();
            Outcome = outcome;
        }
    }
}
