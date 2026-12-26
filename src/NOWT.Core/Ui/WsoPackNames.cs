using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    /// <summary>
    /// WSO Yappinator's voice packs by the names a player would use (no Unity types, so it is unit tested). Packs are
    /// folders called things like "Prez (by Nikkorap)": the name is the part before the brackets, the maker inside them.
    /// </summary>
    internal static class WsoPackNames
    {
        /// <summary>A name per pack, in the same order. Packs whose short names clash keep their full ones.</summary>
        public static string[] Short(IReadOnlyList<string> packs)
        {
            string[] names = packs.Select(Name).ToArray();
            return names.Select((n, i) => names.Count(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase)) > 1 ? Leaf(packs[i]) : n).ToArray();
        }

        /// <summary>Who made a pack, from "(by Someone)" in its folder's name; null if it doesn't say.</summary>
        public static string Maker(string pack)
        {
            string leaf = Leaf(pack);
            int open = leaf.IndexOf('('), close = open < 0 ? -1 : leaf.IndexOf(')', open);
            if (close < 0) return null;
            string inside = leaf.Substring(open + 1, close - open - 1).Trim();
            if (inside.StartsWith("by ", StringComparison.OrdinalIgnoreCase)) inside = inside.Substring(3).Trim();
            return inside.Length > 0 ? inside : null;
        }

        /// <summary>
        /// Recordings that make a good sample of a pack, by file name: what it says at the start of a flight, else a kill,
        /// else a missile launch, else anything.
        /// </summary>
        public static List<string> Samples(IEnumerable<string> files)
        {
            List<string> all = files.ToList();
            foreach (string word in new[] { "spawn", "kill", "fox" })
            {
                List<string> some = all.Where(f => Leaf(f).IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (some.Count > 0) return some;
            }
            return all;
        }

        private static string Name(string pack)
        {
            string leaf = Leaf(pack);
            int open = leaf.IndexOf('(');
            string name = open > 0 ? leaf.Substring(0, open).Trim() : leaf;
            return name.Length > 0 ? name : leaf;
        }

        /// <summary>The last part of a path; "." is the mod's own folder.</summary>
        private static string Leaf(string path)
        {
            string s = (path ?? "").TrimEnd('/', '\\');
            s = s.Substring(s.LastIndexOfAny(new[] { '/', '\\' }) + 1);
            return s == "." || s.Length == 0 ? "Default" : s;
        }
    }
}
