// The player's club (Ultimate Team side): owned cards, starting five, staff, credits, season. Saved as JSON.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClutchDeck.Sim;
using UnityEngine;

namespace ClutchDeck.Game
{
    [Serializable] public sealed class Standing { public string Team; public int W, L, RoundsFor, RoundsAgainst; public int Pts => W * 3; }

    [Serializable]
    public sealed class MyClub
    {
        public string Name = "Mon club";
        public int Credits = 2000;
        public List<string> Owned = new List<string>();          // player and staff card ids
        public string[] Roster = new string[5];                  // Club.Roles order: Entry, AWPer, Support, Lurker, IGL
        public string Coach, Analyst, Mental;
        public int Wins, Losses, Matches, Season = 1, Matchday;  // Matchday = next fixture index (0..6)
        public List<Standing> Table = new List<Standing>();
        public List<string> Opponents = new List<string>();      // fixture order for the season
        public bool StarterOpened;
        public int PacksOpened, Timeouts;

        // ---------- cards
        public static PlayerCard P(string id) => GameData.Players.FirstOrDefault(p => p.Id == id);
        public static StaffCard St(string id) => GameData.Staff.FirstOrDefault(s => s.Id == id);
        public bool Has(string id) => Owned.Contains(id);
        public IEnumerable<PlayerCard> MyPlayers => Owned.Select(P).Where(p => p != null);
        public IEnumerable<StaffCard> MyStaff => Owned.Select(St).Where(s => s != null);
        public PlayerCard[] Starters => Roster.Select(P).ToArray();
        public StaffCard[] StaffCards => new[] { Coach, Analyst, Mental }.Select(St).Where(s => s != null).ToArray();
        public bool RosterComplete => Starters.All(p => p != null);
        public RosterEvaluation Evaluate() => RosterComplete ? ClutchDeck.Sim.Club.Evaluate(Starters, ClutchDeck.Sim.Club.Roles, StaffCards) : null;

        public void SetStaff(StaffCard s)
        {
            if (s.Type == StaffType.Coach) Coach = s.Id; else if (s.Type == StaffType.Analyste) Analyst = s.Id; else Mental = s.Id;
        }
        public string StaffId(StaffType t) => t == StaffType.Coach ? Coach : t == StaffType.Analyste ? Analyst : Mental;

        /** Puts a player in a slot; if he already starts elsewhere the two swap. */
        public void Assign(int slot, string id)
        {
            int cur = Array.IndexOf(Roster, id);
            if (cur >= 0) Roster[cur] = Roster[slot];
            Roster[slot] = id;
        }

        /** Best natural-role player for each empty slot. */
        public void AutoFill(bool replaceAll = false)
        {
            for (int i = 0; i < 5; i++)
            {
                if (!replaceAll && Roster[i] != null && Has(Roster[i])) continue;
                var role = ClutchDeck.Sim.Club.Roles[i];
                var best = MyPlayers.Where(p => !Roster.Contains(p.Id) || Roster[i] == p.Id)
                    .OrderByDescending(p => p.Role == role ? 2 : p.Role2 == role ? 1 : 0).ThenByDescending(p => p.Ovr).FirstOrDefault();
                if (best != null) Assign(i, best.Id);
            }
            foreach (var t in new[] { StaffType.Coach, StaffType.Analyste, StaffType.Mental })
                if (StaffId(t) == null) { var s = MyStaff.Where(x => x.Type == t).OrderByDescending(x => x.Bonus).FirstOrDefault(); if (s != null) SetStaff(s); }
        }

        // ---------- season (round-robin against the 7 other clubs)
        public static string[] League => GameData.Players.Select(p => p.Team).Distinct().ToArray();
        public void NewSeason(int seed)
        {
            var r = new System.Random(seed);
            Opponents = League.OrderBy(_ => r.Next()).Take(7).ToList();
            Table = new List<Standing> { new Standing { Team = Name } };
            foreach (var t in Opponents) Table.Add(new Standing { Team = t });
            Matchday = 0;
        }
        public bool SeasonOver => Matchday >= Opponents.Count;
        public string NextOpponent => SeasonOver ? null : Opponents[Matchday];
        public Standing Row(string team) => Table.First(s => s.Team == team);
        public List<Standing> Ranking => Table.OrderByDescending(s => s.Pts).ThenByDescending(s => s.RoundsFor - s.RoundsAgainst).ThenByDescending(s => s.RoundsFor).ToList();
        public int Rank => Ranking.FindIndex(s => s.Team == Name) + 1;

        public static double TeamRating(string team)
        {
            var ps = ClutchDeck.Sim.Club.Roles.Select(r => GameData.Players.Where(p => p.Team == team).OrderByDescending(p => p.Role == r ? 1 : 0).ThenByDescending(p => p.Ovr).First()).ToArray();
            return ClutchDeck.Sim.Club.Evaluate(ps, ClutchDeck.Sim.Club.Roles, new StaffCard[0]).EffectiveRating;
        }

        /** Records the player's match and simulates the other fixtures of the matchday (rating-based). */
        public void RecordMatchday(int myRounds, int oppRounds, int seed)
        {
            var opp = NextOpponent;
            Add(Name, myRounds, oppRounds); Add(opp, oppRounds, myRounds);
            var others = Opponents.Where(t => t != opp).ToList();
            var r = new System.Random(seed);
            others = others.OrderBy(_ => r.Next()).ToList();
            for (int i = 0; i + 1 < others.Count; i += 2)
            {
                string a = others[i], b = others[i + 1];
                double pa = 1 / (1 + Math.Exp(-(TeamRating(a) - TeamRating(b)) / 4.0));
                bool aw = r.NextDouble() < pa; int lose = r.Next(2, 6);
                Add(a, aw ? 7 : lose, aw ? lose : 7); Add(b, aw ? lose : 7, aw ? 7 : lose);
            }
            Matchday++;
        }
        void Add(string team, int f, int a) { var s = Row(team); s.RoundsFor += f; s.RoundsAgainst += a; if (f > a) s.W++; else s.L++; }

        // ---------- economy
        public const int WinReward = 1200, LossReward = 500, RoundReward = 40;
        public static int SeasonPrize(int rank) => rank == 1 ? 15000 : rank <= 3 ? 8000 : rank <= 5 ? 4000 : 2000;

        // ---------- save
        static string PathFile => System.IO.Path.Combine(Application.persistentDataPath, "club.json");
        public void Save() { try { File.WriteAllText(PathFile, JsonUtility.ToJson(this, true)); } catch (Exception e) { Debug.LogWarning("[ClutchDeck] save failed: " + e.Message); } }
        public static MyClub Load()
        {
            try { if (File.Exists(PathFile)) { var c = JsonUtility.FromJson<MyClub>(File.ReadAllText(PathFile)); if (c != null && c.Roster != null && c.Roster.Length == 5) return c; } }
            catch (Exception e) { Debug.LogWarning("[ClutchDeck] load failed: " + e.Message); }
            return null;
        }
        public static void Delete() { try { File.Delete(PathFile); } catch { } }
    }
}
