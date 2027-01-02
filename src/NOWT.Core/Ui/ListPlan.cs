using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    internal enum ListOrder { Strength, Price, Name }

    /// <summary>One item of a list: a caption (no entry), or a unit, which may stand for a family.</summary>
    internal struct ListLine
    {
        public ListEntry entry;
        /// <summary>What a caption says: a group, or within a group the units' common <see cref="ListEntry.strength"/>.</summary>
        public int section;
        /// <summary>For a unit: how many variants it stands for, else 1.</summary>
        public int count;
        /// <summary>The item of a family whose versions stand under it; and one of these versions.</summary>
        public bool open, version;
    }

    /// <summary>
    /// What a menu's list shows. Every group under its name, or one of them under captions for its ranks. A family of
    /// variants is one item, and one family at a time may be open, with its versions under it like the branches of a tree.
    /// Variants can belong to different groups: with every group listed the family stands once, under its home's name, with
    /// all of them; with one group picked it holds only those of that group. No game or Unity types.
    /// </summary>
    internal static class ListPlan
    {
        /// <summary>The entries the filter lets through, in the list's order: by group, then families by their first member.</summary>
        public static List<T> Listed<T>(IEnumerable<T> all, ListFilter filter, ListOrder order) where T : ListEntry
        {
            // a family keeps the order it comes in, the original first, and stands where that one belongs
            var units = new List<List<T>>();
            var families = new Dictionary<string, List<T>>();
            foreach (T e in all)
            {
                if (!filter.Passes(e)) continue;
                if (e.family != null && families.TryGetValue(e.family, out List<T> f)) { f.Add(e); continue; }
                units.Add(f = new List<T> { e });
                if (e.family != null) families[e.family] = f;
            }
            IOrderedEnumerable<List<T>> sorted = units.OrderBy(u => Heading(u[0], u.Count, filter));
            if (order == ListOrder.Strength) sorted = sorted.ThenBy(u => u[0].strength);
            if (order != ListOrder.Name) sorted = sorted.ThenBy(u => u[0].price);
            return sorted.ThenBy(u => u.Count > 1 ? u[0].title ?? u[0].name : u[0].name, StringComparer.OrdinalIgnoreCase).SelectMany(u => u).ToList();
        }

        /// <summary>The group whose name an item stands under. A variant that is alone in the list stands under its own.</summary>
        private static int Heading(ListEntry first, int count, ListFilter filter) => filter.Group < 0 && count > 1 && first.home >= 0 ? first.home : first.group;

        /// <summary>The items for what <see cref="Listed{T}"/> returned. What a search finds stands open.</summary>
        /// <param name="sections">Captions within the picked group, where the list is in the order of strength.</param>
        /// <param name="opened">Any member of the family that is open, if one is.</param>
        public static List<ListLine> Lines(IReadOnlyList<ListEntry> listed, ListFilter filter, bool sections, ListEntry opened = null)
        {
            var lines = new List<ListLine>();
            bool byGroup = filter.Group < 0;
            int last = int.MinValue, section = 0;
            foreach (ListLine row in Rows(listed, opened, filter.Searching))
            {
                ListLine line = row;
                if (!line.version)
                {
                    section = byGroup ? Heading(line.entry, line.count, filter) : (int)line.entry.strength;
                    if ((byGroup || sections) && section != last) lines.Add(new ListLine { section = last = section });
                }
                line.section = section;
                lines.Add(line);
            }
            return lines;
        }

        /// <summary>The items without captions, for entries of which each family's stand together.</summary>
        /// <param name="allOpen">Every family is open, not only that of <paramref name="opened"/>.</param>
        public static List<ListLine> Rows(IReadOnlyList<ListEntry> listed, ListEntry opened, bool allOpen)
        {
            var lines = new List<ListLine>();
            for (int at = 0, end; at < listed.Count; at = end)
            {
                ListEntry first = listed[at];
                for (end = at + 1; end < listed.Count && Same(first, listed[end]);) end++;
                bool open = end - at > 1 && (allOpen || Same(first, opened));
                lines.Add(new ListLine { entry = first, count = end - at, open = open });
                for (int i = at; open && i < end; i++) lines.Add(new ListLine { entry = listed[i], count = 1, version = true });
            }
            return lines;
        }

        /// <summary>The lowest and the highest price of an item's units.</summary>
        public static (float least, float most) Prices(IReadOnlyList<ListEntry> listed, ListEntry of)
        {
            float least = of.price, most = of.price;
            foreach (ListEntry e in listed)
            {
                if (!Same(e, of)) continue;
                least = Math.Min(least, e.price);
                most = Math.Max(most, e.price);
            }
            return (least, most);
        }

        /// <summary>Whether two units share an item: the same unit, or variants of one family.</summary>
        public static bool Same(ListEntry a, ListEntry b) =>
            a == b || a != null && b != null && a.family != null && a.family == b.family;

        /// <summary>How many lines each group would have, were it picked, with the other filters: a family counts once in every group it has a variant in.</summary>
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
