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
    /// THE SIZE RULE, for menus that stand over a scene. The scene gets the screen, the menu its edges: at least two
    /// thirds stay free. Text keeps its size, empty room goes. A panel is one column, never wider on a wider
    /// screen, as tall as its content, and scrolls from <see cref="PanelMost"/> on. Descriptions open on demand; a
    /// list's search and filters stay in view (ListPanel).
    /// Theater Command's windows use the same sizes.
    /// Sizes are for a canvas 2160 high, so they are twice the pixels of a 1080 screen, like the design boards.
    /// </summary>
    internal static class Compact
    {
        public const float Scale = 0.5f, ScreenH = WideLayout.BaseHeight / Scale;
        public static float ScreenW => MenuKit.Wide / Scale;

        /// <summary>To the screen's edge and between panels; inside a panel; between blocks; between tiles.</summary>
        public const float Edge = 24f, Pad = 20f, Gap = 12f, TileGap = 8f;
        /// <summary>The strips at the top and in the bottom left corner, and where the panels between them start.</summary>
        public const float Strip = 68f, FootY = ScreenH - Strip, PanelY = Strip + Edge;
        /// <summary>Heights: a tab, a row to click, a row to read, a heading, a button or field, a small button.</summary>
        public const float TabH = 56f, RowH = 56f, FactH = 44f, HeadingH = 40f, ButtonH = 52f, ChipH = 48f;
        public const float PanelMost = 1280f;
        /// <summary>The button that goes on, and those beside it, in the bottom right corner.</summary>
        public const float GoH = 64f, GoY = ScreenH - Edge - GoH;
        /// <summary>Text: what is read, titles and buttons (Michroma), captions (Michroma).</summary>
        public const float Reading = 30f, Label = 20f, Caption = 18f;

        /// <summary>A panel; a click between its controls isn't one on the world.</summary>
        public static RectTransform Panel(Transform t, string name, float x, float y, float w, float h)
        {
            RectTransform rt = H.SBox(t, name, x, y, w, h);
            rt.GetComponent<Image>().raycastTarget = true;
            return rt;
        }

        private const float BarW = 8f;

        /// <summary>A scroll area whose bar stands in the panel's margin, right of it.</summary>
        public static ScrollRect Scroller(Transform p, string name, float x, float y, float w, float h, out RectTransform content)
        {
            ScrollRect sr = H.Scroller(p, name, x, y, w, h, out content);
            sr.scrollSensitivity = 2f * RowH;
            MoveScroller(sr, x, y, w, h);
            return sr;
        }

        public static void MoveScroller(ScrollRect sr, float x, float y, float w, float h)
        {
            MenuKit.Move(sr.viewport, x, y, w, h);
            MenuKit.Move((RectTransform)sr.verticalScrollbar.transform, x + w + (Pad - BarW) / 2f, y, BarW, h);
        }

        /// <summary>The strip in the bottom left corner: the way back and the keys, only as wide as they are.</summary>
        public sealed class KeyStrip
        {
            /// <summary>Where it ends; boxes that reach further left stand over it (PanelFit.Bottom).</summary>
            public readonly float right;
            public readonly RectTransform strip;
            /// <summary>A few words between the way back and the keys, if there is room for them.</summary>
            public readonly TextMeshProUGUI info;
            private readonly H.SBtn back;

            public KeyStrip(Transform t, string backText, Action goBack, params (string key, string what)[] hints) : this(t, backText, goBack, 0f, hints) { }

            public KeyStrip(Transform t, string backText, Action goBack, float infoW, params (string key, string what)[] hints)
            {
                back = H.MakeBtn(t, "Back", Edge, FootY + (Strip - ButtonH) / 2f, ButtonH, backText, false, goBack, size: Label, spacing: 0.04f, padding: 24f);
                float x = Edge + back.rt.sizeDelta.x + 32f;
                if (infoW > 0f)
                {
                    info = S.Label(t, "Info", Fc.Wide, 19f, S.Dim, x, FootY, infoW, Strip, 0.04f);
                    H.ShrinkToFit(info, 13f);
                    x += infoW + 32f;
                }
                foreach ((string key, string what) in hints) x = S.KeyHint(t, x, FootY + 14f, key, what, out _, 40f, 19f) + 32f;
                right = x;
                strip = MenuKit.CornerStrip(t, FootY, right);
                strip.SetAsFirstSibling(); // under what stands on it
            }

            public void Paint() => H.Paint(back, true);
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
                Image back = MenuKit.Box(root, "ShowPanels", 0, FootY, 10, Strip, S.Black);
                hint = back.rectTransform;
                hint.sizeDelta = new Vector2(S.KeyHint(hint, Edge, 14f, "H", "SHOW PANELS", out _, 40f, 19f) + 32f, Strip);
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

        /// <summary>A filter's look: gold when it is on.</summary>
        public static void PaintFilter(H.SBtn b, bool on)
        {
            H.Paint(b, true);
            b.neon.SetGold(on);
            b.label.color = on ? S.Gold : b.hit.hover ? S.White : S.Body;
        }
    }
}
