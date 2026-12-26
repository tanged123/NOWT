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
    /// With 0.35's 3D HUD on, CombatHUD.ShowWeaponStation builds the 3D HUD's weapon display (a reticle on the
    /// cockpit glass) instead of the flat one, so from the chase view the laser-guided sight, the bomb sight
    /// (CCIP and CCRP) and the turret crosshairs (helicopters, gun pods) are gone, along with NOWT's sights
    /// that restyle them (LaserSight, BombSight, HeliHud).
    ///
    /// For those three kinds of station, outside the cockpit the game builds its flat display instead, as it
    /// does with the 3D HUD off, and builds it again when the camera goes in or out of the cockpit, without the
    /// weapon-switch click. Guns and missiles keep the 3D HUD's display: NOWT already covers them in the chase
    /// view (GunPip, the range bar, NotchCue).
    ///
    /// Cargo too with the Cargo Reticle mod, whose sight (a copy of the game's bomb sight) shows on whichever
    /// cargo display is up.
    /// </summary>
    internal static class ChaseFlatWeapons
    {
        private static readonly AccessTools.FieldRef<CombatHUD, HUDWeaponState> StateRef =
            AccessTools.FieldRefAccess<CombatHUD, HUDWeaponState>("weaponState");

        /// <summary>The station ShowWeaponStation is building a display for (read by its patched 3D HUD check).</summary>
        [ThreadStatic] private static WeaponStation building;
        private static bool quiet, broken;

        /// <summary>
        /// True for the stations whose display has no chase-view stand-in: the game would give them its flat
        /// turret, bombing or laser-guided display (same order of checks as ShowWeaponStation).
        /// </summary>
        internal static bool WantsFlat(WeaponStation s)
        {
            WeaponInfo w = s?.WeaponInfo;
            if (w == null) return false;
            if (s.HasTurret()) return true;
            if (w.boresight) return false;
            if (w.bomb) return true;
            if (w.cargo) return ModCompat.CargoReticle.Installed;
            if (w.troops || w.sling) return false;
            return w.laserGuided;
        }

        /// <summary>IsPhysical3D, as ShowWeaponStation sees it: false outside the cockpit for those stations.</summary>
        public static bool UsePhysical(HUDModeManager mode) =>
            mode.IsPhysical3D && !(ChaseMarkersPatch.FlatOverride && WantsFlat(building));

        /// <summary>
        /// Per frame (before the HUD's LateUpdate): if the display built for the current station is the wrong kind
        /// for where the camera is now, build it again.
        /// </summary>
        public static void Tick()
        {
            if (broken) return;
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (hud == null || hud.aircraft == null) return;
            WeaponStation station = hud.GetWeaponStation();
            if (!WantsFlat(station)) return;
            var mode = SceneSingleton<HUDModeManager>.i;
            if (mode == null || !mode.IsPhysical3D || SceneSingleton<PhysicalHUDRoot>.i == null) return;
            HUDWeaponState st = StateRef(hud);
            if (st == null) return;
            bool flatNow = !(st is PhysicalHUDWeaponState);
            bool flatWanted = ChaseMarkersPatch.FlatOverride;
            if (flatNow == flatWanted) return;
            try
            {
                quiet = true;
                hud.ShowWeaponStation(station);
                if (!flatWanted && hud.targetDesignator != null)
                    hud.targetDesignator.enabled = false; // the flat display switched it on; the 3D HUD keeps it off
            }
            catch (Exception e)
            {
                broken = true;
                Plugin.Log.LogWarning($"HUD: couldn't rebuild the weapon display for the chase view; its sight stays blank there: {e.Message}");
            }
            finally { quiet = false; }
        }

        [HarmonyPatch(typeof(CombatHUD), nameof(CombatHUD.ShowWeaponStation))]
        internal static class ShowPatch
        {
            private static void Prefix(WeaponStation weaponStation) => building = weaponStation;
            private static void Finalizer() => building = null;

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
            {
                MethodInfo getter = AccessTools.PropertyGetter(typeof(HUDModeManager), nameof(HUDModeManager.IsPhysical3D));
                MethodInfo use = AccessTools.Method(typeof(ChaseFlatWeapons), nameof(UsePhysical));
                int swapped = 0;
                foreach (CodeInstruction ci in code)
                {
                    if (ci.Calls(getter))
                    {
                        ci.opcode = OpCodes.Call;
                        ci.operand = use;
                        swapped++;
                    }
                    yield return ci;
                }
                if (swapped == 0)
                {
                    broken = true;
                    Plugin.Log.LogWarning("HUD: CombatHUD.ShowWeaponStation no longer checks the 3D HUD; laser, bomb and turret sights stay blank in the chase view.");
                }
            }
        }

        /// <summary>
        /// The flat CCIP pipper draws its line towards the flat velocity vector, which FlightHud stops moving while
        /// the 3D HUD is on (it's hidden then). In the chase view, put that hidden marker where the aircraft is going
        /// first, the way FlightHud would, so the line points at the flight path marker.
        /// </summary>
        private static void AimLine(Aircraft aircraft)
        {
            if (!ChaseMarkersPatch.FlatOverride || aircraft == null || aircraft.cockpit == null) return;
            var fh = SceneSingleton<FlightHud>.i;
            var csm = SceneSingleton<CameraStateManager>.i;
            Rigidbody rb = aircraft.cockpit.rb;
            if (fh == null || fh.velocityVector == null || csm == null || csm.mainCamera == null || rb == null) return;
            Vector3 v = rb.linearVelocity;
            Vector3 p = csm.mainCamera.WorldToScreenPoint(aircraft.cockpit.transform.position + v * 1000f);
            if (Vector3.Dot(csm.transform.forward, v) > 0f) p.z = 0f;
            fh.velocityVector.transform.position = p;
        }

        [HarmonyPatch(typeof(HUDBombingState), nameof(HUDBombingState.UpdateWeaponDisplay))]
        internal static class BombLinePatch
        {
            private static void Prefix(Aircraft aircraft, bool __runOriginal)
            {
                if (__runOriginal) AimLine(aircraft);
            }
        }

        /// <summary>The Cargo Reticle mod draws its sight right after this method, with the same line.</summary>
        [HarmonyPatch(typeof(HUDCargoState), nameof(HUDCargoState.UpdateWeaponDisplay))]
        internal static class CargoLinePatch
        {
            private static void Prefix(Aircraft aircraft)
            {
                if (ModCompat.CargoReticle.Installed) AimLine(aircraft);
            }
        }

        /// <summary>No weapon-switch click when the display is only rebuilt for a camera change.</summary>
        [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.PlayInterfaceOneShot))]
        internal static class QuietPatch
        {
            private static bool Prefix() => !quiet;
        }
    }
}
