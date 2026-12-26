using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    /// <summary>
    /// Remembers what was said on each occasion, so a random pick can leave out the latest (no Unity types, so it is unit
    /// tested). Half of an occasion's lines rest at a time: none comes back before as many others were said.
    /// </summary>
    internal sealed class FreshLines
    {
        private readonly Dictionary<string, List<string>> said = new Dictionary<string, List<string>>();

        /// <summary>This line was just said on this occasion.</summary>
        public void Said(string occasion, string line)
        {
            if (!said.TryGetValue(occasion, out List<string> lines)) said[occasion] = lines = new List<string>();
            lines.Remove(line);
            lines.Add(line);
        }

        /// <summary>
        /// The pool without the lines said last. Only lines that are <paramref name="always"/> possible count for how many
        /// may rest, so at least half of those stay in whatever the conditions of the others.
        /// </summary>
        public List<T> Of<T>(string occasion, IReadOnlyCollection<T> pool, Func<T, string> text, Func<T, bool> always)
        {
            if (!said.TryGetValue(occasion, out List<string> lines)) return pool.ToList();
            var here = new HashSet<string>(pool.Select(text));
            List<string> known = lines.Where(here.Contains).ToList();
            int rest = pool.Count(always) / 2;
            var resting = new HashSet<string>(known.Skip(Math.Max(0, known.Count - rest)));
            return pool.Where(l => !resting.Contains(text(l))).ToList();
        }
    }
}
