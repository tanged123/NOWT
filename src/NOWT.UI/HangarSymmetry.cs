using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Symmetric pylon pairs on the hangar screen. The game links a pair of hardpoint sets (left / right) and, while
    /// both carry the same thing, shows one selector for both (the partner hides) with a split button beside it.
    /// Splitting shows the partner so each side can be picked on its own; the game links them again once both sides
    /// carry the same thing. The hangar screen lists only the shown selectors, so without the split button a linked
    /// pair could only be set together. SPLIT on the slot calls the game's own WeaponSelector.SplitSymmetry.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float SplitW = 50f, SplitH = 16f;

        /// <summary>The game shows its split button exactly while this selector stands for a linked pair.</summary>
        private static bool IsLinkedPair(WeaponSelector sel)
        {
            var b = F<Button>(sel, "symmetryButton");
            return b != null && b.gameObject.activeSelf;
        }

        private static void MakeSlotSplit(Slot s)
        {
            s.split = MakeBtn(s.head.rectTransform, "Split", 0, 0, SplitW, SplitH, new Color(1, 1, 1, 0.14f),
                Blue.WithAlphaC(0.35f), new Color(1, 1, 1, 0.06f), () => Split(s.sel));
            Vector2 r = new Vector2(1, 0.5f);
            Ui.Place(s.split.rt, r, r, new Vector2(-4f, 0f), new Vector2(SplitW, SplitH));
            s.split.label = Text(s.split.rt, "Label", 10, Ui.CText, TextAlignmentOptions.Center, 0, 0, SplitW, SplitH);
            s.split.label.text = "<cspace=0.08em>SPLIT</cspace>";
            s.split.rt.gameObject.SetActive(false);
        }

        /// <summary>Shows SPLIT on a linked pair, and names the pair when the game has no name for it.</summary>
        private static string DrawSlotSplit(Slot s, bool usable, string label)
        {
            bool pair = s.sel != null && usable && IsLinkedPair(s.sel);
            if (s.split.rt.gameObject.activeSelf != pair) s.split.rt.gameObject.SetActive(pair);
            float right = pair ? 4f + SplitW + 6f : 8f; // the title stops short of the button
            if (!Mathf.Approximately(s.title.rectTransform.offsetMax.x, -right)) Ui.Fill(s.title.rectTransform, 12, 0, right, 0);
            if (!pair) return label;
            bool open = openSlot >= 0 && openSlot < slots.Count && slots[openSlot] == s;
            s.split.bg.color = s.split.hit.hover ? s.split.hover : open ? new Color(0, 0, 0, 0.18f) : s.split.normal;
            s.split.label.color = open ? Ui.CInk : Ui.CText;
            return string.IsNullOrWhiteSpace(label) ? PairName(s.sel) : label;
        }

        private static void Split(WeaponSelector sel)
        {
            if (sel == null || !IsLinkedPair(sel)) return;
            CloseList();
            try { sel.SplitSymmetry(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: splitting pylons: {e.Message}"); }
        }

        /// <summary>
        /// A linked pair whose hardpoint sets have no SymmetryName shows a blank title in the game. Name it from the
        /// words its two sets share at the end: "Left Fuselage Pylon" + "Right Fuselage Pylon" = "FUSELAGE PYLON X2".
        /// </summary>
        private static string PairName(WeaponSelector sel)
        {
            string a = F<HardpointSet>(sel, "hardpointSet")?.name ?? "";
            var other = F<WeaponSelector>(sel, "symmetryWeaponSelector");
            string b = other != null ? F<HardpointSet>(other, "hardpointSet")?.name ?? "" : "";
            string shared = NOWT.HangarText.SharedEnding(a, b);
            return (shared.Length > 0 ? shared : a).ToUpperInvariant() + " X2";
        }
    }
}
