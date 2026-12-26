using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// An aircraft's tier and home nation, as Modpack Balance has them (ModCompat.ModpackBalance). An aircraft it has no
    /// rule for has neither.
    /// </summary>
    internal struct AircraftTags
    {
        /// <summary>The tiers from the weakest up, by Modpack Balance's names.</summary>
        public static readonly string[] Tiers = { "Fodder", "Workhorse", "Advanced", "Elite", "Bomber", "Ace" };
        /// <summary>The same as the page shows them: it already has a group called Bombers.</summary>
        public static readonly string[] TierLabels = { "FODDER", "WORKHORSE", "ADVANCED", "ELITE", "STRATEGIC", "ACE" };
        /// <summary>How many of a tier bar's <see cref="Bars"/> are lit: a strategic bomber ranks with the elite.</summary>
        private static readonly int[] Lit = { 1, 2, 3, 4, 4, 5 };
        public const int Bars = 5;

        public static readonly string[] Nations = { "US", "Europe", "Russia", "China", "Japan", "Israel" };
        public static readonly string[] NationCodes = { "US", "EU", "RU", "CN", "JP", "IL" };

        private int tier, nation; // one more than the place in the lists above, so that nothing set is "none"

        public int Tier => tier - 1;
        public int Nation => nation - 1;
        public int LitBars => tier > 0 ? Lit[tier - 1] : 0;
        public string NationCode => nation > 0 ? NationCodes[nation - 1] : "";

        public static int LitFor(int tier) => Lit[tier];

        /// <summary>Reads { tier, tier label, home nation }; anything unknown counts as none.</summary>
        public static AircraftTags Read(string[] info)
        {
            var t = new AircraftTags();
            if (info == null) return t;
            if (info.Length > 0) t.tier = Array.IndexOf(Tiers, info[0]) + 1;
            if (info.Length > 2) t.nation = Array.IndexOf(Nations, info[2]) + 1;
            return t;
        }
    }

    /// <summary>
    /// What the filter buttons over the aircraft lists let through: ranks and nations in the hangar, tiers and nations in
    /// the encyclopedia. Within one kind any chosen one will do; an aircraft has to pass every kind. None chosen lets
    /// everything through.
    /// </summary>
    internal sealed class TagFilter
    {
        private readonly HashSet<int> ranks = new HashSet<int>(), tiers = new HashSet<int>(), nations = new HashSet<int>();

        public bool Any => ranks.Count + tiers.Count + nations.Count > 0;
        public bool HasRank(int rank) => ranks.Contains(rank);
        public bool HasTier(int tier) => tiers.Contains(tier);
        public bool HasNation(int nation) => nations.Contains(nation);
        public void ToggleRank(int rank) { if (!ranks.Remove(rank)) ranks.Add(rank); }
        public void ToggleTier(int tier) { if (!tiers.Remove(tier)) tiers.Add(tier); }
        public void ToggleNation(int nation) { if (!nations.Remove(nation)) nations.Add(nation); }
        public void Clear() { ranks.Clear(); tiers.Clear(); nations.Clear(); }

        /// <param name="rank">The rank's place in the list (AircraftRanks.Group); only matters where ranks can be chosen.</param>
        public bool Passes(AircraftTags t, int rank = -1) =>
            (ranks.Count == 0 || ranks.Contains(rank)) && (tiers.Count == 0 || tiers.Contains(t.Tier)) && (nations.Count == 0 || nations.Contains(t.Nation));
    }
}
