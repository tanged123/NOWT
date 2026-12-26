using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>Where one group stands in the hangar's list: its first column and row, and how many columns it has.</summary>
    internal struct GroupPlace
    {
        public int column, columns;
        public float y;
    }

    /// <summary>
    /// Stacks the hangar list's groups. Small ones (half a line or less) share a line when they fit on it, so that a
    /// group of three doesn't leave most of the list's width empty. No game or Unity types.
    /// </summary>
    internal static class RosterLayout
    {
        /// <summary>A group gets at least this many columns, or its heading would run into the next one's.</summary>
        public const int MinColumns = 2;

        /// <summary>
        /// Places every group that has tiles; <paramref name="places"/> gets one entry per group. Returns the height it all
        /// takes, 0 with nothing to show. A line is a heading (head) over rows of tiles (row, with the gap under it).
        /// </summary>
        public static float Place(IReadOnlyList<int> tiles, int columns, float head, float row, float gap, IList<GroupPlace> places)
        {
            float y = 0f;
            int used = 0; // columns taken by the small groups on the current line
            for (int g = 0; g < tiles.Count; g++)
            {
                int n = tiles[g];
                places[g] = default;
                if (n <= 0) continue;
                bool small = n * 2 <= columns;
                if (used > 0 && (!small || used + Math.Max(n, MinColumns) > columns)) { y += head + row; used = 0; }
                places[g] = new GroupPlace { column = used, columns = small ? Math.Max(n, MinColumns) : columns, y = y };
                if (small) used += Math.Max(n, MinColumns);
                else y += head + (n + columns - 1) / columns * row;
            }
            if (used > 0) y += head + row;
            return y > 0f ? y - gap : 0f;
        }
    }
}
