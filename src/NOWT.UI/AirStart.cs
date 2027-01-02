using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The test range's start in the air. The game has no such spawn point: every aircraft you choose comes out of a
    /// hangar. So the pick opens the hangar of one of your bases, where you choose and arm the aircraft as always, and
    /// only the last step differs: it appears flying over the middle of the range (<see cref="RangePlan"/>).
    /// </summary>
    internal static class AirStart
    {
        private static bool picked;

        /// <summary>The next aircraft starts in the air. Only on the test range.</summary>
        public static bool On => picked && TestRange.Active;

        public static readonly string Name = $"Air start, {RangePlan.AirStartHeight:N0} m";

        private static (float x, float z, float heading) Place => RangePlan.AirStart(MissionManager.CurrentMission?.Name);

        public static GlobalPosition At => new GlobalPosition(Place.x, 0f, Place.z);

        public static void Pick() => picked = true;
        public static void Clear() => picked = false;

        /// <summary>The base whose hangars open for it: the one on land with the most aircraft. A carrier you called may go down meanwhile.</summary>
        public static Airbase Hangars(IEnumerable<Airbase> bases) =>
            bases.OrderBy(a => a.TryGetAttachedUnit(out _)).ThenByDescending(a => a.GetAvailableAircraft().Count).FirstOrDefault();

        /// <summary>What Hangar.TrySpawnAircraft does for a player, without the hangar.</summary>
        internal static void Launch(Airbase from, Player player, AircraftDefinition d, LiveryKey livery, Loadout loadout,
            Dictionary<VehicleDefinition, FactionHQ.RuntimeSupply> cargo, float fuel)
        {
            bool helicopter = TestRange.LikeHelicopter(d);
            GlobalPosition at = At;
            at.y = RangePlan.EntryHeight(RangePlan.AirStartHeight, TestRange.GroundAt(at), helicopter);
            Quaternion facing = Quaternion.Euler(0f, Place.heading, 0f);
            float speed = RangePlan.EntrySpeed(d.aircraftParameters.maxSpeed);
            NetworkSceneSingleton<Spawner>.i.SpawnAircraft(player, d.unitPrefab, loadout, fuel, livery, at, facing,
                facing * Vector3.forward * speed, null, from.CurrentHQ, null, 1f, 0.5f);
            player.FlyOwnedAirframe(d);
            if (cargo != null && cargo.Count > 0) from.CurrentHQ.WithdrawReservedVehicles(cargo);
            Plugin.Log.LogInfo($"Test range: air start, {d.unitName} at {at.y:F0} m and {speed:F0} m/s.");
        }
    }

    [HarmonyPatch(typeof(Airbase), nameof(Airbase.TrySpawnAircraft))]
    internal static class AirStartPatch
    {
        private static bool Prefix(Airbase __instance, Player player, AircraftDefinition definition, LiveryKey livery, Loadout loadout,
            Dictionary<VehicleDefinition, FactionHQ.RuntimeSupply> cargoSupply, float fuelLevel, ref Airbase.TrySpawnResult __result)
        {
            if (player == null || !player.IsLocalPlayer || !AirStart.On || !__instance.CanSpawnAircraft(definition)) return true;
            AirStart.Launch(__instance, player, definition, livery, loadout, cargoSupply, fuelLevel);
            __result = new Airbase.TrySpawnResult(true, null, false);
            return false;
        }
    }

    /// <summary>Clicking a base's icon on the map picks that base instead.</summary>
    [HarmonyPatch(typeof(AirbaseMapIcon), nameof(AirbaseMapIcon.ClickIcon))]
    internal static class AirStartIconPatch
    {
        private static void Prefix() => AirStart.Clear();
    }
}
