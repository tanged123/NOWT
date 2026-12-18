using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// Ace Combat Reloads (plugin AceCombatReloads) reloads weapons and countermeasures in flight from a reserve.
    /// It shows the reserve ("+24") and the reload progress by writing into the game's own weapon and
    /// countermeasure readouts, which NOWT's HUD hides and replaces, so under NOWT they were never seen. NOWT
    /// reads the same numbers here and its weapons line shows them itself.
    ///
    /// Read by reflection only (ReloadState.ForLocalHud → AircraftState.Stations / Countermeasures →
    /// StationTracker.Reserve / NextProgress), so NOWT needs nothing from it to build or run; a renamed member
    /// turns the integration off with one warning.
    /// </summary>
    internal static class AceCombatReloadsCompat
    {
        public const string Guid = "AceCombatReloads";

        /// <summary>No reload under way (see Station's progress).</summary>
        public const float NoReload = -1f;

        private static readonly ModCompat.Plugin plugin = new ModCompat.Plugin(Guid, "Ace Combat Reloads", "AceCombatReloads", "Ace Combat Reloads", () =>
            "NOWT's weapons line shows its reserves and reloads.");

        private static bool looked, installed, broken;
        private static MethodInfo forLocalHud;
        private static FieldInfo stationsField, cmField;
        private static PropertyInfo reserveProp;
        private static MethodInfo nextProgress;

        private static int stateFrame = -1;
        private static object state;
        private static Aircraft stateAircraft;

        /// <summary>Ace Combat Reloads is loaded and the integration is on.</summary>
        public static bool Enabled
        {
            get
            {
                if (!NowtCore.Cfg.AceCombatReloadsIntegration.Value) return false;
                if (!looked) Look();
                return installed && !broken;
            }
        }

        /// <summary>
        /// Reserve rounds and reload progress (0..1, or NoReload) for one of the local aircraft's weapon
        /// stations. False if the station has no reserve tracked (not reloadable, or the mod is off).
        /// </summary>
        public static bool Station(Aircraft ac, WeaponStation station, out int reserve, out float progress)
        {
            reserve = 0;
            progress = NoReload;
            if (ac == null || station == null || !Enabled) return false;
            try
            {
                object s = LocalState(ac);
                if (s == null) return false;
                int index = ac.weaponStations.IndexOf(station);
                if (index < 0 || !(stationsField.GetValue(s) is IDictionary stations) || !stations.Contains(index)) return false;
                object tracker = stations[index];
                if (tracker == null) return false;
                reserve = (int)reserveProp.GetValue(tracker);
                if (!station.Reloading) progress = Progress(tracker); // the game's own reload shows as its own
                return true;
            }
            catch (Exception e) { Fail("reading a weapon reserve", e); return false; }
        }

        /// <summary>
        /// Reserve and reload progress for the local aircraft's countermeasure with this display name
        /// (flares, chaff), summed over its ejectors. False if none is tracked.
        /// </summary>
        public static bool Countermeasure(Aircraft ac, string displayName, out int reserve, out float progress)
        {
            reserve = 0;
            progress = NoReload;
            if (ac == null || string.IsNullOrEmpty(displayName) || !Enabled) return false;
            try
            {
                object s = LocalState(ac);
                if (s == null || !(cmField.GetValue(s) is IDictionary cms)) return false;
                bool any = false;
                foreach (DictionaryEntry kv in cms)
                {
                    if (kv.Key == null || kv.Value == null) continue;
                    string name = (kv.Key as global::Countermeasure)?.displayName;
                    if (!string.Equals(name, displayName, StringComparison.OrdinalIgnoreCase)) continue;
                    any = true;
                    reserve += (int)reserveProp.GetValue(kv.Value);
                    progress = Math.Max(progress, Progress(kv.Value));
                }
                return any;
            }
            catch (Exception e) { Fail("reading a countermeasure reserve", e); return false; }
        }

        private static float Progress(object tracker)
        {
            var args = new object[] { (double)Time.timeSinceLevelLoad, 0.0 }; // the clock Ace Combat Reloads keeps
            float p = (float)nextProgress.Invoke(tracker, args);
            return p < 0f ? NoReload : Mathf.Clamp01(p);
        }

        /// <summary>The mod's state for the local aircraft, looked up once per frame.</summary>
        private static object LocalState(Aircraft ac)
        {
            int f = Time.frameCount;
            if (f != stateFrame)
            {
                stateFrame = f;
                var args = new object[] { null };
                state = forLocalHud.Invoke(null, args);
                stateAircraft = args[0] as Aircraft;
            }
            return stateAircraft == ac ? state : null;
        }

        private static void Look()
        {
            looked = true;
            var info = plugin.Info;
            installed = info != null;
            if (!installed) return;

            Type reloadState = AccessTools.TypeByName("AceCombatReloads.Game.ReloadState");
            Type aircraftState = AccessTools.TypeByName("AceCombatReloads.Game.AircraftState");
            Type tracker = AccessTools.TypeByName("AceCombatReloads.Core.StationTracker");
            forLocalHud = reloadState != null ? AccessTools.Method(reloadState, "ForLocalHud") : null;
            stationsField = aircraftState != null ? AccessTools.Field(aircraftState, "Stations") : null;
            cmField = aircraftState != null ? AccessTools.Field(aircraftState, "Countermeasures") : null;
            reserveProp = tracker != null ? AccessTools.Property(tracker, "Reserve") : null;
            nextProgress = tracker != null ? AccessTools.Method(tracker, "NextProgress") : null;

            if (forLocalHud == null || stationsField == null || cmField == null || reserveProp == null || nextProgress == null)
            {
                broken = true;
                NowtCore.Log.LogWarning($"Ace Combat Reloads {info.Metadata?.Version} found, but its reload state can't be read (renamed in an update?): " +
                    "NOWT's weapons line won't show reserves.");
            }
        }

        private static void Fail(string what, Exception e)
        {
            if (broken) return;
            broken = true;
            NowtCore.Log.LogWarning($"Ace Combat Reloads integration off for this session: failed {what}: {e.Message}");
        }
    }
}
