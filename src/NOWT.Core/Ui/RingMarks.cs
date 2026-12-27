using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// What stands on the ring round the watched unit, kept free of Unity so it is tested: the names of the radars, with
    /// those that would lie over each other joined, and how urgent a missile is.
    /// </summary>
    internal static class RingMarks
    {
        /// <summary>Degrees two names must be apart to be read side by side.</summary>
        public const float Apart = 30f;
        private const float Close = 1500f, Far = 15000f; // metres: at full strength, and at the least

        /// <summary>One name on the ring, for one radar or for several that point the same way.</summary>
        internal sealed class Name
        {
            public int First;     // the number of the radar it is placed and coloured by: the first one added
            public float Bearing;
            internal int Radars { get; private set; }
            private readonly List<string> labels = new List<string>();
            private readonly List<int> counts = new List<int>();

            /// <summary>A line for each kind, two at most, with how many there are: "SHP x2".</summary>
            public string Text
            {
                get
                {
                    string first = Line(0);
                    return labels.Count == 1 ? first : labels.Count == 2 ? first + "\n" + Line(1) : $"{first}\n+{Radars - counts[0]}";
                }
            }

            private string Line(int i) => counts[i] > 1 ? $"{labels[i]} x{counts[i]}" : labels[i];

            internal void Count(string label)
            {
                Radars++;
                int i = labels.IndexOf(label);
                if (i >= 0) { counts[i]++; return; }
                labels.Add(label);
                counts.Add(1);
            }
        }

        /// <summary>
        /// Adds the next radar, the most dangerous first: to the nearest name within <see cref="Apart"/> of it, or as a
        /// new one. A joined name keeps the place and colour of its most dangerous radar.
        /// </summary>
        public static void Add(List<Name> names, string label, float bearing)
        {
            int number = 0;
            Name nearest = null;
            float best = Apart;
            foreach (Name n in names)
            {
                number += n.Radars;
                float off = Math.Abs(RwrMath.Wrap(n.Bearing - bearing));
                if (off >= best) continue;
                best = off;
                nearest = n;
            }
            if (nearest == null) names.Add(nearest = new Name { First = number, Bearing = bearing });
            nearest.Count(label);
        }

        /// <summary>How far inside the ring a name's middle lies, so that it stays clear of the bar across the ring. x, y: its direction.</summary>
        public static float Inset(string text, float x, float y)
        {
            int lines = 1, line = 0, longest = 0;
            foreach (char c in text)
            {
                if (c == '\n') { lines++; line = 0; }
                else longest = Math.Max(longest, ++line);
            }
            return 9f + Math.Abs(x) * longest * 3.2f + Math.Abs(y) * lines * 6f;
        }

        /// <summary>0 for a missile far off, 1 for one about to hit.</summary>
        public static float Urgency(float distance) => 1f - Math.Max(0f, Math.Min(1f, (distance - Close) / (Far - Close)));
    }
}
