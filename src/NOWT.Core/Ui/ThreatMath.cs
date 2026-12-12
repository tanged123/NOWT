using System;
using System.Collections.Generic;
using System.Globalization;

namespace NOWT
{
    /// <summary>
    /// Wording and ordering for incoming-missile warnings: seeker tags, clock bearings, high/low and time to
    /// impact. Game-free, unit tested.
    /// </summary>
    internal static class ThreatMath
    {
        /// <summary>Elevation (degrees above your horizon) beyond which a missile is called HIGH or LOW.</summary>
        public const float HighLowDeg = 20f;

        /// <summary>Closing speeds at or below this (m/s) count as not closing: no time to impact.</summary>
        public const float MinClosing = 1f;

        /// <summary>
        /// Short seeker tag for the game's seeker name: IR, SARH and ARH stay as they are; "INS / Opt." and
        /// "Optical" become OPT, "Laser" becomes LSR, and a missile without a seeker shows MSL.
        /// </summary>
        public static string SeekerTag(string seeker)
        {
            switch (seeker)
            {
                case null:
                case "": return "MSL";
                case "INS / Opt.": return "OPT";
                case "Optical": return "OPT";
                case "Laser": return "LSR";
                default: return seeker.ToUpperInvariant();
            }
        }

        /// <summary>Seconds until a missile this far (m) away, closing this fast (m/s), arrives; infinity if not closing.</summary>
        public static float TimeToImpact(float distance, float closing) =>
            closing > MinClosing ? distance / closing : float.PositiveInfinity;

        /// <summary>
        /// How urgent a missile is, lower first: by time to impact, and after every missile that is closing,
        /// by distance.
        /// </summary>
        public static float Urgency(float distance, float closing)
        {
            float tti = TimeToImpact(distance, closing);
            return float.IsInfinity(tti) ? 1e6f + distance : tti;
        }

        /// <summary>
        /// Clock position (1 to 12) of a bearing measured clockwise from the nose in degrees: 0 is 12 o'clock,
        /// 90 is 3 o'clock, -90 (or 270) is 9 o'clock. Each hour covers 30 degrees centred on it.
        /// </summary>
        public static int Clock(float bearingDeg)
        {
            float b = bearingDeg % 360f;
            if (b < 0f) b += 360f;
            int hour = (int)Math.Floor((b + 15f) / 30f) % 12;
            return hour == 0 ? 12 : hour;
        }

        /// <summary>HIGH or LOW when the missile is more than <see cref="HighLowDeg"/> above or below your horizon, else empty.</summary>
        public static string HighLow(float elevationDeg) =>
            elevationDeg > HighLowDeg ? "HIGH" : elevationDeg < -HighLowDeg ? "LOW" : "";

        /// <summary>Where a missile is, as a pilot calls it: "8 O'CLOCK LOW", "12 O'CLOCK".</summary>
        public static string Position(float bearingDeg, float elevationDeg)
        {
            string hl = HighLow(elevationDeg);
            string clock = Clock(bearingDeg) + " O'CLOCK";
            return hl.Length > 0 ? clock + " " + hl : clock;
        }

        /// <summary>Whole seconds to impact for display, or "--" when the missile isn't closing.</summary>
        public static string Seconds(float tti) =>
            float.IsInfinity(tti) || float.IsNaN(tti) ? "--" : Math.Max(0, (int)Math.Round(tti)).ToString();

        /// <summary>Distance and position in sentence case, for the radar card: "4.2 km, 7 o'clock high".</summary>
        public static string Callout(float distanceM, float bearingDeg, float elevationDeg)
        {
            string s = Km(distanceM) + " km, " + Clock(bearingDeg) + " o'clock";
            string hl = HighLow(elevationDeg);
            return hl.Length > 0 ? s + " " + hl.ToLowerInvariant() : s;
        }

        /// <summary>Kilometres with one decimal, culture-independent: 4150 m is "4.2".</summary>
        public static string Km(float meters) => (meters / 1000f).ToString("0.0", CultureInfo.InvariantCulture);

        /// <summary>
        /// The missiles listed under the radar card's header: every index except the most urgent one, in list order
        /// (nearest first), at most <paramref name="max"/>.
        /// </summary>
        public static List<int> Others(int count, int urgent, int max)
        {
            var list = new List<int>();
            for (int i = 0; i < count && list.Count < max; i++)
                if (i != urgent) list.Add(i);
            return list;
        }
    }
}
