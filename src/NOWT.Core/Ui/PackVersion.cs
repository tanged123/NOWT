namespace NOWT.Core.Ui
{
    /// <summary>
    /// The version of the modpack NOWT was installed with, for the main menu's top bar. The pack's installer writes it
    /// to <see cref="FileName"/> in the BepInEx folder; NOWT installed by itself has no such file and shows nothing.
    /// </summary>
    public static class PackVersion
    {
        public const string FileName = "modpack-version.txt";

        /// <summary>Longer than any real version ("1.0.0-beta.2"); keeps a wrong file from filling the bar.</summary>
        public const int MaxLength = 20;

        /// <summary>
        /// The version on the file's first line, or null when there is none to show: no text, an empty line, or
        /// anything but letters, digits, dots, dashes and pluses (so no rich text tags reach the label).
        /// </summary>
        public static string Parse(string text)
        {
            if (text == null) return null;
            string line = text.TrimStart('\uFEFF').Split('\n')[0].Trim();
            if (line.Length == 0 || line.Length > MaxLength) return null;
            foreach (char c in line)
            {
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')
                          || c == '.' || c == '-' || c == '+';
                if (!ok) return null;
            }
            return line;
        }
    }
}
