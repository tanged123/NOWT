using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// THE SIZE RULE, for menus that stand over a scene. The scene keeps the middle of the screen, the menu gets its
    /// edges. A panel is one column, never wider on a wider screen, as tall as its content, and scrolls from
    /// <see cref="PanelMost"/> on. Room, not lines, keeps its parts apart, and what doesn't fit airily waits behind a
    /// click; a list's search and filters stay in view (ListPanel).
    /// Everything has to fit a 4:3 screen, <see cref="ScreenW"/> 2880 wide. Theater Command's windows use the same sizes.
    /// Sizes are for a canvas 2160 high, so they are twice the pixels of a 1080 screen.
    /// </summary>
    internal static class Compact
    {
        public const float Scale = 0.5f, ScreenH = WideLayout.BaseHeight / Scale;
        public static float ScreenW => MenuKit.Wide / Scale;

        /// <summary>To the screen's edge and between panels; inside a panel; between blocks; between tiles.</summary>
        public const float Edge = 48f, Pad = 40f, Gap = 24f, TileGap = 12f;
        /// <summary>The strip at the top, and where the panels under it start.</summary>
        public const float Strip = 88f, PanelY = Strip + Edge;
        /// <summary>Heights: a tab, a row to click, a row to read, a heading, a button or field, a small button.</summary>
        public const float TabH = 64f, RowH = 72f, FactH = 60f, HeadingH = 52f, ButtonH = 72f, ChipH = 60f;
        /// <summary>The buttons in the bottom corners: the way back at the left, the one that goes on at the right.</summary>
        public const float GoH = 96f, GoY = ScreenH - Edge - GoH, FootY = GoY;
        /// <summary>The tallest a panel gets: down to the buttons in the corners.</summary>
        public const float PanelMost = FootY - Edge - PanelY;
        /// <summary>Text: a heading, what is read, buttons, what matters less.</summary>
        public const float Title = 38f, Reading = 34f, Label = 34f, Caption = 28f;

        /// <summary>A panel; a click between its controls isn't one on the world.</summary>
        public static RectTransform Panel(Transform t, string name, float x, float y, float w, float h)
        {
            RectTransform rt = H.SBox(t, name, x, y, w, h);
            rt.GetComponent<Image>().raycastTarget = true;
            return rt;
        }

        /// <summary>The strip at the top: where the page is, and a few words at the right, which are returned.</summary>
        public static TextMeshProUGUI Head(Transform t, string where, string page) => Head(t, where, page, out _);

        public static TextMeshProUGUI Head(Transform t, string where, string page, out TextMeshProUGUI title)
        {
            MenuKit.HeadStrip(t, Strip);
            TextMeshProUGUI crumb = S.Label(t, "Crumb", Fc.Text, Label, S.Dim, Edge, 0, 900, Strip);
            crumb.text = where;
            float x = Edge + S.Width(crumb) + 16f;
            title = S.Label(t, "Title", Fc.TextMedium, Label, S.White, x, 0, ScreenW / 2f - x, Strip);
            title.text = page;
            return S.Label(t, "Status", Fc.Text, Reading, S.Dim, ScreenW - Edge - 2400f, 0, 2400f, Strip, 0f, TextAlignmentOptions.MidlineRight);
        }

        /// <summary>A quiet heading over a group in a column.</summary>
        public static TextMeshProUGUI Caps(Transform p, string text, float x, float y, float w)
        {
            TextMeshProUGUI l = S.Label(p, "Lbl", Fc.Text, Caption, S.Dim, x, y, w, HeadingH);
            l.text = text;
            return l;
        }

        /// <summary>A button of a set width, whose word shrinks to fit it.</summary>
        public static H.SBtn FixedButton(Transform p, string name, float x, float w, string text, Action click)
        {
            H.SBtn b = H.MakeBtn(p, name, x, 0, ButtonH, text, false, click, w: w, size: Label);
            MenuKit.Move(b.label.rectTransform, 12f, 0, w - 24f, ButtonH);
            H.ShrinkToFit(b.label, 22f);
            return b;
        }

        /// <summary>Text over as many lines as it takes; returns its bottom.</summary>
        public static float Lines(TextMeshProUGUI t, string text, float x, float y, float w)
        {
            t.enableWordWrapping = true;
            Ui.SetText(t, text);
            float h = string.IsNullOrEmpty(text) ? 0f : Mathf.Ceil(MenuKit.Height(t, text, w));
            MenuKit.Move(t.rectTransform, x, y, w, h);
            return y + h;
        }

        /// <summary>Buttons in the bottom right corner, the one that goes on first; the hidden ones take no room.</summary>
        public static void PlaceGo(params H.SBtn[] fromTheRight)
        {
            float x = ScreenW - Edge;
            foreach (H.SBtn b in fromTheRight)
            {
                if (!b.rt.gameObject.activeSelf) continue;
                x -= b.rt.sizeDelta.x;
                MenuKit.Move(b.rt, x, GoY, b.rt.sizeDelta.x, GoH);
                x -= Gap;
            }
        }

        /// <summary>A button for the bottom right corner; gold for the one that leads on.</summary>
        public static H.SBtn GoButton(Transform t, string name, string text, bool gold, Action click) =>
            H.MakeBtn(t, name, 0, GoY, GoH, text, gold, click, padding: 48f, loose: true);

        private const float BarW = 8f;

        /// <summary>A scroll area whose bar stands in the panel's margin, right of it.</summary>
        public static ScrollRect Scroller(Transform p, string name, float x, float y, float w, float h, out RectTransform content)
        {
            ScrollRect sr = H.Scroller(p, name, x, y, w, h, out content);
            sr.scrollSensitivity = 2f * RowH;
            // the plate of a word at either edge reaches past the text's line: it isn't cut off there
            sr.viewport.GetComponent<RectMask2D>().padding = new Vector4(-ListWord.Side, 0f, -ListWord.Side, 0f);
            MoveScroller(sr, x, y, w, h);
            return sr;
        }

        public static void MoveScroller(ScrollRect sr, float x, float y, float w, float h)
        {
            MenuKit.Move(sr.viewport, x, y, w, h);
            MenuKit.Move((RectTransform)sr.verticalScrollbar.transform, x + w + (Pad - BarW) / 2f, y, BarW, h);
        }

        /// <summary>The bottom left corner: the way back, then the keys, only as wide as they are.</summary>
        public sealed class KeyStrip
        {
            /// <summary>Where it ends; boxes that reach further left stand over it (PanelFit.Bottom).</summary>
            public readonly float right;
            /// <summary>A few words between the way back and the keys, if there is room for them.</summary>
            public readonly TextMeshProUGUI info;
            private readonly H.SBtn backB;
            /// <summary>What it is made of, for a page that asks what the pointer is on; hints is null without keys.</summary>
            public readonly RectTransform back, hints;

            public KeyStrip(Transform t, string backText, Action goBack, params (string key, string what)[] hints) : this(t, backText, goBack, 0f, hints) { }

            public KeyStrip(Transform t, string backText, Action goBack, float infoW, params (string key, string what)[] shown)
            {
                backB = H.MakeBtn(t, "Back", Edge, FootY, GoH, backText, false, goBack, padding: 48f, loose: true);
                back = backB.rt;
                right = Edge + back.sizeDelta.x;
                if (infoW <= 0f && shown.Length == 0) return;
                float x = Pad;
                hints = MenuKit.Box(t, "Keys", right + TileGap, FootY, 10, GoH, S.Panel).rectTransform;
                if (infoW > 0f)
                {
                    info = S.Label(hints, "Info", Fc.Text, Caption, S.Body, x, 0, infoW, GoH);
                    H.ShrinkToFit(info, 20f);
                    x += infoW + Pad;
                }
                foreach ((string key, string what) in shown) x = S.KeyHint(hints, x, 0, key, what, out _, GoH, Caption) + Pad;
                hints.sizeDelta = new Vector2(x, GoH);
                right += TileGap + x;
            }

            public void Paint() => H.Paint(backB, true);
        }

        /// <summary>
        /// Everything on a page but the scene, which H hides and brings back as in the main menu. Build the page on
        /// <see cref="panels"/>.
        /// </summary>
        public sealed class Curtain
        {
            public readonly RectTransform panels;
            public bool Hidden { get; private set; }
            private readonly CanvasGroup group;
            private readonly RectTransform hint;

            public Curtain(Transform root)
            {
                panels = Ui.Rect("Panels", root);
                Ui.Fill(panels);
                group = panels.gameObject.AddComponent<CanvasGroup>();
                Image back = MenuKit.Box(root, "ShowPanels", Edge, FootY, 10, GoH, S.Panel);
                hint = back.rectTransform;
                hint.sizeDelta = new Vector2(S.KeyHint(hint, Pad, 0, "H", "Show panels", out _, GoH, Caption) + Pad, GoH);
                MenuKit.Hit(back, () => Set(false));
                Set(false);
            }

            public void Set(bool hidden)
            {
                Hidden = hidden;
                group.alpha = hidden ? 0f : 1f;
                group.blocksRaycasts = !hidden;
                hint.gameObject.SetActive(hidden);
            }

            public void Toggle() => Set(!Hidden);
        }

        /// <summary>A filter's look: lighter when it is on.</summary>
        public static void PaintFilter(H.SBtn b, bool on)
        {
            b.picked = on;
            H.Paint(b, true);
        }
    }
}
