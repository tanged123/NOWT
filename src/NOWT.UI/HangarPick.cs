using System;
using System.Collections.Generic;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// Picking an aircraft in the hangar. The game takes the old aircraft away before it puts the new one there. If that
    /// fails the camera has nothing left to look at and leaves the hangar, with the game's own menu still open.
    /// </summary>
    internal static partial class HangarScreen
    {
        private static void PickCraft(ListEntry e)
        {
            AircraftDefinition picked = ((Craft)e).def, before = menu.GetSelectedType();
            try { SelectType(picked); }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Hangar: {picked.unitName} can't be shown, back to {(before != null ? before.unitName : "none")}: {ex}");
                if (before == null || before == picked || !menu.CanFlyAircraft(before)) return;
                menu.SetSelectedType(before); // the game's list still counts it as shown, so ask for it directly
                SelectType(before);
            }
        }

        private static void SelectType(AircraftDefinition def) => F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu")?.SetSelectedType(def);
    }

    /// <summary>
    /// Keeps the game's rule that only an aircraft in the menu's own list can be flown. The F-4E Phantom's mod says yes
    /// for its jet at every airbase with a runway, also where the mission forbids it ("Modpack Low and Slow"). The menu
    /// then looked for it in a list without it. Runs after every mod's change.
    /// </summary>
    [HarmonyPatch(typeof(AircraftSelectionMenu), nameof(AircraftSelectionMenu.CanFlyAircraft))]
    internal static class HangarListedOnlyPatch
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(AircraftDefinition definition, List<AircraftDefinition> ___aircraftSelection, ref bool __result)
        {
            if (__result && !___aircraftSelection.Contains(definition)) __result = false;
        }
    }
}
