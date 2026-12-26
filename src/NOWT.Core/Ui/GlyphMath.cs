using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>A flat map (x, y) → (A·x + B·y + Tx, C·x + D·y + Ty).</summary>
    internal readonly struct FlatMap
    {
        public readonly float A, B, C, D, Tx, Ty;

        public FlatMap(float a, float b, float c, float d, float tx, float ty)
        {
            A = a; B = b; C = c; D = d; Tx = tx; Ty = ty;
        }

        public static FlatMap Identity => new FlatMap(1, 0, 0, 1, 0, 0);

        public float X(float x, float y) => A * x + B * y + Tx;
        public float Y(float x, float y) => C * x + D * y + Ty;
    }

    /// <summary>
    /// Sums for moving the parts of the damage diagram, the aircraft from above with its nose up, with the real aircraft
    /// (no Unity or game types, so it is unit tested). Aircraft space is the game's: x right, y up, z forward, in metres.
    /// </summary>
    internal static class GlyphMath
    {
        /// <summary>How thick a part looks edge-on, against its length: a nacelle on its end is still a circle.</summary>
        private const float Thickness = 0.28f;

        /// <summary>
        /// How a flat part looks from above after turning by degrees about an axis through a hinge: turned for a swept
        /// wing (upright axis), foreshortened for a tilting rotor or a folding tip (level axis).
        /// </summary>
        /// <param name="ax">The axis in aircraft space, any length above zero.</param>
        /// <param name="hx">The hinge on the diagram, right.</param>
        /// <param name="hy">The hinge on the diagram, up (towards the nose).</param>
        public static FlatMap Turn(float ax, float ay, float az, float degrees, float hx, float hy)
        {
            float len = (float)Math.Sqrt(ax * ax + ay * ay + az * az);
            if (!(len > 1e-6f)) return FlatMap.Identity;
            ax /= len; ay /= len; az /= len;
            double r = degrees * Math.PI / 180.0;
            float c = (float)Math.Cos(r), s = (float)Math.Sin(r), k = 1f - c;

            // The level part of the turn: where "right" (x) and "forward" (z) end up, seen from above.
            float a = c + ax * ax * k, b = ay * s + ax * az * k;
            float cc = -ay * s + ax * az * k, d = c + az * az * k;

            float level = ax * ax + az * az;
            if (level > 1e-6f)
            {
                // Seen edge-on the part would vanish, so keep its thickness along the way it is foreshortened.
                float facing = c + ay * ay * k; // 1 = seen flat, 0 = edge-on
                float shown = (float)Math.Sqrt(facing * facing + Thickness * Thickness * (1f - Math.Min(1f, facing * facing)));
                float px = az, py = -ax; // across the axis
                float n = shown - facing;
                a += n * px * px; b += n * px * py;
                cc += n * px * py; d += n * py * py;
            }
            return new FlatMap(a, b, cc, d, hx - a * hx - b * hy, hy - cc * hx - d * hy);
        }

        /// <summary>
        /// What a turn about this axis is called on the HUD: SWEEP about an upright axis, TILT about one across the
        /// aircraft, FOLD about one along it.
        /// </summary>
        public static string MotionName(float ax, float ay, float az)
        {
            float x = Math.Abs(ax), y = Math.Abs(ay), z = Math.Abs(az);
            return y >= x && y >= z ? "SWEEP" : x >= z ? "TILT" : "FOLD";
        }

        /// <summary>A part's place on the aircraft (x right, z forward, metres) and on the diagram (u right, v up).</summary>
        public readonly struct Pair
        {
            public readonly float X, Z, U, V;
            public Pair(float x, float z, float u, float v) { X = x; Z = z; U = u; V = v; }
        }

        /// <summary>
        /// Where the aircraft sits on its diagram, from parts seen on both: u = scale·x + offsetU, v = scale·z + offsetV.
        /// The diagram's units can start anywhere (the game's start at a corner), so both offsets are found. Pairs far off
        /// the rest are left out (a part drawn elsewhere than its model). error: the typical miss, in diagram units.
        /// False with too few pairs to tell.
        /// </summary>
        public static bool Fit(IReadOnlyList<Pair> pairs, out float scale, out float offsetU, out float offsetV, out float error)
        {
            scale = offsetU = offsetV = 0f;
            error = float.MaxValue;
            int n = pairs.Count;
            if (n < 4) return false;
            var use = new bool[n];
            for (int i = 0; i < n; i++) use[i] = true;
            var miss = new float[n];
            for (int pass = 0; pass < 6; pass++)
            {
                float xm = 0f, zm = 0f, um = 0f, vm = 0f;
                int m = 0;
                for (int i = 0; i < n; i++)
                    if (use[i]) { xm += pairs[i].X; zm += pairs[i].Z; um += pairs[i].U; vm += pairs[i].V; m++; }
                xm /= m; zm /= m; um /= m; vm /= m;
                float top = 0f, bottom = 0f;
                for (int i = 0; i < n; i++)
                {
                    if (!use[i]) continue;
                    Pair p = pairs[i];
                    top += (p.X - xm) * (p.U - um) + (p.Z - zm) * (p.V - vm);
                    bottom += (p.X - xm) * (p.X - xm) + (p.Z - zm) * (p.Z - zm);
                }
                if (bottom < 1e-4f) return false;
                scale = top / bottom;
                offsetU = um - scale * xm;
                offsetV = vm - scale * zm;
                for (int i = 0; i < n; i++)
                {
                    float du = scale * pairs[i].X + offsetU - pairs[i].U, dv = scale * pairs[i].Z + offsetV - pairs[i].V;
                    miss[i] = (float)Math.Sqrt(du * du + dv * dv);
                }
                var sorted = (float[])miss.Clone();
                Array.Sort(sorted);
                error = sorted[n / 2];
                float limit = Math.Max(2f * error, 1e-3f);
                for (int i = 0; i < n; i++) use[i] = miss[i] <= limit;
            }
            return scale > 0f;
        }

        /// <summary>
        /// Why these pairs can't tell where the aircraft sits, in words for the log; null when they look usable.
        /// </summary>
        public static string Unusable(IReadOnlyList<Pair> pairs)
        {
            if (pairs.Count < 4) return $"only {pairs.Count} of its fixed parts have a picture";
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = x0, z1 = x1, u0 = x0, u1 = x1, v0 = x0, v1 = x1;
            foreach (Pair p in pairs)
            {
                x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X); z0 = Math.Min(z0, p.Z); z1 = Math.Max(z1, p.Z);
                u0 = Math.Min(u0, p.U); u1 = Math.Max(u1, p.U); v0 = Math.Min(v0, p.V); v1 = Math.Max(v1, p.V);
            }
            if (Math.Max(x1 - x0, z1 - z0) < 0.1f) return "its parts are all in one place";
            if (Math.Max(u1 - u0, v1 - v0) < 1f) return "its part pictures are all in one place";
            return null;
        }

        /// <summary>
        /// The middle of what is painted (true) in a picture, as fractions of its size from the bottom left. False for
        /// an empty picture.
        /// </summary>
        public static bool Middle(bool[] painted, int width, int height, out float x, out float y)
        {
            int x0 = width, y0 = height, x1 = -1, y1 = -1;
            for (int i = 0; i < painted.Length; i++)
            {
                if (!painted[i]) continue;
                int px = i % width, py = i / width;
                x0 = Math.Min(x0, px); x1 = Math.Max(x1, px); y0 = Math.Min(y0, py); y1 = Math.Max(y1, py);
            }
            x = (x0 + x1 + 1) * 0.5f / width;
            y = (y0 + y1 + 1) * 0.5f / height;
            return x1 >= 0;
        }

        /// <summary>A mask (width·height, true = set) grown by radius pixels every way, corners included.</summary>
        public static bool[] Grow(bool[] mask, int width, int height, int radius)
        {
            var across = new bool[mask.Length];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (!mask[y * width + x]) continue;
                    int to = Math.Min(width - 1, x + radius);
                    for (int i = Math.Max(0, x - radius); i <= to; i++) across[y * width + i] = true;
                }
            var grown = new bool[mask.Length];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (!across[y * width + x]) continue;
                    int to = Math.Min(height - 1, y + radius);
                    for (int i = Math.Max(0, y - radius); i <= to; i++) grown[i * width + x] = true;
                }
            return grown;
        }
    }
}
