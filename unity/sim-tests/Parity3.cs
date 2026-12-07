// dotnet run -c Release -- parity3 parity3.txt : the C# engine v3 must reproduce the TypeScript traces exactly.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ClutchDeck.Sim;
using ClutchDeck.Sim.V3;

static class Parity3
{
    static string F(double x) => (x + 0.0).ToString("F6", CultureInfo.InvariantCulture);
    static string B(bool b) => b ? "true" : "false";
    static string S(Side s) => s == Side.A ? "A" : "B";
    static readonly string[] ReasonTxt = { "élimination", "bombe", "défuse", "temps" };
    static PlayerCard[] Tier(int o) => Club.Roles.Select(r => GameData.Players.First(p => p.Role == r && p.Ovr == o)).ToArray();
    static Loadout[] Full() => Enumerable.Range(0, 5).Select(i => new Loadout { Weapon = i == 1 ? Weapon.awp : Weapon.rifle, Armor = true, Kit = i >= 3, Smoke = 1, Flash = 2, Molly = 1 }).ToArray();
    static Loadout[] Eco() => Enumerable.Range(0, 5).Select(i => new Loadout { Weapon = Weapon.pistol, Smoke = 0, Flash = 1, Molly = 0 }).ToArray();

    static string L(CastLine l) => $"{F(l.T)}/{l.Who}/{l.Hype}/{l.Text}";
    public static List<string> Trace(int n)
    {
        var lines = new List<string>();
        foreach (var s in Data.TStrats) foreach (var c in Data.CtSetups) for (int k = 0; k < n; k++)
        {
            uint seed = (uint)(1000 + k * 17 + s.Id.Length * 3 + c.Id.Length);
            var ctSide = k % 2 == 1 ? Side.A : Side.B; var T = ctSide == Side.A ? Side.B : Side.A;
            var inp = new RoundInput3
            {
                CtSide = ctSide, TStrat = s.Id, CtSetup = c.Id, Rng = new Rng(seed),
                Form = new[] { 1.2, -0.7 }, Tilt = new[] { 0.0, 0.5 }, Boost = new[] { (double)(k % 2), 0.0 },
                Interactive = new[] { k % 3 == 1, k % 3 == 2 },
                Policy = (d, r) => d.Options[(int)Math.Floor(r.Next() * d.Options.Length)],
            };
            inp.Teams[0] = new Team3 { Name = "A", Players = Tier(72), BaseR = new[] { 75.0, 76, 74, 77, 73 }, CtPos = (string[])Data.DefaultCtPos.Clone(), Mental = 1.5 };
            inp.Teams[1] = new Team3 { Name = "B", Players = Tier(72).Reverse().ToArray(), BaseR = new[] { 78.0, 74, 75, 76, 79 }, CtPos = new[] { "aLong", "aAnchor", "mid", "bEntrance", "bAnchor" }, Mental = 0 };
            inp.Loadout[(int)T] = s.Eco ? Eco() : Full(); inp.Loadout[(int)ctSide] = Full();
            var round = new Round3(inp);
            var it = round.Run();
            var cast = new Caster(new CastContext { TeamNames = new[] { "Alpha", "Bravo" }, Players = new[] { Tier(72), Tier(72).Reverse().ToArray() }, CtSide = ctSide, Round = k + 1, Score = new[] { k, 1 }, TStrat = s.Id, CtSetup = c.Id, EcoT = s.Eco, MatchPoint = k == 2 ? Side.A : (Side?)null, Seed = (int)seed });
            var cl = cast.Intro().Select(L).ToList();
            var ev = new List<string>(); int fr = 0; double sum = 0;
            while (it.MoveNext())
            {
                if (it.Current is Decision3 d)
                {
                    var a = d.Options[(int)Math.Floor(d.T) % d.Options.Length];
                    ev.Add(string.Join(":", "D", d.Kind.ToString(), S(d.Team), F(d.T), a));
                    round.Answer = a; continue;
                }
                var v = (Ev3)it.Current;
                cl.AddRange(cast.Feed(v).Select(L));
                switch (v.Type)
                {
                    case ClutchDeck.Sim.V3.EvType.frame: fr++; for (int i = 0; i < v.Frame.Length; i++) sum += v.Frame[i] * ((i % 7) + 1); break;
                    case ClutchDeck.Sim.V3.EvType.kill: ev.Add(string.Join(":", "k", F(v.T), S(v.KillerTeam) + v.KillerIdx, S(v.VictimTeam) + v.VictimIdx, v.Weapon.ToString(), F(v.At.X), F(v.At.Y), B(v.Trade), B(v.Flashed), v.Through)); break;
                    case ClutchDeck.Sim.V3.EvType.util: ev.Add(string.Join(":", "u", F(v.T), v.Util.ToString(), S(v.Team) + v.By, F(v.Land), F(v.From.X), F(v.From.Y))); break;
                    case ClutchDeck.Sim.V3.EvType.plant: ev.Add(string.Join(":", "p", F(v.T), v.Site.ToString(), v.By.ToString())); break;
                    case ClutchDeck.Sim.V3.EvType.defuse: ev.Add(string.Join(":", "d", F(v.T), v.By.ToString(), B(v.Kit))); break;
                    case ClutchDeck.Sim.V3.EvType.call: ev.Add(string.Join(":", "c", F(v.T), S(v.Team), v.Tag, v.Text)); break;
                    case ClutchDeck.Sim.V3.EvType.spot: ev.Add(string.Join(":", "s", F(v.T), S(v.Team) + v.Idx, v.Area)); break;
                    case ClutchDeck.Sim.V3.EvType.end: ev.Add(string.Join(":", "e", F(v.T), S(v.Winner), ReasonTxt[(int)v.Reason])); break;
                }
            }
            var o = round.Outcome;
            lines.Add(string.Join(" ", s.Id, c.Id, seed.ToString(), S(o.Winner), ReasonTxt[(int)o.Reason], B(o.Planted), o.Site.HasValue ? o.Site.Value.ToString() : "-", F(o.Duration), string.Join(",", o.AliveA), string.Join(",", o.AliveB), "F" + fr, F(sum), "|", string.Join(" ", ev), "#", string.Join(" ~ ", cl)));
        }
        return lines;
    }

    public static int Run(string path)
    {
        var want = File.ReadAllLines(path).Where(l => l.Length > 0).ToArray();
        int n = want.Length / (Data.TStrats.Length * Data.CtSetups.Length);
        var got = Trace(n);
        int bad = 0;
        for (int i = 0; i < want.Length; i++)
        {
            if (i < got.Count && got[i] == want[i]) continue;
            bad++;
            if (bad <= 2)
            {
                var g = i < got.Count ? got[i] : "(missing)";
                int p = 0; while (p < g.Length && p < want[i].Length && g[p] == want[i][p]) p++;
                Console.WriteLine($"DIFF round {i} at char {p}\n  TS: {want[i].Substring(Math.Max(0, p - 120), Math.Min(260, want[i].Length - Math.Max(0, p - 120)))}\n  C#: {g.Substring(Math.Max(0, p - 120), Math.Min(260, g.Length - Math.Max(0, p - 120)))}");
            }
        }
        Console.WriteLine($"parity v3: {want.Length - bad}/{want.Length} rounds identical");
        return bad == 0 ? 0 : 1;
    }
}
