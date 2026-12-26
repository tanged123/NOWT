using System;

namespace NOWT
{
    /// <summary>
    /// The numbers and names on NOWT's Customize Mission page: slider steps, what the game calls a value, and how many
    /// AI aircraft a side really gets. No game or Unity types.
    /// </summary>
    internal static class MissionOptionMath
    {
        /// <summary>The highest AI aircraft number the page offers; the game's own slider ends at 16.</summary>
        public const int MostAiAircraft = 64;

        /// <summary>
        /// The AI aircraft a side keeps in the air, as the game counts it when it launches: its limit, more for every
        /// enemy player and fewer for every friendly one.
        /// </summary>
        public static int InTheAir(int limit, float addPerEnemy, float reducePerFriend, int enemies, int friends) =>
            Math.Max(0, (int)Math.Ceiling(limit + enemies * (double)addPerEnemy - friends * (double)reducePerFriend));

        /// <summary>Rounded to two digits (1034 -> 1000, 2.06 -> 2.1): money sliders cover a wide range.</summary>
        public static float Nice(float value)
        {
            if (value == 0f) return 0f;
            double unit = Math.Pow(10, Math.Floor(Math.Log10(Math.Abs(value))) - 1);
            return (float)(Math.Round(value / unit, MidpointRounding.AwayFromZero) * unit);
        }

        /// <summary>The nearest whole number of steps from min, kept between min and max.</summary>
        public static float Snap(float value, float min, float max, float step)
        {
            if (step > 0f) value = (float)Math.Round(min + Math.Round((value - (double)min) / step, MidpointRounding.AwayFromZero) * step, 4);
            return Math.Max(min, Math.Min(max, value));
        }

        /// <summary>Where a slider is for a value, 0 to 1. Money sliders are square: finer for small sums, as in the game.</summary>
        public static float Position(float value, float min, float max, bool square)
        {
            if (max <= min) return 0f;
            double part = (value - (double)min) / (max - (double)min);
            part = Math.Max(0.0, Math.Min(1.0, part));
            return (float)(square ? Math.Sqrt(part) : part);
        }

        /// <summary>The value at a place on the slider: a whole number of steps, or a two-digit sum on a money slider.</summary>
        public static float ValueAt(float position, float min, float max, float step, bool square)
        {
            position = Math.Max(0f, Math.Min(1f, position));
            if (!square) return Snap(min + position * (max - min), min, max, step);
            return Math.Max(min, Math.Min(max, Nice(min + position * position * (max - min))));
        }

        /// <summary>One small step up or down from a value (the arrow keys); the same value only at the slider's end.</summary>
        public static float Nudge(float value, int direction, float min, float max, float step, bool square)
        {
            if (!square)
            {
                float next = Snap(value + direction * step, min, max, step);
                return next == value ? Snap(value + 2 * direction * step, min, max, step) : next; // a value between two steps
            }
            float at = Position(value, min, max, true);
            for (int i = 1; i <= 200; i++)
            {
                float next = ValueAt(at + direction * i * 0.005f, min, max, 0f, true);
                if (direction > 0 ? next > value : next < value) return next;
            }
            return value;
        }

        /// <summary>The game's time factor settings, -2 to 3.</summary>
        public static string TimeFactor(float setting)
        {
            switch ((int)Math.Round(setting))
            {
                case -2: return "Stopped";
                case -1: return "0.5x";
                case 1: return "10x";
                case 2: return "30x";
                case 3: return "60x";
                default: return "1x";
            }
        }

        /// <summary>The game's names for a moon phase, 0 to 28 days; below 0 there is no moon.</summary>
        public static string MoonName(float phase) =>
            phase < 0f ? "No moon" : phase <= 2f || phase > 26f ? "New moon" : phase <= 6f ? "First crescent"
            : phase <= 11f ? "First quarter" : phase <= 17f ? "Full moon" : phase <= 22f ? "Last quarter" : "Last crescent";

        private static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        /// <summary>A heading with its compass point: "91° E".</summary>
        public static string Heading(float degrees)
        {
            int d = ((int)Math.Round(degrees) % 360 + 360) % 360;
            return $"{d}° {Points[(int)Math.Round(d / 45.0) % 8]}";
        }

        /// <summary>One value for both sides, or both when they differ ("4 / 6").</summary>
        public static string Sides(params string[] texts)
        {
            foreach (string t in texts)
                if (t != texts[0]) return string.Join(" / ", texts);
            return texts.Length > 0 ? texts[0] : "";
        }
    }
}
