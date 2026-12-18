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
    /// How your missiles went off. The game reports bullet hits only (CombatHUD.DisplayHit), so a missile hit is
    /// read here: it went off armed, not on the ground, touching or within proximity-fuse reach of its target.
    /// </summary>
    internal static class MissileDetonations
    {
        private const float ProximityReach = 30f; // metres past the target's own size

        private static readonly AccessTools.FieldRef<Missile, Unit> Target = AccessTools.FieldRefAccess<Missile, Unit>("target");

        /// <summary>The last missile that went off (compare by reference: it may be destroyed since).</summary>
        internal static Missile LastMissile;
        internal static bool LastWasHit;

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
                    if (t != null && !hitTerrain && __instance.IsArmed())
                    {
                        float d = Vector3.Distance(__instance.transform.position, t.transform.position);
                        hit = hitArmor ? d <= t.maxRadius * 2f + 5f : d <= t.maxRadius + ProximityReach;
                    }
                    LastMissile = __instance;
                    LastWasHit = hit;
                }
                catch { /* never break the game's detonation */ }
            }
        }
    }
}
