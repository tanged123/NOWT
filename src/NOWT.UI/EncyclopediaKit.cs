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
    /// What the encyclopedia's two pages share, the aircraft's (EncyclopediaAircraft) and the other categories'
    /// (EncyclopediaUnits): where things stand, the header with the category tabs, the name card under the unit and the
    /// rows of a facts sheet. Sizes are for a canvas 1440 high.
    /// </summary>
    internal static class EncyclopediaKit
    {
        public const float Scale = 0.75f, Pad = 64f, Gap = 20f, BodyY = 164f, BodyB = 1272f, HeadH = 142f, FootY = 1284f, TabH = 62f;
        public const float TileW = 147f, TileGap = 8f, FilterH = 38f, SearchH = 56f, FactPad = 24f;
        public static float W => MenuKit.Wide / Scale;
        public static float RightW => Mathf.Lerp(800f, 1006f, MenuKit.Extra / Scale / 880f); // 880: what 21:9 has over 16:9
        public static float RightX => W - Pad - RightW;
        /// <summary>The list is a whole number of the aircraft page's tiles wide.</summary>
        public static int Cols => WideLayout.Columns(W * 0.27f, TileW, TileGap, 4);
        public static float ListW => Cols * (TileW + TileGap) - TileGap;
        public static float MidX => Pad + ListW + 16f + Gap;
        public static float MidW => RightX - Gap - MidX;
        public static float FactW => RightW - 2 * FactPad;

        // ---------- tabs and header ----------

        public class Tab { public Image bg, line; public TextMeshProUGUI label; public Hit hit; }
        private static readonly Color TabLit = new Color32(0x24, 0x23, 0x1C, 255);

        public static Tab MakeTab(Transform p, string text, float x, float y, float w, Action click)
        {
            var t = new Tab { bg = MenuKit.Box(p, "Tab " + text, x, y, w, TabH, Color.clear) };
            t.line = MenuKit.Box(t.bg.transform, "Line", 0, TabH - 4f, w, 4f, S.Line);
            t.label = S.Label(t.bg.transform, "L", Fc.Wide, 18, S.Dim, 0, 0, w, TabH, 0.08f, TextAlignmentOptions.Center);
            t.label.text = text;
            H.ShrinkToFit(t.label, 12f);
            t.hit = MenuKit.Hit(t.bg, click);
            return t;
        }

        public static void PaintTab(Tab t, bool on)
        {
            t.bg.color = on ? TabLit : Color.clear;
            t.line.color = on ? S.Gold : S.Line;
            t.label.color = on ? S.Gold : t.hit.hover ? S.White : S.Dim;
        }

        /// <summary>The top and bottom strips: back, the title, the category tabs, and the keys.</summary>
        public class Frame
        {
            private readonly Tab[] tabs = new Tab[EncyclopediaScreen.CatNames.Length];
            private readonly H.SBtn headBack, footBack;

            public Frame(Transform t, Action back, Action<int> goTo, params (string key, string what)[] hints)
            {
                MenuKit.Strips(t, HeadH, FootY); // the scene stays clear between them, and the game's camera still reads the mouse
                headBack = H.MakeBtn(t, "HeadBack", Pad, 44, 56, "", false, back, 56f);
                MissionsScreen.Chevron(headBack.rt, 28, 28, S.White, true, 1.2f);
                S.Label(t, "Title", Fc.Wide, 24, S.White, 142, 44, 420, 56, 0.08f).text = "ENCYCLOPEDIA";
                for (int i = 0; i < tabs.Length; i++)
                {
                    int cat = i;
                    float w = MidW / tabs.Length;
                    tabs[i] = MakeTab(t, EncyclopediaScreen.CatNames[i], MidX + i * w, 40, w, () => goTo(cat));
                }
                float x = Pad;
                foreach ((string key, string what) in hints) x = S.KeyHint(t, x, 1326, key, what, out _) + 28f;
                footBack = H.MakeBtn(t, "Back", W - Pad - 200f, 1312, 80, "BACK", false, back, 200f);
            }

            public void Paint(int category)
            {
                for (int i = 0; i < tabs.Length; i++) PaintTab(tabs[i], i == category);
                H.Paint(headBack, true);
                H.Paint(footBack, true);
            }
        }

        public static string ArrowKeys => S.Has(Fc.Wide, "←→") ? "← →" : "LEFT RIGHT";

        // ---------- the name card, under the unit ----------

        /// <summary>
        /// The name between two arrows, a row of chips, what a page adds of its own, and the description. As tall as its
        /// texts need, from the bottom up.
        /// </summary>
        public class NameCard
        {
            public const float NameH = 84f, ChipH = 38f, AboutMax = 190f, CardPad = 28f, ChipY = NameH + 16f;
            public readonly RectTransform rt;
            public readonly TextMeshProUGUI name;
            /// <summary>The card's top edge: above it is the unit.</summary>
            public float top = BodyB;
            private readonly H.SBtn prev, next;
            private readonly ScrollRect scroll;
            private readonly RectTransform content;
            private readonly TextMeshProUGUI about;
            private readonly (RectTransform rt, TextMeshProUGUI label)[] chips = new (RectTransform, TextMeshProUGUI)[3];

            public NameCard(Transform t, Action<int> step)
            {
                rt = H.SBox(t, "Card", MidX, 922, MidW, 350);
                rt.GetComponent<Image>().raycastTarget = true;
                prev = H.MakeBtn(rt, "Prev", 0, 0, NameH, "", false, () => step(-1), NameH);
                MissionsScreen.Chevron(prev.rt, NameH / 2f, NameH / 2f, S.Gold, true, 1.6f);
                next = H.MakeBtn(rt, "Next", MidW - NameH, 0, NameH, "", false, () => step(1), NameH);
                MissionsScreen.Chevron(next.rt, NameH / 2f, NameH / 2f, S.Gold, false, 1.6f);
                MenuKit.Box(rt, "Rule", 0, NameH, MidW, 2, S.Gold);
                name = S.Label(rt, "Name", Fc.Wide, 36, S.White, NameH + 12, 0, MidW - 2 * NameH - 24, NameH, 0.04f, TextAlignmentOptions.Center);
                H.ShrinkToFit(name, 16f);
                for (int i = 0; i < chips.Length; i++)
                {
                    RectTransform chip = H.SBox(rt, "Chip" + i, 0, ChipY, 10, ChipH);
                    chips[i] = (chip, S.Label(chip, "T", Fc.Wide, 12.5f, S.Body, 0, 0, 10, ChipH, 0.06f, TextAlignmentOptions.Center));
                    chips[i].label.overflowMode = TextOverflowModes.Ellipsis;
                }
                scroll = H.Scroller(rt, "About", CardPad, 0, MidW - 2 * CardPad + 12f, AboutMax, out content);
                about = S.Label(content, "Text", Fc.Text, 22, S.Body, 0, 0, MidW - 2 * CardPad - 6f, 10, 0f, TextAlignmentOptions.TopLeft);
                about.enableWordWrapping = true;
                about.lineSpacing = -8f;
            }

            /// <summary>Up to three chips from the left edge to end; an empty text has none.</summary>
            public void SetChips(float end, params string[] texts)
            {
                float x = CardPad;
                for (int i = 0; i < chips.Length; i++)
                {
                    (RectTransform chip, TextMeshProUGUI label) = chips[i];
                    string text = i < texts.Length ? texts[i] : "";
                    label.text = MissionsScreen.Esc(text);
                    float w = Mathf.Min(S.Width(label) + 30f, end - x);
                    bool any = text.Length > 0 && w > 50f;
                    chip.gameObject.SetActive(any);
                    if (!any) continue;
                    chip.anchoredPosition = new Vector2(x, chip.anchoredPosition.y);
                    chip.sizeDelta = new Vector2(w, ChipH);
                    label.rectTransform.sizeDelta = new Vector2(w, ChipH);
                    x += w + 8f;
                }
            }

            /// <summary>Puts the description this far down the card and fits the card to it.</summary>
            public void SetAbout(string text, float y)
            {
                about.text = MissionsScreen.Esc((text ?? "").Trim());
                float textW = about.rectTransform.sizeDelta.x, h = Mathf.Ceil(MenuKit.Height(about, about.text, textW)) + 4f, shownH = Mathf.Min(h, AboutMax);
                about.rectTransform.sizeDelta = new Vector2(textW, h);
                content.sizeDelta = new Vector2(content.sizeDelta.x, h);
                content.anchoredPosition = Vector2.zero;
                MenuKit.Move(scroll.viewport, CardPad, y, scroll.viewport.sizeDelta.x, shownH);
                MenuKit.Move((RectTransform)scroll.verticalScrollbar.transform, MidW - 14f, y, 6f, shownH);
                float all = y + shownH + 16f;
                top = BodyB - all;
                MenuKit.Move(rt, MidX, top, MidW, all);
            }

            public void Paint(bool canStep)
            {
                H.Paint(prev, canStep);
                H.Paint(next, canStep);
            }
        }

        // ---------- facts ----------

        /// <summary>A scrolled sheet of facts, written anew for each unit: rows of a name and a value, headings and paragraphs.</summary>
        public class FactSheet
        {
            public const float RowH = 43f;
            private const float ColGap = 34f;
            public readonly RectTransform content;
            private readonly ScrollRect scroll;

            public FactSheet(RectTransform p)
            {
                scroll = H.Scroller(p, "Rows", FactPad, 8, RightW - FactPad - 4f, p.sizeDelta.y - 16f, out content);
            }

            public void Clear()
            {
                foreach (Transform old in content) UnityEngine.Object.Destroy(old.gameObject);
            }

            /// <summary>Call last, with the height of it all.</summary>
            public void Finish(float height)
            {
                content.sizeDelta = new Vector2(content.sizeDelta.x, height + 8f);
                scroll.StopMovement();
                content.anchoredPosition = Vector2.zero;
            }

            /// <summary>Figures in two columns, row by row. Returns where they end.</summary>
            public float Figures(System.Collections.Generic.IReadOnlyList<(string, string)> figures, float y)
            {
                float w = (FactW - ColGap) / 2f;
                for (int i = 0; i < figures.Count; i++) Fact(figures[i].Item1, figures[i].Item2, i % 2 * (w + ColGap), y + i / 2 * RowH, w);
                return y + (figures.Count + 1) / 2 * RowH;
            }

            /// <summary>One fact over the whole width, left out without a value. Returns where it ends.</summary>
            public float Row(string key, string value, float y)
            {
                if (string.IsNullOrEmpty(value)) return y;
                Fact(key, MissionsScreen.Esc(value), 0, y, FactW);
                return y + RowH;
            }

            public float Section(string title, float y)
            {
                S.Label(content, "Section", Fc.Wide, 14, S.Gold, 0, y + 20f, FactW, 24, 0.08f).text = title;
                return y + 50f;
            }

            public float Paragraph(string text, float y)
            {
                TextMeshProUGUI t = S.Label(content, "Text", Fc.Text, 23, S.Body, 0, y, FactW, 10, 0f, TextAlignmentOptions.TopLeft);
                t.enableWordWrapping = true;
                t.lineSpacing = -8f;
                t.text = text;
                float h = Mathf.Ceil(MenuKit.Height(t, text, FactW)) + 4f;
                t.rectTransform.sizeDelta = new Vector2(FactW, h);
                return y + h;
            }

            private void Fact(string key, string value, float x, float y, float w)
            {
                MenuKit.Box(content, "Line", x, y + RowH - 1f, w, 1f, S.Line);
                TextMeshProUGUI k = S.Label(content, "K", Fc.Text, 22, S.Dim, x, y, w, RowH);
                k.text = key;
                float kw = S.Width(k) + 16f;
                TextMeshProUGUI v = H.Cut(content, "V", Fc.Text, 22, S.White, x + kw, y, w - kw, RowH, TextAlignmentOptions.MidlineRight);
                H.ShrinkToFit(v, 16f);
                v.text = value;
            }

            private static string Arrow => S.Has(Fc.Text, "→") ? " → " : " > ";
            /// <summary>"before → now" with the old value dimmed, or only the new one.</summary>
            public static string Change(string before, string now) => before == null ? now : $"<color=#8C9096>{before}{Arrow}</color>{now}";
            /// <summary>"Price 5 → 6." for a paragraph.</summary>
            public static string ChangeNote(string what, string before, string now) => $"{what} {before}{Arrow}{now}.";
        }

        /// <summary>Who made it, for a chip.</summary>
        public static string MadeBy(bool known, bool modded, string author) =>
            !known ? "" : !modded ? "THE GAME'S OWN" : author.Length > 0 ? "MOD BY " + author.ToUpperInvariant() : "MODDED";
    }
}
