// Packs (GDD 5): Bronze 3 cards, Argent 4 cards, Or 5 cards with one gold guaranteed; duplicates are quick-sold.
using System;
using System.Collections.Generic;
using System.Linq;
using ClutchDeck.Sim;

namespace ClutchDeck.Game
{
    public enum PackKind { Starter, Bronze, Argent, Or }

    public sealed class PackItem { public PlayerCard Player; public StaffCard Staff; public bool Duplicate; public int Sold; public string Rarity => Player?.Rarity ?? Staff?.Rarity; public int Ovr => Player?.Ovr ?? 0; }

    public static class Packs
    {
        public static int Price(PackKind k) => k == PackKind.Bronze ? 750 : k == PackKind.Argent ? 2500 : k == PackKind.Or ? 7500 : 0;
        public static int Size(PackKind k) => k == PackKind.Bronze ? 3 : k == PackKind.Argent ? 4 : k == PackKind.Or ? 5 : 8;
        public static string Label(PackKind k) => k == PackKind.Bronze ? "Pack Bronze" : k == PackKind.Argent ? "Pack Argent" : k == PackKind.Or ? "Pack Or" : "Pack de départ";
        public static int QuickSell(string rarity) => rarity == "Or" ? 600 : rarity == "Argent" ? 150 : 50;

        static IList<PlayerCard> Pool(string rarity) => GameData.Players.Where(p => p.Rarity == rarity).ToList();
        static T Pick<T>(IList<T> xs, Random r) => xs[r.Next(xs.Count)];

        public static List<PackItem> Open(MyClub club, PackKind kind, Random r)
        {
            var cards = new List<PackItem>();
            if (kind == PackKind.Starter)
            {   // the 5 roles in Bronze/Argent, 2 extras, a silver coach
                foreach (var role in ClutchDeck.Sim.Club.Roles)
                    cards.Add(new PackItem { Player = Pick(GameData.Players.Where(p => p.Role == role && p.Rarity != "Or").ToList(), r) });
                for (int i = 0; i < 2; i++)
                    cards.Add(new PackItem { Player = Pick(GameData.Players.Where(p => p.Rarity != "Or" && cards.All(c => c.Player?.Id != p.Id)).ToList(), r) });
                cards.Add(new PackItem { Staff = Pick(GameData.Staff.Where(s => s.Type == StaffType.Coach && s.Rarity == "Argent").ToList(), r) });
            }
            else
            {
                for (int i = 0; i < Size(kind); i++)
                {
                    if (r.NextDouble() < 0.15 && kind != PackKind.Bronze)
                    {   // staff card
                        var sr = kind == PackKind.Or && r.NextDouble() < 0.5 ? "Or" : r.NextDouble() < 0.5 ? "Argent" : "Bronze";
                        var sp = GameData.Staff.Where(s => s.Rarity == sr).ToList(); if (sp.Count == 0) sp = GameData.Staff.ToList();
                        cards.Add(new PackItem { Staff = Pick(sp, r) }); continue;
                    }
                    string rar;
                    if (kind == PackKind.Or) rar = i == 0 ? "Or" : r.NextDouble() < 0.3 ? "Or" : r.NextDouble() < 0.6 ? "Argent" : "Bronze";
                    else if (kind == PackKind.Argent) rar = i == 0 ? "Argent" : r.NextDouble() < 0.08 ? "Or" : r.NextDouble() < 0.5 ? "Argent" : "Bronze";
                    else rar = r.NextDouble() < 0.1 ? "Argent" : r.NextDouble() < 0.02 ? "Or" : "Bronze";
                    cards.Add(new PackItem { Player = Pick(Pool(rar), r) });
                }
            }
            // reveal order: worst first, best (the "walkout") last
            cards = cards.OrderBy(c => c.Player != null ? c.Player.Ovr : 0).ThenBy(c => c.Player == null ? 0 : 1).ToList();
            var seen = new HashSet<string>(club.Owned);
            foreach (var c in cards)
            {
                var id = c.Player?.Id ?? c.Staff.Id;
                if (seen.Contains(id)) { c.Duplicate = true; c.Sold = QuickSell(c.Rarity); club.Credits += c.Sold; }
                else { seen.Add(id); club.Owned.Add(id); }
            }
            club.PacksOpened++;
            return cards;
        }
    }
}
