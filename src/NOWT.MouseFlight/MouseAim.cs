using System;
using Rewired;
using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Shared mouse-aim state. The aim is stored as a world-space direction, not a point,
    /// so the game's floating-origin shifts (every ~1 km) never move it.
    /// </summary>
    internal static class MouseAim
    {
        public static Aircraft Aircraft { get; private set; }
        public static Vector3 AimDir { get; private set; } = Vector3.forward;
        public static float AimYaw { get; private set; }
        public static float AimPitch { get; private set; }

        private static bool active;
        private static int lastAliveFrame = -100;

        /// <summary>True while a camera (chase or cockpit) is being driven by this mod.</summary>
        public static bool IsLive => active && Aircraft != null && Time.frameCount - lastAliveFrame < 10;

        private static string lastReason;

        public static bool CanHijack(CameraStateManager cam, out Aircraft aircraft)
        {
            string reason = WhyNot(cam, out aircraft);
            if (reason != lastReason)
            {
                lastReason = reason;
                if (reason != null) Plugin.Log.LogInfo($"Mouse aim idle: {reason}");
            }
            return reason == null;
        }

        private static string WhyNot(CameraStateManager cam, out Aircraft aircraft)
        {
            aircraft = null;
            var cfg = Plugin.Cfg;
            if (!Plugin.On) return "module switched off (Mods tab)";
            if (!cfg.Enabled.Value) return "disabled (F8)";
            if (GameManager.gameState != GameState.SinglePlayer && GameManager.gameState != GameState.Multiplayer)
                return $"game state is {GameManager.gameState}";
            if (GameManager.gameState == GameState.Multiplayer && !NowtCore.Cfg.AllowInMultiplayer.Value) return "multiplayer not allowed in settings";
            if (ModCompat.GroundControl.CommanderActive) return "Ground Control's Commander view is up";
            if (cam == null || cam.followingRB == null) return "camera has no rigidbody to follow";
            if (!(cam.followingUnit is Aircraft a)) return "camera is not following an aircraft";
            if (!GameManager.IsLocalAircraft(a)) return "camera is following someone else's aircraft";
            if (a.disabled || a.cockpit == null || a.cockpit.IsDetached()) return "aircraft destroyed or ejected";
            if (a.pilots == null || a.pilots.Length == 0 || a.pilots[0] == null || a.pilots[0].dead) return "pilot dead";
            aircraft = a;
            return null;
        }

        public enum ViewMode { Chase, Cockpit }

        public static ViewMode Mode { get; private set; }

        /// <summary>Free-look offset (yaw, pitch) in degrees while the Free Look button is held.</summary>
        public static Vector2 FreeLook;
        private static bool freeLookHeld;

        /// <summary>Frame on which the aim jumped (view reset, free-look hand-over): not a mouse sweep.</summary>
        public static int JumpFrame = -100;

        private static Aircraft lastAircraft;
        private static float lastAliveTime = -100f;
        private static Player player;

        /// <summary>
        /// Start driving the given view. The aim point is kept when switching views on the same
        /// aircraft; otherwise (or with resetAim) it starts on the flight path.
        /// </summary>
        public static void Activate(Aircraft aircraft, ViewMode mode, bool resetAim = false)
        {
            bool keepAim = !resetAim && aircraft == lastAircraft && Time.unscaledTime - lastAliveTime < 2f;
            Aircraft = aircraft;
            lastAircraft = aircraft;
            Mode = mode;
            active = true;
            FreeLook = Vector2.zero;
            freeLookHeld = false;
            JumpFrame = Time.frameCount;
            if (!keepAim)
            {
                Vector3 dir = aircraft.rb != null && aircraft.rb.velocity.sqrMagnitude > 400f
                    ? aircraft.rb.velocity.normalized
                    : aircraft.cockpit.transform.forward;
                SetDir(dir);
            }
            MarkAlive();
            Plugin.Log.LogInfo($"Mouse aim active ({mode}) on {aircraft.definition.name}");
        }

        public static void Deactivate()
        {
            active = false;
            Aircraft = null;
            Zoom.Reset();
        }

        public static void MarkAlive()
        {
            lastAliveFrame = Time.frameCount;
            lastAliveTime = Time.unscaledTime;
        }

        /// <summary>
        /// Read the mouse this frame: moves the aim, or the free-look offset while Free Look is held.
        /// With screenFrame (the current camera rotation) the aim moves the way the mouse moves on
        /// screen, even upside down, and can go over the top (loops). Without it, the aim moves in
        /// world yaw/pitch with the horizon kept level (chase view).
        /// </summary>
        public static void UpdateFromMouse(float dt, Quaternion? screenFrame = null)
        {
            var cfg = Plugin.Cfg;
            if (player == null) player = ReInput.players.GetPlayer(0);
            bool inputOk = GameManager.flightControlsEnabled && !Cursor.visible;
            Vector2 d = inputOk ? MouseInput.Delta() * cfg.MouseSensitivity.Value / Zoom.Factor : Vector2.zero; // slower when zoomed
            if (cfg.InvertMouseY.Value) d.y = -d.y;

            bool held = inputOk && Input.GetKey(cfg.FreeLookKey.Value);
            if (held)
            {
                freeLookHeld = true;
                FreeLook.x = Mathf.Repeat(FreeLook.x + d.x + 180f, 360f) - 180f;
                FreeLook.y = Mathf.Clamp(FreeLook.y + d.y, -80f, 80f);
            }
            else if (freeLookHeld && inputOk && cfg.FreeLookReleaseAims.Value)
            {
                // Released: the aim takes over where the camera is looking and the plane flies there,
                // instead of the view swinging back to the old aim.
                freeLookHeld = false;
                Vector3 view = screenFrame.HasValue ? screenFrame.Value * Vector3.forward : LookYawPitch * Vector3.forward;
                FreeLook = Vector2.zero;
                JumpFrame = Time.frameCount;
                if (screenFrame.HasValue)
                {
                    AimDir = view.normalized;
                    AimPitch = Mathf.Asin(Mathf.Clamp(AimDir.y, -1f, 1f)) * Mathf.Rad2Deg;
                    AimYaw = Mathf.Atan2(AimDir.x, AimDir.z) * Mathf.Rad2Deg;
                }
                else SetDir(view);
            }
            else
            {
                if (inputOk) freeLookHeld = false;
                FreeLook = Vector2.Lerp(FreeLook, Vector2.zero, 1f - Mathf.Exp(-8f * dt));
                if (screenFrame.HasValue) RotateOnScreen(d.x, d.y, screenFrame.Value);
                else Rotate(d.x, d.y);
            }
        }

        /// <summary>Rotate the aim about the camera's own up/right axes. No pitch limit.</summary>
        public static void RotateOnScreen(float rightDeg, float upDeg, Quaternion frame)
        {
            if (rightDeg == 0f && upDeg == 0f) return;
            Vector3 dir = Quaternion.AngleAxis(rightDeg, frame * Vector3.up)
                        * Quaternion.AngleAxis(-upDeg, frame * Vector3.right)
                        * AimDir;
            dir.Normalize();
            AimDir = dir;
            AimPitch = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            AimYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        }

        /// <summary>Direction the camera should look: the aim plus any free-look offset.</summary>
        public static Quaternion LookYawPitch =>
            Quaternion.Euler(-Mathf.Clamp(AimPitch + FreeLook.y, -89f, 89f), AimYaw + FreeLook.x, 0f);

        /// <summary>Rotate the aim by mouse movement, in degrees. Positive pitch = up.</summary>
        public static void Rotate(float yawDeg, float pitchDeg)
        {
            float max = Plugin.Cfg.MaxAimPitch.Value;
            // Coming from the cockpit the aim may be past the limit; only stop it going further out.
            float limit = Mathf.Min(Mathf.Max(max, Mathf.Abs(AimPitch)), 89.9f);
            AimPitch = Mathf.Clamp(AimPitch + pitchDeg, -limit, limit);
            AimYaw = Mathf.Repeat(AimYaw + yawDeg + 180f, 360f) - 180f;
            AimDir = Quaternion.Euler(-AimPitch, AimYaw, 0f) * Vector3.forward;
        }

        private static void SetDir(Vector3 dir)
        {
            dir.Normalize();
            float max = Plugin.Cfg.MaxAimPitch.Value;
            AimPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg, -max, max);
            AimYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            AimDir = Quaternion.Euler(-AimPitch, AimYaw, 0f) * Vector3.forward;
        }
    }

    internal static class MouseInput
    {
        private static bool useLegacy = true;

        /// <summary>Raw mouse movement this frame (Unity "Mouse X/Y" units, about 0.1 per pixel).</summary>
        public static Vector2 Delta()
        {
            if (useLegacy)
            {
                try
                {
                    return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
                }
                catch (ArgumentException)
                {
                    useLegacy = false;
                    Plugin.Log.LogWarning("Unity 'Mouse X/Y' axes not defined; falling back to Rewired mouse.");
                }
            }
            var mouse = ReInput.controllers?.Mouse;
            return mouse == null ? Vector2.zero : new Vector2(mouse.GetAxisRaw(0), mouse.GetAxisRaw(1));
        }
    }
}
