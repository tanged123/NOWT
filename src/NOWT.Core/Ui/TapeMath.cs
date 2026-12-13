using System;
using System.Globalization;

namespace NOWT
{
    /// <summary>
    /// Scrolling tapes for the centre layout (docs/hud-layout.md, "Centre tapes"): which ticks a speed, altitude or
    /// heading tape shows, and where. A tape is centred on the current value; ticks sit every <c>step</c> units,
    /// <c>px</c> reference pixels apart, every <c>majorEvery</c>-th one long. Game-free so it can be unit tested
    /// (tests/NOWT.Tests/TapeMathTests.cs).
    /// </summary>
    internal static class TapeMath
    {
        public struct Tick
        {
            /// <summary>The value at this tick (unwrapped: a heading tape can give -10 or 370).</summary>
            public float Value;
            /// <summary>Reference px from the tape's centre, positive toward higher values.</summary>
            public float Offset;
            public bool Major;
        }

        /// <summary>
        /// Fills <paramref name="into"/> with the ticks within <paramref name="halfSpan"/> px of the centre, lowest
        /// first; returns how many. <paramref name="floor"/>: no ticks below it (speed and height don't go negative).
        /// </summary>
        public static int Ticks(float value, float step, int majorEvery, float px, float halfSpan, Tick[] into, float floor = float.NegativeInfinity)
        {
            if (step <= 0f || px <= 0f || into == null) return 0;
            float span = halfSpan / px * step;
            long first = (long)Math.Ceiling((value - span) / step - 1e-4);
            long last = (long)Math.Floor((value + span) / step + 1e-4);
            int n = 0;
            for (long k = first; k <= last && n < into.Length; k++)
            {
                float v = k * step;
                if (v < floor - 1e-4f) continue;
                into[n++] = new Tick
                {
                    Value = v,
                    Offset = (v - value) / step * px,
                    Major = majorEvery > 0 && k % majorEvery == 0,
                };
            }
            return n;
        }

        /// <summary>Compass heading in degrees, 0 to 360, from the forward vector's east (x) and north (z) parts.</summary>
        public static float Heading(float east, float north)
        {
            double deg = Math.Atan2(east, north) * 180.0 / Math.PI;
            return Wrap360((float)deg);
        }

        public static float Wrap360(float deg)
        {
            float d = deg % 360f;
            if (d < 0f) d += 360f;
            return d >= 360f ? 0f : d;
        }

        /// <summary>A tape's tick step for the unit the game reads out: 10 for speeds, 50 m or 100 ft for heights.</summary>
        public static float StepFor(string unit, bool altitude)
        {
            if (!altitude) return 10f;
            return unit != null && unit.Trim().StartsWith("ft", StringComparison.OrdinalIgnoreCase) ? 100f : 50f;
        }

        /// <summary>The number in a game reading's number part ("1,204" → 1204). False if it isn't one.</summary>
        public static bool TryNumber(string number, out float value)
        {
            value = 0f;
            if (string.IsNullOrEmpty(number)) return false;
            return float.TryParse(number.Replace(",", "").Replace(" ", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }
    }
}
