using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>The last unit your shots hit, for the impact camera's HIT badge and the kill feed's crits.</summary>
    internal static class HitNotes
    {
        // Set by DisplayHitPatch.
        internal static Unit LastHitUnit;
        internal static float LastHitTime = -10f;
        internal static int HitCount;
    }

    /// <summary>Note hits on units (the game only draws hit markers in the cockpit).</summary>
    [HarmonyPatch]
    internal static class DisplayHitPatch
    {
        // 0.35: with the 3D HUD on the game reports hits to PhysicalHMDCenter instead of CombatHUD.
        private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CombatHUD), nameof(CombatHUD.DisplayHit));
            yield return AccessTools.Method(typeof(NuclearOption.PhysicalHUD.PhysicalHMDCenter), nameof(NuclearOption.PhysicalHUD.PhysicalHMDCenter.DisplayHit));
        }

        private static void Prefix(Unit hitUnit)
        {
            if (hitUnit == null) return;
            if (hitUnit == HitNotes.LastHitUnit && Time.time - HitNotes.LastHitTime < 1.5f)
                HitNotes.HitCount++;
            else
                HitNotes.HitCount = 1;
            HitNotes.LastHitUnit = hitUnit;
            HitNotes.LastHitTime = Time.time;
            KillFeed.OnHit(hitUnit);
        }
    }

    /// <summary>
    /// How missiles went off. The game reports bullet hits only (CombatHUD.DisplayHit), so a missile hit is read
    /// here: it went off armed, touching or within proximity-fuse reach of its target (for an aircraft, not on the
    /// ground; a ground or naval target sits on the ground, so a ground burst next to it counts). The last few are
    /// kept so several impact cameras can each look up their own missile. Runs where the missile is simulated
    /// (single player, host); elsewhere the impact cameras judge by the target's state.
    /// </summary>
    internal static class MissileDetonations
    {
        private const float ProximityReach = 30f; // metres past the target's own size
        private const int Keep = 16;

        private static readonly AccessTools.FieldRef<Missile, Unit> Target = AccessTools.FieldRefAccess<Missile, Unit>("target");

        private struct Record
        {
            public Missile missile; // compare by reference: it may be destroyed since
            public bool hit;
            public Vector3 position;
        }

        private static readonly Record[] records = new Record[Keep];
        private static int next;

        /// <summary>How this missile went off, if it is one of the last few that did.</summary>
        internal static bool TryGet(Missile missile, out bool hit, out Vector3 position)
        {
            for (int i = 0; i < Keep; i++)
                if (records[i].missile is object && ReferenceEquals(records[i].missile, missile))
                {
                    hit = records[i].hit;
                    position = records[i].position;
                    return true;
                }
            hit = false;
            position = default;
            return false;
        }

        [HarmonyPatch(typeof(Missile), nameof(Missile.Detonate), new[] { typeof(Vector3), typeof(bool), typeof(bool) })]
        private static class DetonatePatch
        {
            private static void Prefix(Missile __instance, bool hitArmor, bool hitTerrain)
            {
                try
                {
                    if (__instance == null || __instance.disabled) return;
                    Unit t = Target(__instance);
                    bool hit = false;
                    if (t != null && __instance.IsArmed() && (!hitTerrain || !(t is Aircraft)))
                    {
                        float d = Vector3.Distance(__instance.transform.position, t.transform.position);
                        hit = hitArmor ? d <= t.maxRadius * 2f + 5f : d <= t.maxRadius + ProximityReach;
                    }
                    records[next] = new Record { missile = __instance, hit = hit, position = __instance.transform.position };
                    next = (next + 1) % Keep;
                }
                catch { /* never break the game's detonation */ }
            }
        }
    }

    /// <summary>Units the game credited to you as kills in the last few seconds (from its kill message).</summary>
    internal static class KillNotes
    {
        private const int Keep = 16;
        private static readonly Unit[] units = new Unit[Keep];
        private static readonly float[] times = new float[Keep];
        private static int next;

        internal static void Add(Unit unit)
        {
            if (unit is null) return;
            units[next] = unit;
            times[next] = Time.unscaledTime;
            next = (next + 1) % Keep;
        }

        /// <summary>The kill credited at or after <paramref name="since"/> at slot <paramref name="i"/> (0..15), or null.</summary>
        internal static Unit At(int i, float since) => units[i] is object && times[i] >= since ? units[i] : null;

        internal const int Count = Keep;
    }
}
