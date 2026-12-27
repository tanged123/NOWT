using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The panel at the left of a page with several parts: their names in a column that stays in view, the picked one
    /// beside it. It is as tall as the longer of the two; a part that doesn't fit scrolls.
    /// </summary>
    internal sealed class RailPanel
    {
        private const float RailW = 316f, HeadH = 44f, Top = Pad + HeadH + Gap;
        /// <summary>The column with the names, inside its margins: for what a page adds under them.</summary>
        public const float RailIn = RailW - 2f * Pad;
        /// <summary>Where the picked part starts, for what a page puts under it.</summary>
        public const float ColumnX = RailW + Pad;

        /// <summary>The picked part's width.</summary>
        public readonly float width;
        public readonly RectTransform box, content;
        public readonly RailRow[] rows;
        /// <summary>The lines over the picked part: its name, and a few words at the right.</summary>
        public readonly TextMeshProUGUI title, note;
        /// <summary>Where the column with the names ends; a page that adds something there moves it down.</summary>
        public float railBottom;
        private readonly RectTransform rule;
        private readonly ScrollRect scroll;

        public RailPanel(Transform t, float panelW, string caption, string[] names, Action<int> pick)
        {
            width = panelW - ColumnX - Pad;
            box = Panel(t, "Panel", Edge, PanelY, panelW, 200f);
            rule = MenuKit.Box(box, "Rule", RailW, Pad, 2f, 10f, S.Line).rectTransform;
            Caps(box, caption, Pad, Pad, RailIn);
            float y = Pad + HeadingH;
            rows = new RailRow[names.Length];
            for (int i = 0; i < names.Length; i++, y += RailRow.Height)
            {
                int part = i;
                rows[i] = new RailRow(box, "Nav", RailW, () => pick(part));
                rows[i].rt.anchoredPosition = new Vector2(rows[i].rt.anchoredPosition.x, -y);
                rows[i].name.text = names[i];
            }
            railBottom = y;
            title = S.Label(box, "Title", Fc.Wide, Compact.Label, S.Gold, ColumnX, Pad, width, HeadH, 0.04f);
            note = S.Label(box, "Note", Fc.Text, 26f, S.Dim, ColumnX, Pad, width, HeadH, 0f, TextAlignmentOptions.MidlineRight);
            scroll = Scroller(box, "Part", ColumnX, Top, width, 100f, out content);
        }

        /// <summary>
        /// Sizes the panel for a part that tall, and scrolls it to <paramref name="at"/>. <paramref name="foot"/> is the room
        /// for what stays in view under the part; returns where that starts.
        /// </summary>
        public float Fit(float height, float at = 0f, float foot = 0f)
        {
            float under = foot > 0f ? foot + Gap : 0f;
            float view = PanelFit.Height(height, Mathf.Min(PanelMost, FootY - Edge - PanelY) - Top - under - Pad);
            content.sizeDelta = new Vector2(width, height);
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(at, 0f, height - view));
            MoveScroller(scroll, ColumnX, Top, width, view);
            float bottom = Mathf.Max(railBottom, Top + view + under);
            box.sizeDelta = new Vector2(box.sizeDelta.x, bottom + Pad);
            rule.sizeDelta = new Vector2(2f, bottom - Pad);
            return Top + view + Gap;
        }

        public void Paint(int picked)
        {
            for (int i = 0; i < rows.Length; i++) rows[i].Paint(i == picked);
        }
    }
}
