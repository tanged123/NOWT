using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>Where the compact menus' panels go and how large they get. No game or Unity types.</summary>
    internal static class PanelFit
    {
        /// <summary>
        /// Breaks a row of buttons into lines no wider than <paramref name="room"/>: how many go on each line, in order. One
        /// that is too wide by itself still gets its line.
        /// </summary>
        public static List<int> Lines(IReadOnlyList<float> widths, float gap, float room)
        {
            var lines = new List<int>();
            float used = 0f;
            foreach (float w in widths)
            {
                if (lines.Count > 0 && used + gap + w <= room)
                {
                    lines[lines.Count - 1]++;
                    used += gap + w;
                }
                else
                {
                    lines.Add(1);
                    used = w;
                }
            }
            return lines;
        }

        /// <summary>
        /// The bottom edge of a box beside the strip in the bottom left corner: as low as <paramref name="lowest"/> where the
        /// strip ends before the box begins, else over the strip.
        /// </summary>
        public static float Bottom(float left, float stripRight, float stripTop, float lowest, float gap) =>
            left >= stripRight + gap ? lowest : Math.Min(lowest, stripTop - gap);

        /// <summary>How many of n buttons stand on a line: two of two or four, three of any other number.</summary>
        public static int Columns(int n) => n <= 2 || n == 4 ? 2 : 3;
        public static int Rows(int n, int columns) => (n + columns - 1) / columns;

        /// <summary>A panel is as tall as its content up to a limit; from there on the content scrolls.</summary>
        public static float Height(float content, float most) => Math.Max(0f, Math.Min(content, most));
    }
}
