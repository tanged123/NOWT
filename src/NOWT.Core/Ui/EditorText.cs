using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NOWT
{
    /// <summary>How the mission editor's pages write dates and the names of saves. No game or Unity types.</summary>
    internal static class EditorText
    {
        /// <summary>"Today, 14:02", "Yesterday, 09:30", "Dec 30", and with its year from another one. Empty without a date.</summary>
        public static string Date(DateTime? when, DateTime now)
        {
            if (!when.HasValue) return "";
            DateTime t = when.Value;
            string clock = t.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (t.Date == now.Date) return "Today, " + clock;
            if (t.Date == now.Date.AddDays(-1)) return "Yesterday, " + clock;
            return t.ToString(t.Year == now.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The name of a save kept beside a mission. The game numbers its own, newest first ("00_AutoSave_OnPlay"); their
        /// dates stand beside them, so the number is left out. One that the player named stays as it is.
        /// </summary>
        public static string Save(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return "";
            if (folder == "V5_Backup") return "Before the format change";
            int at = folder.IndexOf("_AutoSave", StringComparison.OrdinalIgnoreCase);
            if (at != 2 || !char.IsDigit(folder[0]) || !char.IsDigit(folder[1])) return folder;
            switch (folder.Substring(at + "_AutoSave".Length).ToLowerInvariant())
            {
                case "": case "_timed": return "Autosave";
                case "_onplay": return "Autosave before playing";
                case "_onexit": return "Autosave on leaving";
                default: return folder;
            }
        }

        /// <summary>What stands beside a mission that has other saves.</summary>
        public static string Saves(int count) => count <= 0 ? "" : count == 1 ? "1 other save" : count + " other saves";

        /// <summary>
        /// Turns one of a few switches over. The last one that is on stays on: a mission needs a side and a player mode.
        /// </summary>
        public static int Toggle(int flags, int bit)
        {
            int next = flags ^ bit;
            return next == 0 ? flags : next;
        }

        /// <summary>Whether a mission's name has every word of the search in it.</summary>
        public static bool Matches(string name, string query) =>
            string.IsNullOrWhiteSpace(query) || query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .All(w => (name ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>Newest first; without a date last; by name where that doesn't decide.</summary>
        public static int NewestFirst(DateTime? a, string nameA, DateTime? b, string nameB)
        {
            int c = Comparer<DateTime>.Default.Compare(b ?? DateTime.MinValue, a ?? DateTime.MinValue);
            return c != 0 ? c : string.Compare(nameA, nameB, StringComparison.OrdinalIgnoreCase);
        }
    }
}
