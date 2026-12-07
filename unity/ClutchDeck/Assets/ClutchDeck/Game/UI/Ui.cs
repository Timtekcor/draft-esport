// Tiny uGUI kit built from code: canvas, rounded panels, labels, buttons, tweens. Layout in 1920x1080 reference pixels, origin top-left.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ClutchDeck.Game
{
    public static class Ui
    {
        public static Font Font;
        public static Canvas Canvas;
        public static RectTransform Root;
        public static MonoBehaviour Runner;
        static Sprite rounded, roundedSmall, circle, glow;

        public static readonly Color Bg = new Color(0.05f, 0.06f, 0.08f, 0.92f);
        public static readonly Color Bg2 = new Color(0.11f, 0.12f, 0.15f, 0.95f);
        public static readonly Color Accent = new Color(1f, 0.74f, 0.22f);
        public static readonly Color Text = new Color(0.94f, 0.95f, 0.97f);
        public static readonly Color Dim = new Color(0.62f, 0.65f, 0.7f);
        public static readonly Color Good = new Color(0.45f, 0.9f, 0.5f);
        public static readonly Color Bad = new Color(1f, 0.38f, 0.32f);

        public static void Init(MonoBehaviour runner)
        {
            Runner = runner;
            Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go = new GameObject("UI", typeof(RectTransform));
            UnityEngine.Object.DontDestroyOnLoad(go);
            Canvas = go.AddComponent<Canvas>(); Canvas.renderMode = RenderMode.ScreenSpaceOverlay; Canvas.sortingOrder = 10;
            var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 1f;
            go.AddComponent<GraphicRaycaster>();
            Root = (RectTransform)go.transform;
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem"); UnityEngine.Object.DontDestroyOnLoad(es);
                es.AddComponent<EventSystem>();
                var t = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
                if (t != null) es.AddComponent(t); else es.AddComponent<StandaloneInputModule>();
            }
            rounded = MakeRounded(64, 18); roundedSmall = MakeRounded(32, 8); circle = MakeRounded(64, 32); glow = MakeGlow(128);
        }

        // ---------- sprites
        static Sprite MakeRounded(int size, int radius)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0, Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius))), dy = Mathf.Max(0, Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(radius - d + 0.5f)));
            }
            t.Apply();
            return Sprite.Create(t, new UnityEngine.Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }
        static Sprite MakeGlow(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x - size / 2f, y - size / 2f).magnitude / (size / 2f);
                t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1 - d), 2.2f)));
            }
            t.Apply();
            return Sprite.Create(t, new UnityEngine.Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }
        public static Sprite Rays(int size, int count)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                var v = new Vector2(x - size / 2f, y - size / 2f); float d = v.magnitude / (size / 2f);
                float a = Mathf.Atan2(v.y, v.x) * count / 2f; float ray = Mathf.Pow(Mathf.Abs(Mathf.Cos(a)), 12f);
                t.SetPixel(x, y, new Color(1, 1, 1, ray * Mathf.Clamp01(1 - d) * Mathf.Clamp01(d * 4)));
            }
            t.Apply();
            return Sprite.Create(t, new UnityEngine.Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        // ---------- building blocks
        public static RectTransform Node(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h); rt.anchoredPosition = new Vector2(x + w / 2, -(y + h / 2));
            return rt;
        }
        /** Child placed relative to its parent's top-left corner. */
        public static RectTransform Child(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var rt = Node(parent, name, 0, 0, w, h);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x + w / 2, -(y + h / 2));
            return rt;
        }
        public static RectTransform Stretch(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform)); var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; return rt;
        }

        public static Image Panel(RectTransform rt, Color c, bool round = true, bool small = false)
        {
            var img = rt.gameObject.GetComponent<Image>() ?? rt.gameObject.AddComponent<Image>();
            img.color = c; if (round) { img.sprite = small ? roundedSmall : rounded; img.type = Image.Type.Sliced; }
            return img;
        }
        public static Image Glow(RectTransform rt, Color c) { var i = rt.gameObject.AddComponent<Image>(); i.sprite = glow; i.color = c; i.raycastTarget = false; return i; }
        public static Image Circle(RectTransform rt, Color c) { var i = rt.gameObject.AddComponent<Image>(); i.sprite = circle; i.color = c; return i; }

        public static Text Label(RectTransform parent, string s, float x, float y, float w, float h, int size = 24, TextAnchor a = TextAnchor.MiddleLeft, Color? c = null, bool bold = false)
        {
            var rt = Child(parent, "Text", x, y, w, h);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font; t.text = s; t.fontSize = size; t.alignment = a; t.color = c ?? Text; t.supportRichText = true;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            var sh = rt.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.6f); sh.effectDistance = new Vector2(1.5f, -1.5f);
            return t;
        }

        public static Button Button(RectTransform parent, string s, float x, float y, float w, float h, Action onClick, Color? bg = null, int size = 24, bool enabled = true)
        {
            var rt = Child(parent, "Button", x, y, w, h);
            var img = Panel(rt, bg ?? Bg2);
            var b = rt.gameObject.AddComponent<Button>();
            var col = b.colors; col.normalColor = Color.white; col.highlightedColor = new Color(1.25f, 1.25f, 1.25f); col.pressedColor = new Color(0.8f, 0.8f, 0.8f); col.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f); col.fadeDuration = 0.08f; b.colors = col;
            b.targetGraphic = img; b.interactable = enabled;
            if (onClick != null) b.onClick.AddListener(() => onClick());
            Label(rt, s, 12, 0, w - 24, h, size, TextAnchor.MiddleCenter, enabled ? Text : Dim, true);
            rt.gameObject.AddComponent<HoverPop>();
            return b;
        }

        public static void Clear(Transform t) { for (int i = t.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(t.GetChild(i).gameObject); }

        // ---------- tweens (unscaled time)
        public static float EaseOut(float t) => 1 - (1 - t) * (1 - t) * (1 - t);
        public static float EaseBack(float t) { const float c1 = 1.70158f, c3 = c1 + 1; return 1 + c3 * Mathf.Pow(t - 1, 3) + c1 * Mathf.Pow(t - 1, 2); }
        public static Coroutine Run(IEnumerator e) => Runner.StartCoroutine(e);
        public static IEnumerator Tween(float dur, Action<float> f)
        {
            float t = 0; while (t < dur) { f(t / dur); yield return null; t += Time.unscaledDeltaTime; } f(1);
        }
        public static IEnumerator Wait(float s) { float t = 0; while (t < s) { yield return null; t += Time.unscaledDeltaTime; } }
        public static CanvasGroup Group(RectTransform rt) => rt.GetComponent<CanvasGroup>() ?? rt.gameObject.AddComponent<CanvasGroup>();
        public static IEnumerator FadeIn(RectTransform rt, float dur = 0.25f) { var g = Group(rt); g.alpha = 0; return Tween(dur, k => g.alpha = EaseOut(k)); }
    }

    /** Slight scale-up on hover for buttons and cards. */
    public sealed class HoverPop : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public float Scale = 1.04f; float target = 1, cur = 1; Vector3 baseScale; bool init;
        public void OnPointerEnter(PointerEventData e) { target = Scale; }
        public void OnPointerExit(PointerEventData e) { target = 1; }
        void Update()
        {   // relative to the scale the element was given (cards are placed scaled down)
            if (!init) { baseScale = transform.localScale; init = true; }
            if (Mathf.Approximately(cur, target)) return;
            cur = Mathf.MoveTowards(cur, target, Time.unscaledDeltaTime * 1.2f); transform.localScale = baseScale * cur;
        }
    }

    /** Spins a RectTransform (light rays behind a card). */
    public sealed class Spin : MonoBehaviour { public float Speed = 20; void Update() { transform.Rotate(0, 0, Speed * Time.unscaledDeltaTime); } }
}
