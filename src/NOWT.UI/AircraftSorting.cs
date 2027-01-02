using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Which of the hangar's groups an aircraft is in, by <see cref="AircraftGroups"/> and the player's own Aircraft
    /// Groups setting. The hangar list and the test range's opponents share it. Also which family of variants it belongs
    /// to, by <see cref="AircraftFamilies"/>, the modpack's records and the Aircraft Families setting.
    /// </summary>
    internal static class AircraftSorting
    {
        private static readonly Dictionary<AircraftDefinition, AircraftGroup> groupOf = new Dictionary<AircraftDefinition, AircraftGroup>();
        private static Dictionary<string, AircraftGroup> ownGroups;
        private static string ownGroupsText;
        private static Dictionary<string, string> ownFamilies;
        private static string ownFamiliesText;

        public static AircraftGroup GroupOf(AircraftDefinition def)
        {
            ReadOwnGroups();
            if (groupOf.TryGetValue(def, out AircraftGroup g)) return g;
            var t = new AircraftTraits
            {
                antiSurface = def.roleIdentity.antiSurface,
                antiAir = def.roleIdentity.antiAir,
                mass = def.mass,
                maxSpeed = def.aircraftParameters != null ? def.aircraftParameters.maxSpeed : 0f
            };
            GameObject prefab = def.unitPrefab;
            if (prefab != null)
            {
                t.helicopter = prefab.GetComponentInChildren<AutopilotHelo>(true) != null;
                t.cargo = prefab.GetComponentInChildren<AutopilotTiltwing>(true) != null || prefab.GetComponentInChildren<CargoRamp>(true) != null;
            }
            return groupOf[def] = AircraftGroups.Of(def.code, def.unitName, t, ownGroups, ModCompat.ModpackBalance.GroupOf(def.jsonKey));
        }

        /// <summary>The player's Aircraft Families setting, read again when it changes.</summary>
        private static Dictionary<string, string> OwnFamilies()
        {
            string own = Plugin.Cfg.AircraftFamilies.Value;
            if (ownFamilies != null && own == ownFamiliesText) return ownFamilies;
            ownFamiliesText = own;
            var bad = new List<string>();
            ownFamilies = AircraftFamilies.Parse(own, bad);
            foreach (string b in bad) Plugin.Log.LogWarning($"Aircraft Families: can't read \"{b}\"; write it as \"Su-35 = Su-33\" or \"F-16XL = none\".");
            return ownFamilies;
        }

        /// <summary>What an aircraft goes by in a list: its code, or its name where it has none.</summary>
        public static string CodeOf(AircraftDefinition def) => string.IsNullOrEmpty(def.code) ? def.unitName ?? "" : def.code;

        /// <summary>
        /// Names a row that isn't a version's: the aircraft's code and what follows it in its name, or its family's name, and how
        /// many versions the row stands for.
        /// </summary>
        public static void NameRow(ListEntry e, AircraftDefinition def, int versions, out string name, out string more)
        {
            if (versions > 1 && e.title != null) (name, more) = AircraftFamilies.Split(e.title, def.code);
            else
            {
                name = CodeOf(def);
                more = string.IsNullOrEmpty(def.code) ? "" : AircraftFamilies.WithoutCode(def.code, def.unitName);
            }
            if (versions > 1) more += (more.Length > 0 ? ", " : "") + UnitFamilies.Count(versions);
        }

        /// <summary>A few words on what sets a version apart from its family.</summary>
        public static string VersionNote(ListEntry e, AircraftDefinition def) => e.version ?? AircraftFamilies.Note(def.code, def.unitName);

        /// <summary>The headings of an aircraft list, in the groups' order.</summary>
        public static readonly string[] GroupNames = Enumerable.Range(0, AircraftGroups.Count).Select(g => ((AircraftGroup)g).ToString()).ToArray();

        /// <summary>
        /// Gives a list's entries their family and group, and puts each family's original first. A family stands where its
        /// original does; the others keep the order they came in, by price as the game sorts them, unless the modpack's
        /// records have one for them.
        /// </summary>
        public static void SetFamilies<T>(List<T> entries, Func<T, AircraftDefinition> aircraft) where T : ListEntry
        {
            List<FamilyPlace> recorded = entries.ConvertAll(e => ModCompat.ModpackBalance.FamilyOf(aircraft(e).jsonKey));
            string[] names = AircraftFamilies.OfAll(entries.Select((e, i) => (aircraft(e).code, aircraft(e).unitName, recorded[i].name)).ToList(), OwnFamilies());
            var families = new List<List<(T entry, int place)>>();
            var named = new Dictionary<string, List<(T, int)>>();
            for (int i = 0; i < names.Length; i++)
            {
                T e = entries[i];
                string name = names[i];
                if (name == null || !named.TryGetValue(name, out List<(T, int)> f))
                {
                    families.Add(f = new List<(T, int)>());
                    if (name != null) named[name] = f;
                }
                bool known = name != null && name == recorded[i].name;
                e.family = name;
                e.version = known && recorded[i].version.Length > 0 ? recorded[i].version : null;
                f.Add((e, known ? recorded[i].place : int.MaxValue));
            }
            entries.Clear();
            foreach (List<(T entry, int place)> family in families)
            {
                bool known = family.Exists(m => m.place < int.MaxValue);
                List<T> f = (known ? family.OrderBy(m => m.place) : family.AsEnumerable()).Select(m => m.entry).ToList();
                if (!known && f[0].family != null)
                {
                    int at = AircraftFamilies.Lead(f[0].family, f.ConvertAll(e => aircraft(e).code));
                    T original = f[at];
                    f.RemoveAt(at);
                    f.Insert(0, original);
                }
                foreach (T e in f)
                {
                    e.group = (int)GroupOf(aircraft(f[0]));
                    e.title = known ? e.family : null;
                }
                entries.AddRange(f);
            }
        }

        /// <summary>
        /// For Theater Command, which finds this by name: an aircraft's family, an empty text, and its place in the family (the
        /// lowest one leads). Null for an aircraft by itself. The same three that ModpackBalance.HangarInfo.FamilyOf gives.
        /// </summary>
        public static string[] FamilyFor(AircraftDefinition def)
        {
            FamilyPlace recorded = ModCompat.ModpackBalance.FamilyOf(def.jsonKey);
            string family = AircraftFamilies.Of(def.code, def.unitName, OwnFamilies(), recorded.name);
            if (family == null) return null;
            int place = family == recorded.name ? recorded.place : string.Equals(def.code, family, StringComparison.OrdinalIgnoreCase) ? 0 : 1;
            return new[] { family, "", place.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        }

        private static void ReadOwnGroups()
        {
            string own = Plugin.Cfg.AircraftGroups.Value;
            if (ownGroups != null && own == ownGroupsText) return;
            ownGroupsText = own;
            var bad = new List<string>();
            ownGroups = AircraftGroups.Parse(own, bad);
            groupOf.Clear();
            foreach (string b in bad) Plugin.Log.LogWarning($"Aircraft Groups: can't read \"{b}\"; write it as \"KR-44 = Attack\".");
        }
    }
}
