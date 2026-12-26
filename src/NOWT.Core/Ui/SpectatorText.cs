using System;

namespace NOWT
{
    /// <summary>The wording and the unit order of the spectator panel. No game or Unity types.</summary>
    internal static class SpectatorText
    {
        /// <summary>
        /// What the watched unit is doing, from the game's own state name ("taxiing to runway", "Using Guns"), as one
        /// plain phrase. Empty when the game has nothing to say, as for other players' aircraft on a server.
        /// </summary>
        public static string Doing(string state)
        {
            string s = (state ?? "").Trim();
            switch (s.ToLowerInvariant())
            {
                case "":
                case "null":
                case "none": return "";
                case "dead": return "Pilot dead";
                case "no target": return "Looking for a target";
                case "player controlled": return "Flown by a player";
                // a ship's states are single words
                case "holding": return "Holding position";
                case "navigating": return "Under way";
                case "launching": return "Launching craft";
                case "unloading": return "Unloading";
                case "returning": return "Returning to base";
                default: return char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant();
            }
        }

        /// <summary>A unit's condition, from what is left of its parts (0 to 1). Full only when nothing is missing.</summary>
        public static string Condition(float left, bool gone) =>
            gone ? "Destroyed" : $"{(int)Math.Floor(Math.Max(0f, Math.Min(1f, left)) * 100f + 0.001f)}%";

        /// <summary>The missile warning; empty when there is none. distance: how far off the nearest one is, or null.</summary>
        public static string Incoming(int missiles, string distance)
        {
            if (missiles <= 0) return "";
            string s = missiles == 1 ? "1 MISSILE INCOMING" : $"{missiles} MISSILES INCOMING";
            if (string.IsNullOrEmpty(distance)) return s;
            return missiles == 1 ? $"{s}, {distance}" : $"{s}, NEAREST {distance}";
        }

        /// <summary>
        /// The next place in a list of units to watch, going round at both ends. current is -1 when the watched unit
        /// isn't in the list: then it starts at the first going forward and at the last going back. -1 for an empty list.
        /// </summary>
        public static int Step(int count, int current, int dir)
        {
            if (count <= 0) return -1;
            if (current < 0 || current >= count) return dir < 0 ? count - 1 : 0;
            return ((current + dir) % count + count) % count;
        }

        /// <summary>Left edges of cells that share a width by weight; a weight of 0 leaves the cell out (NaN).</summary>
        public static float[] Columns(float width, params float[] weights)
        {
            float sum = 0f, x = 0f;
            foreach (float w in weights) sum += Math.Max(0f, w);
            var left = new float[weights.Length];
            for (int i = 0; i < weights.Length; i++)
            {
                if (!(weights[i] > 0f)) { left[i] = float.NaN; continue; }
                left[i] = x;
                x += width * weights[i] / sum;
            }
            return left;
        }
    }
}
