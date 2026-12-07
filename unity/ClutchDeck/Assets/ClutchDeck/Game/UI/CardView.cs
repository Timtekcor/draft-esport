// Player and staff cards (FUT-style): rarity gradient, rating, role, portrait, six attributes. Also the face-down back.
using System.Collections.Generic;
using ClutchDeck.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace ClutchDeck.Game
{
    public static class CardView
    {
        public const float W = 240, H = 340;
        static readonly Dictionary<string, Sprite> faces = new Dictionary<string, Sprite>();
        static Sprite back;

        public static (Color top, Color bottom, Color edge, Color ink) Palette(string rarity) =>
            rarity == "Or" ? (new Color(0.55f, 0.4f, 0.06f), new Color(0.98f, 0.82f, 0.36f), new Color(1f, 0.95f, 0.7f), new Color(0.16f, 0.11f, 0.02f)) :
            rarity == "Argent" ? (new Color(0.38f, 0.44f, 0.52f), new Color(0.84f, 0.88f, 0.93f), new Color(0.97f, 0.98f, 1f), new Color(0.1f, 0.12f, 0.16f)) :
            (new Color(0.36f, 0.22f, 0.12f), new Color(0.78f, 0.53f, 0.32f), new Color(0.95f, 0.72f, 0.5f), new Color(0.15f, 0.08f, 0.03f));

        static Sprite Face(string rarity)
        {
            if (faces.TryGetValue(rarity, out var s)) return s;
            var (top, bottom, edge, _) = Palette(rarity);
            int w = 240, h = 340, r = 22;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float dx = Mathf.Max(0, Mathf.Max(r - x, x - (w - 1 - r))), dy = Mathf.Max(0, Mathf.Max(r - y, y - (h - 1 - r)));
                float d = Mathf.Sqrt(dx * dx + dy * dy); float a = Mathf.Clamp01(r - d + 0.5f);
                float k = (float)y / h;
                var c = Color.Lerp(top, bottom, k);
                // diagonal sheen + border
                float sheen = Mathf.Clamp01(1 - Mathf.Abs((x + y * 0.6f) / (w + h * 0.6f) - 0.62f) * 9f) * 0.22f;
                c = Color.Lerp(c, Color.white, sheen);
                float border = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));
                if (d > r - 5 || (d <= 0 && border < 5)) c = edge;
                c.a = a; t.SetPixel(x, y, c);
            }
            t.Apply();
            return faces[rarity] = Sprite.Create(t, new UnityEngine.Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        static Sprite Back()
        {
            if (back != null) return back;
            int w = 240, h = 340, r = 22;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float dx = Mathf.Max(0, Mathf.Max(r - x, x - (w - 1 - r))), dy = Mathf.Max(0, Mathf.Max(r - y, y - (h - 1 - r)));
                float d = Mathf.Sqrt(dx * dx + dy * dy); float a = Mathf.Clamp01(r - d + 0.5f);
                bool stripe = ((x + y) / 14) % 2 == 0;
                var c = stripe ? new Color(0.09f, 0.1f, 0.14f) : new Color(0.12f, 0.13f, 0.18f);
                float border = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));
                if (d > r - 5 || (d <= 0 && border < 5)) c = new Color(1f, 0.74f, 0.22f);
                c.a = a; t.SetPixel(x, y, c);
            }
            t.Apply();
            return back = Sprite.Create(t, new UnityEngine.Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        public static string RoleShort(Role r) => r == Role.Entry ? "ENT" : r == Role.AWPer ? "AWP" : r == Role.Support ? "SUP" : r == Role.Lurker ? "LRK" : "IGL";
        public static string RoleName(Role r) => r == Role.Entry ? "Entry" : r == Role.AWPer ? "AWPer" : r == Role.Support ? "Support" : r == Role.Lurker ? "Lurker" : "IGL";

        /** A card node at (x, y) in parent; scale 1 = 240x340. */
        /** Card node whose visual top-left (after scaling around its centre) is at (x, y). */
        static RectTransform Node(RectTransform parent, string name, float x, float y, float scale)
        {
            var rt = Ui.Child(parent, name, 0, 0, W, H); rt.localScale = Vector3.one * scale;
            rt.anchoredPosition = new Vector2(x + W * scale / 2, -(y + H * scale / 2));
            return rt;
        }

        public static RectTransform Player(RectTransform parent, PlayerCard p, float x, float y, float scale = 1f)
        {
            var rt = Node(parent, "Card_" + p.Pseudo, x, y, scale);
            var img = rt.gameObject.AddComponent<Image>(); img.sprite = Face(p.Rarity);
            var ink = Palette(p.Rarity).ink;
            var portrait = Ui.Child(rt, "Portrait", 64, 18, 164, 176);
            var raw = portrait.gameObject.AddComponent<RawImage>(); raw.texture = Portraits.For(p); raw.raycastTarget = false;
            if (raw.texture == null) raw.color = new Color(0, 0, 0, 0);
            Ui.Label(rt, $"<b>{p.Ovr}</b>", 14, 18, 70, 56, 50, TextAnchor.MiddleCenter, ink);
            Ui.Label(rt, RoleShort(p.Role), 14, 72, 70, 26, 20, TextAnchor.MiddleCenter, ink, true);
            Ui.Label(rt, p.Nation, 8, 100, 80, 22, 13, TextAnchor.MiddleCenter, ink);
            var band = Ui.Child(rt, "Band", 10, 194, W - 20, 38); Ui.Panel(band, new Color(0, 0, 0, 0.18f), true, true);
            Ui.Label(rt, p.Pseudo.ToUpperInvariant(), 10, 194, W - 20, 38, 27, TextAnchor.MiddleCenter, ink, true);
            Ui.Label(rt, p.Team, 10, 230, W - 20, 22, 15, TextAnchor.MiddleCenter, ink);
            string[] n = { "AIM", "RÉF", "UTI", "LEC", "CLU", "LEA" }; int[] v = { p.AIM, p.REFLEX, p.UTILITY, p.GAMESENSE, p.CLUTCH, p.LEADERSHIP };
            for (int i = 0; i < 6; i++)
            {
                float cx = i < 3 ? 26 : 130, cy = 256 + (i % 3) * 25;
                Ui.Label(rt, $"<b>{v[i]}</b> {n[i]}", cx, cy, 100, 24, 18, TextAnchor.MiddleLeft, ink);
            }
            return rt;
        }

        public static string StaffType(StaffType t) => t == Sim.StaffType.Coach ? "COACH" : t == Sim.StaffType.Analyste ? "ANALYSTE" : "MENTAL";

        public static RectTransform Staff(RectTransform parent, StaffCard s, float x, float y, float scale = 1f)
        {
            var rt = Node(parent, "Staff_" + s.Nom, x, y, scale);
            var img = rt.gameObject.AddComponent<Image>(); img.sprite = Face(s.Rarity);
            var ink = Palette(s.Rarity).ink;
            Ui.Label(rt, "STAFF", 0, 24, W, 30, 20, TextAnchor.MiddleCenter, ink, true);
            Ui.Label(rt, StaffType(s.Type), 0, 70, W, 60, 40, TextAnchor.MiddleCenter, ink, true);
            var band = Ui.Child(rt, "Band", 10, 150, W - 20, 70); Ui.Panel(band, new Color(0, 0, 0, 0.18f), true, true);
            Ui.Label(rt, s.Nom, 14, 150, W - 28, 70, 24, TextAnchor.MiddleCenter, ink, true);
            Ui.Label(rt, $"+{s.Bonus} bonus", 0, 236, W, 34, 26, TextAnchor.MiddleCenter, ink, true);
            Ui.Label(rt, s.Style == "-" ? "" : $"Style : {s.Style}", 0, 276, W, 28, 18, TextAnchor.MiddleCenter, ink);
            return rt;
        }

        public static RectTransform FaceDown(RectTransform parent, float x, float y, float scale = 1f)
        {
            var rt = Node(parent, "Back", x, y, scale);
            rt.gameObject.AddComponent<Image>().sprite = Back();
            Ui.Label(rt, "<b>CD</b>", 0, 120, W, 100, 64, TextAnchor.MiddleCenter, new Color(1f, 0.74f, 0.22f));
            return rt;
        }

        /** Empty slot placeholder. */
        public static RectTransform Empty(RectTransform parent, string label, float x, float y, float scale = 1f)
        {
            var rt = Node(parent, "Empty", x, y, scale);
            Ui.Panel(rt, new Color(1, 1, 1, 0.06f));
            Ui.Label(rt, label, 0, 0, W, H, 26, TextAnchor.MiddleCenter, Ui.Dim, true);
            return rt;
        }

        public static RectTransform Item(RectTransform parent, PackItem it, float x, float y, float scale = 1f) =>
            it.Player != null ? Player(parent, it.Player, x, y, scale) : Staff(parent, it.Staff, x, y, scale);
    }
}
