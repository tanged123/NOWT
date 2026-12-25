using System;
using System.Collections.Generic;
using System.Globalization;

namespace NOWT
{
    /// <summary>
    /// Words and numbers for the HUD's aircraft gadgets: engine nozzles, tilting rotors, swing wings, a helicopter's
    /// pusher (no Unity or game types, so it is unit tested).
    /// </summary>
    internal static class GadgetText
    {
        private static readonly Dictionary<string, string> ModeNames = new Dictionary<string, string>
        {
            { "Forward", "FORWARD" }, { "ShortTakeoff", "SHORT T/O" }, { "Takeoff", "SHORT T/O" },
            { "ShortLanding", "SHORT LDG" }, { "Hover", "HOVER" }, { "Reverse", "REVERSE" },
            { "Auto", "AUTO" }, { "Manual", "MANUAL" }, { "True", "AUTO" }, { "False", "MANUAL" },
        };

        /// <summary>The game's name for a control mode as the HUD shows it; one it doesn't know comes back in capitals.</summary>
        public static string Mode(string gameName)
        {
            if (string.IsNullOrEmpty(gameName)) return "";
            return ModeNames.TryGetValue(gameName, out string s) ? s : gameName.ToUpperInvariant();
        }

        /// <summary>"38°". Rounds to whole degrees, never "-0°".</summary>
        public static string Degrees(float angle) => Whole(angle) + "°";

        /// <summary>
        /// The game's extra control axis (0..1) as -1..1 for an axis that rests at split, with a dead zone of idle either
        /// side, as in the game's CustomAxis1Gauge. An axis that rests at the bottom (split 0) only goes 0..1.
        /// </summary>
        public static float AxisSetting(float axis, float split, float idle)
        {
            float top = split + idle, bottom = split - idle;
            if (axis > top && top < 1f) return Math.Min(1f, (axis - top) / (1f - top));
            if (axis < bottom && bottom > 0f) return Math.Max(-1f, (axis - bottom) / bottom);
            return 0f;
        }

        /// <summary>"+80%", "-40%" or "0%" for a setting of -1..1.</summary>
        public static string Percent(float setting)
        {
            int p = (int)Math.Round(setting * 100f);
            return (p > 0 ? "+" : "") + p.ToString(CultureInfo.InvariantCulture) + "%";
        }

        /// <summary>The label for a gauge of that axis: its own, unless that is the generic "THROTTLE" (or nothing).</summary>
        public static string AxisLabel(string gaugeLabel, bool pusher)
        {
            if (pusher) return "PUSHER";
            string s = (gaugeLabel ?? "").Trim().ToUpperInvariant();
            return s.Length == 0 || s == "THROTTLE" ? "AUX THRUST" : s;
        }

        private static string Whole(float v) => ((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture);
    }
}
