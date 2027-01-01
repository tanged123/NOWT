using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Hangs real weapons on the encyclopedia's aircraft: what each hardpoint set may carry, what it carries now, and the
    /// figures that come of it. The game does the mounting (WeaponManager.SpawnWeapons), the way the hangar's preview has it.
    /// There is no base, faction or player here, so nothing is short of stock; the limits on what fits where still hold.
    /// </summary>
    internal sealed class AircraftFitting
    {
        public readonly HardpointSet[] sets;
        public readonly List<WeaponMount>[] options;
        private readonly Aircraft aircraft;
        private readonly WeaponManager manager;
        private WeaponMount[] fitted;
        private bool baysOpen;

        /// <summary>0 to 1: what the thrust or power to weight is figured with. The aircraft here stands with dry tanks.</summary>
        public float fuel;

        /// <summary>Null when the aircraft has nothing to fit.</summary>
        public static AircraftFitting For(Aircraft aircraft)
        {
            WeaponManager m = aircraft != null ? aircraft.weaponManager : null;
            return m != null && m.hardpointSets != null && m.hardpointSets.Length > 0 ? new AircraftFitting(aircraft, m) : null;
        }

        private AircraftFitting(Aircraft aircraft, WeaponManager manager)
        {
            this.aircraft = aircraft;
            this.manager = manager;
            sets = manager.hardpointSets;
            options = Array.ConvertAll(sets, WeaponsFor);
            fitted = new WeaponMount[sets.Length];
            fuel = aircraft.definition.aircraftParameters.DefaultFuelLevel;
        }

        /// <summary>What a hardpoint set may carry, by name as in the hangar.</summary>
        public static List<WeaponMount> WeaponsFor(HardpointSet set)
        {
            var list = new List<WeaponMount>();
            WeaponChecker.GetAvailableWeaponsNonAlloc(null, set, null, null, false, list);
            list.Sort((a, b) => string.Compare(a.mountName, b.mountName, StringComparison.CurrentCulture));
            return list;
        }

        /// <summary>What a row of stations is called: a pair by the game's name for both, or by what its two names share.</summary>
        public static string StationName(HardpointSet[] sets, PylonRow row)
        {
            string a = sets[row.first].name ?? "";
            if (!row.Pair) return a;
            string both = sets[row.second].SymmetryName;
            if (string.IsNullOrEmpty(both)) both = sets[row.first].SymmetryName;
            if (!string.IsNullOrEmpty(both)) return both;
            string shared = NOWT.HangarText.SharedEnding(a, sets[row.second].name);
            return (shared.Length > 0 ? shared : a) + " ×2";
        }

        public WeaponMount this[int set] => fitted[set];
        public WeaponMount[] Fitted => (WeaponMount[])fitted.Clone();

        /// <summary>The loadout the game would give this aircraft first.</summary>
        public static WeaponMount[] Default(Aircraft aircraft)
        {
            Loadout d = aircraft.definition.aircraftParameters.DefaultPlayerLoadout;
            return d == null ? Array.Empty<WeaponMount>() : d.mounts.ConvertAll(m => m.WeaponMount).ToArray();
        }

        /// <summary>
        /// The parts of a loadout without which the aircraft looks unfinished: the radome of an AWACS, the turret of the
        /// YAL-1 or of a helicopter's gun. Null when it has none.
        /// </summary>
        public static WeaponMount[] OwnParts(Aircraft aircraft, WeaponMount[] loadout)
        {
            HardpointSet[] sets = aircraft.weaponManager != null ? aircraft.weaponManager.hardpointSets : null;
            if (sets == null) return null;
            WeaponMount[] parts = FittingRules.OwnParts(loadout, sets.Length, m => m.radar || m.turret || (m.info != null && m.info.energy), i => WeaponsFor(sets[i]).Count);
            return Array.Exists(parts, m => m != null) ? parts : null;
        }

        /// <summary>
        /// Fits a whole loadout, one weapon per set, null for none. A set drops a weapon it may not carry, or that a weapon
        /// on another set rules out. False, with the weapons as they were, when the game can't mount it.
        /// </summary>
        public bool Fit(WeaponMount[] want, int first = -1)
        {
            WeaponMount[] before = fitted, now = FittingRules.Settle(want, sets.Length, (i, w) => options[i].Contains(w), i => sets[i].precludingHardpointSets, first);
            if (Mount(now)) return true;
            if (!Mount(before)) Clear();
            return false;
        }

        /// <summary>Fits one weapon on some sets; sets it rules out are emptied.</summary>
        public bool Fit(PylonRow row, WeaponMount weapon)
        {
            WeaponMount[] want = Fitted;
            want[row.first] = weapon;
            if (row.Pair) want[row.second] = weapon;
            return Fit(want, row.first);
        }

        /// <summary>The set whose weapon keeps this one from carrying any, or -1.</summary>
        public int BlockedBy(int set) => FittingRules.BlockedBy(set, fitted, i => sets[i].precludingHardpointSets);

        private bool Mount(WeaponMount[] weapons)
        {
            fitted = weapons;
            try
            {
                var loadout = new Loadout();
                foreach (WeaponMount w in weapons) loadout.mounts.Add(Loadout.Mount.FromWeaponMountSafe(w));
                aircraft.Networkloadout = loadout;
                manager.SpawnWeapons();
                OpenBays(baysOpen);
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Encyclopedia: mounting weapons on {aircraft.definition.name}: {e}");
                return false;
            }
        }

        /// <summary>Takes everything off. Always before the aircraft goes: a radar pod is a body of its own to the game.</summary>
        public void Clear()
        {
            fitted = new WeaponMount[sets.Length];
            if (aircraft == null || manager == null) return; // gone with the scene
            try { manager.RemoveWeapons(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Encyclopedia: taking weapons off: {e.Message}"); }
        }

        public void OpenBays(bool open)
        {
            if (!open && !baysOpen) return;
            baysOpen = open;
            foreach (HardpointSet set in sets)
                foreach (Hardpoint h in set.hardpoints)
                    if (h?.bayDoors != null) h.SetBayDoorsInstant(open);
        }

        // ---------- figures ----------

        public string Value => UnitConverter.ValueReading(manager.GetCurrentValue(includeCargo: true));
        public string Load => UnitConverter.WeightReading(manager.GetCurrentMass());
        public string Rcs => aircraft.RCS.ToString("0.0###");

        /// <summary>Thrust to weight, or power to weight for a propeller or rotor, with the tanks at <see cref="fuel"/>.</summary>
        public string Push(out bool power)
        {
            float mass = 0f, tanks = 0f, thrust = 0f;
            foreach (UnitPart part in aircraft.GetAllParts()) mass += part.mass;
            foreach (FuelTank tank in aircraft.GetFuelTanks()) tanks += tank.GetCapacity();
            mass += tanks * fuel - aircraft.GetFuelQuantity();
            power = aircraft.GetMaxPower(out float kw) && kw > 0f;
            if (mass <= 0f) return "-";
            if (power) return UnitConverter.PowerToWeightReading(kw * 0.001f / mass);
            return aircraft.GetMaxThrust(out thrust) && thrust > 0f ? (thrust / (mass * 9.81f)).ToString("0.00") : "-";
        }
    }

    /// <summary>
    /// The game ends its weapon mounting by telling the combat HUD, which the encyclopedia doesn't have, so there it would
    /// stop with an error halfway. This does the same work without the HUD, only there.
    /// </summary>
    [HarmonyPatch(typeof(WeaponManager), "OrganizeWeaponStations")]
    internal static class EncyclopediaWeaponsPatch
    {
        private static bool Prefix(WeaponManager __instance, Aircraft ___aircraft, LiveryData ___liveryData)
        {
            if (GameManager.gameState != GameState.Encyclopedia || SceneSingleton<CombatHUD>.i != null) return true;
            __instance.UpdateColorables(___liveryData);
            List<WeaponStation> stations = ___aircraft.weaponStations;
            for (int i = stations.Count - 1; i >= 0; i--)
            {
                stations[i].TypeLookup = new Dictionary<UnitDefinition, OpportunityThreat>();
                stations[i].Number = (byte)i;
                stations[i].SortWeapons(___aircraft);
                stations[i].AccountAmmo();
            }
            __instance.currentWeaponStation = stations.Count > 0 ? stations[0] : null;
            return false;
        }
    }
}
