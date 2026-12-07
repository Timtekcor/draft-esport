// Match layer v2, ported from packages/sim/src/v2/match.ts: MR12 + OT MR3, CS2 economy, buys, tilt, timeouts, AI.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ClutchDeck.Sim
{
    public enum AiLevel { smart, random }

    public sealed class Tendencies { public int TRounds, CtRounds; public double AShare, StackA, StackB; public List<TCall> LastCalls; }

    public static class Match
    {
        public const int Start = 800, OtStart = 12500, Cap = 16000, WinElim = 3250, WinBomb = 3500, PlantBonus = 800;
        public const int LossBase = 1400, LossStep = 500, LossMax = 3400, FullBuy = 3900, ForceBuy = 2000;
        public const int RifleT = 2700, RifleCT = 3000, Awp = 4750, Smg = 1250, Armor = 1000, Kevlar = 650, KitPrice = 400, UtilPrice = 300;
        static readonly Dictionary<Weapon, int> KillReward = new Dictionary<Weapon, int> { [Weapon.pistol] = 300, [Weapon.smg] = 600, [Weapon.rifle] = 300, [Weapon.awp] = 100 };

        static Side Other(Side s) => s == Side.A ? Side.B : Side.A;
        static PlayerState Fresh(int money) => new PlayerState { Money = money };

        /** Team ratings from the cards, staff and chemistry (same formula as buildTeam in packages/sim). */
        public static TeamSetup MakeSetup(string name, PlayerCard[] players, StaffCard[] staff = null, CtPos[] ctPos = null, double tendencyA = 0.5)
        {
            staff = staff ?? new StaffCard[0];
            var ev = Club.Evaluate(players, Club.Roles, staff);
            double coach = staff.Where(s => s.Type == StaffType.Coach).Sum(s => s.Bonus);
            double analyst = staff.Where(s => s.Type == StaffType.Analyste).Sum(s => s.Bonus);
            double mental = staff.Where(s => s.Type == StaffType.Mental).Sum(s => s.Bonus);
            var igl = players.OrderByDescending(p => p.LEADERSHIP + (p.Role == Role.IGL ? 50 : 0)).First();
            var sup = players.OrderByDescending(p => p.UTILITY).First();
            double teamBonus = (igl.LEADERSHIP - 70) * GameData.LeadK + (sup.UTILITY - 70) * GameData.UtilK + coach * 0.6 + analyst * 0.5;
            var baseR = ev.Slots.Select(s => s.SlotOvr + GameData.ChemEffect[s.Chem] + teamBonus).ToArray();
            return new TeamSetup { Name = name, Players = players, BaseR = baseR, CtPos = (CtPos[])(ctPos ?? MapData.DefaultCtPos).Clone(), Mental = mental, TeamChem = ev.TeamChem, Rating = ev.AvgSlotOvr, TendencyA = tendencyA };
        }

        public static MatchState NewMatch(uint seed, V2Params p = null)
        {
            p = p ?? V2Params.Default;
            var rng = new Rng(seed ^ 0x5eedu);
            var s = new MatchState { Seed = seed };
            s.CtSide = rng.Next() < 0.5 ? Side.A : Side.B;
            for (int k = 0; k < 2; k++) s.Players[k] = Enumerable.Range(0, 5).Select(_ => Fresh(Start)).ToArray();
            s.Form[0] = rng.Gauss(0, p.FormSd); s.Form[1] = rng.Gauss(0, p.FormSd);
            return s;
        }

        public static bool IsPistolRound(MatchState s) => s.Round == 1 || s.Round == 13;
        public static int TeamMoney(MatchState s, Side side) => s.Players[(int)side].Sum(p => p.Money);
        public static int LossBonus(int streak) => Math.Min(LossMax, LossBase + LossStep * Math.Max(0, streak - 1));

        public static BuyCall RecommendBuy(MatchState s, Side side)
        {
            if (IsPistolRound(s)) return BuyCall.full;
            var ps = s.Players[(int)side];
            double avg = TeamMoney(s, side) / 5.0;
            int armed = ps.Count(p => p.SavedWeapon == Weapon.rifle || p.SavedWeapon == Weapon.awp);
            if (avg >= FullBuy || (avg >= FullBuy - 1200 && armed >= 2)) return BuyCall.full;
            double next = avg + LossBonus(s.LossStreak[(int)side] + 1);
            bool matchPoint = Math.Max(s.Score[0], s.Score[1]) >= 12 + 3 * s.Overtime;
            if (avg >= ForceBuy && (next < FullBuy || matchPoint || s.LossStreak[(int)side] >= 4)) return BuyCall.force;
            return BuyCall.eco;
        }

        public static void ApplyBuy(MatchState s, Side side, BuyCall call)
        {
            bool ct = s.CtSide == side;
            var ps = s.Players[(int)side];
            foreach (var p in ps) { p.Alive = true; p.Kit = false; p.Util = 0; }
            if (IsPistolRound(s))
            {
                for (int i = 0; i < 5; i++)
                {
                    var p = ps[i];
                    p.Weapon = Weapon.pistol; p.Armor = i % 2 == 0 || !ct; p.Money -= p.Armor ? Kevlar : 0; p.Util = p.Armor ? 0 : 2; p.Money -= p.Util * 100; p.SavedWeapon = null;
                }
                return;
            }
            for (int i = 0; i < 5; i++)
            {
                var p = ps[i];
                var saved = p.SavedWeapon;
                p.SavedWeapon = null;
                if (call == BuyCall.eco) { p.Weapon = saved ?? Weapon.pistol; p.Armor = false; continue; }
                bool wantAwp = i == 1 && call == BuyCall.full;
                int gunCost = saved.HasValue ? 0 : wantAwp ? Awp : call == BuyCall.full ? (ct ? RifleCT : RifleT) : Smg;
                int cost = gunCost + (call == BuyCall.full ? Armor : Kevlar);
                bool kit = ct && call == BuyCall.full && (i == 2 || i == 4);
                if (kit) cost += KitPrice;
                int util = call == BuyCall.full ? 3 : 1;
                cost += util * UtilPrice;
                if (p.Money < cost)
                {
                    var donor = ps.Where(d => d != p).OrderByDescending(d => d.Money).First();
                    int need = cost - p.Money;
                    if (donor.Money - need >= (call == BuyCall.full ? FullBuy - 400 : 0)) { donor.Money -= need; p.Money += need; }
                }
                if (p.Money >= cost)
                {
                    p.Money -= cost;
                    p.Weapon = saved ?? (wantAwp ? Weapon.awp : call == BuyCall.full ? Weapon.rifle : Weapon.smg);
                    p.Armor = true; p.Kit = kit; p.Util = util;
                }
                else if (p.Money >= Kevlar) { p.Money -= Kevlar; p.Weapon = saved ?? Weapon.pistol; p.Armor = true; }
                else { p.Weapon = saved ?? Weapon.pistol; p.Armor = false; }
            }
        }

        public static void ApplyOutcome(MatchState s, RoundPlan plan, RoundOutcome o)
        {
            Side C = s.CtSide, T = Other(C), W = o.Winner, L = Other(W);
            foreach (var k in o.Kills) s.Players[(int)k.Killer][k.Idx].Money += KillReward[k.Weapon];
            int winMoney = o.Reason == Reason.bombe || o.Reason == Reason.defuse ? WinBomb : WinElim;
            foreach (var p in s.Players[(int)W]) p.Money += winMoney;
            int lb = LossBonus(s.LossStreak[(int)L] + 1);
            for (int i = 0; i < 5; i++)
            {
                bool tSavedOnTime = L == T && o.Reason == Reason.temps && o.Saved[(int)T].Contains(i);
                s.Players[(int)L][i].Money += tSavedOnTime ? 0 : lb + (L == T && o.Planted ? PlantBonus : 0);
            }
            s.LossStreak[(int)L] = Math.Min(5, s.LossStreak[(int)L] + 1);
            s.LossStreak[(int)W] = Math.Max(0, s.LossStreak[(int)W] - 1);
            for (int side = 0; side < 2; side++)
            {
                for (int i = 0; i < 5; i++)
                {
                    var p = s.Players[side][i];
                    p.Money = Math.Min(Cap, p.Money);
                    p.SavedWeapon = o.Saved[side].Contains(i) && (p.Weapon == Weapon.rifle || p.Weapon == Weapon.awp || p.Weapon == Weapon.smg) ? p.Weapon : (Weapon?)null;
                }
                if (s.Boost[side] > 0) s.Boost[side]--;
            }
            s.Tilt[(int)W] = Math.Max(0, s.Tilt[(int)W] - 1);
            s.Tilt[(int)L] = s.LossStreak[(int)L] >= 3 ? Math.Min(3, s.Tilt[(int)L] + 1) : s.Tilt[(int)L];
            s.Score[(int)W]++;
            var fam = s.Familiarity[(int)T];
            fam[plan.TCall] = Math.Min(3, (fam.TryGetValue(plan.TCall, out var f) ? f : 0) + 1);
            s.History.Add(new HistoryEntry { Round = s.Round, TCall = plan.TCall, CtSetup = plan.CtSetup, TSite = o.Site, Winner = W, Reason = o.Reason, CtSide = C });
            s.Round++;
            if (s.Overtime == 0)
            {
                if (s.Score[(int)W] >= 13) { s.Over = true; return; }
                if (s.Round == 13) Swap(s, Start);
                if (s.Score[0] == 12 && s.Score[1] == 12) { s.Overtime = 1; Swap(s, OtStart, false); }
            }
            else
            {
                int b = 12 + 3 * (s.Overtime - 1);
                if (s.Score[(int)W] >= b + 4) { s.Over = true; return; }
                int played = s.Round - 1 - 24 - 6 * (s.Overtime - 1);
                if (s.Score[0] == b + 3 && s.Score[1] == b + 3) { s.Overtime++; Swap(s, OtStart, false); }
                else if (played == 3) Swap(s, OtStart);
            }
        }
        static void Swap(MatchState s, int money, bool changeSide = true)
        {
            if (changeSide) s.CtSide = Other(s.CtSide);
            for (int k = 0; k < 2; k++) s.Players[k] = Enumerable.Range(0, 5).Select(_ => Fresh(money)).ToArray();
            s.LossStreak = new[] { 1, 1 };
        }

        public static bool CallTimeout(MatchState s, Side side)
        {
            if (s.Timeouts[(int)side] <= 0) return false;
            s.Timeouts[(int)side]--; s.Tilt[(int)side] = 0; s.Boost[(int)side] = 2;
            return true;
        }

        public static Tendencies GetTendencies(MatchState s, Side side)
        {
            var tr = s.History.Where(h => h.CtSide != side).ToList();
            var ctr = s.History.Where(h => h.CtSide == side).ToList();
            return new Tendencies
            {
                TRounds = tr.Count, CtRounds = ctr.Count,
                AShare = tr.Count > 0 ? (double)tr.Count(h => h.TSite == Site.A) / tr.Count : 0.5,
                StackA = ctr.Count > 0 ? (double)ctr.Count(h => h.CtSetup == CtSetup.stackA) / ctr.Count : 0,
                StackB = ctr.Count > 0 ? (double)ctr.Count(h => h.CtSetup == CtSetup.stackB) / ctr.Count : 0,
                LastCalls = tr.Skip(Math.Max(0, tr.Count - 3)).Select(h => h.TCall).ToList(),
            };
        }

        // ---------------- AI ----------------
        static readonly TCall[] AllCalls = { TCall.execA, TCall.execB, TCall.splitA, TCall.rushB, TCall.@default, TCall.fakeAtoB };
        static Site SiteOf(TCall c) => c == TCall.execA || c == TCall.splitA || c == TCall.@default ? Site.A : Site.B;

        public static TCall AiTCall(MatchState s, Side side, TeamSetup team, Rng rng, AiLevel level = AiLevel.smart)
        {
            if (level == AiLevel.random) return AllCalls[(int)Math.Floor(rng.Next() * AllCalls.Length)];
            var opp = GetTendencies(s, Other(side));
            bool eco = RecommendBuy(s, side) == BuyCall.eco && !IsPistolRound(s);
            var last = s.History.Where(h => h.CtSide != side).ToList();
            var last2 = last.Skip(Math.Max(0, last.Count - 2)).Select(h => h.TCall).ToList();
            var w = AllCalls.Select(c =>
            {
                double x = 1;
                var site = SiteOf(c);
                x *= site == Site.A ? 0.6 + team.TendencyA : 1.6 - team.TendencyA;
                if (opp.CtRounds >= 3) x *= site == Site.A ? 1 + 2 * (opp.StackB - opp.StackA) + 0.0 : 1 + 2 * (opp.StackA - opp.StackB);
                if (eco) x *= c == TCall.rushB ? 2.5 : c == TCall.@default ? 0.4 : 1;
                if (last2.Contains(c)) x *= 0.45;
                if (c == TCall.fakeAtoB && opp.CtRounds >= 3 && opp.StackA > 0.3) x *= 1.6;
                return Math.Max(0.05, x);
            }).ToList();
            return rng.PickWeighted(AllCalls, w);
        }

        public static CtSetup AiCtSetup(MatchState s, Side side, Rng rng, AiLevel level = AiLevel.smart)
        {
            var all = new[] { CtSetup.standard, CtSetup.stackA, CtSetup.stackB, CtSetup.aggressive };
            if (level == AiLevel.random) return all[(int)Math.Floor(rng.Next() * 4)];
            var opp = GetTendencies(s, Other(side));
            if (opp.TRounds >= 3)
            {
                if (opp.AShare >= 0.65 && rng.Next() < 0.7) return CtSetup.stackA;
                if (opp.AShare <= 0.35 && rng.Next() < 0.7) return CtSetup.stackB;
            }
            double r = rng.Next();
            return r < 0.6 ? CtSetup.standard : r < 0.78 ? CtSetup.aggressive : r < 0.89 ? CtSetup.stackA : CtSetup.stackB;
        }

        static readonly Regex SiteCounts = new Regex(@"(\d+) à A, (\d+) à B");
        public static string AiDecision(Decision d, MatchState s, TeamSetup[] teams, Rng rng)
        {
            double r = rng.Next();
            if (d.Kind == DecisionKind.rotate) return d.Seen >= 3 ? (r < 0.75 ? "rotate" : "hold") : d.Seen == 2 ? (r < 0.35 ? "rotate" : "hold") : r < 0.1 ? "rotate" : "hold";
            if (d.Kind == DecisionKind.site)
            {
                var m = SiteCounts.Match(d.Prompt);
                int a = m.Success ? int.Parse(m.Groups[1].Value) : 1, b = m.Success ? int.Parse(m.Groups[2].Value) : 1;
                return a < b ? (r < 0.8 ? "A" : "B") : a > b ? (r < 0.8 ? "B" : "A") : r < 0.5 ? "A" : "B";
            }
            return r < 0.65 ? "save" : "play";
        }
        public static string RandomDecision(Decision d, MatchState s, TeamSetup[] teams, Rng rng) => d.Options[(int)Math.Floor(rng.Next() * d.Options.Length)];

        public static RoundPlan AiPlan(MatchState s, TeamSetup[] teams, Rng rng, AiLevel[] level)
        {
            Side C = s.CtSide, T = Other(C);
            for (int k = 0; k < 2; k++) if (level[k] == AiLevel.smart && s.LossStreak[k] >= 4 && s.Tilt[k] >= 2) CallTimeout(s, (Side)k);
            var plan = new RoundPlan { TCall = AiTCall(s, T, teams[(int)T], rng, level[(int)T]) };
            plan.CtSetup = AiCtSetup(s, C, rng, level[(int)C]);
            plan.Buy = new[] { RecommendBuy(s, Side.A), RecommendBuy(s, Side.B) };
            return plan;
        }

        public sealed class PlayedRound { public RoundPlan Plan; public RoundOutcome Out; public Side CtSide; }
        public sealed class MatchResultV2 { public MatchState State; public List<PlayedRound> Rounds; public Side Winner; }

        /** Headless full match, both sides AI. */
        public static MatchResultV2 PlayMatch(TeamSetup A, TeamSetup B, uint seed, AiLevel[] level = null, V2Params p = null, DecisionPolicy policy = null)
        {
            level = level ?? new[] { AiLevel.smart, AiLevel.smart };
            var s = NewMatch(seed, p);
            var teams = new[] { A, B };
            var rng = new Rng(seed);
            var rounds = new List<PlayedRound>();
            DecisionPolicy pol = policy ?? ((d, st, tm, r) => level[(int)d.Team] == AiLevel.random ? RandomDecision(d, st, tm, r) : AiDecision(d, st, tm, r));
            while (!s.Over && s.Round < 80)
            {
                var plan = AiPlan(s, teams, rng, level);
                for (int k = 0; k < 2; k++) if (level[k] == AiLevel.random && !IsPistolRound(s)) plan.Buy[k] = new[] { BuyCall.full, BuyCall.force, BuyCall.eco }[(int)Math.Floor(rng.Next() * 3)];
                ApplyBuy(s, Side.A, plan.Buy[0]); ApplyBuy(s, Side.B, plan.Buy[1]);
                var ct = s.CtSide;
                var runner = new RoundRunner(s, teams, plan, rng, new[] { false, false }, pol, p);
                var it = runner.Run();
                while (it.MoveNext()) { }
                rounds.Add(new PlayedRound { Plan = plan, Out = runner.Outcome, CtSide = ct });
                ApplyOutcome(s, plan, runner.Outcome);
            }
            return new MatchResultV2 { State = s, Rounds = rounds, Winner = s.Score[0] > s.Score[1] ? Side.A : Side.B };
        }
    }
}
