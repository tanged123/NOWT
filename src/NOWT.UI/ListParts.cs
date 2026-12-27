using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    // What the lists of the compact menus are made of (ListPanel, MissionsScreen, SettingsScreen, WorkshopScreen).

    /// <summary>A small button whose text always fits: the filters, what is filtered (with a ✕) and the order of a list.</summary>
    internal class ListChip
    {
        private const float Side = 14f, CrossW = 26f, Tight = 9f;
        public const float Size = 27f;
        /// <summary>Choosing it would leave nothing: faint.</summary>
        public bool none;
        public Action click;
        public bool Shown => rt.gameObject.activeSelf;
        private readonly RectTransform rt, x;
        private readonly Neon neon;
        private readonly Hit hit;
        private readonly TextMeshProUGUI label;

        public ListChip(Transform parent, string name, Action click, bool cross = false)
        {
            this.click = click;
            Image bg = MenuKit.Box(parent, name, 0, 0, 10, ChipH, Color.clear);
            rt = bg.rectTransform;
            neon = Neon.Add(rt, behind: true);
            hit = MenuKit.Hit(bg, () => this.click?.Invoke());
            label = H.Cut(rt, "Label", Fc.Text, Size, S.White, 0, 0, 10, ChipH, cross ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center);
            H.ShrinkToFit(label, 18f);
            if (!cross) return;
            x = LineMark.Cross(rt, 8f, ChipH / 2f, 16f, S.White).rectTransform;
        }

        private float CrossRoom => x != null ? CrossW : 0f;

        public float WidthFor(string text)
        {
            label.fontSize = label.fontSizeMax = Size; // it is measured at the latter
            label.text = text;
            return Mathf.Ceil(S.Width(label)) + 4f + 2f * Side + CrossRoom;
        }

        /// <summary>The size at which a centred text fits a chip that wide.</summary>
        public float SizeFor(string text, float w)
        {
            label.fontSize = label.fontSizeMax = Size; // it is measured at the latter
            label.text = text;
            return Mathf.Floor(Size * Mathf.Min(1f, (w - 2f * Tight) / (S.Width(label) + 1f)));
        }

        public void Set(string text, float left, float top, float w, float size = Size)
        {
            rt.gameObject.SetActive(true);
            MenuKit.Move(rt, left, top, w, ChipH);
            label.text = text;
            label.fontSizeMax = size;
            float side = x != null ? Side : Tight; // centred text needs less room at its sides
            MenuKit.Move(label.rectTransform, side, 0, w - 2f * side - CrossRoom, ChipH);
            if (x != null) x.anchoredPosition = new Vector2(w - Side - 16f, x.anchoredPosition.y);
        }

        public void Hide() => rt.gameObject.SetActive(false);

        public void Paint(bool on)
        {
            if (!Shown) return;
            neon.SetGold(on);
            neon.SetFill(hit.hover ? S.Hover : S.BoxBg);
            label.color = on ? S.Gold : none ? S.Faint : S.White;
        }
    }

    /// <summary>A line in the column left of a list: a group and how many it has, with a gold bar when it is picked.</summary>
    internal sealed class RailRow
    {
        public const float Height = 50f;
        public readonly RectTransform rt;
        public readonly TextMeshProUGUI name;
        private readonly Image bg, bar;
        private readonly TextMeshProUGUI count;
        private readonly Hit hit;
        private int number = -1; // none shown until it is set
        /// <summary>Something in the group needs a look: its number is red.</summary>
        public bool alarm;

        public RailRow(Transform parent, string id, float railW, Action click)
        {
            bg = MenuKit.Box(parent, id, 2f, 0, railW - 2f, Height, Color.clear);
            rt = bg.rectTransform;
            bar = MenuKit.Box(rt, "Bar", 0, 0, 6f, Height, S.Gold);
            count = S.Label(rt, "Count", Fc.Text, 28, S.Dim, railW - 2f - Pad - 60f, 0, 60f, Height, 0f, TextAlignmentOptions.MidlineRight);
            name = H.Cut(rt, "Name", Fc.Text, Reading, S.White, Pad, 0, railW - 2f * Pad - 64f, Height);
            H.ShrinkToFit(name, 22f);
            hit = MenuKit.Hit(bg, click);
        }

        public int Number
        {
            set
            {
                number = value;
                count.text = value.ToString();
            }
        }

        public void Paint(bool on)
        {
            bg.color = on ? MenuKit.A(S.Gold, 0.16f) : hit.hover ? S.Hover : Color.clear;
            bar.enabled = on;
            name.color = on ? S.Gold : number == 0 ? S.Faint : S.White;
            count.color = alarm ? S.Red : on ? S.Gold : number == 0 ? S.Faint : S.Dim;
        }
    }
}
