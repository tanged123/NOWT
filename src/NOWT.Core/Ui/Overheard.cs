using System;
using System.Text.RegularExpressions;

namespace NOWT
{
    /// <summary>
    /// Which of an ace squadron's radio lines suit somebody who commands or watches. Many are said to the pilot the
    /// squadron hunts ("You've made the evening news twice"), and then nobody is in that cockpit.
    /// </summary>
    internal static class Overheard
    {
        private static readonly Regex you = new Regex(@"\b(you|your|yours|yourself)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Occasions on which the aces talk to each other, so that a "you" is a wingman. More specific ones begin the same ("splitThreat").
        private static readonly string[] amongThemselves =
        {
            "talk", "cover", "split", "rejoin", "member", "pincer", "salvo", "hold", "escort", "newLead", "chatterIngress", "winchester", "bingo", "break", "dark",
        };

        /// <summary>The line is meant for the hunted pilot. The occasion is NO Aces High's name for it ("intro"); without one the line is part of a talk among the aces.</summary>
        internal static bool ToThePilot(string occasion, string line) =>
            !string.IsNullOrEmpty(occasion) && !string.IsNullOrEmpty(line)
            && !Array.Exists(amongThemselves, a => occasion.StartsWith(a, StringComparison.Ordinal)) && you.IsMatch(line);
    }
}
