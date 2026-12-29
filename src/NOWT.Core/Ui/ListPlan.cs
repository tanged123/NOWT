using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    internal enum ListOrder { Strength, Price, Name }

    /// <summary>One item of a list: a caption (no entry), a unit, or one of the variants after an opened family.</summary>
    internal struct ListLine
    {
        public ListEntry entry;
        /// <summary>What a caption says: a group, or within a group the units' common <see cref="ListEntry.strength"/>.</summary>
        public int section;
        /// <summary>For a unit: how many variants it stands for, else 1.</summary>
        public int count;
        /// <summary>A family whose variants follow it.</summary>
        public bool open;
        /// <summary>One of those.</summary>
        public bool variant;
    }

    /// <summary>
    /// What a menu's list shows. One group at a time, under captions for its ranks or classes, so that the list is never a
    /// wall of units; over all groups the captions are theirs. A family of variants is one item until one of them is the
    /// current unit. No game or Unity types.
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

        /// <summary>The items for what <see cref="Listed{T}"/> returned.</summary>
        /// <param name="sections">Captions within the picked group, where the list is in the order of strength.</param>
        public static List<ListLine> Lines(IReadOnlyList<ListEntry> listed, ListFilter filter, bool sections, ListEntry current)
        {
            var lines = new List<ListLine>();
            bool byGroup = filter.Group < 0;
            int last = int.MinValue;
            for (int at = 0, end; at < listed.Count; at = end)
            {
                ListEntry first = listed[at];
                bool open = first == current;
                for (end = at + 1; end < listed.Count && SameFamily(first, listed[end]); end++) open |= listed[end] == current;
                int section = byGroup ? first.group : (int)first.strength;
                if ((byGroup || sections) && section != last) lines.Add(new ListLine { section = last = section });
                lines.Add(new ListLine { entry = first, section = section, count = end - at, open = open && end - at > 1 });
                for (int i = at + 1; i < end && open; i++) lines.Add(new ListLine { entry = listed[i], section = section, count = 1, variant = true });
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
