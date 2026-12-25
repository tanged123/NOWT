using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace NOWT
{
    /// <summary>What a NOWT notice shows of a game popup's texts. No game types, so it can be unit tested.</summary>
    internal static class NoticeText
    {
        private static readonly Regex AnyTag = new Regex("<[^>]*>");
        private static readonly Regex Spaces = new Regex(@"\s+");

        /// <summary>One line without tags, in capitals: titles and button labels.</summary>
        public static string Plain(string text) =>
            text == null ? "" : Spaces.Replace(AnyTag.Replace(text, ""), " ").Trim().ToUpperInvariant();

        /// <summary>The text holds pictures (key glyphs) that only the game's own label can draw.</summary>
        public static bool HasPictures(string text) =>
            text != null && text.IndexOf("<sprite", System.StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>
        /// Splits a popup's texts, top to bottom, into a title and a body. With a title given they are all body;
        /// without one the first of several is the title, and a lone text goes under "NOTICE".
        /// </summary>
        public static void Split(IEnumerable<string> texts, string given, out string title, out string body)
        {
            var kept = new List<string>();
            foreach (string t in texts) if (Plain(t).Length > 0) kept.Add(t.Trim());
            title = given;
            if (string.IsNullOrEmpty(title))
            {
                title = "NOTICE";
                if (kept.Count > 1) { title = Plain(kept[0]); kept.RemoveAt(0); }
            }
            body = string.Join("\n\n", kept);
        }
    }
}
