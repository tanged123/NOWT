using System;

namespace NOWT
{
    /// <summary>Text helpers for the hangar screen (game-free, unit tested).</summary>
    internal static class HangarText
    {
        private static readonly char[] Space = { ' ' };

        /// <summary>
        /// The whole words two names share at their end, in the first name's spelling:
        /// "Left Fuselage Pylon" and "Right Fuselage Pylon" give "Fuselage Pylon". Words compare without case.
        /// Empty when the last words differ, or when either name is empty. Two equal names give the name itself.
        /// </summary>
        public static string SharedEnding(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return "";
            string[] wa = a.Trim().Split(Space, StringSplitOptions.RemoveEmptyEntries);
            string[] wb = b.Trim().Split(Space, StringSplitOptions.RemoveEmptyEntries);
            int n = 0;
            while (n < wa.Length && n < wb.Length
                   && string.Equals(wa[wa.Length - 1 - n], wb[wb.Length - 1 - n], StringComparison.OrdinalIgnoreCase))
                n++;
            return n == 0 ? "" : string.Join(" ", wa, wa.Length - n, n);
        }

        /// <summary>
        /// A station's name as a line of a list: "Inner Wing Pylons" and "INNER WING PYLONS" give "Inner wing pylons". Among
        /// words in mixed case, one in capitals or with a digit is a name and stays: "Wing pylons (HSAB)".
        /// </summary>
        public static string Sentence(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            bool shouted = name == name.ToUpperInvariant();
            string[] words = name.Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                string w = words[i];
                bool keep = !shouted && (w == w.ToUpperInvariant() || w.IndexOfAny(Digits) >= 0);
                if (!keep) words[i] = i == 0 ? w.Substring(0, Math.Min(1, w.Length)).ToUpperInvariant() + (w.Length > 1 ? w.Substring(1).ToLowerInvariant() : "") : w.ToLowerInvariant();
            }
            return string.Join(" ", words);
        }

        /// <summary>A weapon's type as it is shown: the shorts of the guidance in capitals, as the game writes them, the rest as plain words.</summary>
        public static string WeaponType(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return "Other";
            string shown = key.Trim();
            return Array.IndexOf(Guidance, shown.ToUpperInvariant()) >= 0 ? shown.ToUpperInvariant() : Sentence(shown);
        }

        // the game's own, then those of mods
        private static readonly string[] Guidance = { "IR", "ARH", "SARH", "ARAD", "INS", "IIR", "SALH", "MMW", "GPS", "TV" };

        /// <summary>
        /// A livery's name for the player: without the "(app data)" the game puts after liveries it read from its own folder
        /// on the PC. Saved loadouts keep the game's full label, by which they find the livery again.
        /// </summary>
        public static string Livery(string label)
        {
            const string note = " (app data)";
            if (string.IsNullOrEmpty(label)) return "";
            return label.EndsWith(note, StringComparison.OrdinalIgnoreCase) ? label.Substring(0, label.Length - note.Length) : label;
        }

        private static readonly char[] Digits = "0123456789".ToCharArray();
    }
}
