using System;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Symmetric pylon pairs on the hangar screen. The game links a pair of hardpoint sets (left / right) and, while
    /// both carry the same thing, shows one selector for both (the partner hides) with a split button beside it.
    /// Splitting shows the partner so each side can be picked on its own; the game links them again once both sides
    /// carry the same thing. The hangar screen lists only the shown selectors, so without the split button a linked
    /// pair could only be set together. SPLIT on the pylon card calls the game's own WeaponSelector.SplitSymmetry.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float SplitW = 96f, SplitH = 44f;

        /// <summary>The game shows its split button exactly while this selector stands for a linked pair.</summary>
        private static bool IsLinkedPair(WeaponSelector sel)
        {
            var b = F<Button>(sel, "symmetryButton");
            return b != null && b.gameObject.activeSelf;
        }

        private static void MakeSlotSplit(Slot s)
        {
            s.split = MakeBtn(s.rt, "Split", CardW - CardIn - SplitW, 6f, SplitH, "Split", false, () => Split(s.sel), SplitW, Compact.Caption);
            s.split.rt.gameObject.SetActive(false);
        }

        /// <summary>Shows SPLIT beside a linked pair's name. Returns the x where the strip's free room ends.</summary>
        private static float DrawSlotSplit(Slot s)
        {
            bool pair = s.sel != null && s.usable && IsLinkedPair(s.sel);
            if (s.split.rt.gameObject.activeSelf != pair) s.split.rt.gameObject.SetActive(pair);
            if (!pair) return CardW - CardIn;
            Paint(s.split, true);
            return CardW - CardIn - SplitW - 12f;
        }

        private static void Split(WeaponSelector sel)
        {
            if (sel == null || !IsLinkedPair(sel)) return;
            CloseCargo();
            try { sel.SplitSymmetry(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: splitting pylons: {e.Message}"); }
        }

        /// <summary>
        /// A linked pair whose hardpoint sets have no SymmetryName shows a blank title in the game. Name it from the
        /// words its two sets share at the end: "Left Fuselage Pylon" + "Right Fuselage Pylon" = "Fuselage pylon x2".
        /// </summary>
        private static string PairName(WeaponSelector sel)
        {
            string a = F<HardpointSet>(sel, "hardpointSet")?.name ?? "";
            var other = F<WeaponSelector>(sel, "symmetryWeaponSelector");
            string b = other != null ? F<HardpointSet>(other, "hardpointSet")?.name ?? "" : "";
            string shared = NOWT.HangarText.SharedEnding(a, b);
            return NOWT.HangarText.Sentence(shared.Length > 0 ? shared : a) + " x2";
        }
    }
}
