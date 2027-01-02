using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// Draws a damage picture as lines when it is only an outline around one even shade: the same outline, with the
    /// seams between the aircraft's parts inside it, as the game's own pictures have. The seams come from the filled
    /// pictures that show each part's damage. No game or Unity types.
    /// </summary>
    internal static class PartLines
    {
        /// <summary>A part's filled picture, and where it lies on the damage picture.</summary>
        public sealed class Part
        {
            public bool[] Lit;
            public int Width, Height;

            /// <summary>The point of this picture at (x, y) of the damage picture, both 0 to 1 from the lower left: u = Ux x + Uy y + U0.</summary>
            public float Ux, Uy, U0, Vx, Vy, V0;

            /// <summary>How much of the damage picture it covers.</summary>
            internal float Area()
            {
                int lit = 0;
                foreach (bool b in Lit) if (b) lit++;
                float turn = Math.Abs(Ux * Vy - Uy * Vx);
                return !(turn > 0f) || float.IsInfinity(turn) ? 0f : lit / (float)(Width * Height) / turn;
            }
        }

        private const int Fine = 2;            // small points along each side of a point, for smooth lines
        private const float Outline = 2.8f, Seam = 1.6f; // widths in points of a drawing of EvenLines.Longest
        private const int Bright = 100;        // of 255: an outline is at least this light
        private const int Differs = 40;        // of 255: a line inside differs by more from the shade around it
        private const int Filled = 50;         // of 255: an inside this light is a fill; EvenLines would turn it solid white
        private const float FewOnFill = 0.05f; // of a filled inside: gaps between the parts make up to 0.043
        private const float FewOnBlack = 0.02f; // of a black inside: the sparsest picture with real lines has 0.04
        private const float Enough = 0.7f;     // of the aircraft must belong to a part, or the seams would mean nothing
        private const float Speck = 0.0015f;   // of the aircraft: a smaller patch of a part is no shape of its own

        /// <summary>Whether the picture has nothing drawn inside its outline.</summary>
        public static bool Empty(byte[] rgba, int width, int height)
        {
            byte[] light = Light(rgba, width, height);
            bool[] inside = Inside(light, width, height);
            if (!Bounds(inside, width, height, out int left, out int right, out int low, out int high)) return false;
            int longest = Math.Max(right - left, high - low) + 1;
            float[] depth = DistanceTo(inside, false, width, height);
            float margin = Math.Max(4f, longest / 80f);
            var shades = new int[256];
            int points = 0;
            for (int i = 0; i < light.Length; i++)
                if (depth[i] > margin) { shades[light[i]]++; points++; }
            if (points < longest * longest * 0.01f) return false; // all thin: nothing to draw in
            int shade = 0;
            for (int sum = shades[0]; sum * 2 < points; sum += shades[++shade]) { }
            int lines = 0;
            for (int s = 0; s < 256; s++) if (Math.Abs(s - shade) > Differs) lines += shades[s];
            return lines < points * (shade >= Filled ? FewOnFill : FewOnBlack);
        }

        /// <summary>The picture as lines, RGBA with its ground as it was (black or clear); null if it has no outline.</summary>
        public static byte[] Draw(byte[] rgba, int width, int height, IReadOnlyList<Part> parts, out int newWidth, out int newHeight)
        {
            newWidth = width;
            newHeight = height;
            bool[] old = Inside(Light(rgba, width, height), width, height);
            if (!Bounds(old, width, height, out int left, out int right, out int low, out int high)) return null;
            int longest = Math.Max(right - left, high - low) + 1;
            float shrink = Math.Max(1f, longest / (float)EvenLines.Longest);
            newWidth = Math.Max(1, (int)Math.Round(width / shrink));
            newHeight = Math.Max(1, (int)Math.Round(height / shrink));
            float line = longest / shrink / EvenLines.Longest * Fine;

            int w = newWidth * Fine, h = newHeight * Fine;
            var inside = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    inside[y * w + x] = old[y * height / h * width + x * width / w];
            float[] toEdge = DistanceTo(inside, false, w, h);
            float[] toSeam = Seams(inside, parts, w, h);

            bool onBlack = rgba[3] >= 128;
            var made = new byte[newWidth * newHeight * 4];
            for (int y = 0; y < newHeight; y++)
                for (int x = 0; x < newWidth; x++)
                {
                    float sum = 0f;
                    for (int k = 0; k < Fine * Fine; k++)
                    {
                        int i = (y * Fine + k / Fine) * w + x * Fine + k % Fine;
                        if (!inside[i]) continue;
                        float edge = Outline * line + 0.5f - toEdge[i];
                        float seam = toSeam == null ? 0f : Seam * line / 2f + 1f - toSeam[i];
                        sum += Math.Max(0f, Math.Min(1f, Math.Max(edge, seam)));
                    }
                    byte v = (byte)Math.Round(sum / (Fine * Fine) * 255f);
                    int at = (y * newWidth + x) * 4;
                    made[at] = made[at + 1] = made[at + 2] = onBlack ? v : (byte)255;
                    made[at + 3] = onBlack ? (byte)255 : v;
                }
            return made;
        }

        /// <summary>How far each point is from a seam between two parts; null if the parts don't cover the aircraft.</summary>
        private static float[] Seams(bool[] inside, IReadOnlyList<Part> parts, int w, int h)
        {
            // Seen from above parts lie over each other. The smaller one counts, or it would vanish in the larger.
            var order = new List<Part>(parts);
            order.RemoveAll(p => p.Area() <= 0f);
            order.Sort((a, b) => b.Area().CompareTo(a.Area()));
            var owner = new int[w * h];
            for (int i = 0; i < owner.Length; i++) owner[i] = -1;
            for (int n = 0; n < order.Count; n++) Stamp(order[n], n, owner, inside, w, h);

            int all = 0, owned = 0;
            for (int i = 0; i < owner.Length; i++)
                if (inside[i]) { all++; if (owner[i] >= 0) owned++; }
            if (owned < all * Enough) return null;

            Spread(owner, inside, w, h);
            DropSpecks(owner, w, h, all * Speck);
            Spread(owner, inside, w, h);
            owner = Smooth(Smooth(owner, w, h), w, h);

            var seam = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (owner[i] < 0) continue;
                    if (x + 1 < w && owner[i + 1] >= 0 && owner[i + 1] != owner[i]) seam[i] = true;
                    if (y + 1 < h && owner[i + w] >= 0 && owner[i + w] != owner[i]) seam[i] = true;
                }
            return DistanceTo(seam, true, w, h);
        }

        private static void Stamp(Part p, int number, int[] owner, bool[] inside, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                float down = (y + 0.5f) / h;
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (!inside[i]) continue;
                    float across = (x + 0.5f) / w;
                    float u = (p.Ux * across + p.Uy * down + p.U0) * p.Width, v = (p.Vx * across + p.Vy * down + p.V0) * p.Height;
                    if (u >= 0f && v >= 0f && u < p.Width && v < p.Height && p.Lit[(int)v * p.Width + (int)u]) owner[i] = number;
                }
            }
        }

        /// <summary>Gives what no part covers to the nearest one.</summary>
        private static void Spread(int[] owner, bool[] inside, int w, int h)
        {
            var next = new Queue<int>();
            for (int i = 0; i < owner.Length; i++) if (owner[i] >= 0) next.Enqueue(i);
            while (next.Count > 0)
            {
                int i = next.Dequeue();
                foreach (int j in Beside(i, w, h))
                    if (j >= 0 && inside[j] && owner[j] < 0) { owner[j] = owner[i]; next.Enqueue(j); }
            }
        }

        private static void DropSpecks(int[] owner, int w, int h, float least)
        {
            var seen = new bool[owner.Length];
            var patch = new List<int>();
            for (int start = 0; start < owner.Length; start++)
            {
                if (seen[start] || owner[start] < 0) continue;
                patch.Clear();
                patch.Add(start);
                seen[start] = true;
                for (int k = 0; k < patch.Count; k++)
                    foreach (int j in Beside(patch[k], w, h))
                        if (j >= 0 && !seen[j] && owner[j] == owner[start]) { seen[j] = true; patch.Add(j); }
                if (patch.Count < least) foreach (int i in patch) owner[i] = -1;
            }
        }

        /// <summary>Gives each point to the part that most of its neighbourhood belongs to, so that ragged seams become straight.</summary>
        private static int[] Smooth(int[] owner, int w, int h)
        {
            const int reach = 4;
            var made = (int[])owner.Clone();
            var count = new Dictionary<int, int>();
            for (int y = reach; y < h - reach; y++)
                for (int x = reach; x < w - reach; x++)
                {
                    int i = y * w + x, own = owner[i];
                    if (own < 0) continue;
                    if (owner[i - reach] == own && owner[i + reach] == own && owner[i - reach * w] == own && owner[i + reach * w] == own) continue;
                    count.Clear();
                    for (int v = -reach; v <= reach; v++)
                        for (int u = -reach; u <= reach; u++)
                        {
                            int o = owner[i + v * w + u];
                            if (o < 0 || u * u + v * v > reach * reach + 1) continue;
                            count.TryGetValue(o, out int n);
                            count[o] = n + 1;
                        }
                    int best = own;
                    foreach (KeyValuePair<int, int> c in count) if (c.Value > count[best]) best = c.Key;
                    made[i] = best;
                }
            return made;
        }

        private static IEnumerable<int> Beside(int i, int w, int h)
        {
            int x = i % w;
            yield return x > 0 ? i - 1 : -1;
            yield return x < w - 1 ? i + 1 : -1;
            yield return i >= w ? i - w : -1;
            yield return i < w * (h - 1) ? i + w : -1;
        }

        private static byte[] Light(byte[] rgba, int width, int height)
        {
            var light = new byte[width * height];
            for (int i = 0; i < light.Length; i++)
                light[i] = (byte)(Math.Max(rgba[i * 4], Math.Max(rgba[i * 4 + 1], rgba[i * 4 + 2])) * rgba[i * 4 + 3] / 255);
            return light;
        }

        /// <summary>All that can't be reached from the picture's rim without crossing a bright line.</summary>
        private static bool[] Inside(byte[] light, int width, int height)
        {
            var inside = new bool[light.Length];
            for (int i = 0; i < inside.Length; i++) inside[i] = true;
            var next = new Stack<int>();
            void Reach(int i)
            {
                if (i < 0 || !inside[i] || light[i] >= Bright) return;
                inside[i] = false;
                next.Push(i);
            }
            for (int x = 0; x < width; x++) { Reach(x); Reach((height - 1) * width + x); }
            for (int y = 0; y < height; y++) { Reach(y * width); Reach(y * width + width - 1); }
            while (next.Count > 0) foreach (int j in Beside(next.Pop(), width, height)) Reach(j);
            return inside;
        }

        private static bool Bounds(bool[] on, int width, int height, out int left, out int right, out int low, out int high)
        {
            left = width; right = -1; low = height; high = -1;
            for (int i = 0; i < on.Length; i++)
            {
                if (!on[i]) continue;
                int x = i % width, y = i / width;
                left = Math.Min(left, x); right = Math.Max(right, x);
                low = Math.Min(low, y); high = Math.Max(high, y);
            }
            return right >= 0;
        }

        /// <summary>The distance to the nearest point that is as asked, to within a few hundredths (two sweeps).</summary>
        private static float[] DistanceTo(bool[] map, bool value, int w, int h)
        {
            const float side = 1f, slant = 1.4142f;
            var d = new float[map.Length];
            for (int i = 0; i < d.Length; i++) d[i] = map[i] == value ? 0f : 1e6f;
            void Try(int i, int x, int y, float step)
            {
                // Beyond the picture is no point of it: an aircraft that touches the rim ends there.
                float there = x < 0 || y < 0 || x >= w || y >= h ? value ? 1e6f : 0f : d[y * w + x];
                if (there + step < d[i]) d[i] = there + step;
            }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    Try(i, x - 1, y, side); Try(i, x, y - 1, side); Try(i, x - 1, y - 1, slant); Try(i, x + 1, y - 1, slant);
                }
            for (int y = h - 1; y >= 0; y--)
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = y * w + x;
                    Try(i, x + 1, y, side); Try(i, x, y + 1, side); Try(i, x + 1, y + 1, slant); Try(i, x - 1, y + 1, slant);
                }
            return d;
        }
    }
}
