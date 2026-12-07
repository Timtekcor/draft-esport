// Club screens (uGUI): welcome + starter pack, hub, pack store, pack opening with walkout, team builder, collection, league table.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ClutchDeck.Sim;
using UnityEngine;
using UnityEngine.UI;
using Random = System.Random;

namespace ClutchDeck.Game
{
    public sealed class Meta : MonoBehaviour
    {
        public static Meta I;
        public MyClub Club;
        public bool Busy;                     // an animation is running (autoplay waits on it)
        public string Screen = "";
        RectTransform root, screen;
        Text creditsText;
        readonly Random rng = new Random(Environment.TickCount);
        public bool NoSave;                   // autoplay test: never touch the real save

        void Awake() { I = this; }

        public void Show()
        {
            if (root == null) { root = Ui.Stretch(Ui.Root, "Meta"); }
            root.gameObject.SetActive(true);
            if (Club == null && !NoSave) Club = MyClub.Load();
            if (Club == null) Welcome(); else Hub();
        }
        public void Hide() { if (root != null) root.gameObject.SetActive(false); }
        void Save() { if (!NoSave) Club.Save(); }

        RectTransform NewScreen(string name, bool dim = true)
        {
            Screen = name; Debug.Log("[ClutchDeck] screen " + name);
            if (screen != null) Destroy(screen.gameObject);
            screen = Ui.Stretch(root, name);
            if (dim)
            {
                var shade = Ui.Stretch(screen, "Shade"); var img = shade.gameObject.AddComponent<Image>(); img.color = new Color(0.02f, 0.03f, 0.05f, 0.78f);
            }
            Ui.Run(Ui.FadeIn(screen, 0.2f));
            return screen;
        }

        void TopBar(RectTransform s, string title, Action back)
        {
            var bar = Ui.Node(s, "TopBar", 0, 0, 1920, 96); Ui.Panel(bar, new Color(0.03f, 0.035f, 0.05f, 0.95f), false);
            var line = Ui.Child(bar, "Line", 0, 92, 1920, 4); line.gameObject.AddComponent<Image>().color = Ui.Accent;
            if (back != null) Ui.Button(bar, "‹  Retour", 30, 22, 170, 52, back, null, 22);
            Ui.Label(bar, $"<b>{title}</b>", back != null ? 230 : 40, 0, 900, 92, 40, TextAnchor.MiddleLeft, Ui.Text);
            var coin = Ui.Child(bar, "Coin", 1560, 30, 34, 34); Ui.Circle(coin, Ui.Accent);
            Ui.Label(coin, "<b>C</b>", 0, 0, 34, 34, 20, TextAnchor.MiddleCenter, new Color(0.2f, 0.12f, 0));
            creditsText = Ui.Label(bar, $"<b>{Club.Credits:N0}</b> crédits", 1604, 0, 300, 92, 28, TextAnchor.MiddleLeft, Ui.Accent);
        }

        // ================= welcome / starter
        void Welcome()
        {
            var s = NewScreen("welcome");
            Ui.Label(s, "<b>CLUTCHDECK</b>", 0, 170, 1920, 120, 110, TextAnchor.MiddleCenter, Ui.Accent);
            Ui.Label(s, "Construis ton club. Ouvre des packs. Gagne la ligue.", 0, 300, 1920, 50, 32, TextAnchor.MiddleCenter, Ui.Dim);
            Ui.Label(s, "Nom de ton club", 660, 420, 600, 40, 24, TextAnchor.MiddleLeft, Ui.Dim);
            var fieldRt = Ui.Child(s, "Name", 660, 465, 600, 76); Ui.Panel(fieldRt, Ui.Bg2);
            var txt = Ui.Label(fieldRt, "", 24, 0, 552, 76, 36, TextAnchor.MiddleLeft, Ui.Text, true);
            var input = fieldRt.gameObject.AddComponent<InputField>(); input.textComponent = txt; input.characterLimit = 18; input.text = "ClutchDeck FC";
            Ui.Button(s, "<b>CRÉER MON CLUB ET OUVRIR MON PACK DE DÉPART</b>", 560, 600, 800, 90, () =>
            {
                Club = new MyClub { Name = string.IsNullOrWhiteSpace(input.text) ? "ClutchDeck FC" : input.text.Trim() };
                Club.NewSeason(rng.Next());
                OpenPack(PackKind.Starter, () => { Club.AutoFill(); Club.StarterOpened = true; Save(); Team(true); });
            }, new Color(0.62f, 0.42f, 0.08f), 28);
        }
        public void AutoCreate(string name) { Club = new MyClub { Name = name }; Club.NewSeason(rng.Next()); }

        // ================= hub
        public void Hub()
        {
            Game.I.MenuCamera(true);
            var s = NewScreen("hub", false);
            var left = Ui.Node(s, "LeftShade", 0, 0, 1060, 1080); var lg = left.gameObject.AddComponent<Image>(); lg.color = new Color(0.02f, 0.03f, 0.05f, 0.82f);
            TopBar(s, Club.Name.ToUpperInvariant(), null);
            var ev = Club.Evaluate();
            // play tile
            var play = Ui.Node(s, "Play", 60, 140, 940, 300); Ui.Panel(play, new Color(0.55f, 0.36f, 0.06f, 0.95f));
            var glow = Ui.Child(play, "Glow", 560, -80, 520, 460); Ui.Glow(glow, new Color(1f, 0.85f, 0.4f, 0.35f));
            if (Club.SeasonOver)
            {
                Ui.Label(play, "<b>SAISON TERMINÉE</b>", 40, 30, 860, 60, 44);
                Ui.Label(play, $"Classement final : {Club.Rank}e sur 8", 40, 100, 860, 40, 28);
                Ui.Button(play, "<b>NOUVELLE SAISON</b>", 40, 196, 400, 74, () => { Club.Season++; Club.NewSeason(rng.Next()); Save(); Hub(); }, Ui.Bg, 28);
            }
            else
            {
                string opp = Club.NextOpponent; double oppR = MyClub.TeamRating(opp);
                Ui.Label(play, $"SAISON {Club.Season}  ·  JOURNÉE {Club.Matchday + 1}/7", 40, 24, 860, 36, 22, TextAnchor.MiddleLeft, new Color(1, 0.92f, 0.75f), true);
                Ui.Label(play, $"<b>{Club.Name}</b>  contre  <b>{opp}</b>", 40, 64, 880, 64, 40);
                Ui.Label(play, ev != null ? $"Ta note <b>{ev.EffectiveRating:0.0}</b>   ·   adversaire <b>{oppR:0.0}</b>   ·   premier à 7 rounds" : "Complète ton équipe pour jouer", 40, 130, 880, 40, 24, TextAnchor.MiddleLeft, new Color(1, 0.95f, 0.85f));
                Ui.Button(play, "<b>▶  JOUER LE MATCH</b>", 40, 196, 420, 78, () => { if (Club.RosterComplete) Play(); else Team(); }, Ui.Bg, 30, true);
                Ui.Label(play, $"Victoire +{MyClub.WinReward} · Défaite +{MyClub.LossReward} · +{MyClub.RoundReward}/round", 490, 196, 440, 78, 20, TextAnchor.MiddleLeft, new Color(1, 0.92f, 0.75f));
            }
            Tile(s, 60, 470, "PACKS", "Bronze, Argent, Or", Store, new Color(0.18f, 0.2f, 0.28f));
            Tile(s, 540, 470, "MON ÉQUIPE", ev != null ? $"Note {ev.EffectiveRating:0.0} · chimie {ev.TeamChem}/15" : "À compléter", () => Team(), new Color(0.14f, 0.24f, 0.22f));
            Tile(s, 60, 680, "COLLECTION", $"{Club.Owned.Count}/{GameData.Players.Length + GameData.Staff.Length} cartes", () => Collection(0), new Color(0.22f, 0.16f, 0.26f));
            Tile(s, 540, 680, "CLASSEMENT", $"{Club.Rank}e · {Club.Wins} V - {Club.Losses} D", Table, new Color(0.26f, 0.16f, 0.14f));
            Ui.Label(s, "Espace : pause · 1/2/3 : vitesse · C : caméra · H : temps forts", 60, 1010, 940, 40, 18, TextAnchor.MiddleLeft, Ui.Dim);
            // starting five on the right
            if (ev != null)
            {
                Ui.Label(s, "<b>TON CINQ DE DÉPART</b>", 1100, 640, 760, 40, 26, TextAnchor.MiddleLeft, Ui.Text);
                for (int i = 0; i < 5; i++) CardView.Player(s, Club.Starters[i], 1100 + i * 152, 690, 0.6f);
            }
            if (pendingRewards != null) { var r = pendingRewards; pendingRewards = null; RewardPopup(r); }
        }

        void Tile(RectTransform s, float x, float y, string title, string sub, Action go, Color c)
        {
            var b = Ui.Button(s, "", x, y, 460, 180, go, c);
            var rt = (RectTransform)b.transform;
            Ui.Label(rt, $"<b>{title}</b>", 30, 40, 400, 56, 38);
            Ui.Label(rt, sub, 30, 100, 400, 40, 22, TextAnchor.MiddleLeft, Ui.Dim);
        }

        void Play()
        {
            Hide();
            Game.I.StartClubMatch(Club, (uint)rng.Next());
        }

        // ================= after a match
        string[] pendingRewards;
        public void AfterMatch(int my, int opp)
        {
            bool win = my > opp;
            int gain = (win ? MyClub.WinReward : MyClub.LossReward) + my * MyClub.RoundReward;
            Club.Credits += gain; Club.Matches++; if (win) Club.Wins++; else Club.Losses++;
            string oppName = Club.NextOpponent;
            Club.RecordMatchday(my, opp, rng.Next());
            var lines = new List<string> { win ? $"<b>VICTOIRE {my}-{opp}</b> contre {oppName}" : $"<b>DÉFAITE {my}-{opp}</b> contre {oppName}", $"+{gain:N0} crédits" };
            if (Club.SeasonOver)
            {
                int prize = MyClub.SeasonPrize(Club.Rank); Club.Credits += prize;
                lines.Add($"Fin de saison : {Club.Rank}e place, prime de <b>{prize:N0}</b> crédits");
            }
            Save();
            pendingRewards = lines.ToArray();
            Show();
        }

        void RewardPopup(string[] lines)
        {
            var modal = Ui.Stretch(screen, "RewardShade"); modal.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.6f);
            var p = Ui.Node(modal, "Reward", 560, 300, 800, 150 + lines.Length * 56); Ui.Panel(p, new Color(0.06f, 0.07f, 0.1f, 1f));
            var top = Ui.Child(p, "Top", 0, 0, 800, 8); top.gameObject.AddComponent<Image>().color = Ui.Accent;
            for (int i = 0; i < lines.Length; i++) Ui.Label(p, lines[i], 30, 30 + i * 56, 740, 50, i == 0 ? 36 : 26, TextAnchor.MiddleCenter, i == 1 ? Ui.Accent : Ui.Text);
            Ui.Button(p, "<b>CONTINUER</b>", 270, 60 + lines.Length * 56, 260, 64, () => Destroy(modal.gameObject), new Color(0.55f, 0.36f, 0.06f), 24);
            Ui.Run(Ui.Tween(0.35f, k => p.localScale = Vector3.one * Ui.EaseBack(k)));
        }

        // ================= store
        void Store()
        {
            var s = NewScreen("store");
            TopBar(s, "PACKS", Hub);
            var kinds = new[] { PackKind.Bronze, PackKind.Argent, PackKind.Or };
            string[] desc = { "3 cartes joueurs\nsurtout Bronze, 10 % d'Argent", "4 cartes\n1 Argent garantie, chance d'Or, staff possible", "5 cartes\n1 Or garantie, 30 % d'Or ensuite, staff possible" };
            for (int i = 0; i < 3; i++)
            {
                var k = kinds[i]; float x = 180 + i * 540;
                var tile = Ui.Node(s, "Pack", x, 170, 480, 780); Ui.Panel(tile, Ui.Bg);
                var art = Ui.Child(tile, "Art", 90, 40, 300, 420);
                var rar = k == PackKind.Bronze ? "Bronze" : k == PackKind.Argent ? "Argent" : "Or";
                var pal = CardView.Palette(rar);
                var g = Ui.Child(tile, "Glow", 0, 0, 480, 500); Ui.Glow(g, new Color(pal.bottom.r, pal.bottom.g, pal.bottom.b, 0.35f));
                PackArt(art, rar);
                Ui.Label(tile, $"<b>{Packs.Label(k).ToUpperInvariant()}</b>", 0, 480, 480, 50, 36, TextAnchor.MiddleCenter);
                Ui.Label(tile, desc[i], 30, 534, 420, 80, 21, TextAnchor.MiddleCenter, Ui.Dim);
                int price = Packs.Price(k); bool can = Club.Credits >= price;
                Ui.Button(tile, $"<b>{price:N0} crédits</b>", 90, 650, 300, 80, () => { Club.Credits -= price; Save(); OpenPack(k, Store); }, can ? new Color(0.55f, 0.36f, 0.06f) : Ui.Bg2, 28, can);
            }
        }

        static void PackArt(RectTransform art, string rar)
        {
            var pal = CardView.Palette(rar);
            var img = Ui.Panel(art, pal.bottom);
            var inner = Ui.Child(art, "Inner", 14, 14, art.sizeDelta.x - 28, art.sizeDelta.y - 28); Ui.Panel(inner, pal.top);
            Ui.Label(art, "<b>CLUTCH\nDECK</b>", 0, 0, art.sizeDelta.x, art.sizeDelta.y * 0.75f, (int)(art.sizeDelta.x * 0.17f), TextAnchor.MiddleCenter, pal.edge);
            Ui.Label(art, rar.ToUpperInvariant(), 0, art.sizeDelta.y * 0.7f, art.sizeDelta.x, art.sizeDelta.y * 0.2f, (int)(art.sizeDelta.x * 0.09f), TextAnchor.MiddleCenter, pal.edge, true);
        }

        // ================= pack opening
        public void OpenPack(PackKind kind, Action done)
        {
            var items = Packs.Open(Club, kind, rng);
            Save();
            Ui.Run(PackRoutine(kind, items, done));
        }

        IEnumerator PackRoutine(PackKind kind, List<PackItem> items, Action done)
        {
            Busy = true;
            var s = NewScreen("pack");
            var bgImg = s.Find("Shade").GetComponent<Image>(); bgImg.color = new Color(0.01f, 0.01f, 0.02f, 0.95f);
            string rar = kind == PackKind.Or ? "Or" : kind == PackKind.Argent ? "Argent" : kind == PackKind.Bronze ? "Bronze" : "Argent";
            var pal = CardView.Palette(rar);
            var rays = Ui.Node(s, "Rays", 460, 40, 1000, 1000); var ri = rays.gameObject.AddComponent<Image>(); ri.sprite = Ui.Rays(256, 14); ri.color = new Color(pal.bottom.r, pal.bottom.g, pal.bottom.b, 0.0f); ri.raycastTarget = false;
            rays.gameObject.AddComponent<Spin>().Speed = 12;
            var pack = Ui.Node(s, "Pack", 810, 240, 300, 420); PackArt(pack, rar);
            Ui.Label(s, $"<b>{Packs.Label(kind).ToUpperInvariant()}</b>", 0, 120, 1920, 70, 48, TextAnchor.MiddleCenter, pal.edge);
            var hint = Ui.Label(s, "Clique pour ouvrir", 0, 700, 1920, 50, 28, TextAnchor.MiddleCenter, Ui.Dim);
            yield return Ui.Tween(0.5f, k => { pack.localScale = Vector3.one * Ui.EaseBack(k); ri.color = new Color(pal.bottom.r, pal.bottom.g, pal.bottom.b, 0.35f * k); });
            // wait for a click (or auto in tests)
            bool clicked = false; var b = pack.gameObject.AddComponent<Button>(); b.onClick.AddListener(() => clicked = true);
            float wait = 0; while (!clicked && !(Game.I.Autoplay && wait > 0.6f)) { pack.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Time.unscaledTime * 3) * 2); wait += Time.unscaledDeltaTime; yield return null; }
            Destroy(hint.gameObject);
            // shake, flash, burst
            yield return Ui.Tween(0.7f, k => { pack.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(k * 60) * 6 * k); pack.localScale = Vector3.one * (1 + 0.12f * k); });
            var flash = Ui.Stretch(s, "Flash"); var fi = flash.gameObject.AddComponent<Image>(); fi.color = Color.white; fi.raycastTarget = false;
            Destroy(pack.gameObject);
            yield return Ui.Tween(0.45f, k => fi.color = new Color(1, 1, 1, 1 - k));
            Destroy(flash.gameObject);

            // the best card gets a walkout when it is gold (or the starter pack's best)
            var best = items.Last();
            bool walkout = best.Player != null && (best.Rarity == "Or" || kind == PackKind.Starter);
            int n = items.Count; float scale = n > 5 ? 0.78f : 0.9f; float cw = CardView.W * scale + 24;
            float x0 = 960 - n * cw / 2;
            var backs = new List<RectTransform>();
            for (int i = 0; i < n; i++)
            {
                var c = CardView.FaceDown(s, x0 + i * cw, 330, scale);
                c.localScale = Vector3.zero; backs.Add(c);
                var cc = c; Ui.Run(Ui.Tween(0.3f, k => cc.localScale = Vector3.one * scale * Ui.EaseBack(k)));
                yield return Ui.Wait(0.08f);
            }
            yield return Ui.Wait(0.4f);
            for (int i = 0; i < n; i++)
            {
                var it = items[i];
                if (i == n - 1 && walkout) { yield return Walkout(s, it, ri); }
                var back = backs[i]; float x = x0 + i * cw;
                yield return Ui.Tween(0.14f, k => back.localScale = new Vector3(scale * (1 - k), scale, 1));
                Destroy(back.gameObject);
                var face = CardView.Item(s, it, x, 330, scale);
                face.localScale = new Vector3(0, scale, 1);
                if (it.Rarity == "Or") { var gl = Ui.Child(s, "Glow", x - 60, 270, CardView.W * scale + 120, CardView.H * scale + 120); Ui.Glow(gl, new Color(1, 0.8f, 0.3f, 0.55f)); gl.SetSiblingIndex(face.GetSiblingIndex()); }
                yield return Ui.Tween(0.18f, k => face.localScale = new Vector3(scale * Ui.EaseBack(k), scale, 1));
                var tag = it.Duplicate ? $"<color=#ffb36b>Doublon  +{it.Sold}</color>" : "<color=#8f8>NOUVEAU</color>";
                Ui.Label(s, $"<b>{tag}</b>", x, 330 + CardView.H * scale + 10, CardView.W * scale, 34, 22, TextAnchor.MiddleCenter);
                if (creditsText != null) creditsText.text = $"<b>{Club.Credits:N0}</b> crédits";
                yield return Ui.Wait(it.Rarity == "Or" ? 0.6f : 0.3f);
            }
            int sold = items.Sum(i => i.Sold);
            Ui.Label(s, sold > 0 ? $"Doublons revendus : +{sold} crédits" : "Toutes les cartes sont nouvelles !", 0, 830, 1920, 40, 26, TextAnchor.MiddleCenter, Ui.Dim);
            Busy = false;
            bool cont = false;
            Ui.Button(s, "<b>CONTINUER</b>", 810, 900, 300, 76, () => cont = true, new Color(0.55f, 0.36f, 0.06f), 28);
            float t = 0; while (!cont && !(Game.I.Autoplay && t > 1.5f)) { t += Time.unscaledDeltaTime; yield return null; }
            Game.I.AutoShotNow("pack_" + kind);
            if (Game.I.Autoplay) yield return Game.I.ShotDone();
            done?.Invoke();
        }

        IEnumerator Walkout(RectTransform s, PackItem it, Image rays)
        {
            var p = it.Player;
            var stage = Ui.Stretch(s, "Walkout"); var bg = stage.gameObject.AddComponent<Image>(); bg.color = new Color(0, 0, 0, 0);
            yield return Ui.Tween(0.3f, k => bg.color = new Color(0, 0, 0, 0.92f * k));
            string[] steps = { p.Nation.ToUpperInvariant(), CardView.RoleName(p.Role).ToUpperInvariant(), p.Team.ToUpperInvariant() };
            foreach (var st in steps)
            {
                var l = Ui.Label(stage, $"<b>{st}</b>", 0, 440, 1920, 140, 96, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.45f));
                var lr = (RectTransform)l.transform;
                yield return Ui.Tween(0.35f, k => { lr.localScale = Vector3.one * (1.6f - 0.6f * Ui.EaseOut(k)); l.color = new Color(1f, 0.85f, 0.45f, k); });
                yield return Ui.Wait(0.55f);
                Destroy(l.gameObject);
            }
            var rr = Ui.Node(stage, "Rays", 360, -60, 1200, 1200); var ri = rr.gameObject.AddComponent<Image>(); ri.sprite = Ui.Rays(256, 18); ri.color = new Color(1f, 0.8f, 0.35f, 0.7f); ri.raycastTarget = false;
            rr.gameObject.AddComponent<Spin>().Speed = 25;
            var card = CardView.Player(stage, p, 960 - CardView.W * 0.8f, 200, 1.6f);
            yield return Ui.Tween(0.45f, k => card.localScale = Vector3.one * 1.6f * Ui.EaseBack(k));
            Ui.Label(stage, $"<b>{p.Pseudo}</b>  ·  {p.Ovr}", 0, 780, 1920, 80, 54, TextAnchor.MiddleCenter, Ui.Accent);
            Game.I.AutoShotNow("walkout");
            yield return Ui.Wait(Game.I.Autoplay ? 1.2f : 2.2f);
            yield return Ui.Tween(0.3f, k => Ui.Group(stage).alpha = 1 - k);
            Destroy(stage.gameObject);
        }

        // ================= team builder
        int selSlot = 0, page = 0;
        public void Team(bool fromStarter = false)
        {
            var s = NewScreen("team");
            TopBar(s, "MON ÉQUIPE", Hub);
            var ev = Club.Evaluate();
            // summary
            var sum = Ui.Node(s, "Summary", 60, 120, 1800, 70); Ui.Panel(sum, Ui.Bg);
            Ui.Label(sum, ev != null ? $"Note d'équipe <b><color=#ffbd38>{ev.EffectiveRating:0.0}</color></b>     Chimie <b>{ev.TeamChem}/15</b>     Bonus staff <b>+{ev.StaffBonus:0.0}</b>" : "Il manque des joueurs : choisis une carte pour chaque rôle.", 30, 0, 1300, 70, 28);
            Ui.Button(sum, "Meilleure équipe auto", 1480, 10, 300, 50, () => { Club.AutoFill(true); Save(); Team(); }, null, 22);
            if (fromStarter) Ui.Label(sum, "Ton pack de départ a rempli l'équipe. Améliore-la avec des packs !", 820, 0, 660, 70, 20, TextAnchor.MiddleRight, Ui.Good);
            // 5 slots
            for (int i = 0; i < 5; i++)
            {
                float x = 60 + i * 230; var role = ClutchDeck.Sim.Club.Roles[i];
                Ui.Label(s, $"<b>{CardView.RoleName(role).ToUpperInvariant()}</b>", x, 205, 200, 30, 22, TextAnchor.MiddleCenter, i == selSlot ? Ui.Accent : Ui.Dim);
                var p = Club.Starters[i];
                RectTransform c = p != null ? CardView.Player(s, p, x, 238, 0.83f) : CardView.Empty(s, "+", x, 238, 0.83f);
                int slot = i; var btn = c.gameObject.AddComponent<Button>(); btn.onClick.AddListener(() => { selSlot = slot; page = 0; Team(); }); c.gameObject.AddComponent<HoverPop>();
                if (i == selSlot) { var hl = Ui.Child(c, "Sel", -8, -8, CardView.W + 16, CardView.H + 16); Ui.Panel(hl, new Color(1f, 0.74f, 0.22f, 0.35f)); hl.SetAsFirstSibling(); }
                if (ev != null)
                {
                    var sl = ev.Slots[i];
                    string chem = new string('●', sl.Chem) + new string('○', 3 - sl.Chem);
                    string pen = sl.RolePenalty < 0 ? $"  <color=#ff8a70>{sl.RolePenalty} hors rôle</color>" : "";
                    Ui.Label(s, $"<color=#ffbd38>{chem}</color>{pen}", x, 528, 200, 30, 20, TextAnchor.MiddleCenter);
                }
            }
            // staff
            var types = new[] { StaffType.Coach, StaffType.Analyste, StaffType.Mental };
            for (int i = 0; i < 3; i++)
            {
                float x = 1240 + i * 210; var st = MyClub.St(Club.StaffId(types[i]));
                Ui.Label(s, $"<b>{CardView.StaffType(types[i])}</b>", x, 205, 190, 30, 22, TextAnchor.MiddleCenter, selSlot == 5 + i ? Ui.Accent : Ui.Dim);
                var c = st != null ? CardView.Staff(s, st, x, 238, 0.78f) : CardView.Empty(s, "+", x, 238, 0.78f);
                int slot = 5 + i; var btn = c.gameObject.AddComponent<Button>(); btn.onClick.AddListener(() => { selSlot = slot; page = 0; Team(); }); c.gameObject.AddComponent<HoverPop>();
            }
            Ui.Label(s, "Chimie : joueurs de la même équipe, région ou nation, et chacun à son rôle. ●●● = +2,5 à la note, ○○○ = -4.", 60, 560, 1800, 30, 19, TextAnchor.MiddleLeft, Ui.Dim);
            // candidates
            var list = Ui.Node(s, "List", 60, 600, 1800, 440); Ui.Panel(list, Ui.Bg);
            if (selSlot < 5)
            {
                var role = ClutchDeck.Sim.Club.Roles[selSlot];
                var cands = Club.MyPlayers.OrderByDescending(p => p.Role == role ? 2 : p.Role2 == role ? 1 : 0).ThenByDescending(p => p.Ovr).ToList();
                Ui.Label(list, $"Tes cartes pour le poste <b>{CardView.RoleName(role)}</b> ({cands.Count})", 30, 8, 1000, 40, 24);
                Page(list, cands.Count, 7, (i, x) =>
                {
                    var p = cands[i]; var c = CardView.Player(list, p, x, 56, 0.98f * 0.72f / 0.72f * 0.72f);
                    bool starter = Club.Roster.Contains(p.Id);
                    var b = c.gameObject.AddComponent<Button>(); b.onClick.AddListener(() => { Club.Assign(selSlot, p.Id); Save(); Team(); }); c.gameObject.AddComponent<HoverPop>();
                    string fit = p.Role == role ? "<color=#8f8>son rôle</color>" : p.Role2 == role ? "<color=#ffd27a>rôle secondaire (-2)</color>" : "<color=#ff8a70>hors rôle (-8)</color>";
                    Ui.Label(list, (starter ? "<b>titulaire</b> · " : "") + fit, x, 56 + CardView.H * 0.72f + 4, CardView.W * 0.72f, 30, 16, TextAnchor.MiddleCenter);
                });
            }
            else
            {
                var type = types[selSlot - 5];
                var cands = Club.MyStaff.Where(x => x.Type == type).OrderByDescending(x => x.Bonus).ToList();
                Ui.Label(list, $"Ton staff : <b>{CardView.StaffType(type)}</b> ({cands.Count})", 30, 8, 1000, 40, 24);
                if (cands.Count == 0) Ui.Label(list, "Aucune carte de ce type : on en trouve dans les packs Argent et Or.", 30, 180, 1700, 40, 24, TextAnchor.MiddleCenter, Ui.Dim);
                Page(list, cands.Count, 7, (i, x) =>
                {
                    var st = cands[i]; var c = CardView.Staff(list, st, x, 56, 0.72f);
                    var b = c.gameObject.AddComponent<Button>(); b.onClick.AddListener(() => { Club.SetStaff(st); Save(); Team(); }); c.gameObject.AddComponent<HoverPop>();
                });
            }
        }

        void Page(RectTransform list, int count, int per, Action<int, float> draw)
        {
            int pages = Mathf.Max(1, (count + per - 1) / per); page = Mathf.Clamp(page, 0, pages - 1);
            for (int k = 0; k < per; k++) { int i = page * per + k; if (i >= count) break; draw(i, 90 + k * 236); }
            if (pages > 1)
            {
                Ui.Button(list, "‹", 10, 180, 60, 100, () => { page = (page + pages - 1) % pages; Refresh(); }, null, 40);
                Ui.Button(list, "›", 1730, 180, 60, 100, () => { page = (page + 1) % pages; Refresh(); }, null, 40);
                Ui.Label(list, $"{page + 1}/{pages}", 1500, 8, 270, 40, 22, TextAnchor.MiddleRight, Ui.Dim);
            }
        }
        void Refresh() { if (Screen == "team") Team(); else if (Screen == "collection") Collection(page); }

        // ================= collection
        void Collection(int pg)
        {
            page = pg;
            var s = NewScreen("collection");
            TopBar(s, "COLLECTION", Hub);
            var all = GameData.Players.OrderByDescending(p => p.Ovr).ToList();
            int own = all.Count(p => Club.Has(p.Id));
            Ui.Label(s, $"Joueurs : <b>{own}/{all.Count}</b>   ·   Staff : <b>{GameData.Staff.Count(x => Club.Has(x.Id))}/{GameData.Staff.Length}</b>", 60, 116, 1200, 50, 26);
            var grid = Ui.Node(s, "Grid", 60, 170, 1800, 880);
            int per = 14, pages = (all.Count + per - 1) / per; page = Mathf.Clamp(page, 0, pages - 1);
            for (int k = 0; k < per; k++)
            {
                int i = page * per + k; if (i >= all.Count) break;
                float x = 90 + (k % 7) * 236, y = (k / 7) * 430;
                var p = all[i];
                if (Club.Has(p.Id)) CardView.Player(grid, p, x, y, 0.72f);
                else { var c = CardView.FaceDown(grid, x, y, 0.72f); Ui.Label(c, $"{p.Rarity}\n{CardView.RoleShort(p.Role)}", 0, 230, CardView.W, 80, 24, TextAnchor.MiddleCenter, Ui.Dim); }
            }
            Ui.Button(s, "‹", 60, 520, 60, 120, () => Collection((page + pages - 1) % pages), null, 40);
            Ui.Button(s, "›", 1800, 520, 60, 120, () => Collection((page + 1) % pages), null, 40);
            Ui.Label(s, $"Page {page + 1}/{pages}", 1500, 116, 360, 50, 22, TextAnchor.MiddleRight, Ui.Dim);
        }

        // ================= league table
        void Table()
        {
            var s = NewScreen("table");
            TopBar(s, $"CLASSEMENT · SAISON {Club.Season}", Hub);
            var t = Ui.Node(s, "Table", 360, 150, 1200, 760); Ui.Panel(t, Ui.Bg);
            string[] hdr = { "#", "Club", "J", "V", "D", "Rounds", "Pts" }; float[] xs = { 30, 100, 640, 730, 820, 910, 1080 };
            for (int k = 0; k < hdr.Length; k++) Ui.Label(t, $"<b>{hdr[k]}</b>", xs[k], 20, 200, 40, 22, TextAnchor.MiddleLeft, Ui.Dim);
            var rank = Club.Ranking;
            for (int i = 0; i < rank.Count; i++)
            {
                var r = rank[i]; float y = 70 + i * 82; bool me = r.Team == Club.Name;
                var row = Ui.Child(t, "Row", 16, y, 1168, 74); Ui.Panel(row, me ? new Color(0.55f, 0.36f, 0.06f, 0.7f) : new Color(1, 1, 1, i % 2 == 0 ? 0.04f : 0.02f), true, true);
                string[] v = { (i + 1).ToString(), r.Team, (r.W + r.L).ToString(), r.W.ToString(), r.L.ToString(), $"{r.RoundsFor}-{r.RoundsAgainst}", $"<b>{r.Pts}</b>" };
                for (int k = 0; k < v.Length; k++) Ui.Label(t, v[k], xs[k], y, k == 1 ? 520 : 160, 74, k == 1 ? 28 : 26, TextAnchor.MiddleLeft, Ui.Text, me);
            }
            Ui.Label(s, $"Primes de fin de saison : 1er {MyClub.SeasonPrize(1):N0} · 2e-3e {MyClub.SeasonPrize(2):N0} · 4e-5e {MyClub.SeasonPrize(4):N0} · ensuite {MyClub.SeasonPrize(8):N0} crédits", 0, 940, 1920, 40, 22, TextAnchor.MiddleCenter, Ui.Dim);
        }
    }
}
