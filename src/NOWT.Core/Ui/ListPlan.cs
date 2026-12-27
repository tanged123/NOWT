using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    internal enum ListOrder { Strength, Price, Name }

    /// <summary>One line of a list: a heading (no entry), a unit, or one of the variants under an opened family.</summary>
    internal struct ListLine
    {
        public ListEntry entry;
        public int group;
        /// <summary>Under a heading: how many lines it has when open. For a unit: how many variants it stands for, else 1.</summary>
        public int count;
        /// <summary>A heading or a family whose units are listed under it.</summary>
        public bool open;
        /// <summary>Set in under the family's first.</summary>
        public bool variant;
    }

    /// <summary>
    /// What the lines of a menu's list are. With nothing filtered the groups are folded but one, so that the list never
    /// starts as a wall of units; with a filter or a search everything it finds shows. A family of variants is one line until
    /// one of them is the current unit. No game or Unity types.
    /// </summary>
    internal static class ListPlan
    {
        /// <summary>The entries the filter lets through, in the list's order: by group, then families by their first member.</summary>
        public static List<T> Listed<T>(IEnumerable<T> all, ListFilter filter, ListOrder order) where T : ListEntry
        {
            // a family keeps the order it comes in, the original first, and stands where that one belongs
            var units = new List<List<T>>();
            var families = new Dictionary<(int, string), List<T>>();
            foreach (T e in all)
            {
                if (!filter.Passes(e)) continue;
                if (e.family != null && families.TryGetValue((e.group, e.family), out List<T> f)) { f.Add(e); continue; }
                units.Add(f = new List<T> { e });
                if (e.family != null) families[(e.group, e.family)] = f;
            }
            IOrderedEnumerable<List<T>> sorted = units.OrderBy(u => u[0].group);
            if (order == ListOrder.Strength) sorted = sorted.ThenBy(u => u[0].strength);
            if (order != ListOrder.Name) sorted = sorted.ThenBy(u => u[0].price);
            return sorted.ThenBy(u => u[0].name, StringComparer.OrdinalIgnoreCase).SelectMany(u => u).ToList();
        }

        /// <summary>The lines for what <see cref="Listed{T}"/> returned.</summary>
        /// <param name="openGroup">The group that is open while nothing is filtered, -1 for none.</param>
        public static List<ListLine> Lines(IReadOnlyList<ListEntry> listed, ListFilter filter, int openGroup, ListEntry current)
        {
            var lines = new List<ListLine>();
            for (int from = 0, to; from < listed.Count; from = to)
            {
                int group = listed[from].group;
                bool open = filter.Any || group == openGroup;
                int heading = lines.Count, units = 0;
                if (filter.Group < 0) lines.Add(new ListLine { group = group, open = open });
                for (to = from; to < listed.Count && listed[to].group == group;)
                {
                    int end = to + 1;
                    while (end < listed.Count && SameFamily(listed[to], listed[end])) end++;
                    units++;
                    if (open)
                    {
                        bool unfolded = false;
                        for (int i = to; i < end && end - to > 1; i++) unfolded |= listed[i] == current;
                        lines.Add(new ListLine { entry = listed[to], group = group, count = end - to, open = unfolded });
                        for (int i = to + 1; i < end && unfolded; i++) lines.Add(new ListLine { entry = listed[i], group = group, count = 1, variant = true });
                    }
                    to = end;
                }
                if (filter.Group < 0) lines[heading] = new ListLine { group = group, open = open, count = units };
            }
            return lines;
        }

        private static bool SameFamily(ListEntry a, ListEntry b) => a.family != null && a.group == b.group && a.family == b.family;

        /// <summary>How many lines a group would have with the other filters: each family counts once.</summary>
        public static int[] GroupCounts(IEnumerable<ListEntry> all, ListFilter filter, int groups)
        {
            var counts = new int[groups];
            var seen = new HashSet<(int, string)>();
            foreach (ListEntry e in all)
                if (e.group < groups && filter.Passes(e, ListFilter.Kind.Group) && (e.family == null || seen.Add((e.group, e.family)))) counts[e.group]++;
            return counts;
        }

        /// <summary>Whether something from top to bottom is whole in the shown part of a scrolled list, not cut by its edge.</summary>
        public static bool Whole(float top, float bottom, float scrolled, float shown) =>
            top >= scrolled - 1f && bottom <= scrolled + shown + 1f; // 1: rounding at either end of the list

        /// <summary>"GROUND AND SHIPS" as it reads in a column: "Ground and ships". Short names like SAM stay as they are.</summary>
        public static string Plain(string heading)
        {
            string[] words = heading.Split(' ');
            for (int i = 0; i < words.Length; i++)
                if (words[i].Length > 3 || words[i] == "AND")
                    words[i] = i > 0 ? words[i].ToLowerInvariant() : words[i].Substring(0, 1) + words[i].Substring(1).ToLowerInvariant();
            return string.Join(" ", words);
        }
    }
}
