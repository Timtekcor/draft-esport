// Match rules around the v3 round engine: rosters, sides, score (MR12 or short MR6), simple CS2 economy and AI calls.
using System;
using System.Collections.Generic;
using System.Linq;
using ClutchDeck.Sim;
using ClutchDeck.Sim.V3;

namespace ClutchDeck.Game
{
    public enum Buy { Full, Force, Eco, Pistol }

    public sealed class TeamInfo
    {
        public string Name; public PlayerCard[] Players; public double[] BaseR; public string[] CtPos; public double Rating;
        public int[] Money = new int[5]; public int LossStreak; public int[] Kills = new int[5], Deaths = new int[5];
        public Weapon[] Kept = new Weapon[5]; public bool[] KeptAlive = new bool[5];
    }

    public sealed class MatchFlow
    {
        public const int Start = 800, Cap = 16000, WinElim = 3250, WinBomb = 3500, PlantBonus = 800;
        static readonly Dictionary<Weapon, int> KillReward = new Dictionary<Weapon, int> { [Weapon.pistol] = 300, [Weapon.smg] = 600, [Weapon.rifle] = 300, [Weapon.awp] = 100 };

        public readonly TeamInfo[] Teams = new TeamInfo[2];
        public readonly int[] Score = new int[2];
        public int Round; // rounds played
        public readonly int Half; public int ToWin => Half + 1;
        public Side CtSide = Side.B;
        public Side Human = Side.A;
        public uint Seed;
        public readonly Rng Rng;
        public List<(Side winner, Reason3 reason, Side ct)> History = new List<(Side, Reason3, Side)>();

        public static string[] TeamNames => GameData.Players.Select(p => p.Team).Distinct().ToArray();

        public MatchFlow(string teamA, string teamB, int half, uint seed)
        {
            Half = half; Seed = seed; Rng = new Rng(seed);
            Teams[0] = MakeTeam(teamA); Teams[1] = MakeTeam(teamB);
            CtSide = Rng.Next() < 0.5 ? Side.A : Side.B;
            ResetMoney();
        }

        /** Club of the user (its own five + staff) against a league team. */
        public MatchFlow(string myName, PlayerCard[] myFive, StaffCard[] myStaff, string opponent, int half, uint seed)
        {
            Half = half; Seed = seed; Rng = new Rng(seed);
            Teams[0] = MakeTeam(myName, myFive, myStaff); Teams[1] = MakeTeam(opponent);
            CtSide = Rng.Next() < 0.5 ? Side.A : Side.B;
            ResetMoney();
        }

        static TeamInfo MakeTeam(string name)
        {
            var ps = Club.Roles.Select(r => GameData.Players.Where(p => p.Team == name).OrderByDescending(p => p.Role == r ? 1 : 0).ThenByDescending(p => p.Ovr).First()).ToArray();
            return MakeTeam(name, ps, new StaffCard[0]);
        }

        static TeamInfo MakeTeam(string name, PlayerCard[] ps, StaffCard[] staff)
        {
            var ev = Club.Evaluate(ps, Club.Roles, staff);
            double bonus = ev.EffectiveRating - ev.AvgSlotOvr;
            return new TeamInfo
            {
                Name = name, Players = ps, Rating = ev.EffectiveRating,
                BaseR = ev.Slots.Select(s => s.SlotOvr + bonus).ToArray(),
                CtPos = (string[])Data.DefaultCtPos.Clone(),
            };
        }

        void ResetMoney()
        {
            foreach (var t in Teams) { for (int i = 0; i < 5; i++) { t.Money[i] = Start; t.Kept[i] = Weapon.pistol; t.KeptAlive[i] = false; } t.LossStreak = 0; }
        }

        public Side TSide => CtSide == Side.A ? Side.B : Side.A;
        public bool IsPistol => Round == 0 || Round == Half;
        public bool Over
        {
            get
            {
                int a = Score[0], b = Score[1], hi = Math.Max(a, b), lo = Math.Min(a, b);
                if (hi < ToWin) return false;
                if (lo < Half) return true;                     // regulation win
                return hi - lo >= 2;                             // prolongation: win by two
            }
        }
        public bool MatchPointFor(Side s) { Score[(int)s]++; bool o = Over; Score[(int)s]--; return o; }

        public static int LossBonus(int streak) => Math.Min(3400, 1400 + 500 * Math.Max(0, streak - 1));
        public int AvgMoney(Side s) => (int)Teams[(int)s].Money.Average();

        public Buy Recommend(Side s)
        {
            if (IsPistol) return Buy.Pistol;
            int avg = AvgMoney(s); bool ct = s == CtSide;
            int full = ct ? 4900 : 4300;
            if (avg >= full) return Buy.Full;
            if (avg + LossBonus(Teams[(int)s].LossStreak + 1) < full && avg < 2400) return Buy.Eco;
            return Buy.Force;
        }

        /** Spends money and returns the loadouts. Surviving players keep their weapon. */
        public Loadout[] ApplyBuy(Side s, Buy b)
        {
            var t = Teams[(int)s]; bool ct = s == CtSide; var lo = new Loadout[5];
            for (int i = 0; i < 5; i++)
            {
                var l = new Loadout { Weapon = t.KeptAlive[i] ? t.Kept[i] : Weapon.pistol };
                int m = t.Money[i];
                int Pay(int c) { if (m >= c) { m -= c; return 1; } return 0; }
                if (b == Buy.Pistol) { if (i % 2 == 0) l.Armor = Pay(650) == 1; else l.Flash = Pay(200); }
                else if (b == Buy.Eco) { if (m >= 1000 && i == 4) l.Flash = Pay(200); }
                else
                {
                    bool awper = i == 1 && b == Buy.Full;
                    if (l.Weapon == Weapon.pistol || (awper && l.Weapon != Weapon.awp))
                    {
                        if (awper && m >= 4750 + 1000) { m -= 4750; l.Weapon = Weapon.awp; }
                        else if (b == Buy.Full && m >= (ct ? 3100 : 2700) + 1000) { m -= ct ? 3100 : 2700; l.Weapon = Weapon.rifle; }
                        else if (m >= 1250 + 650) { m -= 1250; l.Weapon = Weapon.smg; }
                    }
                    l.Armor = Pay(1000) == 1 || Pay(650) == 1;
                    if (ct && b == Buy.Full) l.Kit = i >= 2 && Pay(400) == 1;
                    if (b == Buy.Full) { l.Smoke = Pay(300); l.Flash = Pay(200) + Pay(200); l.Molly = Pay(ct ? 500 : 400); }
                    else l.Flash = Pay(200);
                }
                t.Money[i] = m; lo[i] = l;
            }
            return lo;
        }

        public TStrat AiStrat(Buy b)
        {
            var pool = Data.TStrats.Where(s => b == Buy.Full || b == Buy.Pistol ? true : s.Eco).ToArray();
            if (pool.Length == 0) pool = Data.TStrats;
            return pool[(int)Math.Floor(Rng.Next() * pool.Length)];
        }
        public CtSetupDef AiSetup() => Data.CtSetups[(int)Math.Floor(Rng.Next() * Data.CtSetups.Length)];

        /** AI in-round calls: attack the emptier site, rotate on strong contact, save when hopeless. */
        public static string AiPolicy(Decision3 d, Rng r)
        {
            switch (d.Kind)
            {
                case DecisionKind3.site: return d.SeenA == d.SeenB ? (r.Next() < 0.5 ? "A" : "B") : d.SeenA < d.SeenB ? "A" : "B";
                case DecisionKind3.rotate: return d.Seen >= 3 || (d.Seen == 2 && r.Next() < 0.5) ? "rotate" : "hold";
                default: return d.Prompt.StartsWith("1 contre 1") || r.Next() < 0.35 ? "play" : "save";
            }
        }

        public void ApplyOutcome(Outcome3 o, Loadout[][] lo)
        {
            Side W = o.Winner, L = W == Side.A ? Side.B : Side.A;
            foreach (var k in o.Kills) { var t = Teams[(int)k.Killer]; t.Money[k.Idx] = Math.Min(Cap, t.Money[k.Idx] + KillReward[k.Weapon]); t.Kills[k.Idx]++; }
            for (int s = 0; s < 2; s++)
            {
                var alive = s == 0 ? o.AliveA : o.AliveB; var t = Teams[s];
                for (int i = 0; i < 5; i++)
                {
                    bool al = alive.Contains(i);
                    if (!al) t.Deaths[i]++;
                    t.KeptAlive[i] = al; t.Kept[i] = lo[s][i].Weapon;
                }
            }
            var win = Teams[(int)W]; var lose = Teams[(int)L];
            int reward = o.Reason == Reason3.bombe ? WinBomb : WinElim;
            for (int i = 0; i < 5; i++) win.Money[i] = Math.Min(Cap, win.Money[i] + reward);
            lose.LossStreak++; win.LossStreak = Math.Max(0, win.LossStreak - 1);
            int lb = LossBonus(lose.LossStreak) + (L == TSide && o.Planted ? PlantBonus : 0);
            for (int i = 0; i < 5; i++) lose.Money[i] = Math.Min(Cap, lose.Money[i] + lb);
            Score[(int)W]++;
            History.Add((W, o.Reason, CtSide));
            Round++;
            if (Round == Half || (Round > Half * 2 && (Round - Half * 2) % 3 == 0)) { SwitchSides(); }
            else if (Round == Half * 2) { SwitchSides(); foreach (var t in Teams) for (int i = 0; i < 5; i++) t.Money[i] = 10000; } // prolongation: fresh money
        }

        void SwitchSides()
        {
            CtSide = CtSide == Side.A ? Side.B : Side.A;
            if (Round == Half) ResetMoney();
        }
    }
}
