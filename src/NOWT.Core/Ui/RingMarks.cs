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
        /// <summary>Degrees two bars across the ring must be apart to be told from each other.</summary>
        public const float BarsApart = 7f;
        /// <summary>Of the ring's box: what the unit's picture may fill, so that the names stand between its wings and the ring.</summary>
        public const float UnitRoom = 0.52f;
        private const float RingRoom = 8f, HalfLetter = 3.2f, HalfLine = 6f; // the text is 12 high
        private const float Close = 1500f, Far = 15000f; // metres: at full strength, and at the least

        /// <summary>One name on the ring, for one radar or for several that point the same way.</summary>
        internal sealed class Name
        {
            public int First;     // the number of the radar it is placed and coloured by: the first one added
            public float Bearing;
            internal int Radars { get; private set; }
            private readonly List<string> labels = new List<string>();
            private readonly List<int> counts = new List<int>();

            /// <summary>The kinds, two at most, with how many there are: "SHP x2". Two short lines at the unit's sides.</summary>
            public string Text
            {
                get
                {
                    // Above and below the unit there is room beside each other, at its sides, where its wings are, below each other.
                    char between = Math.Abs(Math.Sin(Bearing * Math.PI / 180.0)) < 0.5 ? ' ' : '\n';
                    if (labels.Count == 1) return counts[0] > 1 ? $"{labels[0]}{between}x{counts[0]}" : labels[0];
                    string first = Line(0);
                    return first + between + (labels.Count == 2 ? Line(1) : $"+{Radars - counts[0]}");
                }
            }

            /// <summary>Its middle, from the ring's middle, and half of its size. In the text's own units, y up.</summary>
            public float X { get; private set; }
            public float Y { get; private set; }
            public float HalfW { get; private set; }
            public float HalfH { get; private set; }

            internal void Place(float radius)
            {
                string text = Text;
                int lines = 1, line = 0, longest = 0;
                foreach (char c in text)
                {
                    if (c == '\n') { lines++; line = 0; }
                    else longest = Math.Max(longest, ++line);
                }
                HalfW = longest * HalfLetter + 1f;
                HalfH = lines * HalfLine;
                double b = Bearing * Math.PI / 180.0;
                float x = (float)Math.Sin(b), y = (float)Math.Cos(b);
                float r = radius - RingRoom - Math.Abs(x) * HalfW - Math.Abs(y) * HalfH;
                X = x * r;
                Y = y * r;
            }

            internal bool Overlaps(Name n) => Math.Abs(X - n.X) < HalfW + n.HalfW && Math.Abs(Y - n.Y) < HalfH + n.HalfH;

            /// <summary>Takes in the radars of a less dangerous name.</summary>
            internal void Absorb(Name n)
            {
                for (int i = 0; i < n.labels.Count; i++) Count(n.labels[i], n.counts[i]);
            }

            private string Line(int i) => counts[i] > 1 ? $"{labels[i]} x{counts[i]}" : labels[i];

            internal void Count(string label, int radars = 1)
            {
                Radars += radars;
                int i = labels.IndexOf(label);
                if (i >= 0) { counts[i] += radars; return; }
                labels.Add(label);
                counts.Add(radars);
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

        /// <summary>
        /// Places each name just inside a ring of this radius, clear of the bars across it. Two that would lie over each
        /// other, as on a small ring, become one at the more dangerous one's place.
        /// </summary>
        public static void Place(List<Name> names, float radius)
        {
            foreach (Name n in names) n.Place(radius);
            for (int i = 0; i < names.Count; i++)
                for (int j = i + 1; j < names.Count; j++)
                {
                    if (!names[i].Overlaps(names[j])) continue;
                    names[i].Absorb(names[j]);
                    names.RemoveAt(j);
                    names[i].Place(radius);
                    i = -1; // it is longer now and may touch another one: from the start
                    break;
                }
        }

        /// <summary>0 for a missile far off, 1 for one about to hit.</summary>
        public static float Urgency(float distance) => 1f - Math.Max(0f, Math.Min(1f, (distance - Close) / (Far - Close)));
    }
}
