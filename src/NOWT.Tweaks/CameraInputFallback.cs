using System;
using HarmonyLib;
using Rewired;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Free, controlled, orbit and flyby cameras: look around with the mouse even when the game's
    /// "Pan View" / "Tilt View" actions have no mouse bind (then those cameras can't be turned at all).
    /// Only acts while neither action has an enabled mouse bind, so working binds are never doubled up.
    ///
    /// Each camera turns by a different formula (free/controlled: per frame, orbit and flyby: per second),
    /// so the mouse movement is scaled per camera to give the same degrees per pixel everywhere.
    /// The free and controlled cameras also need "Free Look" held: with the fallback on it counts as held
    /// while the cursor is hidden, or while right mouse is held with a menu open.
    /// </summary>
    internal static class CameraInputFallback
    {
        private const float DegPerUnit = 1.5f; // degrees per Unity "Mouse X/Y" unit (about 0.15 deg per pixel)

        private static float nextCheck;
        private static bool unbound;
        private static bool logged;
        private static int frame = -1;
        private static Vector2 delta;

        /// <summary>True while Pan/Tilt View have no enabled mouse bind (checked every 2 s).</summary>
        private static bool Unbound()
        {
            if (Time.unscaledTime < nextCheck) return unbound;
            nextCheck = Time.unscaledTime + 2f;
            unbound = false;
            try
            {
                if (!ReInput.isReady) return false;
                Player player = ReInput.players.GetPlayer(0);
                InputAction pan = ReInput.mapping.GetAction("Pan View"), tilt = ReInput.mapping.GetAction("Tilt View");
                if (player == null || pan == null || tilt == null) return false;
                bool found = false;
                foreach (ControllerMap map in player.controllers.maps.GetAllMaps(ControllerType.Mouse))
                {
                    if (!map.enabled) continue;
                    foreach (ActionElementMap aem in map.AllMaps)
                        if (aem.enabled && (aem.actionId == pan.id || aem.actionId == tilt.id)) { found = true; break; }
                    if (found) break;
                }
                unbound = !found;
            }
            catch (Exception e)
            {
                Plugin.Cfg.CameraMouseFallback.Value = false;
                Plugin.Log.LogError($"Camera mouse fallback failed and was turned off: {e}");
            }
            return unbound;
        }

        private enum Cam { None, PerFrame, Orbit, Flyby }

        private static Cam Current(out CameraStateManager cam)
        {
            cam = SceneSingleton<CameraStateManager>.i;
            if (cam == null || cam.currentState == null) return Cam.None;
            CameraBaseState s = cam.currentState;
            if (s == cam.freeState || s == cam.controlledState) return Cam.PerFrame;
            if (s == cam.orbitState) return Cam.Orbit;
            if (s == cam.TVState) return Cam.Flyby;
            return Cam.None;
        }

        private static bool Active(out Cam kind)
        {
            kind = Cam.None;
            if (!Plugin.Cfg.CameraMouseFallback.Value || DynamicMap.mapMaximized || Bridge.MouseAimLive()) return false;
            if (GameManager.gameState == GameState.Editor || NowtCore.MenuWorld) return false;
            if (ModCompat.GroundControl.CommanderActive) return false; // its RTS camera has its own controls
            kind = Current(out _);
            return kind != Cam.None && Unbound();
        }

        private static bool LookHeld => !Cursor.visible || Input.GetMouseButton(1);

        private static Vector2 Delta()
        {
            if (frame != Time.frameCount)
            {
                frame = Time.frameCount;
                try { delta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")); }
                catch (ArgumentException) { delta = Vector2.zero; }
            }
            return delta;
        }

        public static void Axis(string actionName, ref float result)
        {
            bool pan = actionName == "Pan View";
            if (!pan && actionName != "Tilt View") return;
            if (!Active(out Cam kind) || !LookHeld) return;
            Vector2 d = Delta() * Plugin.Cfg.CameraMouseSpeed.Value;
            float v = pan ? d.x : -d.y; // the game's Tilt View is "down" positive
            if (v == 0f) return;
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            switch (kind)
            {
                case Cam.PerFrame: result = v * DegPerUnit / (0.3f * Mathf.Max(PlayerSettings.viewSensitivity, 0.05f)); break; // angle += a * 0.3 * sens
                case Cam.Orbit: result = v * DegPerUnit / (90f * Mathf.Max(PlayerSettings.viewSensitivity, 0.05f) * dt); break; // angle += a * 90 * sens * dt
                case Cam.Flyby: result = v * DegPerUnit / (3f * dt); break;                     // angle += a * 3 * dt
            }
            if (!logged) { logged = true; Plugin.Log.LogInfo("Camera: 'Pan View'/'Tilt View' have no mouse bind; turning the camera from the mouse directly."); }
        }

        /// <summary>
        /// The game's "invert" view setting turns left and right around in its free and controlled cameras, where every other
        /// view turns up and down around. Both axes the other way undoes the one and does the other.
        /// </summary>
        public static void Upright(string actionName, ref float result)
        {
            if (result == 0f || !PlayerSettings.viewInvertPitch || (actionName != "Pan View" && actionName != "Tilt View")) return;
            if (ModCompat.GroundControl.CommanderActive || Current(out _) != Cam.PerFrame) return;
            result = -result;
        }

        public static void Button(string actionName, ref bool result)
        {
            if (actionName != "Free Look") return;
            if (Active(out Cam kind) && kind == Cam.PerFrame && LookHeld) result = true;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.GetAxis), new[] { typeof(string) })]
    internal static class CameraAxisFallbackPatch
    {
        private static void Postfix(string actionName, ref float __result)
        {
            if (__result == 0f) CameraInputFallback.Axis(actionName, ref __result);
            CameraInputFallback.Upright(actionName, ref __result);
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.GetButton), new[] { typeof(string) })]
    internal static class CameraFreeLookFallbackPatch
    {
        private static void Postfix(string actionName, ref bool __result)
        {
            if (!__result) CameraInputFallback.Button(actionName, ref __result);
        }
    }
}
