using System.Collections.Generic;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Which of the hangar's groups an aircraft is in, by <see cref="AircraftGroups"/> and the player's own Aircraft
    /// Groups setting. The hangar list and the test range's opponents share it.
    /// </summary>
    internal static class AircraftSorting
    {
        private static readonly Dictionary<AircraftDefinition, AircraftGroup> groupOf = new Dictionary<AircraftDefinition, AircraftGroup>();
        private static Dictionary<string, AircraftGroup> ownGroups;
        private static string ownGroupsText;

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
            return groupOf[def] = AircraftGroups.Of(def.code, def.unitName, t, ownGroups);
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
