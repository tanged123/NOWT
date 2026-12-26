using System.Collections.Generic;

namespace NOWT
{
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
    /// Stacks the groups of a list, in order. Every group starts a line of its own: two on one line are read as one, however
    /// much width a group of three leaves empty. No game or Unity types.
    /// </summary>
    internal static class RosterLayout
    {
        /// <summary>
        /// Finds where every group starts; <paramref name="tops"/> gets one height per group, 0 for one without tiles.
        /// Returns the height it all takes, 0 with nothing to show.
        /// </summary>
        public static float Place(IReadOnlyList<int> tiles, int columns, RosterSizes sizes, IList<float> tops)
        {
            float y = 0f;
            for (int g = 0; g < tiles.Count; g++)
            {
                tops[g] = tiles[g] > 0 ? y : 0f;
                if (tiles[g] > 0) y += sizes.head + (tiles[g] + columns - 1) / columns * (sizes.tile + sizes.gap);
            }
            return y > 0f ? y - sizes.gap : 0f;
        }

        /// <summary>
        /// The sizes that show the whole list without scrolling: the normal ones, or as little tighter as it takes. The
        /// heights to fit are tried in order. A list too long even for the tight sizes scrolls anyway, so it gets the normal ones.
        /// </summary>
        public static RosterSizes Fit(IReadOnlyList<int> tiles, int columns, RosterSizes normal, RosterSizes tight, params float[] heights)
        {
            var tops = new float[tiles.Count];
            float most = Place(tiles, columns, normal, tops), least = Place(tiles, columns, tight, tops);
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
