using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// While you watch another unit without an aircraft of your own, the movement keys take the camera around it. The
    /// game drops to the free camera on the first touch of one, and the unit is lost. Left and right circle, up and down
    /// raise and lower, forward and back go closer and farther off, Left Shift doubles it. The Let Go Key is what ends it.
    /// The keys are the game's own free camera binds.
    ///
    /// With a living aircraft of your own nothing changes: the same keys may be flying it.
    /// </summary>
    internal static class WatchCamera
    {
        private static readonly AccessTools.FieldRef<CameraOrbitState, float> pan = AccessTools.FieldRefAccess<CameraOrbitState, float>("panView"),
            tilt = AccessTools.FieldRefAccess<CameraOrbitState, float>("tiltView"), orbitZoom = AccessTools.FieldRefAccess<CameraOrbitState, float>("zoomSpeed");
        private static readonly AccessTools.FieldRef<CameraChaseState, float> chaseZoom = AccessTools.FieldRefAccess<CameraChaseState, float>("zoomSpeed");

        /// <summary>True while the camera holds on to the unit it watches.</summary>
        internal static bool Holds
        {
            get
            {
                if (!Plugin.Cfg.KeepWatchedUnit.Value || GameManager.gameState == GameState.Editor || NowtCore.MenuWorld) return false;
                if (ModCompat.GroundControl.CommanderActive) return false; // the RTS mode has a follow camera of its own
                CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
                return cam != null && cam.followingUnit != null && !Flying;
            }
        }

        /// <summary>You have a living aircraft of your own.</summary>
        private static bool Flying => GameManager.GetLocalAircraft(out Aircraft own) && !own.disabled;

        /// <summary>The key that lets go, or None while there is none or it does nothing.</summary>
        internal static KeyCode LetGoKey => Holds ? Plugin.Cfg.LetGoKey.Value : KeyCode.None;

        /// <summary>Seconds without an aircraft before the Let Go Key counts: a pilot who is shot down may still be firing with it.</summary>
        private const float AfterFlight = 3f;
        private static float flownAt = -AfterFlight;

        /// <summary>Lets go of the unit when the key is pressed: the free camera, looking at it, as the game leaves it.</summary>
        internal static void Tick()
        {
            if (Flying) flownAt = Time.unscaledTime;
            KeyCode key = Plugin.Cfg.LetGoKey.Value;
            if (key == KeyCode.None || !Input.GetKeyDown(key) || Time.unscaledTime - flownAt < AfterFlight || Cursor.visible || !GameManager.flightControlsEnabled || DynamicMap.mapMaximized || !Holds) return;
            CameraControlUI menu = SceneSingleton<CameraControlUI>.i;
            if (menu != null && menu.isOpen) return; // Space runs the camera moves set up there
            CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
            CameraBaseState now = cam.currentState;
            if (now == cam.orbitState || now == cam.chaseState || now == cam.TVState) cam.SetFollowingUnit(null);
        }

        /// <summary>The movement keys, x right, y up, z forward; false while none is held or the camera menu has them switched off.</summary>
        private static bool Keys(CameraStateManager cam, out Vector3 keys)
        {
            keys = default;
            if (!cam.allowInputs || !Holds) return false;
            Rewired.Player p = GameManager.playerInput;
            keys = new Vector3(p.GetAxis("Move Lateral"), p.GetAxis("Move Vertical"), p.GetAxis("Move Longitudinal"));
            return keys != Vector3.zero;
        }

        private static bool Fast => Input.GetKey(KeyCode.LeftShift); // as in the game's free camera

        internal static void Orbit(CameraOrbitState state, CameraStateManager cam)
        {
            if (cam.currentState != state || !Keys(cam, out Vector3 keys)) return;
            float dt = Time.unscaledDeltaTime;
            WatchMath.Circle(ref pan(state), ref tilt(state), keys.x, keys.y, Fast, dt);
            orbitZoom(state) = WatchMath.Zoom(orbitZoom(state), keys.z, Fast, dt);
        }

        /// <summary>The chase view stays behind the aircraft, so the keys that circle go over to the orbit view.</summary>
        internal static void Chase(CameraChaseState state, CameraStateManager cam)
        {
            if (cam.currentState != state || !GameManager.flightControlsEnabled || !Keys(cam, out Vector3 keys)) return;
            if (Mathf.Abs(keys.x) > 0.1f || Mathf.Abs(keys.y) > 0.1f) cam.SwitchState(cam.orbitState);
            else chaseZoom(state) = WatchMath.Zoom(chaseZoom(state), keys.z, Fast, Time.unscaledDeltaTime);
        }
    }

    [HarmonyPatch(typeof(CameraOrbitState), "AnyMoveInput")]
    internal static class OrbitKeepsUnitPatch
    {
        private static void Postfix(ref bool __result) { if (__result && WatchCamera.Holds) __result = false; }
    }

    [HarmonyPatch(typeof(CameraChaseState), "AnyMoveInput")]
    internal static class ChaseKeepsUnitPatch
    {
        private static void Postfix(ref bool __result) { if (__result && WatchCamera.Holds) __result = false; }
    }

    [HarmonyPatch(typeof(CameraOrbitState), "Inputs")]
    internal static class OrbitKeysPatch
    {
        private static void Postfix(CameraOrbitState __instance, CameraStateManager cam) => WatchCamera.Orbit(__instance, cam);
    }

    [HarmonyPatch(typeof(CameraChaseState), nameof(CameraChaseState.UpdateState))]
    internal static class ChaseKeysPatch
    {
        private static void Postfix(CameraChaseState __instance, CameraStateManager cam) => WatchCamera.Chase(__instance, cam);
    }
}
