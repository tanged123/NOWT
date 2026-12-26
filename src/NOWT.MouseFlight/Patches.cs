using HarmonyLib;
using NuclearOption.UI;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// HUD in chase cam. The game hides it in CameraChaseState.EnterState -> CheckHUD() via
    /// FlightHud.EnableCanvas(false), and only re-enables it for the cockpit after map/pause.
    /// The HUD is a screen-space canvas positioned with mainCamera.WorldToScreenPoint, so it
    /// already follows whichever camera is active once switched on.
    /// </summary>
    internal static class HudFix
    {
        public static void Show(Aircraft aircraft)
        {
            if (!Plugin.Cfg.ShowHudInChase.Value || aircraft == null) return;
            if (DynamicMap.mapMaximized || LeaderboardMenu.IsOpen()) return;
            SceneSingleton<FlightHud>.i?.SetAircraft(aircraft);
            FlightHud.EnableCanvas(enable: true);
            DynamicMap.EnableCanvas(enable: true);
        }

        public static void Restore(CameraStateManager cam)
        {
            if (cam != null && cam.currentState == cam.chaseState)
            {
                FlightHud.EnableCanvas(enable: false);
                DynamicMap.EnableCanvas(enable: false);
            }
        }
    }

    [HarmonyPatch(typeof(CameraChaseState), nameof(CameraChaseState.UpdateState))]
    internal static class ChaseUpdatePatch
    {
        private static bool Prefix(CameraStateManager cam) => !ChaseCamera.Update(cam);
    }

    /// <summary>
    /// The game's view key goes cockpit -> orbit (not chase); chase is only reached with "Center"
    /// from orbit. While mouse aim can run, send orbit view of our own aircraft straight to chase.
    /// </summary>
    /// <summary>
    /// When you take a new aircraft the game puts the camera in the cockpit (Aircraft.SetupLocalPlayerAndUI).
    /// With "Start In Chase View" on, switch to the chase view, so you don't have to press the view key every flight.
    ///
    /// The switch must not happen inside SetupLocalPlayerAndUI: an exception there aborts the rest of the aircraft's
    /// client setup (half a HUD, stuck in the cockpit). So the postfix only notes the aircraft, and
    /// <see cref="BeforeCamera"/> switches once setup has finished, before the camera is placed for that frame: the
    /// first picture is the chase view already, without a glimpse of the cockpit.
    /// </summary>
    [HarmonyPatch(typeof(Aircraft), "SetupLocalPlayerAndUI")]
    internal static class SpawnViewPatch
    {
        private static readonly SpawnViewWait wait = new SpawnViewWait();
        private static Aircraft pending;
        private static bool warned;

        private static void Postfix(Aircraft __instance)
        {
            if (!Plugin.On || !Plugin.Cfg.StartInChase.Value) return;
            pending = __instance;
            wait.Start();
        }

        /// <summary>Per-frame: switch a freshly set-up aircraft's camera from the cockpit to the chase view.</summary>
        public static void BeforeCamera(CameraStateManager cam)
        {
            if (pending == null) return;
            if (wait.RanOut(UnityEngine.Time.unscaledDeltaTime))
            {
                pending = null;
                Plugin.Log.LogInfo("Start In Chase View: the switch didn't work out in time; leaving the view as it is.");
                return;
            }
            if (pending.disabled || cam.followingUnit != pending) { pending = null; return; }
            if (cam.currentState != cam.cockpitState) return; // still on the hangar or elevator camera: wait
            try
            {
                cam.SwitchState(cam.chaseState);
                pending = null;
            }
            catch (System.Exception e) // something isn't ready yet: try again next frame
            {
                if (warned) return;
                warned = true;
                Plugin.Log.LogWarning($"Start In Chase View: couldn't switch to the chase view yet: {e}");
            }
        }
    }

    [HarmonyPatch(typeof(CameraStateManager), "LateUpdate")]
    internal static class SpawnViewSwitchPatch
    {
        private static void Prefix(CameraStateManager __instance) => SpawnViewPatch.BeforeCamera(__instance);
    }

    /// <summary>
    /// Leaving the cockpit view stops the game's stall sound (RunAoAFeedback with no aircraft). In the first 0.1 s of
    /// a level, an air start for example, that sound was never made, and the game throws. Nothing to stop then.
    /// </summary>
    [HarmonyPatch(typeof(AoAFeedback), nameof(AoAFeedback.RunAoAFeedback))]
    internal static class StallSoundNotMadePatch
    {
        private static bool Prefix(Aircraft aircraft, UnityEngine.Object ____source) => aircraft != null || ____source != null;
    }

    [HarmonyPatch(typeof(CameraOrbitState), nameof(CameraOrbitState.UpdateState))]
    internal static class OrbitUpdatePatch
    {
        /// <summary>Orbit was picked in the camera menu (hold Switch View): keep it until the view changes.</summary>
        public static bool ChosenFromMenu;

        private static bool Prefix(CameraStateManager cam)
        {
            if (ChosenFromMenu || !MouseAim.CanHijack(cam, out _)) return true;
            cam.SwitchState(cam.chaseState);
            return false;
        }
    }

    [HarmonyPatch(typeof(CameraControlUI), nameof(CameraControlUI.SetCamOrbit))]
    internal static class MenuOrbitPatch
    {
        private static void Prefix() => OrbitUpdatePatch.ChosenFromMenu = true;
    }

    [HarmonyPatch(typeof(CameraOrbitState), nameof(CameraOrbitState.LeaveState))]
    internal static class OrbitLeavePatch
    {
        private static void Postfix() => OrbitUpdatePatch.ChosenFromMenu = false;
    }

    /// <summary>
    /// The game's "Free Look" (right mouse by default) is left bound so the free and controlled cameras
    /// can turn, but while mouse aim flies, right mouse is NOWT's zoom: the game doesn't see Free Look then.
    /// </summary>
    [HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetButton), new[] { typeof(string) })]
    internal static class BlockGameFreeLookPatch
    {
        private static void Postfix(string actionName, ref bool __result)
        {
            if (__result && MouseAim.IsLive && actionName == "Free Look") __result = false;
        }
    }

    [HarmonyPatch(typeof(CameraChaseState), nameof(CameraChaseState.LeaveState))]
    internal static class ChaseLeavePatch
    {
        private static void Postfix() => MouseAim.Deactivate();
    }

    [HarmonyPatch(typeof(CameraCockpitState), nameof(CameraCockpitState.UpdateState))]
    internal static class CockpitUpdatePatch
    {
        private static void Prefix(CameraStateManager cam) => CockpitCamera.BeforeGame(cam);
        private static void Postfix(CameraStateManager cam) => CockpitCamera.Update(cam);
    }

    [HarmonyPatch(typeof(CameraCockpitState), nameof(CameraCockpitState.LeaveState))]
    internal static class CockpitLeavePatch
    {
        private static void Prefix(CameraStateManager cam) => CockpitCamera.Unzoom(cam);
        private static void Postfix() => MouseAim.Deactivate();
    }

    /// <summary>
    /// FlightHud rolls the HUD by (camera roll - aircraft roll). That cancels out in the cockpit,
    /// but the chase camera stays level, so the HUD would spin with the plane. Hold it level instead.
    /// </summary>
    [HarmonyPatch(typeof(FlightHud), "Update")]
    internal static class FlightHudLevelPatch
    {
        private static readonly AccessTools.FieldRef<FlightHud, UnityEngine.Transform> HudCenterRef =
            AccessTools.FieldRefAccess<FlightHud, UnityEngine.Transform>("HUDCenter");

        private static void Postfix(FlightHud __instance)
        {
            if (!MouseAim.IsLive || MouseAim.Mode != MouseAim.ViewMode.Chase) return;
            UnityEngine.Transform center = HudCenterRef(__instance);
            if (center != null) center.rotation = UnityEngine.Quaternion.identity;
        }
    }

    [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.Minimize))]
    internal static class MapMinimizePatch
    {
        private static void Postfix()
        {
            if (MouseAim.IsLive) HudFix.Show(MouseAim.Aircraft);
        }
    }

    [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.Maximize))]
    internal static class MapMaximizePatch
    {
        private static void Postfix()
        {
            if (MouseAim.IsLive) FlightHud.EnableCanvas(enable: false);
        }
    }

    [HarmonyPatch(typeof(GameplayUI), nameof(GameplayUI.ResumeGame))]
    internal static class ResumePatch
    {
        private static void Postfix()
        {
            if (MouseAim.IsLive) HudFix.Show(MouseAim.Aircraft);
        }
    }

    /// <summary>
    /// Flight input. PilotPlayerState.FixedUpdateState calls PlayerAxisControls() then
    /// aircraft.FilterInputs(), so writing here keeps the game's fly-by-wire and G limiter.
    /// </summary>
    [HarmonyPatch(typeof(PilotPlayerState), "PlayerAxisControls")]
    internal static class AxisControlsPatch
    {
        private static readonly AccessTools.FieldRef<PilotBaseState, ControlInputs> InputsRef =
            AccessTools.FieldRefAccess<PilotBaseState, ControlInputs>("controlInputs");
        private static readonly AccessTools.FieldRef<PilotBaseState, Pilot> PilotRef =
            AccessTools.FieldRefAccess<PilotBaseState, Pilot>("pilot");
        private static readonly AccessTools.FieldRef<PilotPlayerState, float> StrengthRef =
            AccessTools.FieldRefAccess<PilotPlayerState, float>("pilotStrength");

        private static void Postfix(PilotPlayerState __instance)
        {
            if (!Plugin.AllowedHere()) return;
            Pilot pilot = PilotRef(__instance);
            if (pilot == null || pilot.aircraft == null || pilot.aircraft.cockpit == null) return;
            if (MouseAim.IsLive && pilot.aircraft != MouseAim.Aircraft) return;
            if (pilot.aircraft.cockpit.IsDetached()) return;
            if (StrengthRef(__instance) < 0.2f) return; // blacked out (G-LOC): no control, same as vanilla
            ControlInputs inputs = InputsRef(__instance);
            if (inputs == null) return;
            if (!MouseAim.IsLive)
            {
                // Mouse aim is off or another view is up: the player flies by hand.
                Aircraft ac = pilot.aircraft;
                bool onGround = ac.radarAlt < ac.definition.spawnOffset.y + 0.5f || FlightController.WeightOnWheels(ac);
                HeliKeys.Apply(ac, onGround, ref inputs.pitch, ref inputs.roll);
                KeyStall.Apply(ac, !onGround && !Helicopters.Is(ac) && !ac.IsAutoHoverEnabled(), ref inputs.pitch);
                return;
            }
            FlightController.Apply(pilot.aircraft, inputs);

            // The game's virtual-joystick marker isn't used while mouse aim flies the plane.
            var hud = SceneSingleton<FlightHud>.i;
            if (hud != null && hud.virtualJoystickPos != null && hud.virtualJoystickPos.gameObject.activeSelf)
                hud.virtualJoystickPos.gameObject.SetActive(false);
        }
    }
}

