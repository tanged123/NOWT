using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// Where an objective's name goes on the round minimap: beside or over its diamond, inside the rim and clear of what is
    /// drawn there already (game-free, unit tested). In pixels from the map's top left corner (y down).
    /// </summary>
    internal static class ScopeLabels
    {
        /// <summary>From the diamond's centre to its name.</summary>
        public const float Beside = 12f;

        public const float Height = 16f;

        private const float RimGap = 3f, Step = 6f;
        private const int Steps = 8;

        /// <summary>
        /// Finds the nearest place level with the diamond or a little above or under it, on its right if there is room
        /// there, else on its left, else centred over or under it. False if there is none: the diamond then goes without
        /// a name. The diamond itself has to be in taken.
        /// </summary>
        /// <param name="size">The map's width and height.</param>
        public static bool Place(float x, float y, float width, float size, IReadOnlyList<ScreenRect> taken, out ScreenRect label)
        {
            for (int k = 0; k <= 2 * Steps; k++)
            {
                float middle = y + (k + 1) / 2 * Step * (k % 2 == 1 ? -1f : 1f);
                for (int side = 0; side < 3; side++)
                {
                    float left = side == 0 ? x + Beside : side == 1 ? x - Beside - width : x - width / 2f;
                    label = new ScreenRect(left, left + width, middle - Height / 2f, middle + Height / 2f);
                    if (InRim(label, size / 2f) && Clear(label, taken)) return true;
                }
            }
            label = default;
            return false;
        }

        private static bool InRim(ScreenRect r, float radius)
        {
            float dx = Math.Max(Math.Abs(r.Left - radius), Math.Abs(r.Right - radius));
            float dy = Math.Max(Math.Abs(r.Top - radius), Math.Abs(r.Bottom - radius));
            float reach = radius - RimGap;
            return dx * dx + dy * dy <= reach * reach;
        }

        private static bool Clear(ScreenRect r, IReadOnlyList<ScreenRect> taken)
        {
            for (int i = 0; i < taken.Count; i++)
                if (r.Touches(taken[i], 0f)) return false;
            return true;
        }
    }
}
