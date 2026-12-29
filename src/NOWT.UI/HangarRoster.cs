using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The aircraft list of hangar step 1 (ListPanel): the game's aircraft in the encyclopedia's groups, one tile for each
    /// family of variants (AircraftFamilies), with how many the player has and the base's stock or the price. What the
    /// player can't have now is faint.
    /// </summary>
    internal static partial class HangarScreen
    {
        /// <summary>One aircraft the player may pick.</summary>
        private class Craft : ListEntry
        {
            public AircraftDefinition def;
            public Sprite icon;
        }

        private const float RowFade = 0.12f; // s
        private const float RosterRefresh = 1f; // s; settings of ours and of other mods can change while the hangar is open
        private const float LookRefresh = 0.2f; // s; stock, funds and rank
        private static readonly string[] RosterOrders = { "rank", "price", "name" };
        private static readonly Dictionary<AircraftDefinition, Craft> crafts = new Dictionary<AircraftDefinition, Craft>();
        private static readonly ListFilter rosterFilter = new ListFilter(); // for the session
        private static readonly List<AircraftDefinition> offered = new List<AircraftDefinition>(), offeredNow = new List<AircraftDefinition>();
        private static float nextRosterRead, nextLook;
        private static Player rosterPlayer;
        private static ListPanel list;

        private static void BuildRoster(RectTransform p) =>
            list = new ListPanel(p, "Search name, nation, mod or author", true, true, Look,
                e => F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu")?.SetSelectedType(((Craft)e).def));

        private static void DrawRoster(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            rosterPlayer = player;
            ReadRoster(F<List<AircraftSelectionButton>>(inv, "listAircraftButtons"), player);
            list.SetCurrent(CraftOf(selected));
            bool live = Time.unscaledTime >= nextLook;
            if (live) nextLook = Time.unscaledTime + LookRefresh;
            list.Draw(live);
        }

        /// <summary>Reads the game's list, without the variants their mods switch off. Fills ours again only if it changed.</summary>
        private static void ReadRoster(List<AircraftSelectionButton> buttons, Player player)
        {
            if (offered.Count > 0 && Time.unscaledTime < nextRosterRead) return;
            nextRosterRead = Time.unscaledTime + RosterRefresh;

            offeredNow.Clear();
            if (buttons != null)
                foreach (AircraftSelectionButton b in buttons)
                    if (b != null && b.definition != null && !offeredNow.Contains(b.definition) && ModCompat.VariantSwitches.Offered(b.definition, player))
                        offeredNow.Add(b.definition);
            if (offeredNow.Count > 0 && offeredNow.SequenceEqual(offered)) return;
            offered.Clear();
            offered.AddRange(offeredNow);

            crafts.Clear();
            var entries = new List<Craft>();
            foreach (AircraftDefinition def in offered)
            {
                AircraftFacts facts = ModCompat.ModpackBalance.FactsOf(def.jsonKey);
                var c = new Craft
                {
                    def = def, icon = Ui.LineIcon(def.mapIcon, onlyOnBlack: true), name = def.code ?? "", price = def.value,
                    tags = ModCompat.ModpackBalance.TagsOf(def.jsonKey), rank = AircraftRanks.Group(def.aircraftParameters.rankRequired),
                    rebalanced = facts.Rebalanced, modded = facts.Modded
                };
                c.strength = c.rank;
                c.words = new[] { def.code, def.unitName, c.tags.NationName, facts.Mod, facts.Author };
                entries.Add(crafts[def] = c);
            }
            AircraftSorting.SetFamilies(entries, c => c.def);
            list.Fill(entries, "aircraft", AircraftSorting.GroupNames, AircraftSorting.GroupNames, RosterOrders, rosterFilter);
        }

        private static Craft CraftOf(AircraftDefinition def) => def != null && crafts.TryGetValue(def, out Craft c) ? c : null;

        /// <summary>A folded family's tile speaks for all of it: how many the player has, and whether any is in reach.</summary>
        private static void Look(ListEntry e, ListLine line, ListLook look)
        {
            var c = (Craft)e;
            Player player = rosterPlayer;
            bool folded = line.count > 1 && !line.open, reach = false, reserved = false;
            int have = 0;
            foreach (Craft of in folded ? crafts.Values.Where(o => o.family == c.family && rosterFilter.Passes(o)) : new[] { c })
            {
                int own = player.OwnedAirframeTypeCount(of.def, includeReserved: true);
                have += own;
                reserved |= player.PossessesReservedAirframe(of.def);
                reach |= AircraftRanks.InReach(menu.CanFlyAircraft(of.def), own > 0, player.PlayerRank, of.def.aircraftParameters.rankRequired, player.Allocation, of.def.value);
            }

            look.icon = c.icon;
            look.name = c.def.code;
            look.faint = !reach;

            // the stock, or before its rank what it costs: that is the other way to get it
            int rank = c.def.aircraftParameters.rankRequired, stock = player.HQ != null ? player.HQ.GetUnitSupply(c.def) : 0;
            string supply = have == 0 && player.PlayerRank < rank ? AircraftRanks.Price(c.def.value) : stock + " in stock";
            string mine = reserved && have <= 1 ? "Requested" : have > 0 ? $"You own {have}" : null;
            // the captions have the rank only while they are ranks
            if (list.Order != ListOrder.Strength || rosterFilter.Group < 0) supply = $"Rank {c.rank}, {supply}";
            look.note = mine ?? (folded ? $"{line.count} versions" : supply);
        }

        /// <summary>
        /// Fades a row in while it is whole, else out, so that a list that scrolls never rests on half a row.
        /// </summary>
        internal static void Fade(CanvasGroup g, bool whole)
        {
            g.alpha = Mathf.MoveTowards(g.alpha, whole ? 1f : 0f, Time.unscaledDeltaTime / RowFade);
            g.blocksRaycasts = whole;
        }

    }
}
