using System;

namespace NOWT
{
    /// <summary>
    /// Gives a damage picture's lines the strength and weight that all others have. The game and each mod drew theirs at
    /// another size, so on the HUD some were bold and others nearly gone. The drawing keeps its place in the
    /// picture, because the parts' own pictures lie on top of it. No game or Unity types.
    /// </summary>
    internal static class EvenLines
    {
        /// <summary>Points along the longest side of the drawing afterwards; a smaller one keeps its size.</summary>
        public const int Longest = 504;

        /// <summary>The line weight to reach at least, in points of a drawing of <see cref="Longest"/>.</summary>
        public const float Weight = 2.8f;

        private const float Faint = 40f; // of 255: below it is ground

        /// <summary>
        /// Takes RGBA bytes and returns the new ones, with their size; null if nothing is drawn. A picture on a black ground
        /// (the game's, for a material that adds light) stays one, and a picture on a clear ground too.
        /// </summary>
        public static byte[] Redraw(byte[] rgba, int width, int height, out int newWidth, out int newHeight)
        {
            newWidth = width;
            newHeight = height;
            bool onBlack = Solid(rgba, 0) && Solid(rgba, width - 1) && Solid(rgba, width * (height - 1)) && Solid(rgba, width * height - 1);
            var light = new float[width * height];
            int left = width, right = -1, low = height, high = -1;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width + x) * 4;
                    float v = Math.Max(rgba[i], Math.Max(rgba[i + 1], rgba[i + 2])) * rgba[i + 3] / 255f;
                    light[y * width + x] = v;
                    if (v <= Faint) continue;
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    low = Math.Min(low, y); high = Math.Max(high, y);
                }
            if (right < 0) return null;

            int longest = Math.Max(right - left, high - low) + 1;
            float shrink = Math.Max(1f, longest / (float)Longest);
            newWidth = Math.Max(1, (int)Math.Round(width / shrink));
            newHeight = Math.Max(1, (int)Math.Round(height / shrink));
            float[] small = Brightest(light, width, height, newWidth, newHeight);
            Strengthen(small);
            float weight = MeanWeight(small, newWidth, newHeight) * Longest * shrink / longest;
            if (weight < Weight) small = Widen(small, newWidth, newHeight, Math.Min(1f, (Weight - weight) / 2f));

            var made = new byte[small.Length * 4];
            for (int i = 0; i < small.Length; i++)
            {
                byte v = (byte)Math.Round(small[i] * 255f);
                made[i * 4] = made[i * 4 + 1] = made[i * 4 + 2] = onBlack ? v : (byte)255;
                made[i * 4 + 3] = onBlack ? (byte)255 : v;
            }
            return made;
        }

        private static bool Solid(byte[] rgba, int point) => rgba[point * 4 + 3] >= 128;

        /// <summary>Each new point takes the brightest of the old ones under it: a mean would wash thin lines out.</summary>
        private static float[] Brightest(float[] old, int width, int height, int newWidth, int newHeight)
        {
            var made = new float[newWidth * newHeight];
            for (int y = 0; y < newHeight; y++)
            {
                int y0 = y * height / newHeight, y1 = Math.Max(y0 + 1, (y + 1) * height / newHeight);
                for (int x = 0; x < newWidth; x++)
                {
                    int x0 = x * width / newWidth, x1 = Math.Max(x0 + 1, (x + 1) * width / newWidth);
                    float best = 0f;
                    for (int v = y0; v < y1; v++)
                        for (int u = x0; u < x1; u++) best = Math.Max(best, old[v * width + u]);
                    made[y * newWidth + x] = best;
                }
            }
            return made;
        }

        /// <summary>Measured against the picture's own strong lines (all but the brightest 15 %), so faint drawings come out as solid as bold ones.</summary>
        private static void Strengthen(float[] light)
        {
            var count = new int[256];
            int drawn = 0;
            foreach (float v in light)
                if (v > Faint) { count[Math.Min(255, (int)v)]++; drawn++; }
            int strong = 255;
            for (int above = 0; strong > Faint && above + count[strong] <= drawn * 0.15f; strong--) above += count[strong];
            for (int i = 0; i < light.Length; i++)
                light[i] = Math.Max(0f, Math.Min(1f, (light[i] - strong * 0.35f) / (strong * 0.45f)));
        }

        /// <summary>The area of the lines over half their edge. A slanted edge counts its steps, 1.27 times its length on average.</summary>
        private static float MeanWeight(float[] light, int width, int height)
        {
            float area = 0f;
            int edges = 0;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    area += light[i];
                    bool on = light[i] > 0.5f;
                    if (x > 0 && on != light[i - 1] > 0.5f) edges++;
                    if (y > 0 && on != light[i - width] > 0.5f) edges++;
                }
            return edges == 0 ? float.MaxValue : 2f * area / edges * 1.27f;
        }

        /// <summary>Lights the points beside each line by this share of its own light.</summary>
        private static float[] Widen(float[] light, int width, int height, float share)
        {
            var made = (float[])light.Clone();
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    float beside = 0f;
                    if (x > 0) beside = Math.Max(beside, light[i - 1]);
                    if (x < width - 1) beside = Math.Max(beside, light[i + 1]);
                    if (y > 0) beside = Math.Max(beside, light[i - width]);
                    if (y < height - 1) beside = Math.Max(beside, light[i + width]);
                    made[i] = Math.Max(made[i], beside * share);
                }
            return made;
        }
    }
}
