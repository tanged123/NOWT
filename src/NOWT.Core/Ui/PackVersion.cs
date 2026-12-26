namespace NOWT.Core.Ui
{
    /// <summary>
    /// The modpack NOWT was installed with, for the main menu's top bar. The pack's installer writes
    /// <see cref="FileName"/> in the BepInEx folder: the version on line 1 and, optionally, the pack's name on line 2.
    /// NOWT installed by itself has no such file and shows nothing.
    /// </summary>
    public static class PackVersion
    {
        public const string FileName = "modpack-version.txt";

        /// <summary>Shown in front of the version when the file has no usable name.</summary>
        public const string DefaultName = "MODPACK";

        /// <summary>Longer than any real version ("1.0.0-beta.2"); keeps a wrong file from filling the bar.</summary>
        public const int MaxVersionLength = 20;

        /// <summary>The longest name that still leaves the bar's links readable.</summary>
        public const int MaxNameLength = 24;

        /// <summary>
        /// "NAME 1.0.0" in the bar's capitals, or null when line 1 holds no plain version. Neither line can carry rich
        /// text tags into the label.
        /// </summary>
        public static string Label(string text)
        {
            if (text == null) return null;
            string[] lines = text.TrimStart('\uFEFF').Split('\n');
            string version = Clean(lines[0], MaxVersionLength, ".-+");
            if (version == null) return null;
            string name = lines.Length > 1 ? Clean(lines[1], MaxNameLength, " .,-+'&!:()") : null;
            return (name?.ToUpperInvariant() ?? DefaultName) + " " + version;
        }

        /// <summary>The trimmed line, or null if it is empty, too long, or has more than letters, digits and the extra characters.</summary>
        private static string Clean(string line, int maxLength, string extra)
        {
            line = line.Trim();
            if (line.Length == 0 || line.Length > maxLength) return null;
            foreach (char c in line)
            {
                bool plain = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
                if (!plain && extra.IndexOf(c) < 0) return null;
            }
            return line;
        }
    }
}
