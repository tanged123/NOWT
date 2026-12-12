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
        /// <summary>One AI plane answering a lock: when its flare burst starts and ends.</summary>
        private sealed class Burst
        {
            public Aircraft Plane;
            public byte FlareIndex;
            public float StartAt, EndAt;
        }

        // One per plane answering, so several locks started together (multi-target) each get their own answer.
        private static readonly System.Collections.Generic.List<Burst> bursts = new System.Collections.Generic.List<Burst>();

        /// <summary>A lock has just begun on this unit.</summary>
        public static void OnLockStart(Unit u)
        {
            if (!(u is Aircraft a) || a.disabled || a.Player != null || !a.IsServer) return; // AI planes we host only
            foreach (Burst b in bursts) if (b.Plane == a) return; // already answering
            if (Random.value >= Plugin.Cfg.AiFlareChance.Value) return; // decided not to
            int idx = FlareIndex(a);
            if (idx < 0) return; // no flares on board (or none left)

            float start = Time.time + Random.Range(0.15f, 0.4f); // reaction time
            bursts.Add(new Burst { Plane = a, FlareIndex = (byte)idx, StartAt = start, EndAt = start + Random.Range(0.5f, 1f) });
        }

        public static void Tick()
        {
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                Burst b = bursts[i];
                if (b.Plane == null || b.Plane.disabled) { bursts.RemoveAt(i); continue; }
                if (Time.time < b.StartAt) continue;
                if (Time.time < b.EndAt)
                {
                    // Held on for the burst (the AI's own evade logic may switch it off).
                    if (!b.Plane.countermeasureTrigger || b.Plane.countermeasureManager.activeIndex != b.FlareIndex)
                        b.Plane.Countermeasures(true, b.FlareIndex);
                    continue;
                }
                if (b.Plane.countermeasureTrigger) b.Plane.Countermeasures(false, b.FlareIndex);
                bursts.RemoveAt(i);
            }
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
