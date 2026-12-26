using System.Collections.Generic;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// The Submarine Pack makes its boats as aircraft, so the game's encyclopedia files them there, on a runway. These
    /// patches move them to its ships, on the water. They work on the game's browser, so NOWT's pages and its plain
    /// fallback page all get the same lists.
    /// </summary>
    [HarmonyPatch(typeof(EncyclopediaBrowser))]
    internal static class EncyclopediaSubmarines
    {
        // the first unit already stands there, and it is the cheapest, never a boat: its place in the list stays
        [HarmonyPostfix, HarmonyPatch(nameof(EncyclopediaBrowser.SelectAircraft))]
        private static void LeaveOut(List<UnitDefinition> ___browseList) => ___browseList.RemoveAll(SubHunt.IsBoat);

        [HarmonyPostfix, HarmonyPatch(nameof(EncyclopediaBrowser.SelectShips))]
        private static void AddToShips(List<UnitDefinition> ___browseList)
        {
            foreach (AircraftDefinition d in Encyclopedia.i.aircraft)
                if (SubHunt.IsBoat(d)) ___browseList.Add(d);
        }

        /// <summary>The game spawns by the open category; a boat among the ships has to be spawned as the aircraft it is.</summary>
        [HarmonyPrefix, HarmonyPatch("SpawnUnit")]
        private static void AsAircraft(EncyclopediaBrowser __instance, UnitDefinition definition, out bool __state)
        {
            __state = __instance.mode == EncyclopediaBrowser.EncyclopediaMode.Ship && SubHunt.IsBoat(definition);
            if (__state) __instance.mode = EncyclopediaBrowser.EncyclopediaMode.Aircraft;
        }

        /// <summary>A finalizer, so that the category is right again even when the spawn failed.</summary>
        [HarmonyFinalizer, HarmonyPatch("SpawnUnit")]
        private static void BackToShips(EncyclopediaBrowser __instance, bool __state)
        {
            if (!__state) return;
            __instance.mode = EncyclopediaBrowser.EncyclopediaMode.Ship;
            if (__instance.GetSpawnedUnit() is Aircraft boat && boat != null) SubHunt.ShowAfloat(boat);
        }
    }
}
