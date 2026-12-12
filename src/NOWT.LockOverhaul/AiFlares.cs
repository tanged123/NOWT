using System.Collections;
using HarmonyLib;
using UnityEngine;

namespace NOWT.LockOverhaul
{
    /// <summary>
    /// The game's AI only flares once a missile is in the air (its evade mode), so it never knows it is being
    /// locked. This gives it a say: the moment a lock begins on an AI plane, it decides once ("AI Flare Chance",
    /// 50/50 by default) whether to answer it. If so, after a short reaction it fires a flare burst, which the
    /// seeker sees like any other flares. Only the server can order an AI's countermeasures, so this works in
    /// single player and when hosting; in someone else's game nothing happens.
    /// </summary>
    internal static class AiFlares
    {
        private static Aircraft victim;
        private static byte flareIndex;
        private static float startAt, endAt;

        /// <summary>A lock has just begun on this unit.</summary>
        public static void OnLockStart(Unit u)
        {
            if (!(u is Aircraft a) || a.disabled || a.Player != null || !a.IsServer) return; // AI planes we host only
            if (a == victim) return; // already answering
            if (Random.value >= Plugin.Cfg.AiFlareChance.Value) return; // decided not to
            int idx = FlareIndex(a);
            if (idx < 0) return; // no flares on board (or none left)

            StopBurst();
            victim = a;
            flareIndex = (byte)idx;
            startAt = Time.time + Random.Range(0.15f, 0.4f); // reaction time
            endAt = startAt + Random.Range(0.5f, 1f);
        }

        public static void Tick()
        {
            if (victim == null) return;
            if (victim.disabled) { victim = null; return; }
            if (Time.time < startAt) return;
            if (Time.time < endAt)
            {
                // Held on for the burst (the AI's own evade logic may switch it off).
                if (!victim.countermeasureTrigger || victim.countermeasureManager.activeIndex != flareIndex)
                    victim.Countermeasures(true, flareIndex);
                return;
            }
            StopBurst();
        }

        private static void StopBurst()
        {
            if (victim != null && !victim.disabled && victim.countermeasureTrigger) victim.Countermeasures(false, flareIndex);
            victim = null;
        }

        /// <summary>Index of the plane's countermeasure station that answers IR missiles and has ammo, or -1.</summary>
        private static int FlareIndex(Aircraft a)
        {
            if (a.countermeasureManager == null) return -1;
            var stations = Traverse.Create(a.countermeasureManager).Field("countermeasureStations").GetValue() as IList;
            if (stations == null) return -1;
            for (int i = 0; i < stations.Count && i < 255; i++)
            {
                var t = Traverse.Create(stations[i]);
                var threats = t.Field("threatTypes").GetValue() as System.Collections.Generic.List<string>;
                int ammo = t.Field("ammo").GetValue<int>();
                if (threats != null && threats.Contains("IR") && ammo > 0) return i;
            }
            return -1;
        }
    }
}
