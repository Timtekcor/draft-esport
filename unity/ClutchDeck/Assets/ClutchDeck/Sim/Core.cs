// ClutchDeck simulation core, ported from packages/sim (TypeScript reference).
// Pure C#: no UnityEngine dependency, so it compiles and runs in tests outside Unity.
// Determinism: same seed and same answers give the same match as the TypeScript engine.
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClutchDeck.Sim
{
    public enum Role { Entry, AWPer, Support, Lurker, IGL }
    public enum StaffType { Coach, Analyste, Mental }

    public sealed class PlayerCard
    {
        public readonly string Id, Pseudo, Team, Region, Nation, Rarity;
        public readonly Role Role, Role2;
        public readonly int Ovr, AIM, REFLEX, UTILITY, GAMESENSE, CLUTCH, LEADERSHIP;
        public PlayerCard(string id, string pseudo, Role role, Role role2, string team, string region, string nation, string rarity, int ovr, int aim, int reflex, int utility, int gamesense, int clutch, int leadership)
        {
            Id = id; Pseudo = pseudo; Role = role; Role2 = role2; Team = team; Region = region; Nation = nation; Rarity = rarity; Ovr = ovr;
            AIM = aim; REFLEX = reflex; UTILITY = utility; GAMESENSE = gamesense; CLUTCH = clutch; LEADERSHIP = leadership;
        }
        /** Copy with every attribute and the overall shifted (used by balance tests). */
        public PlayerCard Shift(int d) => new PlayerCard(Id, Pseudo, Role, Role2, Team, Region, Nation, Rarity, Ovr + d, AIM + d, REFLEX + d, UTILITY + d, GAMESENSE + d, CLUTCH + d, LEADERSHIP + d);
    }

    public sealed class StaffCard
    {
        public readonly string Id, Nom, Style, Rarity;
        public readonly StaffType Type;
        public readonly int Bonus;
        public StaffCard(string id, string nom, StaffType type, string style, int bonus, string rarity) { Id = id; Nom = nom; Type = type; Style = style; Bonus = bonus; Rarity = rarity; }
    }

    /** Deterministic PRNG (mulberry32), bit-identical to packages/sim/src/rng.ts. */
    public sealed class Rng
    {
        private uint s;
        public Rng(uint seed) { s = seed; }
        public double Next()
        {
            unchecked
            {
                uint t = s = s + 0x6d2b79f5u;
                t = (uint)((int)(t ^ (t >> 15)) * (int)(t | 1u));
                t ^= t + (uint)((int)(t ^ (t >> 7)) * (int)(t | 61u));
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
        public double Gauss(double mean = 0, double sd = 1)
        {
            double u = 1 - Next(), v = Next();
            return mean + sd * Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * v);
        }
        public T PickWeighted<T>(IReadOnlyList<T> items, IReadOnlyList<double> weights)
        {
            double total = 0;
            for (int i = 0; i < weights.Count; i++) total += weights[i];
            double x = Next() * total;
            for (int i = 0; i < items.Count; i++) { x -= weights[i]; if (x < 0) return items[i]; }
            return items[items.Count - 1];
        }
    }

    public sealed class SlotResult { public PlayerCard Player; public Role Slot; public int RolePenalty; public int SlotOvr; public int Chem; }
    public sealed class RosterEvaluation { public SlotResult[] Slots; public int TeamChem; public double AvgSlotOvr; public double StaffBonus; public double EffectiveRating; }

    public static class Club
    {
        public static readonly Role[] Roles = { Role.Entry, Role.AWPer, Role.Support, Role.Lurker, Role.IGL };
        static double Round1(double x) => Math.Floor(x * 10 + 0.5) / 10; // JS Math.round semantics

        /** GDD "Chimie": same rules as packages/club. */
        public static RosterEvaluation Evaluate(IReadOnlyList<PlayerCard> players, IReadOnlyList<Role> slots, IReadOnlyList<StaffCard> staff)
        {
            if (players.Count != 5 || slots.Count != 5) throw new ArgumentException("A roster has exactly 5 players and 5 slots");
            if (players.Select(p => p.Id).Distinct().Count() != 5) throw new ArgumentException("A player card can only be used once");
            var tc = players.GroupBy(p => p.Team).ToDictionary(g => g.Key, g => g.Count());
            var rc = players.GroupBy(p => p.Region).ToDictionary(g => g.Key, g => g.Count());
            var nc = players.GroupBy(p => p.Nation).ToDictionary(g => g.Key, g => g.Count());
            bool allInPrimary = slots.Distinct().Count() == 5 && players.Select((p, i) => p.Role == slots[i]).All(x => x);
            var res = new SlotResult[5];
            for (int i = 0; i < 5; i++)
            {
                var p = players[i]; var slot = slots[i];
                int pen = p.Role == slot ? 0 : p.Role2 == slot ? -2 : -8;
                int t = tc[p.Team], r = rc[p.Region];
                int raw = (t >= 4 ? 3 : t == 3 ? 2 : t == 2 ? 1 : 0) + (r >= 3 ? 1 : 0) + (r >= 5 ? 1 : 0) + (nc[p.Nation] >= 3 ? 1 : 0) + (allInPrimary ? 1 : 0);
                res[i] = new SlotResult { Player = p, Slot = slot, RolePenalty = pen, SlotOvr = p.Ovr + pen, Chem = pen <= -8 ? 0 : Math.Min(3, raw) };
            }
            double coach = staff.Where(s => s.Type == StaffType.Coach).Sum(s => s.Bonus);
            double analyst = staff.Where(s => s.Type == StaffType.Analyste).Sum(s => s.Bonus);
            double staffBonus = coach * 0.6 + analyst * 0.5;
            double sumOvr = 0, sumEff = 0;
            foreach (var s in res) { sumOvr += s.SlotOvr; sumEff += s.SlotOvr + GameData.ChemEffect[s.Chem]; }
            return new RosterEvaluation { Slots = res, TeamChem = res.Sum(s => s.Chem), AvgSlotOvr = Round1(sumOvr / 5), StaffBonus = staffBonus, EffectiveRating = Round1(sumEff / 5 + staffBonus) };
        }
    }
}
