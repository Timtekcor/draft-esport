// dotnet run -c Release -- parity parity.json   : the C# engine must reproduce the TypeScript traces exactly
// dotnet run -c Release -- criteria 1000         : balance criteria v2 on the C# engine
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using ClutchDeck.Sim;

static class Program
{
    static string F(double x) => x.ToString("F6", CultureInfo.InvariantCulture);
    static string B(bool b) => b ? "true" : "false";
    static PlayerCard[] Tier(int o) => Club.Roles.Select(r => GameData.Players.First(p => p.Role == r && p.Ovr == o)).ToArray();

    static List<string> Trace(TeamSetup A, TeamSetup Bt, uint seed, bool interactiveA)
    {
        var s = Match.NewMatch(seed);
        var rng = new Rng(seed);
        var teams = new[] { A, Bt };
        var lines = new List<string>();
        while (!s.Over && s.Round < 80)
        {
            var plan = Match.AiPlan(s, teams, rng, new[] { AiLevel.smart, AiLevel.smart });
            Match.ApplyBuy(s, Side.A, plan.Buy[0]); Match.ApplyBuy(s, Side.B, plan.Buy[1]);
            var runner = new RoundRunner(s, teams, plan, rng, new[] { interactiveA, false }, Match.AiDecision);
            var it = runner.Run();
            var ev = new List<string>();
            while (it.MoveNext())
            {
                if (it.Current is Decision d)
                {
                    var a = d.Options[(s.Round + (int)Math.Floor(d.T)) % d.Options.Length];
                    ev.Add(string.Join(":", "D", d.Kind, d.Team, F(d.T), a));
                    runner.Answer = a;
                    continue;
                }
                var v = (RoundEvent)it.Current;
                switch (v.Type)
                {
                    case EvType.kill: ev.Add(string.Join(":", "k", F(v.T), $"{v.KillerTeam}{v.KillerIdx}", $"{v.VictimTeam}{v.VictimIdx}", v.Weapon, v.AtNode, B(v.Trade))); break;
                    case EvType.move: ev.Add(string.Join(":", "m", F(v.T), $"{v.Team}{v.Idx}", F(v.T1), v.Path.Length)); break;
                    case EvType.util: ev.Add(string.Join(":", "u", F(v.T), v.Kind, F(v.At.X), F(v.At.Y))); break;
                    default: ev.Add(string.Join(":", v.Type, F(v.T))); break;
                }
            }
            var o = runner.Outcome;
            lines.Add(string.Join(" ", "R" + s.Round, s.CtSide, plan.TCall, plan.CtSetup, plan.Buy[0], plan.Buy[1], "|", o.Winner, Labels.Reasons[o.Reason], B(o.Planted), o.Site?.ToString() ?? "-", F(o.Duration), "|", string.Join(" ", ev)));
            Match.ApplyOutcome(s, plan, o);
            lines.Add(string.Join(" ", "S", $"{s.Score[0]}-{s.Score[1]}", string.Join(",", s.Players[0].Select(p => p.Money)), string.Join(",", s.Players[1].Select(p => p.Money))));
        }
        return lines;
    }

    static int Parity(string path)
    {
        var refs = JsonSerializer.Deserialize<List<Ref>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        var gold = GameData.Staff.Where(x => x.Rarity == "Or").ToArray();
        var A72 = Match.MakeSetup("A", Tier(72));
        var B76 = Match.MakeSetup("B", Tier(76), new[] { gold[0], gold[3] }, null, 0.75);
        var P = GameData.Players;
        var mixed = Match.MakeSetup("M", new[] { P[1], P[12], P[21], P[24], P[38] }, null, new[] { CtPos.aLong, CtPos.mid, CtPos.aAnchor, CtPos.bEntrance, CtPos.bAnchor });
        int ok = 0, bad = 0;
        foreach (var r in refs)
        {
            int k = int.Parse(r.Name.Split('-')[1]);
            var mine = r.Name.StartsWith("ai") ? Trace(A72, B76, (uint)(1000 + k), false) : Trace(mixed, A72, (uint)(5000 + k), true);
            int n = Math.Max(mine.Count, r.Lines.Count), first = -1;
            for (int i = 0; i < n; i++) if (i >= mine.Count || i >= r.Lines.Count || mine[i] != r.Lines[i]) { first = i; break; }
            if (first < 0) { ok++; continue; }
            bad++;
            if (bad <= 3)
            {
                Console.WriteLine($"DIFF {r.Name} ligne {first}");
                Console.WriteLine("  TS: " + (first < r.Lines.Count ? Cut(r.Lines[first]) : "<fin>"));
                Console.WriteLine("  C#: " + (first < mine.Count ? Cut(mine[first]) : "<fin>"));
            }
        }
        Console.WriteLine($"Parité : {ok}/{refs.Count} matchs identiques à la référence TypeScript");
        return bad == 0 ? 0 : 1;
    }
    static string Cut(string s) => s.Length > 600 ? s.Substring(0, 600) + "…" : s;
    sealed class Ref { public string Name { get; set; } public List<string> Lines { get; set; } }

    static int Criteria(int N)
    {
        var res = new List<(string id, string label, double v, double min, double max)>();
        var A = Match.MakeSetup("A", Tier(72)); var Bt = Match.MakeSetup("B", Tier(72));
        int ctW = 0, rounds = 0, tWins = 0, tWinsPlant = 0, planted = 0, retake = 0, ot = 0, tot = 0, blow = 0; double dur = 0;
        for (int k = 0; k < N; k++)
        {
            var m = Match.PlayMatch(A, Bt, (uint)(1000 + k));
            tot += m.Rounds.Count; if (m.State.Overtime > 0) ot++;
            if (Math.Min(m.State.Score[0], m.State.Score[1]) <= 3) blow++;
            foreach (var r in m.Rounds)
            {
                rounds++; dur += r.Out.Duration;
                bool ctWon = r.Out.Winner == r.CtSide;
                if (ctWon) ctW++; else { tWins++; if (r.Out.Planted) tWinsPlant++; }
                if (r.Out.Planted) { planted++; if (ctWon) retake++; }
            }
        }
        res.Add(("R1", "Rounds gagnés par les CT", (double)ctW / rounds, 0.48, 0.57));
        res.Add(("R3", "Durée moyenne d'un round (s)", dur / rounds, 55, 100));
        res.Add(("R4", "Retakes réussis après pose", (double)retake / planted, 0.15, 0.4));
        res.Add(("M1", "Rounds par match", (double)tot / N, 19, 23));
        res.Add(("M2", "Taux de prolongations", (double)ot / N, 0.04, 0.15));
        double Win(TeamSetup X, TeamSetup Y, uint seed, AiLevel[] lv = null) { int w = 0; for (int k = 0; k < N; k++) if (Match.PlayMatch(X, Y, seed + (uint)k, lv).Winner == Side.A) w++; return (double)w / N; }
        res.Add(("M4", "Victoires roster +5", Win(Match.MakeSetup("A", Tier(72).Select(p => p.Shift(5)).ToArray()), Bt, 5000), 0.65, 0.8));
        res.Add(("D1", "IA tactique contre IA au hasard", Win(A, Bt, 13000, new[] { AiLevel.smart, AiLevel.random }), 0.6, 0.93));
        foreach (var c in res) Console.WriteLine($"{(c.v >= c.min && c.v <= c.max ? "OK" : "KO")}  {c.id,-3} {c.label,-36} {c.v:F3}  [{c.min} - {c.max}]");
        return res.All(c => c.v >= c.min && c.v <= c.max) ? 0 : 1;
    }

    static int Main(string[] args)
    {
        var mode = args.Length > 0 ? args[0] : "parity";
        if (mode == "criteria") return Criteria(args.Length > 1 ? int.Parse(args[1]) : 500);
        if (mode == "parity3") return Parity3.Run(args.Length > 1 ? args[1] : "parity3.txt");
        return Parity(args.Length > 1 ? args[1] : "parity.json");
    }
}
