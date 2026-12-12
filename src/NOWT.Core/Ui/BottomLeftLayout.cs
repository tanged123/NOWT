using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// Sizes and order for the bottom-left weapons and systems cards (docs/hud-layout.md, zones BL Weapons and
    /// BL Systems). Game-free so it can be unit tested (tests/NOWT.Tests/BottomLeftLayoutTests.cs).
    /// All values are reference pixels; y grows up from the screen bottom.
    /// </summary>
    internal static class BottomLeftLayout
    {
        public const float Margin = 32f;          // screen margin
        public const float CardW = 320f;          // weapons card width, and the systems card's minimum
        public const float GroupGap = 8f;         // weapons card to systems card, and between system cards
        public const float Pad = 8f;              // weapons card padding, top and bottom
        public const float SelectedH = 40f;       // the selected weapon's row
        public const float RuleGap = 6f;          // space under the rule below the selected row
        public const float RowH = 24f;            // each other weapon's row
        public const float SystemsH = 62f;        // systems card, nozzle, gear and brake cards

        /// <summary>Height of the weapons card with the selected row and <paramref name="others"/> more rows.</summary>
        public static float WeaponsHeight(int others) =>
            Pad + SelectedH + (others > 0 ? 1f + RuleGap + others * RowH : 0f) + Pad;

        /// <summary>Bottom of the systems row: above the weapons card when it shows, else on the margin.</summary>
        public static float SystemsBottom(bool weaponsShown, int others) =>
            Margin + (weaponsShown ? WeaponsHeight(others) + GroupGap : 0f);

        /// <summary>
        /// The other weapons in the game's cycling order: the station after the selected one first, wrapping
        /// round, so the top row is always what "next weapon" picks. Returns indices into the station list;
        /// with no selection (selected &lt; 0) the list starts at the first station.
        /// </summary>
        public static List<int> CycleOrder(int count, int selected)
        {
            var order = new List<int>();
            if (count <= 0) return order;
            for (int step = 1; step <= count; step++)
            {
                int i = ((selected + step) % count + count) % count;
                if (i != selected) order.Add(i);
            }
            return order;
        }
    }
}
