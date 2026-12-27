using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Radar lock warning: which enemy aircraft have a radar missile (ARH / SARH) aimed at you right now.
    /// Every aircraft's weapon targets reach every client (the game syncs them with RpcSetStationTargets), so
    /// a station holding a radar missile with you as its target, in that missile's range and with a clear line
    /// of sight, counts as a lock. NOWT-UI's missile radar shows these as pulsing strobes toward the enemy.
    /// Missiles already in the air keep the game's own warning.
    /// </summary>
    internal static class LockWarning
    {
        private static readonly Dictionary<WeaponInfo, bool> radarMissiles = new Dictionary<WeaponInfo, bool>();
        private static readonly List<Unit> locks = new List<Unit>();
        private static readonly IList<Unit> none = Array.Empty<Unit>();
        private static float nextScan;
        private static Aircraft scannedFor;

        public static IList<Unit> Get(Aircraft me)
        {
            if (me == null || !Plugin.Cfg.RadarLockWarning.Value || !Plugin.AllowedHere()) return none;
            if (ModCompat.CnoEvil.Active) return none; // its warnings come from what your sensors actually find
            if (me != scannedFor || Time.time >= nextScan) Scan(me);
            return locks;
        }

        private static void Scan(Aircraft me)
        {
            scannedFor = me;
            nextScan = Time.time + 0.25f;
            locks.Clear();
            if (me.NetworkHQ == null) return;
            Vector3 myPos = me.transform.position;
            foreach (Aircraft a in UnitRegistry.allAircraft)
            {
                if (a == null || a == me || a.disabled || a.NetworkHQ == null || a.NetworkHQ == me.NetworkHQ) continue;
                foreach (WeaponStation ws in a.weaponStations)
                {
                    if (ws == null || ws.WeaponInfo == null || !IsRadarMissile(ws.WeaponInfo)) continue;
                    if (ws.GetStationTarget() != me) continue;
                    Vector3 from = a.transform.position;
                    float range = ws.WeaponInfo.targetRequirements.maxRange;
                    if (range > 0f && (myPos - from).sqrMagnitude > range * range * 1.44f) continue; // well out of its range
                    if (Physics.Linecast(from, myPos, PhysicsLayers.StaticsMask)) continue;           // terrain between us
                    locks.Add(a);
                    break;
                }
            }
        }

        private static bool IsRadarMissile(WeaponInfo info)
        {
            if (radarMissiles.TryGetValue(info, out bool radar)) return radar;
            MissileSeeker seeker = info.weaponPrefab != null ? info.weaponPrefab.GetComponentInChildren<MissileSeeker>(true) : null;
            return radarMissiles[info] = seeker is ARHSeeker || seeker is SARHSeeker;
        }
    }
}
