using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// An aircraft's home nation, as Modpack Balance has it (ModCompat.ModpackBalance). An aircraft it has no rule for has
    /// none. The balance tier that comes with it is not for players: no screen names it.
    /// </summary>
    internal struct AircraftTags
    {
        /// <summary>The game's own nations, then real ones, then Ace Combat's, by Modpack Balance's names.</summary>
        public static readonly string[] Nations =
        {
            "Boscali", "Primeva", "US", "Europe", "Russia", "China", "Japan", "Belka", "Erusea", "Estovakia", "Leasath", "Osea", "Usea"
        };
        public static readonly string[] NationCodes = { "BOS", "PRI", "US", "EU", "RU", "CN", "JP", "BEL", "ERU", "EST", "LEA", "OSE", "USE" };

        private int nation; // one more than the place in the list above, so that nothing set is "none"

        public int Nation => nation - 1;
        public string NationName => nation > 0 ? Nations[nation - 1] : "";
        public string NationCode => nation > 0 ? NationCodes[nation - 1] : "";

        /// <summary>Reads { tier, tier label, home nation }; anything unknown counts as none.</summary>
        public static AircraftTags Read(string[] info)
        {
            var t = new AircraftTags();
            if (info == null) return t;
            if (info.Length > 2) t.nation = Array.IndexOf(Nations, info[2]) + 1;
            return t;
        }
    }
}
