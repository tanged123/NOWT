using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    internal enum KillSort { Aircraft, Ship, Vehicle, Building, Munition }

    /// <summary>Whose side a unit is on, seen from yours. Neutral also while you have no side.</summary>
    internal enum FeedSide { Neutral, Friendly, Hostile }

    /// <summary>How much a line matters: Major stays longest and on top, Minor is a running count at the bottom.</summary>
    internal enum FeedRank { Minor, Normal, Major }

    /// <summary>One kill, as the game reports it.</summary>
    internal sealed class KillReport
    {
        public KillSort Sort;
        /// <summary>The killer's name, null when nobody gets the kill (a crash, a collapse).</summary>
        public string Killer;
        public string Verb, Victim;
        /// <summary>The killing unit, and both units' factions, as any number that tells them apart.</summary>
        public long KillerId, KillerTeam, VictimTeam;
        public FeedSide KillerSide, VictimSide;
        /// <summary>You are the killer or the victim, or the munition shot down was yours.</summary>
        public bool YouKiller, YouVictim, YourWeapon;
        public bool KillerAce, VictimAce;
    }

    /// <summary>A stretch of a feed line. Bright: unit names, counts and "ace", coloured by side; the rest are the words between them.</summary>
    internal struct FeedPart
    {
        public string Text;
        public bool Bright;
        public FeedSide Side;

        public FeedPart(string text, bool bright = false, FeedSide side = FeedSide.Neutral)
        {
            Text = text;
            Bright = bright;
            Side = side;
        }
    }

    /// <summary>One line of the feed: a kill, or several alike folded together.</summary>
    internal sealed class FeedLine
    {
        public FeedRank Rank;
        /// <summary>You, or a weapon of yours, are in it.</summary>
        public bool Yours;
        public float First, Last;

        internal KillReport Kill;
        internal List<FeedPart> Message;
        internal int Repeats = 1;
        internal readonly HashSet<long> Killers = new HashSet<long>();
        internal readonly HashSet<string> KillerNames = new HashSet<string>();
        internal readonly List<string> Victims = new List<string>(); // in the order they came
        internal readonly Dictionary<string, int> Counts = new Dictionary<string, int>();

        public float Life => KillBook.LifeOf(Rank);

        internal void Count(KillReport k)
        {
            Killers.Add(k.KillerId);
            KillerNames.Add(k.Killer ?? "");
            string victim = k.Victim ?? "";
            if (!Counts.TryGetValue(victim, out int n)) Victims.Add(victim);
            Counts[victim] = n + 1;
        }

        /// <summary>The line as a sentence: names as they are written, the first letter a capital.</summary>
        public List<FeedPart> Parts()
        {
            List<FeedPart> parts = Words();
            if (Message == null && parts.Count > 0 && parts[0].Text.Length > 0)
            {
                FeedPart first = parts[0];
                first.Text = char.ToUpperInvariant(first.Text[0]) + first.Text.Substring(1);
                parts[0] = first;
            }
            return parts;
        }

        private List<FeedPart> Words()
        {
            var parts = new List<FeedPart>();
            if (Message != null)
            {
                parts.AddRange(Message);
                if (Repeats > 1) parts.Add(new FeedPart("×" + Repeats, true));
                return parts;
            }

            if (Kill.Killer != null)
            {
                string who = Kill.YouKiller ? "you"
                    : KillerNames.Count == 1 ? Kill.Killer
                    : Killers.Count + (Kill.KillerSide == FeedSide.Friendly ? " friendly units" : Kill.KillerSide == FeedSide.Hostile ? " enemy units" : " units");
                if (Kill.KillerAce && Rank == FeedRank.Major) parts.Add(new FeedPart("ace", true));
                parts.Add(new FeedPart(who, true, Kill.KillerSide));
                parts.Add(new FeedPart(Kill.Verb ?? ""));
            }

            if (Kill.YourWeapon) parts.Add(new FeedPart("your", true));
            if (Kill.VictimAce) parts.Add(new FeedPart("ace", true));
            AddVictims(parts);

            if (Kill.Killer == null)
            {
                // The game has no verb for a munition nobody shot down, and would show its bare name.
                string verb = string.IsNullOrEmpty(Kill.Verb) ? "was destroyed" : Kill.Verb;
                parts.Add(new FeedPart(verb));
            }
            return parts;
        }

        private void AddVictims(List<FeedPart> parts)
        {
            if (Kill.YouVictim)
            {
                parts.Add(new FeedPart("you", true, Kill.VictimSide));
                return;
            }
            // The most numerous first; OrderBy keeps the order they came in for the rest.
            List<string> names = Victims.OrderByDescending(v => Counts[v]).ToList();
            int more = names.Skip(KillBook.NamesShown).Sum(v => Counts[v]);
            int shown = Math.Min(names.Count, KillBook.NamesShown);
            for (int i = 0; i < shown; i++)
            {
                string v = names[i], comma = i < shown - 1 ? "," : "";
                bool several = Counts[v] > 1;
                parts.Add(new FeedPart(v + (several ? "" : comma), true, Kill.VictimSide));
                if (several) parts.Add(new FeedPart("×" + Counts[v] + comma, true));
            }
            if (more > 0) parts.Add(new FeedPart("+" + more + " more", true));
        }
    }

    /// <summary>
    /// What the kill feed shows (no Unity types, so it is unit tested). A big battle reports several missiles shot down
    /// a second, which used to push everything else out. Now each kill has a rank:
    ///  - Major: aircraft, ships, aces and your own kills and death. On top, and they stay longest.
    ///  - Normal: vehicles, buildings, repairs, pilots picked up, and missiles you or your weapons are part of.
    ///  - Minor: every other munition shot down, one running count per side at the bottom.
    /// Alike kills by the same unit fold into one line with a count. A full feed drops the least important line first.
    /// </summary>
    internal sealed class KillBook
    {
        /// <summary>How many kinds of victim a folded line names before "+N MORE".</summary>
        internal const int NamesShown = 2;

        /// <summary>A running count starts over after this long, so it says what is happening now.</summary>
        internal const float CountFor = 30f;

        private readonly int max;
        private readonly List<FeedLine> lines = new List<FeedLine>();

        public KillBook(int max) { this.max = max; }

        /// <summary>The lines in the order they show, the top one first.</summary>
        public IReadOnlyList<FeedLine> Lines => lines;

        internal static float LifeOf(FeedRank rank) => rank == FeedRank.Major ? 15f : rank == FeedRank.Normal ? 8f : 6f;

        internal static FeedRank RankOf(KillReport k)
        {
            if (k.YouVictim) return FeedRank.Major;
            if (k.Sort == KillSort.Munition) return k.YouKiller || k.YourWeapon ? FeedRank.Normal : FeedRank.Minor;
            bool big = k.Sort == KillSort.Aircraft || k.Sort == KillSort.Ship;
            return big || k.YouKiller || k.VictimAce ? FeedRank.Major : FeedRank.Normal;
        }

        public void Add(KillReport k, float now)
        {
            FeedRank rank = RankOf(k);
            FeedLine line = lines.Find(l => l.Kill != null && l.Rank == rank && now - l.Last <= l.Life && Folds(l.Kill, k, rank));
            if (line != null && rank == FeedRank.Minor && now - line.First > CountFor)
            {
                lines.Remove(line);
                line = null;
            }
            if (line == null)
            {
                line = new FeedLine
                {
                    Kill = k, Rank = rank, First = now,
                    Yours = k.YouKiller || k.YouVictim || k.YourWeapon
                };
                lines.Add(line);
            }
            line.Count(k);
            line.Last = now;
            Sort();
        }

        /// <summary>A line that isn't a kill (a repair, a pilot rescued), already in words.</summary>
        public void Add(List<FeedPart> message, float now)
        {
            FeedLine line = lines.Find(l => l.Message != null && now - l.Last <= l.Life && l.Message.SequenceEqual(message));
            if (line != null) line.Repeats++;
            else lines.Add(line = new FeedLine { Message = message, Rank = FeedRank.Normal, First = now });
            line.Last = now;
            Sort();
        }

        /// <summary>Drops the lines whose time is up; true if there were any.</summary>
        public bool Expire(float now) => lines.RemoveAll(l => now - l.Last > l.Life) > 0;

        public void Clear() => lines.Clear();

        private static bool Folds(KillReport a, KillReport b, FeedRank rank)
        {
            if (a.Sort != b.Sort || a.Verb != b.Verb || a.KillerTeam != b.KillerTeam || a.VictimTeam != b.VictimTeam) return false;
            if ((a.Killer == null) != (b.Killer == null)) return false;
            if (rank == FeedRank.Minor) return true; // whoever shot them down
            if (a.YouVictim || b.YouVictim || a.VictimAce || b.VictimAce) return false; // each worth its own line
            return a.Killer == b.Killer && a.YouKiller == b.YouKiller && a.YourWeapon == b.YourWeapon && a.KillerAce == b.KillerAce;
        }

        private void Sort()
        {
            // Newest first, but the running counts keep their places: they change too often to swap about.
            List<FeedLine> sorted = lines
                .OrderByDescending(l => l.Rank)
                .ThenByDescending(l => l.Rank == FeedRank.Minor ? l.First : l.Last)
                .Take(max).ToList();
            lines.Clear();
            lines.AddRange(sorted);
        }
    }
}
