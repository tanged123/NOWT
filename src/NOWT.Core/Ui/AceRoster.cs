using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    /// <summary>
    /// Who flies when an ace squadron is called with another number of jets than its own (game-free, unit tested).
    /// </summary>
    internal static class AceRoster
    {
        /// <summary>NO Aces High launches no more than this in one squadron.</summary>
        public const int Most = 16;

        private static readonly string[] Words =
            "One Two Three Four Five Six Seven Eight Nine Ten Eleven Twelve Thirteen Fourteen Fifteen Sixteen Seventeen Eighteen Nineteen Twenty".Split(' ');
        private static readonly string[] Romans = "I II III IV V VI VII VIII IX X XI XII XIII XIV XV XVI XVII XVIII XIX XX".Split(' ');

        /// <summary>One jet: the pilot of the squadron's own list it is taken from, and for a copy of that pilot a callsign of its own.</summary>
        internal struct Place
        {
            public int pilot;
            public bool copy;
            public string callsign; // null: NO Aces High finds one
        }

        /// <summary>
        /// A smaller squadron leaves out the last pilots, never the leader. A larger one repeats its wingmen in turn, or its
        /// leader if it has none. Empty for a squadron without a list of pilots, which NO Aces High makes up.
        /// </summary>
        /// <param name="callsigns">The squadron's own pilots; a callsign may be missing.</param>
        /// <param name="leader">The leader's place in that list.</param>
        public static List<Place> Of(IReadOnlyList<string> callsigns, int leader, int size)
        {
            var roster = new List<Place>();
            if (callsigns.Count == 0) return roster;
            size = Math.Max(1, Math.Min(size, Most));
            List<int> wingmen = Enumerable.Range(0, callsigns.Count).Where(i => i != leader).ToList();
            roster.Add(new Place { pilot = leader, callsign = callsigns[leader] });
            roster.AddRange(wingmen.Take(size - 1).Select(i => new Place { pilot = i, callsign = callsigns[i] }));

            bool alone = wingmen.Count == 0;
            if (alone) wingmen.Add(leader);
            var taken = new HashSet<string>(callsigns.Where(c => c != null), StringComparer.OrdinalIgnoreCase);
            for (int i = 0; roster.Count < size; i++)
            {
                int pilot = wingmen[i % wingmen.Count];
                string callsign = Next(callsigns[pilot], alone, taken);
                if (callsign != null) taken.Add(callsign);
                roster.Add(new Place { pilot = pilot, copy = true, callsign = callsign });
            }
            return roster;
        }

        /// <summary>The next free callsign of the same kind: Harbour 9 after Harbour 8, Vermilion V after Vermilion IV, White 2 after White.</summary>
        /// <param name="alone">The pilot has no wingmen, so a last letter is no number: the X of MISTER X.</param>
        private static string Next(string callsign, bool alone, HashSet<string> taken)
        {
            if (string.IsNullOrWhiteSpace(callsign)) return null;
            int space = callsign.LastIndexOf(' ');
            string stem = space > 0 ? callsign.Substring(0, space) : callsign, last = callsign.Substring(space + 1);
            string[] names = null;
            int number = 1;
            if (space <= 0) { }
            else if (int.TryParse(last, out int figure) && figure >= 0 && figure < 10000) number = figure;
            else if (Array.IndexOf(Words, last) >= 0) number = Array.IndexOf(names = Words, last) + 1;
            else if (!alone && Array.IndexOf(Romans, last) >= 0) number = Array.IndexOf(names = Romans, last) + 1;
            else stem = callsign;
            string next;
            do
            {
                number++;
                next = stem + " " + (names != null && number <= names.Length ? names[number - 1] : number.ToString());
            }
            while (taken.Contains(next));
            return next;
        }
    }
}
