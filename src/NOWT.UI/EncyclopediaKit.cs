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
    /// rows of a facts sheet. The unit gets the screen: the list and the facts are narrow columns at the sides (Compact).
    /// </summary>
    internal static class EncyclopediaKit
    {
        public const float ListW = 744f, ListPanelW = ListW + 2f * Pad, ListX = Edge + Pad, ListTop = PanelY + Pad + ButtonH + Gap;
        /// <summary>The most a list may take before it scrolls: down to the strip in the corner.</summary>
        public const float ListMost = FootY - Edge - Pad - ListTop;
        public const float FactsW = 680f;
        /// <summary>The unit's room, between the list and a panel this wide at the right.</summary>
        public const float MidX = Edge + ListPanelW + Edge;
        public static float MidW(float panelW) => ScreenW - Edge - panelW - Edge - MidX;

        // ---------- tabs and header ----------

        public class Tab { public Image bg, line; public TextMeshProUGUI label; public Hit hit; }

        public static Tab MakeTab(Transform p, string text, float x, float y, float w, float h, Action click)
        {
            var t = new Tab { bg = MenuKit.Box(p, "Tab " + text, x, y, w, h, Color.clear) };
            t.line = MenuKit.Box(t.bg.transform, "Line", 0, h - 4f, w, 4f, S.Line);
            t.label = S.Label(t.bg.transform, "L", Fc.Wide, Label, S.Dim, 0, 0, w, h, 0.05f, TextAlignmentOptions.Center);
            t.label.text = text;
            t.hit = MenuKit.Hit(t.bg, click);
            return t;
        }

        public static void PaintTab(Tab t, bool on)
        {
            S.PaintTab(t.label, t.line, on, t.hit.hover);
        }

        /// <summary>The strip at the top with the category tabs, and the one in the corner with the way back and the keys.</summary>
        public class Frame
        {
            private const float TabW = 212f;
            private readonly Tab[] tabs = new Tab[EncyclopediaScreen.CatNames.Length];
            public readonly KeyStrip keys;

            public Frame(Transform t, Action back, Action<int> goTo, params (string key, string what)[] hints)
            {
                keys = new KeyStrip(t, "‹ BACK", back, hints);
                MenuKit.HeadStrip(t, Strip);
                TextMeshProUGUI title = S.Label(t, "Title", Fc.Wide, 24, S.White, Edge, 0, 10, Strip, 0.04f);
                title.text = "ENCYCLOPEDIA";
                float x = Edge + S.Width(title) + 48f;
                for (int i = 0; i < tabs.Length; i++)
                {
                    int cat = i;
                    tabs[i] = MakeTab(t, EncyclopediaScreen.CatNames[i], x + i * TabW, 0, TabW, Strip - 2f, () => goTo(cat));
                }
                S.Label(t, "Mouse", Fc.Wide, 19, S.Dim, ScreenW - Edge - 900f, 0, 900f, Strip, 0.04f, TextAlignmentOptions.MidlineRight).text =
                    "DRAG TO TURN · WHEEL TO ZOOM";
            }

            public void Paint(int category)
            {
                for (int i = 0; i < tabs.Length; i++) PaintTab(tabs[i], i == category);
                keys.Paint();
            }
        }

        public static string ArrowKeys => S.Has(Fc.Wide, "←→") ? "← →" : "LEFT RIGHT";

        /// <summary>What the camera has for the unit: the room between the panels, or the whole screen without them.</summary>
        public static FreeArea UnitRoom(Curtain curtain, float panelW, float bottom) => curtain.Hidden
            ? new FreeArea(0f, 0f, ScreenW, ScreenH) : new FreeArea(MidX, Strip, MidW(panelW), bottom - Strip);

        // ---------- the list ----------

        /// <summary>The panel of a list, with its search and the button for its filters; as tall as what is listed.</summary>
        public class ListPanel
        {
            private const float FilterW = 144f, NoMatchH = 90f;
            public readonly RectTransform rt, content;
            public readonly TMP_InputField search;
            public readonly ScrollRect scroll;
            public readonly Filters filters;
            private readonly TextMeshProUGUI noMatch;
            private float shown = -1f;

            public ListPanel(Transform t, string placeholder, string nothing)
            {
                rt = Panel(t, "List", Edge, PanelY, ListPanelW, 200f);
                search = H.SearchField(rt, "Search", Pad, Pad, ListW - FilterW - Gap, ButtonH, placeholder, 28f);
                filters = new Filters(t, rt, Pad + ListW - FilterW, Pad, FilterW, Edge + ListPanelW + Gap, PanelY);
                scroll = Scroller(rt, "Rows", Pad, ListTop - PanelY, ListW, 100f, out content);
                noMatch = S.Label(rt, "NoMatch", Fc.Text, Reading, S.Dim, Pad, ListTop - PanelY, ListW, NoMatchH, 0f, TextAlignmentOptions.Center);
                noMatch.text = nothing;
            }

            /// <summary>Fits the panel to a list of this height; 0 when nothing matches.</summary>
            public void Fit(float height)
            {
                if (height == shown) return;
                shown = height;
                bool any = height > 0f;
                noMatch.gameObject.SetActive(!any);
                scroll.viewport.gameObject.SetActive(any);
                content.sizeDelta = new Vector2(ListW, height);
                float h = any ? PanelFit.Height(height, ListMost) : NoMatchH;
                MoveScroller(scroll, Pad, ListTop - PanelY, ListW, h);
                rt.sizeDelta = new Vector2(ListPanelW, ListTop - PanelY + h + Pad);
            }

            public void ToTop()
            {
                scroll.StopMovement();
                content.anchoredPosition = Vector2.zero;
            }

            /// <summary>Whether something in the list is whole, not cut by the edge of what is shown.</summary>
            public bool Whole(float top, float bottom) => RosterLayout.Whole(top, bottom, content.anchoredPosition.y, scroll.viewport.sizeDelta.y);

            /// <summary>Scrolls just far enough to show what lies from top to bottom.</summary>
            public void Show(float top, float bottom)
            {
                float room = scroll.viewport.sizeDelta.y, most = Mathf.Max(0f, content.sizeDelta.y - room), from = content.anchoredPosition.y;
                float to = Mathf.Clamp(Mathf.Clamp(from, bottom - room, Mathf.Max(0f, top)), 0f, most);
                if (to == from) return;
                scroll.StopMovement();
                content.anchoredPosition = new Vector2(0f, to);
            }
        }

        // ---------- the name bar, under the unit ----------

        /// <summary>
        /// One line under the unit: its name between two arrows, what a page adds, and ABOUT, which opens the
        /// description over the line. The bar grows upwards.
        /// </summary>
        public class NameCard
        {
            public const float Most = 1340f, LineH = 84f, ButtonY = (LineH - ChipH) / 2f;
            private const float AboutMost = 400f, Side = 16f;
            /// <summary>For the session, so leafing through reads one description after the other.</summary>
            private static bool aboutOpen;

            public readonly RectTransform rt;
            /// <summary>The line itself, for buttons at <see cref="ButtonY"/>; and what a page has over it.</summary>
            public readonly RectTransform line, extra;
            public readonly TextMeshProUGUI name;
            public readonly float width;
            /// <summary>The bar's top edge: above it is the unit.</summary>
            public float top;
            private readonly float x, bottom;
            private readonly H.SBtn prev, next, aboutBtn;
            private readonly RectTransform rule;
            private readonly ScrollRect scroll;
            private readonly RectTransform content;
            private readonly TextMeshProUGUI about;
            private float right, extraH;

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
                about.lineSpacing = -8f;
                line = MenuKit.TL(rt, "Line", 0, 0, width, LineH);
                rule = MenuKit.Box(line, "Rule", 0, 0, width, 2, S.Line).rectTransform;
                H.SBtn Arrow(string id, float at, bool left)
                {
                    H.SBtn b = H.MakeBtn(line, id, at, (LineH - ButtonH) / 2f, ButtonH, "", false, () => step(left ? -1 : 1), ButtonH);
                    MissionsScreen.Chevron(b.rt, ButtonH / 2f, ButtonH / 2f, S.Gold, left, 1.5f);
                    return b;
                }
                prev = Arrow("Prev", Side, true);
                next = Arrow("Next", width - Side - ButtonH, false);
                right = width - Side - ButtonH - Gap;
                name = H.Cut(line, "UnitName", Fc.Wide, 38, S.White, Side + ButtonH + 20f, 0, 10, LineH);
                name.characterSpacing = 2f;
                H.ShrinkToFit(name, 18f);
                aboutBtn = Button("About", "ABOUT", 128f, () => { aboutOpen = !aboutOpen; LayOut(); });
            }

            /// <summary>Takes room for something at the right end of the line; returns its left edge.</summary>
            public float Take(float w)
            {
                right -= w + TileGap;
                name.rectTransform.sizeDelta = new Vector2(right - name.rectTransform.anchoredPosition.x - Gap, LineH);
                return right + TileGap;
            }

            public H.SBtn Button(string id, string text, float w, Action click) =>
                H.MakeBtn(line, id, Take(w), ButtonY, ChipH, text, false, click, w, 19f, 0.04f);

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
                rule.gameObject.SetActive(y > 0f);
                top = bottom - y - LineH;
                MenuKit.Move(rt, x, top, width, y + LineH);
            }

            public void Paint(bool canStep)
            {
                H.Paint(prev, canStep);
                H.Paint(next, canStep);
                H.Paint(aboutBtn, HasAbout);
                if (HasAbout) aboutBtn.neon.SetGold(aboutOpen);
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
                MenuKit.Box(content, "Line", 0, y + FactH - 2f, W, 2f, S.Line);
                TextMeshProUGUI k = H.Cut(content, "K", Fc.Text, Reading, S.Body, 0, y, W, FactH);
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
                S.Label(content, "Section", Fc.Wide, Label, S.Gold, 0, y + 14f, W, HeadingH, 0.05f).text = title;
                return y + 14f + HeadingH + 2f;
            }

            public float Paragraph(string text, float y)
            {
                TextMeshProUGUI t = S.Label(content, "Text", Fc.Text, Reading, S.Body, 0, y, W, 10, 0f, TextAlignmentOptions.TopLeft);
                t.enableWordWrapping = true;
                t.lineSpacing = -8f;
                t.text = text;
                float h = Mathf.Ceil(MenuKit.Height(t, text, W)) + 4f;
                t.rectTransform.sizeDelta = new Vector2(W, h);
                return y + h;
            }

            private static string Arrow => S.Has(Fc.Text, "→") ? " → " : " > ";
            /// <summary>"before → now" with the old value dimmed, or only the new one.</summary>
            public static string Change(string before, string now) => before == null ? now : $"<color=#8C9096>{before}{Arrow}</color>{now}";
            /// <summary>"Price 5 → 6." for a paragraph.</summary>
            public static string ChangeNote(string what, string before, string now) => $"{what} {before}{Arrow}{now}.";
            /// <summary>A unit's length, width and height in one line.</summary>
            public static string Size(UnitDefinition d) =>
                $"{UnitConverter.DimensionReading(d.length)} × {UnitConverter.DimensionReading(d.width)} × {UnitConverter.DimensionReading(d.height)}";
        }
    }
}
