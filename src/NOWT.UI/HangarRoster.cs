using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The aircraft list of hangar step 1 (ListPanel): the game's aircraft in the encyclopedia's groups, one row for each
    /// family of variants (AircraftFamilies), which opens to its versions, with the price and under it how many the player has, or that none is in stock.
    /// What the player can't have now is faint, and "Available" leaves it out.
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
        private static readonly ListFilter rosterFilter = new ListFilter(); // for the visit
        private static readonly List<AircraftDefinition> offered = new List<AircraftDefinition>(), offeredNow = new List<AircraftDefinition>();
        private static float nextRosterRead, nextLook;
        private static Player rosterPlayer;
        private static ListPanel list;

        private static void BuildRoster(RectTransform p) =>
            list = new ListPanel(p, "Search name, nation, mod or author", true, Look, PickCraft, availability: true);

        private static void DrawRoster(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            rosterPlayer = player;
            ReadRoster(F<List<AircraftSelectionButton>>(inv, "listAircraftButtons"), player);
            list.SetCurrent(CraftOf(selected));
            bool live = Time.unscaledTime >= nextLook;
            if (live)
            {
                nextLook = Time.unscaledTime + LookRefresh;
                ReadReach();
            }
            list.Draw(live);
        }

        /// <summary>Reads the game's list, without what the side can't have and the variants their mods switch off. Fills ours again only if it changed.</summary>
        private static void ReadRoster(List<AircraftSelectionButton> buttons, Player player)
        {
            if (offered.Count > 0 && Time.unscaledTime < nextRosterRead) return;
            nextRosterRead = Time.unscaledTime + RosterRefresh;

            offeredNow.Clear();
            if (buttons != null)
                foreach (AircraftSelectionButton b in buttons)
                    if (b != null && b.definition != null && !offeredNow.Contains(b.definition) && !IsBanned(b.definition, player) && ModCompat.VariantSwitches.Offered(b.definition, player))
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
                    def = def, icon = Ui.LineIcon(def.mapIcon, onlyOnBlack: true), name = AircraftSorting.CodeOf(def), price = def.value,
                    tags = ModCompat.ModpackBalance.TagsOf(def.jsonKey), rank = AircraftRanks.Group(def.aircraftParameters.rankRequired)
                };
                c.strength = c.rank;
                c.words = new[] { def.code, def.unitName, c.tags.NationName, facts.Mod, facts.Author, ModCompat.ModpackBalance.FamilyOf(def.jsonKey).name };
                entries.Add(crafts[def] = c);
            }
            AircraftSorting.SetFamilies(entries, c => c.def);
            list.Fill(entries, "aircraft", AircraftSorting.GroupNames, AircraftSorting.GroupNames, RosterOrders, rosterFilter);
            nextLook = 0f; // what is in reach, before the first draw
        }

        /// <summary>Which aircraft the player can have changes with rank, funds and what they own.</summary>
        private static void ReadReach()
        {
            bool changed = false;
            foreach (Craft c in crafts.Values)
            {
                bool reach = InReach(c);
                changed |= reach != c.available;
                c.available = reach;
            }
            if (changed) list.AvailabilityChanged();
        }

        /// <summary>
        /// On the side's ban list, which the mission fills, and faction arsenals with the other side's aircraft: no base
        /// of the side will ever have it. The game's list shows it all the same. One the player owns stays, to be sold.
        /// </summary>
        private static bool IsBanned(AircraftDefinition def, Player player) =>
            player.HQ != null && player.HQ.restrictedAircraft.Contains(def.jsonKey) && !player.OwnsAirframe(def, includeReserved: true);

        private static Craft CraftOf(AircraftDefinition def) => def != null && crafts.TryGetValue(def, out Craft c) ? c : null;

        /// <summary>A family's row speaks for all of it: what its versions cost, how many the player has, and whether any is in reach or in stock.</summary>
        private static void Look(ListEntry e, ListLine line, ListLook look)
        {
            var c = (Craft)e;
            if (line.version)
            {
                LookVersion(c, line, look);
                return;
            }
            bool reach = false, reserved = false, stock = false;
            int have = 0;
            foreach (Craft of in line.count > 1 ? crafts.Values.Where(o => ListPlan.Same(o, c) && rosterFilter.Passes(o)) : new[] { c })
            {
                have += rosterPlayer.OwnedAirframeTypeCount(of.def, includeReserved: true);
                reserved |= rosterPlayer.PossessesReservedAirframe(of.def);
                reach |= of.available;
                stock |= InStock(of.def) > 0;
            }
            look.icon = c.icon;
            look.faint = !reach;
            AircraftSorting.NameRow(c, c.def, line.count, out look.name, out look.more);
            AddRank(c, line, look);
            look.note = list.PriceOf(line);
            look.state = State(have, reserved, stock);
        }

        /// <summary>One version under its family's row: what sets it apart, and its own price and state.</summary>
        private static void LookVersion(Craft c, ListLine line, ListLook look)
        {
            look.name = c.name;
            look.faint = !c.available;
            look.more = AircraftSorting.VersionNote(c, c.def);
            AddRank(c, line, look);
            look.note = UnitConverter.ValueReading(c.def.value);
            look.state = State(rosterPlayer.OwnedAirframeTypeCount(c.def, includeReserved: true), rosterPlayer.PossessesReservedAirframe(c.def), InStock(c.def) > 0);
        }

        /// <summary>The rank, unless the caption over the row says the same.</summary>
        private static void AddRank(Craft c, ListLine line, ListLook look)
        {
            bool said = list.Order == ListOrder.Strength && rosterFilter.Group >= 0 && line.section == c.rank;
            if (!said) look.more += (look.more.Length > 0 ? ", rank " : "Rank ") + c.rank;
        }

        /// <summary>The line under the price, or null for one that is simply for sale.</summary>
        private static string State(int have, bool reserved, bool stock) =>
            reserved && have <= 1 ? "Requested" : have > 0 ? $"You own {have}" : stock ? null : "None in stock";

        private static int InStock(AircraftDefinition def) => rosterPlayer.HQ != null ? rosterPlayer.HQ.GetUnitSupply(def) : 0;

        private static bool InReach(Craft c) => AircraftRanks.InReach(menu.CanFlyAircraft(c.def), rosterPlayer.OwnedAirframeTypeCount(c.def, includeReserved: true) > 0,
            rosterPlayer.PlayerRank, c.def.aircraftParameters.rankRequired, rosterPlayer.Allocation, c.def.value);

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
