using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;
using static NOWT.UI.Compact;

namespace NOWT.UI
{
    /// <summary>
    /// What the encyclopedia's two pages share, the aircraft's (EncyclopediaAircraft) and the other categories'
    /// (EncyclopediaUnits): where things stand, the header with the category tabs, the name bar under the unit and the
    /// rows of a facts sheet. The unit gets the screen: the list and the facts are columns at the sides (Compact).
    /// </summary>
    internal static class EncyclopediaKit
    {
        public const float FactsW = 720f;
        /// <summary>The unit's room, between the list and a panel this wide at the right.</summary>
        public const float MidX = Edge + ListPanel.PanelW + Edge;
        public static float MidW(float panelW) => ScreenW - Edge - panelW - Edge - MidX;

        // ---------- tabs and header ----------

        /// <summary>A word to click, white when it is the page.</summary>
        public class Tab { public Image bg; public TextMeshProUGUI label; public Hit hit; }

        private const float TabSide = 22f;

        /// <summary>A tab as wide as its word, the word at x; moves x to the next one.</summary>
        public static Tab MakeTab(Transform p, string text, ref float x, float y, float h, Action click)
        {
            var t = new Tab { bg = MenuKit.Box(p, "Tab " + text, x - TabSide, y, 10, h, Color.clear) };
            t.label = S.Label(t.bg.transform, "L", Fc.TextMedium, Label, S.Dim, TabSide, 0, 10, h);
            t.label.text = text;
            float w = Mathf.Ceil(S.Width(t.label)) + 2f;
            t.label.rectTransform.sizeDelta = new Vector2(w, h);
            t.bg.rectTransform.sizeDelta = new Vector2(w + 2f * TabSide, h);
            t.hit = MenuKit.Hit(t.bg, click);
            x += w + 2f * TabSide;
            return t;
        }

        public static void PaintTab(Tab t, bool on) => S.PaintTab(t.label, on, t.hit.hover);

        /// <summary>The strip at the top with the category tabs, and the one in the corner with the way back and the keys.</summary>
        public class Frame
        {
            private readonly Tab[] tabs = new Tab[EncyclopediaScreen.CatNames.Length];
            public readonly KeyStrip keys;

            public Frame(Transform t, Action back, Action<int> goTo, params (string key, string what)[] hints)
            {
                keys = new KeyStrip(t, "Back", back, hints);
                MenuKit.HeadStrip(t, Strip);
                float x = Edge;
                for (int i = 0; i < tabs.Length; i++)
                {
                    int cat = i;
                    tabs[i] = MakeTab(t, EncyclopediaScreen.CatNames[i], ref x, 0, Strip, () => goTo(cat));
                }
                S.Label(t, "Mouse", Fc.Text, Caption, S.Dim, ScreenW - Edge - 900f, 0, 900f, Strip, 0f, TextAlignmentOptions.MidlineRight).text =
                    "Drag to turn, wheel to zoom";
            }

            public void Paint(int category)
            {
                for (int i = 0; i < tabs.Length; i++) PaintTab(tabs[i], i == category);
                keys.Paint();
            }
        }

        public static string ArrowKeys => S.Has(Fc.TextMedium, "←→") ? "← →" : "Left Right";

        /// <summary>What the camera has for the unit: the room between the panels, or the whole screen without them.</summary>
        public static FreeArea UnitRoom(Curtain curtain, float panelW, float bottom) => curtain.Hidden
            ? new FreeArea(0f, 0f, ScreenW, ScreenH) : new FreeArea(MidX, Strip, MidW(panelW), bottom - Strip);

        // ---------- the name bar, under the unit ----------

        /// <summary>
        /// What stands under the unit: its name between two arrows, and under it About, which opens the description over the
        /// name, and what a page adds. The panel grows upwards.
        /// </summary>
        public class NameCard
        {
            public const float Most = 1100f, NameH = 104f, LineH = NameH + ButtonH + Side;
            private const float AboutMost = 400f, Side = 20f;
            /// <summary>For the session, so leafing through reads one description after the other.</summary>
            private static bool aboutOpen;

            public readonly RectTransform rt;
            /// <summary>The name with its buttons; and what a page has over it.</summary>
            public readonly RectTransform line, extra;
            public readonly TextMeshProUGUI name;
            public readonly float width;
            /// <summary>The bar's top edge: above it is the unit.</summary>
            public float top;
            private readonly float x, bottom;
            private readonly H.SBtn prev, next, aboutBtn;
            private readonly ScrollRect scroll;
            private readonly RectTransform content;
            private readonly TextMeshProUGUI about;
            private float taken = Side, extraH;

            /// <summary>panelW: the widest panel the page has at the right, so that the bar stays where it is.</summary>
            public NameCard(Transform t, Action<int> step, float panelW, KeyStrip keys)
            {
                width = Mathf.Min(Most, MidW(panelW));
                x = MidX + (MidW(panelW) - width) / 2f;
                bottom = PanelFit.Bottom(x, keys.right, FootY, ScreenH - Edge, Pad);
                rt = Panel(t, "Name", x, bottom - LineH, width, LineH);
                extra = MenuKit.TL(rt, "Extra", 0, 0, width, 0);
                scroll = Scroller(rt, "About", Pad, Pad, width - 2f * Pad, 10f, out content);
                about = S.Label(content, "Text", Fc.Text, Reading, S.Body, 0, 0, width - 2f * Pad, 10, 0f, TextAlignmentOptions.TopLeft);
                about.enableWordWrapping = true;
                line = MenuKit.TL(rt, "Line", 0, 0, width, LineH);
                H.SBtn Arrow(string id, float at, bool left)
                {
                    H.SBtn b = H.MakeBtn(line, id, at, (NameH - ButtonH) / 2f, ButtonH, "", false, () => step(left ? -1 : 1), ButtonH);
                    LineMark.Chevron(b.rt, ButtonH / 2f, ButtonH / 2f, S.White, left, 1.5f);
                    return b;
                }
                prev = Arrow("Prev", Side, true);
                next = Arrow("Next", width - Side - ButtonH, false);
                name = H.Cut(line, "UnitName", Fc.TextMedium, 56f, S.White, Side + ButtonH + 16f, 0, width - 2f * (Side + ButtonH + 16f), NameH, TextAlignmentOptions.Center);
                H.ShrinkToFit(name, 26f);
                aboutBtn = H.MakeBtn(line, "About", width - Side - AboutW, NameH, ButtonH, "About", false, () => { aboutOpen = !aboutOpen; LayOut(); }, AboutW);
            }

            private const float AboutW = 150f;

            /// <summary>Takes room for something in the line of buttons, from the left; returns its left edge.</summary>
            public float Take(float w)
            {
                float x = taken;
                taken += w + TileGap;
                return x;
            }

            public H.SBtn Button(string id, string text, float w, Action click) =>
                H.MakeBtn(line, id, Take(w), NameH, ButtonH, text, false, click, w);

            /// <summary>Another unit's description, and how much room the page needs for its own row over the line.</summary>
            public void SetText(string description, float extraHeight = 0f)
            {
                about.text = MissionsScreen.Esc((description ?? "").Trim());
                extraH = extraHeight;
                LayOut();
            }

            private bool HasAbout => about.text.Length > 0;

            private void LayOut()
            {
                bool open = aboutOpen && HasAbout;
                scroll.viewport.gameObject.SetActive(open);
                float y = 0f, textW = width - 2f * Pad;
                if (open)
                {
                    float h = Mathf.Ceil(MenuKit.Height(about, about.text, textW)) + 4f, shownH = PanelFit.Height(h, AboutMost);
                    about.rectTransform.sizeDelta = new Vector2(textW, h);
                    content.sizeDelta = new Vector2(textW, h);
                    content.anchoredPosition = Vector2.zero;
                    MoveScroller(scroll, Pad, Pad, textW, shownH);
                    y = Pad + shownH + Pad;
                }
                else scroll.verticalScrollbar.gameObject.SetActive(false);
                extra.anchoredPosition = new Vector2(0f, -y);
                y += extraH;
                line.anchoredPosition = new Vector2(0f, -y);
                top = bottom - y - LineH;
                MenuKit.Move(rt, x, top, width, y + LineH);
            }

            public void Paint(bool canStep)
            {
                H.Paint(prev, canStep);
                H.Paint(next, canStep);
                aboutBtn.picked = aboutOpen && HasAbout;
                H.Paint(aboutBtn, HasAbout);
            }
        }

        // ---------- facts ----------

        /// <summary>
        /// A panel's sheet of facts, written anew for each unit: rows of a name and a value, headings and paragraphs. The
        /// panel is as tall as they are, up to a limit.
        /// </summary>
        public class FactSheet
        {
            private const float W = FactsW - 2f * Pad;
            public readonly RectTransform content;
            private readonly ScrollRect scroll;
            private readonly float top;
            /// <summary>The height the panel needs for the sheet.</summary>
            public float panelH;

            /// <summary>top: how much of the panel is taken over the sheet.</summary>
            public FactSheet(RectTransform panel, float top)
            {
                this.top = top;
                scroll = Scroller(panel, "Facts", Pad, top + Gap, W, 100f, out content);
            }

            public void Clear()
            {
                foreach (Transform old in content) UnityEngine.Object.Destroy(old.gameObject);
            }

            /// <summary>Call last, with the height of it all.</summary>
            public void Finish(float height)
            {
                float shown = PanelFit.Height(height, PanelMost - top - 2f * Gap);
                MoveScroller(scroll, Pad, top + Gap, W, shown);
                content.sizeDelta = new Vector2(W, height);
                scroll.StopMovement();
                content.anchoredPosition = Vector2.zero;
                panelH = top + shown + 2f * Gap;
            }

            /// <summary>One fact, left out without a value. Returns where it ends.</summary>
            public float Row(string key, string value, float y) =>
                string.IsNullOrEmpty(value) ? y : Rich(key, MissionsScreen.Esc(value), y);

            /// <summary>As <see cref="Row"/>, for a value with colours of its own.</summary>
            public float Rich(string key, string value, float y)
            {
                TextMeshProUGUI k = H.Cut(content, "K", Fc.Text, Reading, S.Dim, 0, y, W, FactH);
                k.text = key;
                TextMeshProUGUI v = H.Cut(content, "V", Fc.Text, Reading, S.White, 0, y, W, FactH, TextAlignmentOptions.MidlineRight);
                v.text = value;
                // a long name gives way to its value, a long value gets smaller first
                float kw = Mathf.Min(S.Width(k), Mathf.Max(W * 0.45f, W - S.Width(v) - 20f));
                k.rectTransform.sizeDelta = new Vector2(kw + 2f, FactH);
                H.ShrinkToFit(v, 22f);
                MenuKit.Move(v.rectTransform, kw + 20f, y, W - kw - 20f, FactH);
                return y + FactH;
            }

            public float Section(string title, float y)
            {
                S.Label(content, "Section", Fc.TextMedium, Title, S.White, 0, y + Gap, W, HeadingH).text = title;
                return y + Gap + HeadingH + 4f;
            }

            public float Paragraph(string text, float y)
            {
                TextMeshProUGUI t = S.Label(content, "Text", Fc.Text, Reading, S.Body, 0, y, W, 10, 0f, TextAlignmentOptions.TopLeft);
                t.enableWordWrapping = true;
                t.text = text;
                float h = Mathf.Ceil(MenuKit.Height(t, text, W)) + 4f;
                t.rectTransform.sizeDelta = new Vector2(W, h);
                return y + h;
            }

            private static string Arrow => S.Has(Fc.Text, "→") ? " → " : " > ";
            /// <summary>"before → now" with the old value dimmed, or only the new one.</summary>
            public static string Change(string before, string now) => before == null ? now : $"{S.DimTag}{before}{Arrow}</color>{now}";
            /// <summary>"Price 5 → 6." for a paragraph.</summary>
            public static string ChangeNote(string what, string before, string now) => $"{what} {before}{Arrow}{now}.";
            /// <summary>A unit's length, width and height in one line.</summary>
            public static string Size(UnitDefinition d) =>
                $"{UnitConverter.DimensionReading(d.length)} × {UnitConverter.DimensionReading(d.width)} × {UnitConverter.DimensionReading(d.height)}";
        }
    }
}
