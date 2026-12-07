// French esport caster for engine v3 (Max: play-by-play, Léa: analyst). Port of packages/sim/src/v3/caster.ts (keep in exact parity).
using System;
using System.Collections.Generic;

namespace ClutchDeck.Sim.V3
{
    public enum Speaker { cast, analyste }
    public sealed class CastLine { public double T; public Speaker Who; public string Text; public int Hype; }
    public sealed class CastContext
    {
        public string[] TeamNames = new string[2]; public PlayerCard[][] Players = new PlayerCard[2][];
        public Side CtSide; public int Round; public int[] Score = new int[2]; public string TStrat, CtSetup;
        public bool EcoT, EcoCT; public Side? MatchPoint; public int Seed;
    }

    public sealed class Caster
    {
        static readonly Dictionary<Weapon, string> WEAPON = new Dictionary<Weapon, string> { [Weapon.rifle] = "au fusil", [Weapon.awp] = "à l'AWP", [Weapon.smg] = "à la SMG", [Weapon.pistol] = "au pistolet" };
        static readonly Dictionary<string, string> AT = new Dictionary<string, string>
        {
            ["Spawn T"] = "au spawn T", ["Extérieur long"] = "à l'extérieur du long", ["Long A"] = "dans le long", ["Fosse"] = "dans la fosse", ["Site A"] = "sur le site A",
            ["Rampe A"] = "sur la rampe", ["Court A"] = "au court", ["Haut mid"] = "en haut du mid", ["Mid"] = "au mid", ["Mid CT"] = "au mid côté CT", ["Allée CT"] = "dans l'allée CT",
            ["Spawn CT"] = "au spawn CT", ["Connecteur"] = "au connecteur", ["Site B"] = "sur le site B", ["Tunnels haut"] = "dans les tunnels du haut", ["Tunnels"] = "dans les tunnels", ["Portes B"] = "aux portes B",
        };
        static string At(string area) => area != null && AT.TryGetValue(area, out var s) ? s : "";

        readonly CastContext ctx; readonly Rng rng; readonly List<CastLine> lines = new List<CastLine>();
        double lastT = -9, lastAnalyst = -20; readonly bool[][] alive = { new[] { true, true, true, true, true }, new[] { true, true, true, true, true } };
        readonly Dictionary<string, int> kills = new Dictionary<string, int>();
        bool firstBlood, execCalled, planted, clutchSaid; double plantT; readonly Side T, C; double burstT = -9; int burstN;

        public Caster(CastContext c)
        {
            ctx = c; rng = new Rng((uint)(c.Seed ^ 0x5eed));
            C = c.CtSide; T = c.CtSide == Side.A ? Side.B : Side.A;
        }

        T Pick<T>(params T[] xs) => xs[(int)Math.Floor(rng.Next() * xs.Length)];
        string Nick(Side s, int i) { var p = ctx.Players[(int)s]; return i < p.Length && p[i] != null ? p[i].Pseudo : $"J{i + 1}"; }
        string Team(Side s) => ctx.TeamNames[(int)s];
        int N(Side s) { int n = 0; foreach (var b in alive[(int)s]) if (b) n++; return n; }
        void Say(double t, Speaker who, string text, int hype = 1, bool force = false)
        {
            if (who == Speaker.analyste) { if (!force && t - lastAnalyst < 8) return; lastAnalyst = t; }
            else { if (!force && t - lastT < (hype >= 2 ? 0.6 : 2.2)) return; lastT = t; }
            lines.Add(new CastLine { T = Round3.R2(t), Who = who, Text = text, Hype = hype });
        }
        List<CastLine> Flush() { var r = new List<CastLine>(lines); lines.Clear(); return r; }

        public List<CastLine> Intro()
        {
            int sT = ctx.Score[(int)T], sC = ctx.Score[(int)C];
            string lead = sT == sC ? $"égalité {sT} partout" : sT > sC ? $"{Team(T)} mène {sT} à {sC}" : $"{Team(C)} mène {sC} à {sT}";
            Say(-12, Speaker.cast, $"Round {ctx.Round}, {lead}. {Team(T)} en attaque, {Team(C)} en défense.", 1, true);
            if (ctx.MatchPoint.HasValue) Say(-9, Speaker.cast, $"Balle de match pour {Team(ctx.MatchPoint.Value)} !", 2, true);
            if (ctx.EcoT) Say(-6, Speaker.analyste, Pick($"{Team(T)} n'achète que des pistolets. Il faudra jouer serré, rester groupés et chercher les trades.", $"Round éco côté {Team(T)}. Avec des pistolets, la seule chance c'est la surprise et le nombre."), 0, true);
            else if (ctx.EcoCT) Say(-6, Speaker.analyste, $"{Team(C)} est à court d'argent et joue avec des pistolets : c'est le moment d'exécuter proprement.", 0, true);
            else Say(-6, Speaker.analyste, Pick("Achat complet des deux côtés : fusils, gilets et toute la panoplie d'utilitaires.", "Tout le monde a les moyens ce round-ci, on va voir de vraies exécutions."), 0, true);
            return Flush();
        }

        public List<CastLine> Feed(Ev3 e)
        {
            switch (e.Type)
            {
                case EvType.call:
                    if (e.Tag == "strat")
                    {
                        var s = Array.Find(Data.TStrats, x => x.Id == ctx.TStrat);
                        if (s != null && s.CallAt.HasValue) Say(2, Speaker.analyste, "Ils partent sur un default : prise de contrôle de la carte, l'IGL décidera plus tard du site selon les infos.", 0, true);
                        else if (s != null && (s.Id == "rushB" || s.Id == "contactA")) Say(2, Speaker.analyste, s.Id == "rushB" ? "Tout le monde court vers les tunnels : c'est un rush, pas de temps à perdre." : "Ils avancent au pas, sans bruit : on cherche le contact pour trader.", 0, true);
                        else Say(2, Speaker.analyste, Pick("Placement calme côté attaque, ils attendent leur moment.", "Pas de précipitation en attaque, ils récoltent des infos avant de s'engager."), 0, true);
                    }
                    else if (e.Tag == "setup")
                    {
                        var s = Array.Find(Data.CtSetups, x => x.Id == ctx.CtSetup);
                        if (s != null && s.Id != "standard") Say(6, Speaker.analyste, $"En défense, {Team(C)} joue « {s.Label} ». {s.Desc}", 0, true);
                    }
                    else if (e.Tag == "call") Say(e.T, Speaker.cast, $"{e.Text} ! {Team(T)} se regroupe pour l'exécution.", 2);
                    else if (e.Tag == "rotate") Say(e.T, Speaker.cast, Pick($"{Team(C)} lit l'attaque et fait tourner ses joueurs !", "Rotation ! Les défenseurs ont senti le coup."), 1);
                    else if (e.Tag == "hold") Say(e.T, Speaker.analyste, "Les défenseurs restent en place : ils ne veulent pas tomber dans une feinte.", 0);
                    else if (e.Tag == "late") Say(e.T, Speaker.cast, "Le temps file ! Les attaquants doivent y aller maintenant.", 2);
                    else if (e.Tag == "defusing") Say(e.T, Speaker.cast, Pick("Il touche la bombe !", "Le désamorçage commence !"), 3);
                    else if (e.Tag == "save") Say(e.T, Speaker.analyste, e.Team == C ? "Ils sauvent les armes : perdre le round, mais garder l'économie pour le suivant." : "Le dernier attaquant se replie pour garder son fusil.", 0);
                    break;
                case EvType.util:
                    if (e.Team != T) break;
                    if (e.T - burstT < 3) burstN++; else { burstT = e.T; burstN = 1; }
                    if (burstN == 3 && !execCalled)
                    {
                        execCalled = true;
                        var s = Array.Find(Data.TStrats, x => x.Id == ctx.TStrat);
                        Say(e.T, Speaker.cast, "Les fumées tombent… c'est l'exécution !", 2);
                        if (s != null) Say(e.T + 3, Speaker.analyste, s.Desc, 0);
                    }
                    break;
                case EvType.kill:
                {
                    Side kSide = e.KillerTeam, vSide = e.VictimTeam;
                    alive[(int)vSide][e.VictimIdx] = false;
                    string key = (kSide == Side.A ? "A" : "B") + e.KillerIdx;
                    kills.TryGetValue(key, out var nk); nk++; kills[key] = nk;
                    string k = Nick(kSide, e.KillerIdx), v = Nick(vSide, e.VictimIdx), w = WEAPON[e.Weapon];
                    if (nk == 5) { Say(e.T, Speaker.cast, $"ACE ! {k} les a tous éliminés ! Incroyable !", 3, true); break; }
                    if (nk == 4) { Say(e.T, Speaker.cast, $"Quatre ! {k} est en feu !", 3, true); break; }
                    if (nk == 3) { Say(e.T, Speaker.cast, $"Et de trois pour {k} !", 3, true); break; }
                    if (nk == 2 && firstBlood && !e.Trade) { Say(e.T, Speaker.cast, Pick($"Doublé pour {k} ! {v} tombe à son tour.", $"{k} enchaîne, {v} est le deuxième !"), 2, true); Situation(e.T); break; }
                    if (!firstBlood)
                    {
                        firstBlood = true;
                        Say(e.T, Speaker.cast, Pick($"Premier sang ! {k} élimine {v} {w} {At(e.Through)}.", $"{k} ouvre le round : {v} tombe {At(e.Through)}."), 2, true);
                        if (kSide == C) Say(e.T + 2.5, Speaker.analyste, "Une ouverture côté défense, c'est énorme : l'attaque joue maintenant à quatre contre cinq.", 0);
                        else Say(e.T + 2.5, Speaker.analyste, "L'attaque prend l'avantage numérique : un défenseur en moins, c'est un site plus facile.", 0);
                    }
                    else if (e.Trade) Say(e.T, Speaker.cast, Pick($"{k} trade immédiatement !", $"Échange ! {k} venge son coéquipier."), 2, true);
                    else if (e.Flashed) Say(e.T, Speaker.cast, $"{v} est aveuglé, {k} en profite !", 2, true);
                    else if (e.Weapon == Weapon.awp) Say(e.T, Speaker.cast, Pick($"Coup de sniper de {k} ! {v} ne l'a pas vu venir.", $"L'AWP de {k} claque, {v} au tapis {At(e.Through)}."), 2, true);
                    else Say(e.T, Speaker.cast, Pick($"{k} sur {v}, {At(e.Through)}.", $"{k} élimine {v} {At(e.Through)}.", $"{v} tombe face à {k}."), 1, true);
                    Situation(e.T);
                    break;
                }
                case EvType.plant:
                {
                    planted = true; plantT = e.T;
                    int left = N(T), right = N(C);
                    Say(e.T, Speaker.cast, $"La bombe est posée sur {(e.Site == Site.A ? "A" : "B")} ! {left} contre {right}, 40 secondes au compteur.", 2, true);
                    Say(e.T + 3, Speaker.analyste, left >= right ? "Les attaquants se replacent pour surveiller la bombe : chaque angle compte maintenant." : "Ils ont posé, mais en infériorité : il faudra défendre la bombe à distance.", 0);
                    break;
                }
                case EvType.defuse:
                {
                    double left = plantT + 40 - e.T;
                    Say(e.T, Speaker.cast, left < 3 ? $"Désamorcée sur le fil, il restait {left.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} seconde{(left >= 2 ? "s" : "")} !" : e.Kit ? "Désamorcée avec le kit ! Les défenseurs sauvent le round !" : "Désamorcée sans kit, les défenseurs reprennent le site !", 3, true);
                    break;
                }
                case EvType.end:
                {
                    string who = Team(e.Winner);
                    string txt = e.Reason == Reason3.bombe ? $"Boum ! La bombe explose, round pour {who}." : e.Reason == Reason3.temps ? $"Le temps est écoulé, {who} tient le round." : e.Reason == Reason3.defuse ? $"Round pour {who}." : $"{who} remporte le round par élimination.";
                    Say(e.T + 0.5, Speaker.cast, txt, 2, true);
                    break;
                }
            }
            return Flush();
        }

        void Situation(double t)
        {
            int nt = N(T), nc = N(C);
            if (clutchSaid) return;
            foreach (var s in new[] { T, C })
            {
                int me = N(s), them = N(s == T ? C : T);
                if (me == 1 && them >= 1)
                {
                    int idx = Array.IndexOf(alive[(int)s], true);
                    clutchSaid = true;
                    Say(t + 1.2, Speaker.cast, $"{Nick(s, idx)} se retrouve seul contre {them}… c'est un 1 contre {them} !", 2, true);
                    if (them >= 2) Say(t + 4, Speaker.analyste, "En clutch, il faut isoler les duels un par un et jouer avec le bruit et le temps.", 0);
                    return;
                }
            }
            if (!planted && nt + nc <= 7 && t - lastAnalyst > 10) Say(t + 2, Speaker.analyste, $"On est à {nt} contre {nc}. {(nt > nc ? "L'attaque a l'avantage, elle doit poser vite." : nt < nc ? "La défense est en contrôle, elle peut attendre." : "Tout est encore possible.")}", 0);
        }
    }
}
