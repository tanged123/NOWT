using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    /// <summary>
    /// Names the player starred, kept per owner: the liveries of each aircraft. As text it is one line per star, the
    /// owner, a tab and the name. No game or Unity types.
    /// </summary>
    internal sealed class StarredNames
    {
        private readonly HashSet<(string owner, string name)> stars = new HashSet<(string owner, string name)>();

        public bool Has(string owner, string name) => stars.Contains((Clean(owner), Clean(name)));

        /// <summary>Stars the name, or takes its star away.</summary>
        public void Toggle(string owner, string name)
        {
            var star = (Clean(owner), Clean(name));
            if (star.Item1.Length == 0 || star.Item2.Length == 0) return;
            if (!stars.Remove(star)) stars.Add(star);
        }

        public static StarredNames Parse(IEnumerable<string> lines)
        {
            var read = new StarredNames();
            foreach (string line in lines)
            {
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                string owner = Clean(line.Substring(0, tab)), name = Clean(line.Substring(tab + 1));
                if (owner.Length > 0 && name.Length > 0) read.stars.Add((owner, name));
            }
            return read;
        }

        public string[] Lines() => stars.Select(s => s.owner + "\t" + s.name).OrderBy(l => l, StringComparer.Ordinal).ToArray();

        /// <summary>The names the search finds, by their place in the list: the starred ones first, each part in the list's order.</summary>
        public List<int> Order(string owner, IReadOnlyList<string> names, string query)
        {
            var starred = new List<int>();
            var rest = new List<int>();
            for (int i = 0; i < names.Count; i++)
            {
                if (query.Length > 0 && names[i].IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                (Has(owner, names[i]) ? starred : rest).Add(i);
            }
            starred.AddRange(rest);
            return starred;
        }

        /// <summary>A name from a mod or the Workshop may hold a tab or a line break, which would break the file.</summary>
        private static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
    }
}
