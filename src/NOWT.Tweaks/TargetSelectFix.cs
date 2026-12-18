using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Click-to-select fixes. The game's click (CombatHUD.TargetSelect on the Select release) takes the one
    /// marker nearest the designator, skipping markers flagged selected.
    ///  - Marker flags are synced with the target list first: a marker left flagged selected for a unit no
    ///    longer in the list (the lock overhaul's fire-and-restore could leave one) was skipped for good.
    ///  - With the lock rules on, units they would drop (air while a ground weapon is up) go to the back of the
    ///    pick, so a click on a stack still selects the valid target in it instead of nothing.
    ///  - A click that selects nothing logs what was under the designator.
    /// </summary>
    [HarmonyPatch(typeof(CombatHUD), "TargetSelect")]
    internal static class TargetSelectFix
    {
        private static readonly AccessTools.FieldRef<CombatHUD, List<HUDUnitMarker>> Markers =
            AccessTools.FieldRefAccess<CombatHUD, List<HUDUnitMarker>>("markers");
        private static readonly AccessTools.FieldRef<CombatHUD, List<Unit>> Targets =
            AccessTools.FieldRefAccess<CombatHUD, List<Unit>>("targetList");

        private static Unit firstBefore;
        private static int countBefore;
        private static float lastLog;

        private static void Prefix(CombatHUD __instance, bool paint)
        {
            List<Unit> list = Targets(__instance);
            List<HUDUnitMarker> markers = Markers(__instance);
            if (list == null || markers == null) return;
            foreach (HUDUnitMarker m in markers)
            {
                if (m == null || m.unit == null) continue;
                bool inList = list.Contains(m.unit);
                if (m.selected && !inList) m.DeselectMarker();
                else if (!m.selected && inList) m.SelectMarker();
            }
            firstBefore = list.Count > 0 ? list[0] : null;
            countBefore = list.Count;
        }

        private static void Postfix(CombatHUD __instance, bool paint)
        {
            if (paint || __instance.aircraft == null || __instance.targetDesignator == null) return;
            List<Unit> list = Targets(__instance);
            if (list == null || (list.Count > 0 && list[0] != firstBefore) || Time.unscaledTime - lastLog < 0.5f) return;
            lastLog = Time.unscaledTime;
            // Nothing new selected: say what was near the designator.
            Vector3 d = __instance.targetDesignator.transform.position;
            int near = 0, hidden = 0, sel = 0, excl = 0;
            var tls = SceneSingleton<TargetListSelector>.i;
            List<HUDUnitMarker> markers = Markers(__instance);
            if (markers != null)
                foreach (HUDUnitMarker m in markers)
                {
                    if (m?.image == null || m.unit == null) continue;
                    if (Vector2.Distance(d, m.image.transform.position) > 100f) continue;
                    near++;
                    if (!m.image.enabled) hidden++;
                    else if (m.selected) sel++;
                    else if (tls != null && tls.CheckExclusions(m.unit)) excl++;
                }
            Plugin.Log.LogInfo($"Lock click selected nothing: draw markers {__instance.drawUnitMarkers}, designator ({d.x:0},{d.y:0}), "
                + $"{near} markers within 100 px ({hidden} hidden, {sel} already selected, {excl} excluded), list {countBefore} -> {list.Count}.");
        }
    }

    [HarmonyPatch(typeof(CombatHUD), "AssessUnitPriority")]
    internal static class LockRulesPickPatch
    {
        private static void Postfix(Unit unit, ref float __result)
        {
            if (unit == null || !Plugin.Cfg.LockRules.Value || !Plugin.AllowedHere()) return;
            if (!GameManager.GetLocalAircraft(out Aircraft ac) || ac.weaponManager == null) return;
            if (LockRules.Classify(ac.weaponManager.currentWeaponStation?.WeaponInfo) == LockRules.WeaponKind.Surface
                && LockRules.IsAirTarget(unit))
                __result *= 1e-6f;
        }
    }
}
