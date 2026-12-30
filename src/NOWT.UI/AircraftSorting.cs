using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Which of the hangar's groups an aircraft is in, by <see cref="AircraftGroups"/> and the player's own Aircraft
    /// Groups setting. The hangar list and the test range's opponents share it. Also which family of variants it belongs
    /// to, by <see cref="AircraftFamilies"/> and the Aircraft Families setting.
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

        /// <summary>The aircraft's family ("F-16"), or null when it has none.</summary>
        public static string FamilyOf(AircraftDefinition def)
        {
            string own = Plugin.Cfg.AircraftFamilies.Value;
            if (ownFamilies == null || own != ownFamiliesText)
            {
                ownFamiliesText = own;
                var bad = new List<string>();
                ownFamilies = AircraftFamilies.Parse(own, bad);
                foreach (string b in bad) Plugin.Log.LogWarning($"Aircraft Families: can't read \"{b}\"; write it as \"Su-35 = Su-33\" or \"F-16XL = none\".");
            }
            return AircraftFamilies.Of(def.code, def.unitName, ownFamilies);
        }

        /// <summary>What an aircraft goes by in a list: its code, or its name where it has none.</summary>
        public static string CodeOf(AircraftDefinition def) => string.IsNullOrEmpty(def.code) ? def.unitName ?? "" : def.code;

        /// <summary>What follows it: the rest of its name, and how many versions its row stands for.</summary>
        public static string Nickname(AircraftDefinition def, int versions)
        {
            string rest = string.IsNullOrEmpty(def.code) ? "" : AircraftFamilies.WithoutCode(def.code, def.unitName);
            string count = versions > 1 ? versions + " versions" : "";
            return rest.Length > 0 && count.Length > 0 ? $"{rest}, {count}" : rest + count;
        }

        /// <summary>The headings of an aircraft list, in the groups' order.</summary>
        public static readonly string[] GroupNames = Enumerable.Range(0, AircraftGroups.Count).Select(g => ((AircraftGroup)g).ToString()).ToArray();

        /// <summary>
        /// Gives a list's entries their family and group, and puts each family's original first. A family stands where its
        /// original does; the others keep the order they came in, by price as the game sorts them.
        /// </summary>
        public static void SetFamilies<T>(List<T> entries, Func<T, AircraftDefinition> aircraft) where T : ListEntry
        {
            var families = new List<List<T>>();
            var named = new Dictionary<string, List<T>>();
            foreach (T e in entries)
            {
                string name = FamilyOf(aircraft(e));
                if (name == null || !named.TryGetValue(name, out List<T> f))
                {
                    families.Add(f = new List<T>());
                    if (name != null) named[name] = f;
                }
                e.family = name;
                f.Add(e);
            }
            entries.Clear();
            foreach (List<T> f in families)
            {
                int at = f[0].family != null ? AircraftFamilies.Lead(f[0].family, f.ConvertAll(e => aircraft(e).code)) : 0;
                T lead = f[at];
                f.RemoveAt(at);
                f.Insert(0, lead);
                foreach (T e in f) e.group = (int)GroupOf(aircraft(lead));
                entries.AddRange(f);
            }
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
