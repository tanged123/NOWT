using System;
using System.Collections.Generic;
using System.Text;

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

        /// <summary>
        /// What a submarine is doing, from its crew's state in the Submarine Pack or in Undertow. Empty for a state it
        /// doesn't know. submerge: the crew wants to be under water. holed: it has a leak, which never closes.
        /// </summary>
        public static string Boat(string state, bool submerge, bool holed, float depth, bool sinking)
        {
            if (sinking) return "Sinking";
            bool up = depth < 1f;
            // Submarine Fixes brings a leaking boat up without a state of its own
            if (holed && !submerge && state != "SurfaceStrike" && state != "Evade") return up ? "Pumping out water" : "Surfacing to pump";
            switch (state)
            {
                case "Patrol":
                case "TransitPatrol": return "Patrolling";
                case "Loiter": return "Out of weapons"; // the pack's crews only wait when nothing is left to fire
                case "TorpedoAttack": return "Torpedo attack";
                case "SurfaceStrike": return up ? "Firing missiles" : "Surfacing to attack";
                case "Evade":
                case "EvadeTorpedo": return "Evading";
                case "SnorkelCharge": return "Charging batteries";
                case "StalkEngage": return "Stalking a target";
                case "FloodSurvival": return "Fighting a flood";
                case "HuntSearch": return "Searching";
                case "VlfCommsSync": return "Receiving orders";
                case "LandAttackVls": return "Attacking land";
                case "StrategicStrike": return "Strategic strike";
                default: return "";
            }
        }

        /// <summary>Whether a Submarine Pack crew in this state is after a target; it keeps the last one in mind afterwards.</summary>
        public static bool BoatAttacks(string state) => state == "TorpedoAttack" || state == "SurfaceStrike";

        /// <summary>How much water is in a submarine (0 to 1): "Dry", "35%".</summary>
        public static string Flooding(float share) => share < 0.005f ? "Dry" : $"{(int)Math.Round(Math.Min(1f, share) * 100f)}%";

        /// <summary>A unit's condition, from what is left of its parts (0 to 1). Full only when nothing is missing.</summary>
        public static string Condition(float left, bool gone) =>
            gone ? "Destroyed" : $"{(int)Math.Floor(Math.Max(0f, Math.Min(1f, left)) * 100f + 0.001f)}%";

        /// <summary>The missiles on their way and how far off the nearest is ("2 missiles, 606m"); empty when there are none.</summary>
        public static string Incoming(int missiles, string distance)
        {
            if (missiles <= 0) return "";
            string s = missiles == 1 ? "1 missile" : $"{missiles} missiles";
            return string.IsNullOrEmpty(distance) ? s : $"{s}, {distance}";
        }

        /// <summary>
        /// Seconds until a missile reaches its target at the speed it closes in now; empty while it isn't getting
        /// nearer or is too far off for a guess to mean anything.
        /// </summary>
        public static string Impact(float distance, float closing)
        {
            if (!(closing > 1f) || !(distance >= 0f)) return "";
            float seconds = distance / closing;
            return seconds > 300f ? "" : seconds < 10f ? $"{seconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} s" : $"{(int)Math.Round(seconds)} s";
        }

        /// <summary>An ace's line: "Ace, Vermilion Team, tier 3, 2 of 4 left". Leaves out what isn't known.</summary>
        public static string Ace(string squadron, int tier, int left, int total)
        {
            string s = "Ace";
            if (!string.IsNullOrEmpty(squadron)) s += $", {squadron}";
            if (tier > 0) s += $", tier {tier}";
            if (total > 1) s += $", {left} of {total} left";
            return s;
        }

        /// <summary>
        /// What is said about a unit under its name, as one line: "MiG-29 Fulcrum, elite, $48m, enemy". Empty parts are
        /// left out. A part may have a colour (as #RRGGBB). The first begins with a capital; a word further on that only
        /// had one because it stood alone loses it.
        /// </summary>
        public static string Line(IEnumerable<(string text, string colour)> parts)
        {
            var line = new StringBuilder();
            foreach ((string text, string colour) in parts)
            {
                if (string.IsNullOrEmpty(text)) continue;
                bool first = line.Length == 0;
                string word = first ? char.ToUpperInvariant(text[0]) + text.Substring(1) : Plain(text) ? char.ToLowerInvariant(text[0]) + text.Substring(1) : text;
                if (!first) line.Append(", ");
                if (string.IsNullOrEmpty(colour)) line.Append(word);
                else line.Append("<color=").Append(colour).Append('>').Append(word).Append("</color>");
            }
            return line.ToString();
        }

        private static readonly string[] PlainWords = { "Ace", "Enemy", "Friendly", "Neutral", "Group", "Level", "Upkeep" };

        /// <summary>It begins with an ordinary word and not with a name.</summary>
        private static bool Plain(string text)
        {
            foreach (string w in PlainWords)
                if (text.StartsWith(w, StringComparison.Ordinal) && (text.Length == w.Length || !char.IsLetter(text[w.Length]))) return true;
            return false;
        }

        /// <summary>A key's name as the menus write it: "HOME" gives "Home", "SHIFT + END" gives "Shift + End"; "F5" stays.</summary>
        public static string Key(string name)
        {
            string[] words = (name ?? "").Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                string w = words[i];
                if (w.Length > 1 && Array.TrueForAll(w.ToCharArray(), char.IsLetter))
                    words[i] = w[0] + w.Substring(1).ToLowerInvariant();
            }
            return string.Join(" ", words);
        }

        /// <summary>Splits "Fuel Exchange 60%" into the words and the share done (0 to 1); -1 without a percentage at the end.</summary>
        public static string Work(string text, out float done)
        {
            done = -1f;
            string s = (text ?? "").Trim();
            if (!s.EndsWith("%", StringComparison.Ordinal)) return s;
            int space = s.LastIndexOf(' ');
            if (space <= 0 || !int.TryParse(s.Substring(space + 1, s.Length - space - 2), out int percent)) return s;
            done = Math.Max(0, Math.Min(100, percent)) / 100f;
            return s.Substring(0, space).TrimEnd(',', ':', ' ');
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
    }
}
