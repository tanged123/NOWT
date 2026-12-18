using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Lock rules:
    ///  - AGM / bomb selected: air targets can't be locked at all;
    ///  - "One Lock At A Time" (off by default; then selecting several targets is the game's own): the newest lock
    ///    wins, and holding the multi-lock key (Left Ctrl) while locking adds to the locks instead. A later lock
    ///    without the key drops them all again for the new one.
    /// The game adds new targets at index 0 of WeaponManager's target list, which is the same
    /// List object CombatHUD uses, and every change ends in WeaponManager.TargetListChanged().
    /// </summary>
    internal static class LockRules
    {
        public enum WeaponKind { Other, AirToAir, Surface }

        /// <summary>True while the locks were built with the multi-lock key; cleared by a plain lock.</summary>
        private static bool multi;

        /// <summary>Targets in the list after the last check, to tell a new lock from other changes.</summary>
        private static readonly HashSet<Unit> lastSeen = new HashSet<Unit>();

        private static bool MultiKeyHeld => Input.GetKey(Plugin.Cfg.MultiLockKey.Value);

        /// <summary>True when several locks are allowed right now: always, unless "One Lock At A Time" is on.</summary>
        private static bool MultiAllowed => !Plugin.Cfg.OneLock.Value || multi;

        public static WeaponKind Classify(WeaponInfo w)
        {
            if (w == null) return WeaponKind.Other;
            if (w.bomb || w.glideBomb) return WeaponKind.Surface;
            if (w.gun) return WeaponKind.AirToAir; // guns: one air lock, like AAMs
            if (!w.missile) return WeaponKind.Other;
            return w.effectiveness.antiAir > w.effectiveness.antiSurface ? WeaponKind.AirToAir : WeaponKind.Surface;
        }

        /// <summary>One-line summary for the HUD, e.g. "LOCK 1/1 AIR - AAM/GUN".</summary>
        public static string HudLine(Aircraft ac, out bool warn)
        {
            warn = false;
            if (!Plugin.Cfg.LockRules.Value || ac?.weaponManager == null) return "";
            WeaponKind kind = Classify(ac.weaponManager.currentWeaponStation?.WeaponInfo);
            int n = ac.weaponManager.GetTargetList().Count;
            warn = n > 0;
            string count = !Plugin.Cfg.OneLock.Value ? $"LOCK {n}" : multi && n > 1 ? $"LOCK {n} MULTI" : $"LOCK {n}/1";
            if (kind == WeaponKind.AirToAir) return $"{count} - AAM/GUN";
            if (kind == WeaponKind.Surface) return $"{count} - GROUND ONLY";
            return count;
        }

        /// <summary>
        /// Trim the local player's target list. Returns true if anything was removed.
        /// newLock: called because the list changed (a lock may have been added), not on a weapon switch.
        /// </summary>
        public static bool Enforce(WeaponManager wm, bool newLock)
        {
            if (!Plugin.Cfg.LockRules.Value || !Plugin.AllowedHere()) return false;
            // The lock overhaul narrowing the list for one launch, or putting the selection back: not a new lock.
            if (Bridge.TemporaryTargetChange) return false;
            if (!GameManager.GetLocalAircraft(out Aircraft local) || local.weaponManager != wm) return false;

            WeaponKind kind = Classify(wm.currentWeaponStation?.WeaponInfo);

            var list = wm.GetTargetList();
            if (newLock)
            {
                bool added = false;
                foreach (Unit u in list)
                    if (u != null && !lastSeen.Contains(u)) { added = true; break; }
                if (MultiKeyHeld) multi = true;   // locking with the key held adds to the locks
                else if (added) multi = false;    // a plain lock replaces them all
            }

            bool kept = false, changed = false;
            for (int i = 0; i < list.Count; i++)
            {
                Unit u = list[i];
                bool allowed = !(kind == WeaponKind.Surface && IsAirTarget(u));
                if (allowed && (!kept || MultiAllowed))
                {
                    kept = true; // newest allowed lock (lowest index) stays; with several allowed, all of them
                    continue;
                }
                list.RemoveAt(i--);
                ClearMarker(u);
                changed = true;
            }
            lastSeen.Clear();
            foreach (Unit u in list) if (u != null) lastSeen.Add(u);
            if (list.Count <= 1) multi = false;
            return changed;
        }

        /// <summary>Anything flying: aircraft (incl. helicopters/drones) and missiles in flight.</summary>
        internal static bool IsAirTarget(Unit u) => u is Aircraft || u is Missile;

        private static void ClearMarker(Unit u)
        {
            var hud = SceneSingleton<CombatHUD>.i;
            if (hud != null && hud.TryGetMarker(u, out HUDUnitMarker marker) && marker != null) marker.DeselectMarker();
            SceneSingleton<DynamicMap>.i?.DeselectIcon(u);
        }
    }

    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.TargetListChanged))]
    internal static class TargetListChangedPatch
    {
        private static void Prefix(WeaponManager __instance) => LockRules.Enforce(__instance, newLock: true);
    }

    /// <summary>Switching weapons re-applies the rules (e.g. AAM -> bombs drops air locks).</summary>
    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SetActiveStation))]
    internal static class SetActiveStationPatch
    {
        private static void Postfix(WeaponManager __instance)
        {
            if (LockRules.Enforce(__instance, newLock: false)) __instance.TargetListChanged();
        }
    }
}
