using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace EcoWash
{
    /// <summary>Tiny helper for building uGUI from code with a consistent industrial style.</summary>
    public static class UIKit
    {
        public static readonly Color PanelBg = new Color(0.03f, 0.06f, 0.10f, 0.88f);
        public static readonly Color PanelBgLight = new Color(0.08f, 0.13f, 0.19f, 0.92f);
        public static readonly Color Accent = new Color(0.40f, 0.85f, 1.00f);
        public static readonly Color AccentDim = new Color(0.20f, 0.45f, 0.58f);
        public static readonly Color Text = new Color(0.85f, 0.92f, 0.98f);
        public static readonly Color TextDim = new Color(0.55f, 0.65f, 0.75f);
        public static readonly Color Good = new Color(0.35f, 0.95f, 0.55f);
        public static readonly Color Warn = new Color(1.00f, 0.72f, 0.20f);
        public static readonly Color Bad = new Color(1.00f, 0.35f, 0.30f);

        static Font _font;
        public static Font Font
        {
            get
            {
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return _font;
            }
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Place(this RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
        {
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.offsetMin = oMin;
            rt.offsetMax = oMax;
            return rt;
        }

        public static RectTransform Fill(this RectTransform rt, float pad = 0f) =>
            rt.Place(Vector2.zero, Vector2.one, new Vector2(pad, pad), new Vector2(-pad, -pad));

        public static Image Panel(Transform parent, string name, Color color, bool frame = true)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (frame)
            {
                // thin accent line on top, like a terminal window header
                var line = Rect("Edge", rt).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -2), Vector2.zero);
                var li = line.gameObject.AddComponent<Image>();
                li.color = AccentDim;
                li.raycastTarget = false;
            }
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color color,
                                 TextAnchor align = TextAnchor.UpperLeft, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect("Label", parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = true;
            return t;
        }

        public static Button Button(Transform parent, string label, UnityAction onClick, int size = 18,
                                    Color? bg = null, Color? fg = null)
        {
            var rt = Rect("Button_" + label, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = bg ?? new Color(0.10f, 0.20f, 0.28f, 0.95f);
            var b = rt.gameObject.AddComponent<Button>();
            var cb = b.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.4f, 1.6f, 1.8f);
            cb.pressedColor = new Color(0.7f, 0.8f, 0.9f);
            cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
            cb.colorMultiplier = 1.6f;
            b.colors = cb;
            if (onClick != null) b.onClick.AddListener(onClick);
            var t = Label(rt, label, size, fg ?? Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill(4);
            var edge = Rect("Edge", rt).Place(Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(3, 0));
            var ei = edge.gameObject.AddComponent<Image>();
            ei.color = Accent;
            ei.raycastTarget = false;
            return b;
        }

        public static void SetLabel(this Button b, string text) => b.GetComponentInChildren<Text>().text = text;

        /// <summary>A horizontal progress bar; returns the fill RectTransform (set anchorMax.x).</summary>
        public static RectTransform Bar(Transform parent, Color fill, out Image fillImage, Color? bg = null)
        {
            var back = Rect("Bar", parent).Fill();
            var bi = back.gameObject.AddComponent<Image>();
            bi.color = bg ?? new Color(0.02f, 0.04f, 0.07f, 0.9f);
            bi.raycastTarget = false;
            var f = Rect("Fill", back).Place(Vector2.zero, new Vector2(0, 1), new Vector2(2, 2), new Vector2(-2, -2));
            fillImage = f.gameObject.AddComponent<Image>();
            fillImage.color = fill;
            fillImage.raycastTarget = false;
            return f;
        }

        public static void SetFill(RectTransform fill, float t)
        {
            fill.anchorMax = new Vector2(Mathf.Clamp01(t), 1f);
        }

        public static VerticalLayoutGroup VList(RectTransform rt, float spacing, int pad = 0)
        {
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = new RectOffset(pad, pad, pad, pad);
            v.childControlHeight = true;
            v.childControlWidth = true;
            v.childForceExpandHeight = false;
            v.childForceExpandWidth = true;
            return v;
        }

        public static HorizontalLayoutGroup HList(RectTransform rt, float spacing, int pad = 0)
        {
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = new RectOffset(pad, pad, pad, pad);
            h.childControlHeight = true;
            h.childControlWidth = true;
            h.childForceExpandHeight = true;
            h.childForceExpandWidth = true;
            return h;
        }

        public static LayoutElement Size(Component c, float minH = -1, float prefH = -1, float flexW = -1, float prefW = -1)
        {
            var le = c.gameObject.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            if (minH >= 0) le.minHeight = minH;
            if (prefH >= 0) le.preferredHeight = prefH;
            if (flexW >= 0) le.flexibleWidth = flexW;
            if (prefW >= 0) le.preferredWidth = prefW;
            return le;
        }

        public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
        public static string Col(string s, Color c) => $"<color=#{Hex(c)}>{s}</color>";
        public static string Credits(int v) => (v < 0 ? "-" : "") + Math.Abs(v).ToString("N0") + " CR";
    }
}
