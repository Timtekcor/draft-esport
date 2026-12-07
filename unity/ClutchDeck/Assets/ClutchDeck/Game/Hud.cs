// Broadcast HUD (IMGUI: works with any input backend). Scoreboard, radar, kill feed, team panels, caster subtitles,
// in-round calls, pre-round staff panel (buy + strategy), menus.
using System.Collections.Generic;
using System.Linq;
using ClutchDeck.Sim;
using ClutchDeck.Sim.V3;
using EvType = ClutchDeck.Sim.V3.EvType;
using Site = ClutchDeck.Sim.V3.Site;
using UnityEngine;
using Rect = UnityEngine.Rect;
using Util = ClutchDeck.Sim.V3.Util;

namespace ClutchDeck.Game
{
    public sealed partial class Game
    {
        readonly List<(float time, Ev3 e)> killFeed = new List<(float, Ev3)>();
        readonly List<CastLine> castShown = new List<CastLine>();
        readonly List<(float t, Side team, string text, string tag)> calls = new List<(float, Side, string, string)>();
        string feedNote; Outcome3 lastOutcome; string lastWinnerName; bool lastWasCt;
        int menuTeam = 0, menuOpp = 1; bool menuLong = true;

        void AddKill(Ev3 e) { killFeed.Add((Time.time, e)); if (killFeed.Count > 6) killFeed.RemoveAt(0); }

        // ---------- style
        float S => Screen.height / 1080f;
        static readonly Dictionary<Color, Texture2D> texCache = new Dictionary<Color, Texture2D>();
        static Texture2D Tex(Color c)
        {
            if (texCache.TryGetValue(c, out var t) && t != null) return t;
            t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; t.SetPixel(0, 0, c); t.Apply(); texCache[c] = t; return t;
        }
        static readonly Color Panel = new Color(0.06f, 0.07f, 0.09f, 0.82f), Panel2 = new Color(0.12f, 0.13f, 0.16f, 0.9f);
        static readonly Color Gold = new Color(1f, 0.82f, 0.35f), Dim = new Color(0.6f, 0.62f, 0.66f), Red = new Color(1f, 0.32f, 0.28f);
        GUIStyle label, button, title;
        void Styles()
        {
            int fs = Mathf.RoundToInt(18 * S);
            label = new GUIStyle(GUI.skin.label) { fontSize = fs, richText = true, wordWrap = false, alignment = TextAnchor.MiddleLeft };
            label.normal.textColor = Color.white;
            title = new GUIStyle(label) { fontSize = Mathf.RoundToInt(40 * S), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            button = new GUIStyle(GUI.skin.button) { fontSize = fs, richText = true, wordWrap = true, clipping = TextClipping.Clip };
            button.normal.background = Tex(Panel2); button.hover.background = Tex(new Color(0.22f, 0.24f, 0.3f, 0.95f)); button.active.background = Tex(new Color(0.35f, 0.3f, 0.15f, 1));
            button.normal.textColor = button.hover.textColor = button.active.textColor = Color.white;
            button.padding = new RectOffset(8, 8, 6, 6);
        }
        void Box(Rect r, Color c) { GUI.DrawTexture(r, Tex(c)); }
        void Text(Rect r, string s, int size = 18, TextAnchor a = TextAnchor.MiddleLeft, Color? col = null, bool bold = false, bool wrap = false)
        {
            var st = new GUIStyle(label) { fontSize = Mathf.RoundToInt(size * S), alignment = a, wordWrap = wrap, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal };
            st.normal.textColor = col ?? Color.white;
            GUI.Label(r, s, st);
        }
        bool Btn(Rect r, string s, bool selected = false)
        {
            var st = button;
            if (selected) { st = new GUIStyle(button); st.normal.background = Tex(new Color(0.55f, 0.42f, 0.12f, 0.95f)); }
            return GUI.Button(r, s, st);
        }
        Rect R(float x, float y, float w, float h) => new Rect(x * S, y * S, w * S, h * S);
        float SW => Screen.width / S;

        static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
        Color SideColor(Side s) => Flow != null && s == Flow.TSide ? Look.TeamCorsaires : Look.TeamSentinelles;
        static string WeaponName(Weapon w) => w == Weapon.rifle ? "Vanguard" : w == Weapon.awp ? "Longbow" : w == Weapon.smg ? "Wasp" : "Talon";

        void OnGUI()
        {
            Styles();
            Keys();
            switch (Phase)
            {
                case Phase.Menu: return;   // club screens are uGUI (Meta)
                case Phase.End: DrawEnd(); return;
            }
            if (Phase != Phase.PreRound) DrawLabels();   // at spawn the ten tags pile up on each other
            DrawScoreboard();
            DrawRadar();
            DrawKillFeed();
            DrawTeams();
            if (Phase == Phase.Live || Phase == Phase.PostRound) { DrawCaster(); DrawCalls(); }
            if (Phase == Phase.Live) DrawDecision();
            if (Phase == Phase.PreRound) DrawPreRound();
            if (Phase == Phase.PostRound) DrawPostRound();
            if (Phase != Phase.PreRound || Spectator && !autoplay) DrawControls();
        }

        void Keys()
        {
            var e = Event.current; if (e.type != EventType.KeyDown) return;
            switch (e.keyCode)
            {
                case KeyCode.Space: Paused = !Paused; e.Use(); break;
                case KeyCode.C: cam.Mode = (CamMode)(((int)cam.Mode + 1) % 3); e.Use(); break;
                case KeyCode.Tab: cam.Mode = CamMode.Follow; followIdx = NextAlive(followIdx); e.Use(); break;
                case KeyCode.Alpha1: Speed = 1; Highlights = false; e.Use(); break;
                case KeyCode.Alpha2: Speed = 2; Highlights = false; e.Use(); break;
                case KeyCode.Alpha3: Speed = 4; Highlights = false; e.Use(); break;
                case KeyCode.H: Highlights = !Highlights; e.Use(); break;
            }
        }

        // ---------- menu
        void DrawMenu()
        {
            Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.35f));
            float cx = SW / 2;
            Box(R(cx - 560, 50, 1120, 720), new Color(0.03f, 0.035f, 0.05f, 0.82f));
            Text(R(cx - 400, 70, 800, 70), "CLUTCHDECK", 64, TextAnchor.MiddleCenter, Gold, true);
            Text(R(cx - 400, 140, 800, 34), "Slice 0.3  ·  Citadelle  ·  match commenté", 22, TextAnchor.MiddleCenter, new Color(0.8f, 0.82f, 0.86f));
            var names = MatchFlow.TeamNames;
            Text(R(cx - 520, 210, 500, 30), "Ton club", 22, TextAnchor.MiddleLeft, Gold, true);
            Text(R(cx + 20, 210, 500, 30), "Adversaire", 22, TextAnchor.MiddleLeft, Gold, true);
            for (int i = 0; i < names.Length; i++)
            {
                float y = 250 + (i / 2) * 58, xo = (i % 2) * 250;
                if (Btn(R(cx - 520 + xo, y, 240, 50), names[i], menuTeam == i)) { menuTeam = i; if (menuOpp == i) menuOpp = (i + 1) % names.Length; }
                if (Btn(R(cx + 20 + xo, y, 240, 50), names[i], menuOpp == i) && i != menuTeam) menuOpp = i;
            }
            float y2 = 250 + ((names.Length + 1) / 2) * 58 + 20;
            if (Btn(R(cx - 520, y2, 240, 50), "Format court (7 rounds)", !menuLong)) menuLong = false;
            if (Btn(R(cx - 270, y2, 240, 50), "Format complet (13)", menuLong)) menuLong = true;
            if (Btn(R(cx + 20, y2, 240, 50), Spectator ? "Mode spectateur : oui" : "Mode spectateur : non", Spectator)) Spectator = !Spectator;
            if (Btn(R(cx - 200, y2 + 90, 400, 70), "<b>LANCER LE MATCH</b>")) StartMatch(names[menuTeam], names[menuOpp], menuLong ? 12 : 6);
            Text(R(cx - 500, y2 + 180, 1000, 60), "Tu es le staff de ton club : avant chaque round, choisis l'achat et la stratégie. Pendant le round, l'IGL te demande les appels importants.\nEspace : pause   ·   1/2/3 : vitesse   ·   C : caméra   ·   Tab : suivre un joueur", 17, TextAnchor.UpperCenter, new Color(0.8f, 0.82f, 0.86f), false, true);
        }

        // ---------- top scoreboard
        void DrawScoreboard()
        {
            float cx = SW / 2, w = 760;
            Box(R(cx - w / 2, 12, w, 64), Panel);
            for (int s = 0; s < 2; s++)
            {
                var side = (Side)s; var col = SideColor(side); bool left = s == 0;
                Box(R(left ? cx - w / 2 : cx + w / 2 - 6, 12, 6, 64), col);
                string tag = side == Flow.CtSide ? "CT" : "T";
                Text(R(left ? cx - w / 2 + 16 : cx + 80, 14, 230, 36), $"<b>{Flow.Teams[s].Name}</b>", 24, left ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                Text(R(left ? cx - w / 2 + 16 : cx + 80, 46, 230, 24), $"{tag} · ${Flow.AvgMoney(side)} moy.", 15, left ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, col);
                Text(R(left ? cx - 150 : cx + 70, 12, 80, 64), $"<b>{Flow.Score[s]}</b>", 40, TextAnchor.MiddleCenter, Color.white);
            }
            string clock; Color cc = Color.white;
            string sub = $"Round {Mathf.Min(Flow.Round + 1, 99)}"; Color sc = Dim;
            if (Phase == Phase.Live && planted) { float left = Mathf.Max(0, 40f - (SimT - PlantT())); clock = $"{left:0.0}"; cc = Red; sub = "BOMBE POSÉE"; sc = Red; }
            else if (Phase == Phase.Live) { float left = Mathf.Max(0, (float)Round3.ROUND_TIME - SimT); clock = $"{(int)left / 60}:{(int)left % 60:00}"; }
            else clock = Phase == Phase.PreRound ? "ACHATS" : "FIN";
            Text(R(cx - 70, 14, 140, 36), $"<b>{clock}</b>", 26, TextAnchor.MiddleCenter, cc);
            Text(R(cx - 70, 48, 140, 24), sub, 15, TextAnchor.MiddleCenter, sc, sc == Red);
        }
        float PlantT() { foreach (var e in pb.Events) if (e.Type == EvType.plant && e.T <= SimT) return (float)e.T; return SimT; }

        // ---------- radar
        void DrawRadar()
        {
            float size = 300; var r = R(14, 14, size, size);
            Box(r, Panel);
            if (map.Radar != null) GUI.DrawTexture(r, map.Radar, ScaleMode.StretchToFill, true);
            Vector2 P(Vector3 w) { var g = map.G(w); return new Vector2(r.x + g.x / Geo.W * r.width, r.y + g.y / Geo.H * r.height); }
            if (pb != null && Phase != Phase.PreRound)
                foreach (var e in pb.Events)
                    if (e.Type == EvType.util && e.Util == Util.smoke && e.Land <= SimT && e.Land + P3.Default.SmokeT > SimT)
                    { var p = P(map.W(e.At)); float rad = (float)P3.Default.SmokeR / Geo.W * r.width; Box(new Rect(p.x - rad, p.y - rad, rad * 2, rad * 2), new Color(0.9f, 0.9f, 0.9f, 0.55f)); }
            foreach (var a in actors)
            {
                if (a == null) continue;
                var p = P(a.transform.position); float d = 9 * S;
                if (a.Alive) { Box(new Rect(p.x - d / 2 - 1, p.y - d / 2 - 1, d + 2, d + 2), Color.black); Box(new Rect(p.x - d / 2, p.y - d / 2, d, d), a.TeamColor); }
                else Text(new Rect(p.x - 8 * S, p.y - 10 * S, 16 * S, 20 * S), "x", 16, TextAnchor.MiddleCenter, new Color(a.TeamColor.r, a.TeamColor.g, a.TeamColor.b, 0.7f), true);
            }
            if (planted && Phase != Phase.PreRound) { var p = P(bombPos); Text(new Rect(p.x - 10 * S, p.y - 12 * S, 20 * S, 24 * S), "◆", 20, TextAnchor.MiddleCenter, Red); }
            Text(new Rect(r.x + 6 * S, r.y + 2 * S, 40 * S, 24 * S), "<b>A</b>", 18, TextAnchor.MiddleLeft, Gold);
            Text(new Rect(r.xMax - 30 * S, r.y + 2 * S, 24 * S, 24 * S), "<b>B</b>", 18, TextAnchor.MiddleRight, Gold);
        }

        // ---------- kill feed
        void DrawKillFeed()
        {
            float y = 14;
            for (int i = killFeed.Count - 1; i >= 0; i--)
            {
                var (time, e) = killFeed[i];
                if (Time.time - time > 7f) continue;
                string k = Flow.Teams[(int)e.KillerTeam].Players[e.KillerIdx].Pseudo, v = Flow.Teams[(int)e.VictimTeam].Players[e.VictimIdx].Pseudo;
                string extra = (e.Trade ? "  <color=#9fd>échange</color>" : "") + (e.Flashed ? "  <color=#ffe>aveuglé</color>" : "") + (string.IsNullOrEmpty(e.Through) ? "" : $"  <color=#999>· {e.Through}</color>");
                string s = $"<color={Hex(SideColor(e.KillerTeam))}><b>{k}</b></color>  <color=#bbb>[{WeaponName(e.Weapon)}]</color>  <color={Hex(SideColor(e.VictimTeam))}>{v}</color>{extra}";
                float w = 470;
                Box(R(SW - w - 14, y, w, 32), Panel);
                Text(R(SW - w - 4, y, w - 20, 32), s, 17, TextAnchor.MiddleRight);
                y += 36;
            }
        }

        // ---------- team panels
        void DrawTeams()
        {
            for (int s = 0; s < 2; s++)
            {
                var side = (Side)s; var t = Flow.Teams[s]; bool left = s == 0; var col = SideColor(side);
                float w = 360, x = left ? 14 : SW - w - 14, y0 = 1080 - 14 - 5 * 40 - 34;
                Box(R(x, y0, w, 34), Panel2);
                Box(R(left ? x : x + w - 5, y0, 5, 34 + 5 * 40), col);
                Text(R(x + 14, y0, w - 28, 34), $"<b>{t.Name}</b>  <color=#aaa>{(side == Flow.CtSide ? "Sentinelles · CT" : "Corsaires · T")}</color>", 18, left ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                for (int i = 0; i < 5; i++)
                {
                    var a = actors[s * 5 + i]; bool alive = a == null || a.Alive || Phase == Phase.PreRound;
                    float y = y0 + 34 + i * 40;
                    Box(R(x, y, w, 38), alive ? Panel : new Color(0.16f, 0.07f, 0.07f, 0.88f));
                    string wpn = Phase == Phase.PreRound ? "" : (loadouts != null ? WeaponName(loadouts[s][i].Weapon) : "");
                    string nick = alive ? $"<b>{t.Players[i].Pseudo}</b>" : $"<color=#d9a0a0>× {t.Players[i].Pseudo}</color>";
                    string role = t.Players[i].Role.ToString();
                    string info = $"{nick} <size={Mathf.RoundToInt(13 * S)}><color=#999>{role}</color></size>";
                    string stats = $"<color=#ccc>{wpn}</color>   {t.Kills[i]}/{t.Deaths[i]}   <color=#8d8>${t.Money[i]}</color>";
                    Text(R(x + 14, y, w - 28, 38), left ? info : stats, 17, TextAnchor.MiddleLeft);
                    Text(R(x + 14, y, w - 28, 38), left ? stats : info, 17, TextAnchor.MiddleRight);
                }
            }
        }

        // ---------- caster
        void DrawCaster()
        {
            if (pb == null) return;
            foreach (var l in pb.Lines) if (l.T <= SimT && !castShown.Contains(l)) { castShown.Add(l); if (castShown.Count > 30) castShown.RemoveAt(0); }
            var recent = castShown.Where(l => SimT - l.T < 7f || Phase == Phase.PostRound).Reverse().Take(2).Reverse().ToList();
            if (recent.Count == 0) return;
            float w = 980, x = SW / 2 - w / 2, y = 1080 - 30 - recent.Count * 42;
            foreach (var l in recent)
            {
                bool max = l.Who == Speaker.cast;
                Box(R(x, y, w, 38), Panel);
                Box(R(x, y, 92, 38), max ? new Color(0.75f, 0.2f, 0.18f, 0.95f) : new Color(0.2f, 0.42f, 0.75f, 0.95f));
                Text(R(x, y, 92, 38), $"<b>{(max ? "MAX" : "LÉA")}</b>", 17, TextAnchor.MiddleCenter);
                Text(R(x + 104, y, w - 114, 38), l.Hype >= 2 ? $"<b>{l.Text}</b>" : l.Text, l.Hype >= 2 ? 20 : 18);
                y += 42;
            }
        }

        // ---------- calls (IGL / strategy)
        void DrawCalls()
        {
            float y = 340;
            if (SimT < 7f)
            {
                Side T = Flow.TSide, C = Flow.CtSide;
                bool showT = Spectator || Flow.Human == T, showC = Spectator || Flow.Human == C;
                if (showT) { Box(R(14, y, 300, 52), Panel); Text(R(24, y, 290, 52), $"<color={Hex(Look.TeamCorsaires)}><b>T</b></color> · {tStrat.Label}", 16, TextAnchor.MiddleLeft, null, false, true); y += 56; }
                if (showC) { Box(R(14, y, 300, 52), Panel); Text(R(24, y, 290, 52), $"<color={Hex(Look.TeamSentinelles)}><b>CT</b></color> · {ctSetup.Label}", 16, TextAnchor.MiddleLeft, null, false, true); y += 56; }
            }
            foreach (var c in calls.Where(c => SimT - c.t < 5f && c.tag != "strat" && c.tag != "setup").Reverse().Take(2))
            {
                Box(R(14, y, 300, 44), Panel);
                Text(R(24, y, 290, 44), $"<color={Hex(SideColor(c.team))}>IGL</color> {c.text}", 15, TextAnchor.MiddleLeft, null, false, true); y += 48;
            }
        }

        // ---------- in-round decision
        static string OptLabel(string o) => o == "A" ? "Site A" : o == "B" ? "Site B" : o == "rotate" ? "Faire tourner" : o == "hold" ? "Tenir les positions" : o == "save" ? "Sauver les armes" : o == "play" ? "Jouer le round" : o;
        void DrawDecision()
        {
            var d = pb.Decision;
            if (d == null || Spectator || SimT < (float)d.T) return;
            float w = 700, x = SW / 2 - w / 2, y = 380;
            Box(R(x, y, w, 190), new Color(0.05f, 0.05f, 0.07f, 0.92f));
            Box(R(x, y, w, 5), Gold);
            Text(R(x + 20, y + 12, w - 40, 30), "<b>APPEL DE L'IGL</b>  <color=#aaa>(le jeu est en pause)</color>", 20, TextAnchor.MiddleLeft, Gold);
            Text(R(x + 20, y + 46, w - 40, 64), d.Prompt, 19, TextAnchor.UpperLeft, null, false, true);
            for (int i = 0; i < d.Options.Length; i++)
                if (Btn(R(x + 20 + i * (w - 40) / d.Options.Length, y + 120, (w - 40) / d.Options.Length - 10, 54), $"<b>{OptLabel(d.Options[i])}</b>")) pb.Answer(d.Options[i]);
        }

        // ---------- pre-round staff panel
        static string BuyLabel(Buy b) => b == Buy.Full ? "Achat complet" : b == Buy.Force ? "Force buy" : b == Buy.Eco ? "Éco (on économise)" : "Round pistolet";
        void DrawPreRound()
        {
            float cx = SW / 2;
            Text(R(cx - 400, 104, 800, 50), $"<b>ROUND {Flow.Round + 1}</b>" + (Flow.IsPistol ? "  ·  pistolet" : ""), 30, TextAnchor.MiddleCenter);
            if (Spectator && !autoplay) return;   // autoplay shows the staff panel (AI picks) for the screenshots
            Side me = Flow.Human; bool ct = me == Flow.CtSide;
            float w = 900, x = cx - w / 2, y = 160;
            Box(R(x, y, w, 610), new Color(0.05f, 0.05f, 0.07f, 0.9f));
            Box(R(x, y, w, 5), ct ? Look.TeamSentinelles : Look.TeamCorsaires);
            Text(R(x + 24, y + 14, w - 48, 34), $"<b>{Flow.Teams[(int)me].Name}</b> joue <b>{(ct ? "CT (Sentinelles, défense)" : "T (Corsaires, attaque)")}</b>   ·   argent moyen <color=#8d8>${Flow.AvgMoney(me)}</color>", 20);
            Text(R(x + 24, y + 56, 200, 30), "<b>Achat</b>", 18, TextAnchor.MiddleLeft, Gold);
            var options = Flow.IsPistol ? new[] { Buy.Pistol } : new[] { Buy.Full, Buy.Force, Buy.Eco };
            var rec = Flow.Recommend(me);
            for (int i = 0; i < options.Length; i++)
                if (Btn(R(x + 24 + i * 290, y + 90, 280, 46), BuyLabel(options[i]) + (options[i] == rec ? "  <color=#9f9>(conseillé)</color>" : ""), buys[(int)me] == options[i])) buys[(int)me] = options[i];
            Text(R(x + 24, y + 150, 400, 30), ct ? "<b>Placement défensif</b>" : "<b>Stratégie d'attaque</b>", 18, TextAnchor.MiddleLeft, Gold);
            float yy = y + 186;
            if (ct)
                foreach (var s in Data.CtSetups) { if (Btn(R(x + 24, yy, w - 48, 58), $"<b>{s.Label}</b>\n<size={Mathf.RoundToInt(14 * S)}><color=#bbb>{s.Desc}</color></size>", ctSetupId == s.Id)) ctSetupId = s.Id; yy += 64; }
            else
                foreach (var s in Data.TStrats) { if (Btn(R(x + 24, yy, w - 48, 46), $"<b>{s.Label}</b>{(s.Eco ? "  <color=#fc8>(jouable en éco)</color>" : "")}  <size={Mathf.RoundToInt(14 * S)}><color=#bbb>{s.Desc}</color></size>", tStratId == s.Id)) tStratId = s.Id; yy += 50; }
            if (Btn(R(cx - 170, y + 620, 340, 60), "<b>LANCER LE ROUND</b>")) LaunchRound();
            if (Btn(R(cx + 190, y + 620, 260, 60), timeoutsLeft > 0 ? (BoostNext ? "<b>Temps mort pris</b>" : $"Temps mort ({timeoutsLeft})") : "Plus de temps mort", BoostNext) && !BoostNext) UseTimeout();
            if (!BoostNext && timeoutsLeft > 0 && Flow.Teams[(int)Flow.Human].LossStreak >= 2) Text(R(cx + 190, y + 684, 260, 30), "<color=#fd8>Conseillé : série de défaites</color>", 15, TextAnchor.MiddleCenter);
        }

        void DrawPostRound()
        {
            if (lastOutcome == null) return;
            float cx = SW / 2;
            string why = lastOutcome.Reason == Reason3.bombe ? "la bombe a explosé" : lastOutcome.Reason == Reason3.defuse ? "bombe désamorcée" : lastOutcome.Reason == Reason3.temps ? "temps écoulé" : "équipe adverse éliminée";
            Box(R(cx - 420, 330, 840, 120), new Color(0.04f, 0.04f, 0.05f, 0.9f));
            Box(R(cx - 420, 330, 840, 6), lastWasCt ? Look.TeamSentinelles : Look.TeamCorsaires);
            Text(R(cx - 420, 345, 840, 56), $"<b>{lastWinnerName.ToUpperInvariant()} REMPORTE LE ROUND</b>", 34, TextAnchor.MiddleCenter);
            Text(R(cx - 420, 400, 840, 36), $"{why}  ·  {Flow.Teams[0].Name} {Flow.Score[0]} - {Flow.Score[1]} {Flow.Teams[1].Name}" + (Flow.Round == Flow.Half ? "  ·  <color=#fd8>changement de camp</color>" : ""), 20, TextAnchor.MiddleCenter, Dim);
        }

        void DrawEnd()
        {
            Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.55f));
            float cx = SW / 2;
            int w = Flow.Score[0] > Flow.Score[1] ? 0 : 1;
            Text(R(cx - 500, 120, 1000, 70), $"<b>VICTOIRE DE {Flow.Teams[w].Name.ToUpperInvariant()}</b>", 54, TextAnchor.MiddleCenter, Gold);
            Text(R(cx - 500, 200, 1000, 60), $"{Flow.Teams[0].Name}  {Flow.Score[0]} - {Flow.Score[1]}  {Flow.Teams[1].Name}", 34, TextAnchor.MiddleCenter);
            float y = 300;
            var all = new List<(string nick, string team, int k, int d)>();
            for (int s = 0; s < 2; s++) for (int i = 0; i < 5; i++) all.Add((Flow.Teams[s].Players[i].Pseudo, Flow.Teams[s].Name, Flow.Teams[s].Kills[i], Flow.Teams[s].Deaths[i]));
            var mvp = all.OrderByDescending(p => p.k - p.d * 0.5).First();
            Text(R(cx - 500, y, 1000, 40), $"MVP : <b>{mvp.nick}</b> ({mvp.team}) · {mvp.k} kills / {mvp.d} morts", 24, TextAnchor.MiddleCenter, Gold); y += 60;
            foreach (var p in all.OrderByDescending(p => p.k))
            {
                Box(R(cx - 300, y, 600, 34), Panel);
                Text(R(cx - 290, y, 580, 34), $"<b>{p.nick}</b> <color=#999>{p.team}</color>", 18);
                Text(R(cx - 290, y, 580, 34), $"{p.k} / {p.d}", 18, TextAnchor.MiddleRight); y += 38;
            }
            if (Btn(R(cx - 150, y + 20, 300, 60), "<b>CONTINUER</b>")) FinishMatch();
        }

        void DrawControls()
        {
            float cx = SW / 2, y = 82;
            string[] sp = { "x1", "x2", "x4" }; float[] v = { 1, 2, 4 };
            if (Btn(R(cx - 384, y, 150, 32), "Temps forts", Highlights)) Highlights = !Highlights;
            for (int i = 0; i < 3; i++) if (Btn(R(cx - 230 + i * 54, y, 50, 32), sp[i], !Highlights && Mathf.Approximately(Speed, v[i]))) { Speed = v[i]; Highlights = false; }
            if (Phase == Phase.Live && pb != null && pb.Decision == null && Btn(R(cx - 384, y + 36, 150, 32), Skipping ? "On avance..." : "Passer le round", Skipping)) Skipping = true;
            if (Btn(R(cx - 64, y, 90, 32), Paused ? "Reprendre" : "Pause", Paused)) Paused = !Paused;
            string[] cm = { "Réalisateur", "Vue carte", "Joueur" };
            if (Btn(R(cx + 32, y, 196, 32), "Caméra : " + cm[(int)cam.Mode])) { cam.Mode = (CamMode)(((int)cam.Mode + 1) % 3); }
            if (cam.Mode == CamMode.Follow && Btn(R(cx + 232, y, 90, 32), "Suivant")) followIdx = NextAlive(followIdx);
        }

        void DrawLabels()
        {
            var c = cam.Cam; if (c == null) return;
            foreach (var a in actors)
            {
                if (a == null || !a.Alive) continue;
                var sp = c.WorldToScreenPoint(a.LabelPos);
                if (sp.z < 0) continue;
                float w = 120 * S, h = 22 * S; var r = new Rect(sp.x - w / 2, Screen.height - sp.y - h, w, h);
                // dark tag with a team-colour bar: readable on any floor colour
                float tw = (a.Nick.Length * 9 + 16) * S; var tag = new Rect(sp.x - tw / 2, r.y, tw, h);
                Box(tag, new Color(0.04f, 0.05f, 0.07f, 0.78f)); Box(new Rect(tag.x, tag.yMax - 3 * S, tag.width, 3 * S), a.TeamColor);
                Text(tag, $"<b>{a.Nick}</b>", 14, TextAnchor.MiddleCenter, Color.white);
            }
        }
    }
}
