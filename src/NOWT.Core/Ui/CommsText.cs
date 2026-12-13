using System;
using System.Text.RegularExpressions;

namespace NOWT
{
    /// <summary>
    /// Radio lines for the comms slot (docs/hud-layout.md, zone Comms). NO Aces High sends its chatter to the
    /// game's top-left message box as one line, "Speaker: text", and wraps enemy lines in red chevrons:
    /// <c>&lt;color=#FF4A3D&gt;&lt;noparse&gt;&gt;&gt;&lt;/noparse&gt;&lt;/color&gt; Speaker: text &lt;color=#FF4A3D&gt;&lt;noparse&gt;&lt;&lt;&lt;/noparse&gt;&lt;/color&gt;</c>.
    /// This splits such a line into speaker, text and side, and says how long it stays up. Game-free so it can be
    /// unit tested (tests/NOWT.Tests/CommsTextTests.cs).
    /// </summary>
    internal static class CommsText
    {
        /// <summary>Seconds a line stays: a base, plus reading time per character, capped.</summary>
        public const float BaseLife = 4f, PerChar = 0.05f, MaxLife = 12f;

        /// <summary>Longest text before the first ": " still taken as a speaker ("AWACS", "Stormgate 4").</summary>
        public const int MaxSpeaker = 32;

        private static readonly Regex Chevron = new Regex(@"<color=[^>]*>\s*<noparse>\s*(>>|<<)\s*</noparse>\s*</color>");
        private static readonly Regex AnyTag = new Regex("<[^>]*>");

        public static float Life(string text) => Math.Min(MaxLife, BaseLife + PerChar * (text?.Length ?? 0));

        /// <summary>
        /// Splits a radio line. Returns false for an empty line. A line with no speaker gives an empty speaker
        /// and the whole line as text. Enemy: the line carried NO Aces High's red chevrons.
        /// </summary>
        public static bool TryParse(string raw, out string speaker, out string text, out bool enemy)
        {
            speaker = "";
            text = "";
            enemy = false;
            if (string.IsNullOrEmpty(raw)) return false;

            enemy = Chevron.IsMatch(raw);
            string plain = AnyTag.Replace(Chevron.Replace(raw, ""), "").Trim();
            if (plain.Length == 0) return false;

            int colon = plain.IndexOf(": ", StringComparison.Ordinal);
            if (colon > 0 && colon <= MaxSpeaker)
            {
                speaker = plain.Substring(0, colon).Trim();
                text = plain.Substring(colon + 2).Trim();
            }
            else text = plain;
            return text.Length > 0 || speaker.Length > 0;
        }
    }
}
