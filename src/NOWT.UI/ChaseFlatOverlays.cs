using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// 0.35's 3D HUD (on by default) turns two of the game's flat overlays off and draws them on the cockpit's
    /// HUD glass instead, which can't be seen from the chase view:
    ///  - AirbaseOverlay: the airbase / "Taxi to Runway" marker, and the landing lineup (runway outline and
    ///    glideslope line with its aim point) once the game clears you to land;
    ///  - ObjectiveOverlayManager: the mission objective and waypoint markers;
    ///  - AllyInfo: the name and aircraft of the ally under the cursor.
    /// All return early while HUDModeManager.IsPhysical3D. Here that check reads false while the camera is
    /// outside the cockpit (<see cref="ChaseMarkersPatch.FlatOverride"/>), so the flat versions draw in the chase
    /// view and NOWT's own marker style (ObjectiveMarkers) picks them up as it does with the 3D HUD off.
    /// </summary>
    [HarmonyPatch]
    internal static class ChaseFlatOverlaysPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(AirbaseOverlay), "LateUpdate");
            yield return AccessTools.Method(typeof(ObjectiveOverlayManager), "Update");
            yield return AccessTools.Method(typeof(AllyInfo), "UpdateNearestAlly");
            yield return AccessTools.Method(typeof(AllyInfo), "UpdateAllyInfoOnHover");
            yield return AccessTools.Method(typeof(AllyInfo), "LateUpdate");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            MethodInfo getter = AccessTools.PropertyGetter(typeof(HUDModeManager), nameof(HUDModeManager.IsPhysical3D));
            MethodInfo glass = AccessTools.Method(typeof(ChaseFlatOverlaysPatch), nameof(GlassShows));
            int swapped = 0;
            foreach (CodeInstruction ci in code)
            {
                if (ci.Calls(getter))
                {
                    // Same stack: the HUDModeManager in, a bool out. Labels and blocks stay on the instruction.
                    ci.opcode = OpCodes.Call;
                    ci.operand = glass;
                    swapped++;
                }
                yield return ci;
            }
            if (swapped == 0)
                Plugin.Log.LogWarning($"HUD: {original.DeclaringType?.Name}.{original.Name} no longer checks the 3D HUD; its chase-view fix does nothing.");
        }

        /// <summary>IsPhysical3D, but false while the camera is outside the cockpit (the glass can't be seen).</summary>
        public static bool GlassShows(HUDModeManager mode) => mode.IsPhysical3D && !ChaseMarkersPatch.FlatOverride;
    }

    /// <summary>
    /// The flat AirbaseOverlay works out who's landing where in its own slow update, which still stops with the
    /// 3D HUD on (letting it run too would clear you for landing twice). The 3D HUD's copy, PhysicalAirbaseOverlay,
    /// keeps doing that work outside the cockpit, so in the chase view the flat overlay draws from its state:
    /// nearest airbase, taxi or landing runway, cleared to land. Back in the cockpit the flat overlay hides again.
    /// </summary>
    [HarmonyPatch(typeof(AirbaseOverlay), "LateUpdate")]
    internal static class ChaseAirbaseStatePatch
    {
        private static readonly AccessTools.FieldRef<AirbaseOverlay, Airbase> FlatBase = AccessTools.FieldRefAccess<AirbaseOverlay, Airbase>("nearestAirbase");
        private static readonly AccessTools.FieldRef<AirbaseOverlay, Airbase.Runway.RunwayUsage?> FlatUsage = AccessTools.FieldRefAccess<AirbaseOverlay, Airbase.Runway.RunwayUsage?>("runwayUsage");
        private static readonly AccessTools.FieldRef<AirbaseOverlay, bool> FlatLanding = AccessTools.FieldRefAccess<AirbaseOverlay, bool>("landing");
        private static readonly AccessTools.FieldRef<AirbaseOverlay, bool> FlatTaxiing = AccessTools.FieldRefAccess<AirbaseOverlay, bool>("taxiingToRunway");
        private static readonly AccessTools.FieldRef<AirbaseOverlay, bool> FlatReached = AccessTools.FieldRefAccess<AirbaseOverlay, bool>("reachedRunway");
        private static readonly AccessTools.FieldRef<AirbaseOverlay, string> FlatRunway = AccessTools.FieldRefAccess<AirbaseOverlay, string>("runwayName");

        private static readonly AccessTools.FieldRef<PhysicalAirbaseOverlay, Airbase> GlassBase = AccessTools.FieldRefAccess<PhysicalAirbaseOverlay, Airbase>("nearestAirbase");
        private static readonly AccessTools.FieldRef<PhysicalAirbaseOverlay, Airbase.Runway.RunwayUsage?> GlassUsage = AccessTools.FieldRefAccess<PhysicalAirbaseOverlay, Airbase.Runway.RunwayUsage?>("runwayUsage");
        private static readonly AccessTools.FieldRef<PhysicalAirbaseOverlay, bool> GlassLanding = AccessTools.FieldRefAccess<PhysicalAirbaseOverlay, bool>("landing");
        private static readonly AccessTools.FieldRef<PhysicalAirbaseOverlay, bool> GlassTaxiing = AccessTools.FieldRefAccess<PhysicalAirbaseOverlay, bool>("taxiingToRunway");
        private static readonly AccessTools.FieldRef<PhysicalAirbaseOverlay, bool> GlassReached = AccessTools.FieldRefAccess<PhysicalAirbaseOverlay, bool>("reachedRunway");
        private static readonly AccessTools.FieldRef<PhysicalAirbaseOverlay, string> GlassRunway = AccessTools.FieldRefAccess<PhysicalAirbaseOverlay, string>("runwayName");

        private static PhysicalAirbaseOverlay glass;
        private static float nextFind;
        private static bool broken, logged;

        private static void Prefix(AirbaseOverlay __instance, bool __runOriginal, out PhysicalAirbaseOverlay __state)
        {
            __state = null;
            if (!__runOriginal || broken || !ChaseMarkersPatch.FlatOverride) return;
            try
            {
                if (glass == null && Time.unscaledTime >= nextFind)
                {
                    nextFind = Time.unscaledTime + 1f;
                    glass = UnityEngine.Object.FindAnyObjectByType<PhysicalAirbaseOverlay>();
                }
                if (glass == null) return;
                if (!logged)
                {
                    logged = true;
                    Plugin.Log.LogInfo($"HUD: chase view draws the airbase marker and landing lineup from the 3D HUD's state (flat overlay active {__instance.isActiveAndEnabled}).");
                }
                FlatBase(__instance) = GlassBase(glass);
                FlatUsage(__instance) = GlassUsage(glass);
                FlatLanding(__instance) = GlassLanding(glass);
                FlatTaxiing(__instance) = GlassTaxiing(glass);
                FlatReached(__instance) = GlassReached(glass);
                FlatRunway(__instance) = GlassRunway(glass);
                __state = glass;
            }
            catch (Exception e)
            {
                broken = true;
                Plugin.Log.LogWarning($"HUD: couldn't read the 3D HUD's airbase state; no landing lineup in the chase view: {e.Message}");
            }
        }

        /// <summary>
        /// The flat overlay notices you reaching the runway start while taxiing (it hides the taxi marker then);
        /// the 3D HUD's copy only notices from the cockpit, so hand it back.
        /// </summary>
        private static void Postfix(AirbaseOverlay __instance, PhysicalAirbaseOverlay __state)
        {
            if (__state == null) return;
            if (FlatReached(__instance) && !GlassReached(__state)) GlassReached(__state) = true;
        }
    }
}
