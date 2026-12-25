using TMPro;
using UnityEngine;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Hangar step 2: the shown weapon's description, in a box under the weapon display. It is the text the game's own
    /// menu shows in its information panel. The box is as tall as the text; a weapon without one has no box.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float DescSize = 26f, DescPad = 24f, DescGap = 16f, DescMin = 240f;
        private static float DescY => BodyY + DispH + DescGap;
        /// <summary>Tallest the box gets: all of the column on a wide screen, less at 16:9, where the aircraft stands below it.</summary>
        private static float DescMax => Mathf.Lerp(DescMin, BodyH - DispH - DescGap, WideShare);
        private static RectTransform descBox;
        private static TextMeshProUGUI descText;

        private static void BuildWeaponText(Transform p)
        {
            descBox = SBox(p, "Description", DispX, DescY, DispW, 100f);
            NeonOf(descBox)?.SetFill(OverView);
            descText = S.Label(descBox, "Text", Fc.Text, DescSize, S.Body, DescPad, DescPad - 6f, DispW - 2 * DescPad, 10, 0f, TextAlignmentOptions.TopLeft);
            descText.enableWordWrapping = true;
            descText.lineSpacing = -8f;
            descBox.gameObject.SetActive(false);
        }

        /// <summary>Shows this weapon's description; null hides the box.</summary>
        private static void ShowWeaponText(WeaponMount m)
        {
            string text = m != null && m.info != null ? m.info.description : null;
            if (string.IsNullOrWhiteSpace(text)) text = m != null ? m.description : null;
            bool show = !string.IsNullOrWhiteSpace(text);
            if (descBox.gameObject.activeSelf != show) descBox.gameObject.SetActive(show);
            if (!show) return;
            text = text.Trim();
            if (descText.text == text) return;

            // a row under the pointer can't be left to scroll the text, so one that is too long gets smaller letters
            float w = DispW - 2 * DescPad, room = DescMax - 2 * DescPad + 12f, h;
            float size = DescSize;
            do
            {
                descText.fontSize = size;
                h = Mathf.Ceil(MenuKit.Height(descText, text, w)) + 4f;
            }
            while (h > room && (size -= 1f) >= 17f);
            h = Mathf.Min(h, room);
            descText.overflowMode = TextOverflowModes.Ellipsis;
            Ui.SetText(descText, text);
            descText.rectTransform.sizeDelta = new Vector2(w, h);
            descBox.sizeDelta = new Vector2(DispW, h + 2 * DescPad - 12f);
        }
    }
}
