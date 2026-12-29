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

    /// <summary>
    /// A word to click: a group, a filter, the order of a list. It has no box until it is picked or pointed at. With an
    /// arrow it opens its choices.
    /// </summary>
    internal sealed class ListWord
    {
        /// <summary>Room at its sides, for the plate: a row of words starts this much left of the text over it.</summary>
        public const float Side = 14f;
        private const float ArrowW = 30f;
        /// <summary>Choosing it would leave nothing: faint.</summary>
        public bool none;
        public Action click;
        public readonly RectTransform rt;
        private readonly Plate plate;
        private readonly Hit hit;
        private readonly TextMeshProUGUI label;
        private readonly LineMark arrow;

        public ListWord(Transform parent, string name, Action click, bool opens = false)
        {
            this.click = click;
            rt = MenuKit.TL(parent, name, 0, 0, 10, ChipH);
            plate = rt.gameObject.AddComponent<Plate>();
            hit = MenuKit.Hit(plate, () => this.click?.Invoke());
            label = H.Cut(rt, "Label", Fc.TextMedium, Size, S.Dim, Side, 0, 10, ChipH);
            if (!opens) return;
            arrow = LineMark.Chevron(rt, 0, ChipH / 2f, S.Dim, false);
            arrow.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            arrow.rectTransform.localEulerAngles = new Vector3(0f, 0f, -90f);
        }

        private const float Size = 32f;
        public bool Shown => rt.gameObject.activeSelf;

        /// <summary>Sets the text; returns how wide the word is with it.</summary>
        public float Say(string text)
        {
            Ui.SetText(label, text);
            return Mathf.Ceil(S.Width(label)) + 2f + 2f * Side + (arrow != null ? ArrowW : 0f);
        }

        public void Place(float x, float y, float w)
        {
            rt.gameObject.SetActive(true);
            MenuKit.Move(rt, x, y, w, ChipH);
            label.rectTransform.sizeDelta = new Vector2(w - 2f * Side - (arrow != null ? ArrowW : 0f), ChipH);
            if (arrow != null) arrow.rectTransform.anchoredPosition = new Vector2(w - Side - 8f, -ChipH / 2f);
        }

        public void Hide() => rt.gameObject.SetActive(false);

        /// <param name="on">Picked: white on a plate. Lit: white, for a filter that has something chosen.</param>
        public void Paint(bool on, bool lit = false)
        {
            if (!Shown) return;
            plate.SetPicked(on);
            plate.SetFill(hit.hover ? S.Hover : Color.clear);
            label.color = on || lit || hit.hover ? S.White : none ? S.Faint : S.Dim;
            if (arrow != null) arrow.color = label.color;
        }
    }

    /// <summary>A line in the column at the left of a page: one of its parts, and how many there are in it.</summary>
    internal sealed class RailRow
    {
        public const float Height = 68f;
        public readonly RectTransform rt;
        public readonly TextMeshProUGUI name;
        private readonly Plate plate;
        private readonly TextMeshProUGUI count;
        private readonly Hit hit;
        private int number = -1; // none shown until it is set
        /// <summary>Something in the group needs a look: its number is red.</summary>
        public bool alarm;

        public RailRow(Transform parent, string id, float railW, Action click)
        {
            const float side = 16f;
            float w = railW - 2f * (Pad - side);
            rt = MenuKit.TL(parent, id, Pad - side, 0, w, Height);
            plate = rt.gameObject.AddComponent<Plate>();
            count = S.Label(rt, "Count", Fc.Text, Caption, S.Dim, w - side - 60f, 0, 60f, Height, 0f, TextAlignmentOptions.MidlineRight);
            name = H.Cut(rt, "Name", Fc.TextMedium, Reading, S.White, side, 0, w - 2f * side, Height);
            H.ShrinkToFit(name, 24f);
            hit = MenuKit.Hit(plate, click);
        }

        public int Number
        {
            set
            {
                number = value;
                count.text = value.ToString();
                name.rectTransform.sizeDelta = new Vector2(rt.sizeDelta.x - 32f - S.Width(count) - 12f, Height);
            }
        }

        public void Paint(bool on)
        {
            plate.SetPicked(on);
            plate.SetFill(hit.hover ? S.Hover : Color.clear);
            name.color = number == 0 && !on ? S.Faint : on || hit.hover ? S.White : S.Body;
            count.color = alarm ? S.Red : S.Dim;
        }
    }
}
