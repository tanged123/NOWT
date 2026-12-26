using System;
using System.Collections.Generic;
using System.Globalization;

namespace NOWT
{
    /// <summary>
    /// How the hangar sorts aircraft by the rank they need, and which of them the player could have now. No game or
    /// Unity types; the ranks and prices themselves are read live from the game, since balance mods change them.
    /// </summary>
    internal static class AircraftRanks
    {
        /// <summary>The list has room for ranks 0 to 9. The game's go to 6, Modpack Balance adds a 7th.</summary>
        public const int Count = 10;

        /// <summary>The list's group for a rank; one past the last joins the last.</summary>
        public static int Group(int rank) => Math.Max(0, Math.Min(Count - 1, rank));

        /// <summary>
        /// Which variant a family is listed by: the first that needs the lowest rank. The family stands under that rank,
        /// so a reached heading means that something under each of its tiles can be had.
        /// </summary>
        public static int Lowest(IReadOnlyList<int> ranks)
        {
            int at = 0;
            for (int i = 1; i < ranks.Count; i++) if (ranks[i] < ranks[at]) at = i;
            return at;
        }

        /// <summary>
        /// Whether the player could fly it now: this base has it, and they own one, have the rank to requisition one, or
        /// the money to buy one, which needs no rank. The price has to be under the funds, not equal, as in the game.
        /// </summary>
        public static bool InReach(bool atBase, bool owned, int playerRank, int rank, float funds, float price) =>
            atBase && (owned || playerRank >= rank || funds > price);

        /// <summary>A price in millions as short as a tile needs it: "7.4M", "58M", "425M".</summary>
        public static string Price(float millions) =>
            millions.ToString(millions < 9.95f ? "0.#" : "0", CultureInfo.InvariantCulture) + "M";
    }
}
