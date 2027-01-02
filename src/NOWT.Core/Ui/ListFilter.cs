using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>One unit of a menu's list, as the filters and the order see it (ListFilter, ListPlan). No game or Unity types.</summary>
    internal class ListEntry
    {
        /// <summary>The heading it stands under, as a place in the list's groups.</summary>
        public int group;
        /// <summary>The rank it needs, or -1 where ranks don't matter.</summary>
        public int rank = -1;
        public AircraftTags tags;
        /// <summary>Variants share one entry of the list: the same text here. Null for a unit without any.</summary>
        public string family;
        /// <summary>What the family's row is called, and this variant under it. Null where the entry's own name will do.</summary>
        public string title, version;
        /// <summary>The heading its family stands under when every group is listed, or -1 for its own.</summary>
        public int home = -1;
        public string name = "";
        public float price;
        /// <summary>The list's own order within a group: weakest first.</summary>
        public float strength;
        /// <summary>The player could have it now. A list that offers to show only these keeps it up to date.</summary>
        public bool available = true;
        /// <summary>What a search finds it by, such as code, name, nation, mod and author. Nulls are fine.</summary>
        public string[] words = Array.Empty<string>();
    }

    /// <summary>
    /// What a menu's list lets through: a search, one group, any of the chosen ranks and nations, and if asked only what is available.
    /// Within one kind any chosen value will do; a unit has to pass every kind. Nothing chosen lets everything through.
    /// </summary>
    internal sealed class ListFilter
    {
        public enum Kind { None = -1, Rank, Nation, Group }

        private const int Sets = (int)Kind.Nation + 1;
        private readonly SortedSet<int>[] chosen = new SortedSet<int>[Sets];
        private int beforeSearch = -1;

        /// <summary>The only group shown, or -1 for all.</summary>
        public int Group { get; private set; } = -1;
        public string Query { get; private set; } = "";
        /// <summary>Leaves out what the player can't have now.</summary>
        public bool OnlyAvailable { get; set; }
        public bool Searching => Query.Length > 0;
        /// <summary>Whether anything is left out.</summary>
        public bool Any => Group >= 0 || Narrowed;
        /// <summary>Whether there is a search or a filter besides the group.</summary>
        public bool Narrowed => Searching || OnlyAvailable || Array.Exists(chosen, s => s.Count > 0);

        public ListFilter()
        {
            for (int i = 0; i < Sets; i++) chosen[i] = new SortedSet<int>();
        }

        public bool Has(Kind kind, int value) => chosen[(int)kind].Contains(value);
        public IEnumerable<int> Chosen(Kind kind) => chosen[(int)kind];

        public void Toggle(Kind kind, int value)
        {
            SortedSet<int> s = chosen[(int)kind];
            if (!s.Remove(value)) s.Add(value);
        }

        /// <summary>Shows one group, or all with -1.</summary>
        public void ShowGroup(int group)
        {
            Group = group;
            beforeSearch = -1;
        }

        /// <summary>
        /// A search looks through every group, so the first letter opens them all; without a text the group from before is
        /// back, unless another was picked meanwhile.
        /// </summary>
        public void Search(string text)
        {
            text = (text ?? "").Trim();
            bool was = Searching;
            Query = text;
            if (was == Searching) return;
            if (Searching)
            {
                beforeSearch = Group;
                Group = -1;
            }
            else
            {
                if (Group < 0) Group = beforeSearch;
                beforeSearch = -1;
            }
        }

        public void Clear(Kind kind) => chosen[(int)kind].Clear();

        /// <summary>Drops the search and every filter but the group.</summary>
        public void Widen()
        {
            foreach (SortedSet<int> s in chosen) s.Clear();
            OnlyAvailable = false;
            Search("");
        }

        public void Clear()
        {
            Widen();
            ShowGroup(-1);
        }

        /// <param name="but">A kind that doesn't count, to tell what choosing another of its values would show.</param>
        public bool Passes(ListEntry e, Kind but = Kind.None)
        {
            if (Searching && !Array.Exists(e.words, w => w != null && w.IndexOf(Query, StringComparison.OrdinalIgnoreCase) >= 0)) return false;
            if (OnlyAvailable && !e.available) return false;
            if (but != Kind.Group && Group >= 0 && e.group != Group) return false;
            for (int i = 0; i < Sets; i++)
                if (i != (int)but && chosen[i].Count > 0 && !chosen[i].Contains(Value(e, (Kind)i))) return false;
            return true;
        }

        /// <summary>An entry's value of a kind: its rank, its group, or a place in AircraftTags' lists.</summary>
        public static int Value(ListEntry e, Kind kind)
        {
            switch (kind)
            {
                case Kind.Rank: return e.rank;
                case Kind.Nation: return e.tags.Nation;
                default: return e.group;
            }
        }
    }
}
