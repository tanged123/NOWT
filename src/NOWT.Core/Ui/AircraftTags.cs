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
        /// <summary>The tiers from the weakest up, by Modpack Balance's names. Each lights one bar more than the last, so a number of bars is one word.</summary>
        public static readonly string[] Tiers = { "Fodder", "Workhorse", "Advanced", "Elite", "Ace" };
        public static readonly string[] TierLabels = { "FODDER", "WORKHORSE", "ADVANCED", "ELITE", "ACE" };
        public static int Bars => Tiers.Length;
        /// <summary>Modpack Balance keeps large bombers apart for their weapons. In strength they are with the elite.</summary>
        private const string BomberTier = "Bomber", BombersRankAs = "Elite";

        /// <summary>The game's own nations, then real ones, then Ace Combat's, by Modpack Balance's names.</summary>
        public static readonly string[] Nations =
        {
            "Boscali", "Primeva", "US", "Europe", "Russia", "China", "Japan", "Belka", "Erusea", "Estovakia", "Leasath", "Osea", "Usea"
        };
        public static readonly string[] NationCodes = { "BOS", "PRI", "US", "EU", "RU", "CN", "JP", "BEL", "ERU", "EST", "LEA", "OSE", "USE" };

        private int tier, nation; // one more than the place in the lists above, so that nothing set is "none"

        public int Tier => tier - 1;
        public int Nation => nation - 1;
        public int LitBars => tier;
        public string NationName => nation > 0 ? Nations[nation - 1] : "";
        public string NationCode => nation > 0 ? NationCodes[nation - 1] : "";

        public static int LitFor(int tier) => tier + 1;

        /// <summary>Reads { tier, tier label, home nation }; anything unknown counts as none.</summary>
        public static AircraftTags Read(string[] info)
        {
            var t = new AircraftTags();
            if (info == null) return t;
            if (info.Length > 0) t.tier = Array.IndexOf(Tiers, info[0] == BomberTier ? BombersRankAs : info[0]) + 1;
            if (info.Length > 2) t.nation = Array.IndexOf(Nations, info[2]) + 1;
            return t;
        }
    }
}
