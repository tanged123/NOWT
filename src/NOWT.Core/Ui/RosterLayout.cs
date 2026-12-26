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
    /// The heights an aircraft list is made of: a group's heading (in the hangar only the space over it, since the ranks stand
    /// beside their tiles), a tile, and the gap under a row of tiles.
    /// </summary>
    internal readonly struct RosterSizes
    {
        public readonly float head, tile, gap;

        public RosterSizes(float head, float tile, float gap) { this.head = head; this.tile = tile; this.gap = gap; }

        /// <summary>From one set of sizes (0) to another (1).</summary>
        public static RosterSizes Between(RosterSizes a, RosterSizes b, float t) =>
            new RosterSizes(a.head + (b.head - a.head) * t, a.tile + (b.tile - a.tile) * t, a.gap + (b.gap - a.gap) * t);
    }

    /// <summary>
    /// Stacks an aircraft list's groups. Unless told otherwise, groups that need one row share a line when they fit on it, so that a group of three
    /// doesn't leave most of the list's width empty. No game or Unity types.
    /// </summary>
    internal static class RosterLayout
    {
        /// <summary>A group gets at least this many columns, or its heading would run into the next one's.</summary>
        public const int MinColumns = 2;

        /// <summary>
        /// Places every group that has tiles; <paramref name="places"/> gets one entry per group. Returns the height it all
        /// takes, 0 with nothing to show. A line is a heading over rows of tiles. A one-row group goes on the first line
        /// with room for it, which may be above a longer group that comes before it; without <paramref name="share"/> every
        /// group has its own lines, in order.
        /// </summary>
        public static float Place(IReadOnlyList<int> tiles, int columns, RosterSizes sizes, IList<GroupPlace> places, bool share = true)
        {
            float row = sizes.tile + sizes.gap, y = 0f;
            var shared = new List<GroupPlace>(); // the lines of one-row groups; columns: how many are taken
            for (int g = 0; g < tiles.Count; g++)
            {
                int n = tiles[g];
                places[g] = default;
                if (n <= 0) continue;
                if (n > columns || !share)
                {
                    places[g] = new GroupPlace { columns = columns, y = y };
                    y += sizes.head + (n + columns - 1) / columns * row;
                    continue;
                }
                int wide = Math.Min(columns, Math.Max(n, MinColumns));
                int at = shared.FindIndex(l => l.columns + wide <= columns);
                if (at < 0)
                {
                    at = shared.Count;
                    shared.Add(new GroupPlace { y = y });
                    y += sizes.head + row;
                }
                GroupPlace line = shared[at];
                places[g] = new GroupPlace { column = line.columns, columns = wide, y = line.y };
                line.columns += wide;
                shared[at] = line;
            }
            return y > 0f ? y - sizes.gap : 0f;
        }

        /// <summary>
        /// The sizes that show the whole list without scrolling: the normal ones, or as little tighter as it takes. The
        /// heights to fit are tried in order. A list too long even for the tight sizes scrolls anyway, so it gets the normal ones.
        /// </summary>
        public static RosterSizes Fit(IReadOnlyList<int> tiles, int columns, RosterSizes normal, RosterSizes tight, bool share, params float[] heights)
        {
            var places = new GroupPlace[tiles.Count];
            float most = Place(tiles, columns, normal, places, share), least = Place(tiles, columns, tight, places, share);
            foreach (float h in heights)
            {
                if (most <= h) return normal;
                if (least <= h) return RosterSizes.Between(normal, tight, (most - h) / (most - least)); // the height is linear in the sizes
            }
            return normal;
        }

        /// <summary>Whether something from top to bottom is whole in the shown part of a scrolled list, not cut by its edge.</summary>
        public static bool Whole(float top, float bottom, float scrolled, float shown) =>
            top >= scrolled - 1f && bottom <= scrolled + shown + 1f; // 1: rounding at either end of the list
    }
}
