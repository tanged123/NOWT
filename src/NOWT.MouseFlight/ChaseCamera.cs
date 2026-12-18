using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Replaces CameraChaseState.UpdateState while mouse aim is active.
    /// Runs in CameraStateManager.LateUpdate (after physics), before the floating-origin check.
    /// Only directions and scalars are kept between frames, so origin shifts can't cause jumps.
    /// </summary>
    internal static class ChaseCamera
    {
        private static Quaternion camRot = Quaternion.identity;
        private static float zoom, zoomSpeed;
        private static float baseFov; // FOV before the hold-to-zoom magnification
        private const float Closer = 0.75f;  // the chase distance: 25% closer than one length + one span
        private const float MinZoom = -0.5f; // the wheel can bring it in to half that

        private static Vector3 camUp = Vector3.up;

        /// <summary>
        /// Look along the aim with a camera "up" that carries on smoothly from the last frame, so the
        /// view can go straight up and over (loops) without flipping. Away from vertical it rolls back to
        /// a level horizon at the relevel speed; after the top of a loop that means a smooth half roll.
        /// </summary>
        private static Quaternion OverTheTopLook(float dt, float relevelSpeed)
        {
            Vector3 look = MouseAim.AimDir;
            Vector3 cu = Vector3.ProjectOnPlane(camUp, look);
            Vector3 level = Vector3.ProjectOnPlane(Vector3.up, look);
            if (cu.sqrMagnitude < 1e-6f) cu = level.sqrMagnitude > 1e-6f ? level : Vector3.ProjectOnPlane(camRot * Vector3.up, look);
            cu.Normalize();
            if (level.sqrMagnitude > 1e-6f)
            {
                level.Normalize();
                float vertical = Mathf.Abs(Vector3.Dot(look, Vector3.up));
                float k = (1f - Mathf.Exp(-Mathf.Max(relevelSpeed, 0f) * dt)) * (1f - Mathf.InverseLerp(0.9f, 0.995f, vertical));
                float ang = Vector3.SignedAngle(cu, level, look);
                if (Mathf.Abs(ang) > 179f) ang = 179f; // exactly upside down: pick a side and roll
                float step = Mathf.Clamp(ang * k, -200f * dt, 200f * dt);
                cu = Quaternion.AngleAxis(step, look) * cu;
            }
            camUp = cu;
            Vector2 fl = MouseAim.FreeLook;
            return Quaternion.LookRotation(look, cu) * Quaternion.Euler(-fl.y, fl.x, 0f);
        }

        /// <summary>Returns true if this frame was handled (skip the game's chase camera).</summary>
        public static bool Update(CameraStateManager cam)
        {
            if (!MouseAim.CanHijack(cam, out Aircraft aircraft))
            {
                if (MouseAim.IsLive) HudFix.Restore(cam);
                MouseAim.Deactivate();
                return false;
            }

            var cfg = Plugin.Cfg;
            float dt = Time.unscaledDeltaTime;

            if (!MouseAim.IsLive || MouseAim.Aircraft != aircraft || MouseAim.Mode != MouseAim.ViewMode.Chase)
            {
                MouseAim.Activate(aircraft, MouseAim.ViewMode.Chase);
                camRot = MouseAim.LookYawPitch;
                camUp = Vector3.up;
                zoom = 0f;
                zoomSpeed = 0f;
                baseFov = cam.mainCamera.fieldOfView;
                Zoom.Reset();
                HudFix.Show(aircraft);
            }
            MouseAim.MarkAlive();
            bool overTop = cfg.AllowOverTheTop.Value;
            // Over the top: the mouse moves the aim the way it moves on screen (camera frame), with no
            // pitch limit. Otherwise world yaw/pitch with the horizon level.
            if (overTop) MouseAim.UpdateFromMouse(dt, camRot);
            else MouseAim.UpdateFromMouse(dt);

            // --- Camera distance (scroll wheel, same action the game uses) ---
            if (GameManager.flightControlsEnabled && !Cursor.visible && !DynamicMap.mapMaximized)
                zoomSpeed -= GameManager.playerInput.GetAxis("Zoom View") * 40f * dt;
            zoomSpeed = Mathf.Clamp(Mathf.Lerp(zoomSpeed, 0f, 4f * dt), -10f, 10f);
            zoom = Mathf.Clamp(zoom + zoomSpeed * dt, MinZoom, cfg.MaxZoom.Value);

            // --- Camera pose: level horizon, looking along the aim ---
            var def = aircraft.definition;
            float baseDist = (Mathf.Max(def.length, def.width * 0.7f) + Mathf.Max(def.width, def.length * 0.7f)) * Closer;
            float dist = baseDist * cfg.CamDistance.Value * (1f + zoom);

            Quaternion target = overTop ? OverTheTopLook(dt, cfg.CamRelevelSpeed.Value) : MouseAim.LookYawPitch;
            camRot = Quaternion.Slerp(camRot, target, 1f - Mathf.Exp(-cfg.CamStiffness.Value * dt));

            Vector3 pivot = cam.cameraPivot.position;
            Vector3 desired = pivot + camRot * new Vector3(0f, dist * cfg.CamHeight.Value, -dist);

            // Keep the camera out of terrain and buildings.
            Vector3 offset = desired - pivot;
            if (Physics.Linecast(pivot, desired, out RaycastHit hit, PhysicsLayers.StaticsMask))
                desired = pivot + offset.normalized * Mathf.Max(hit.distance - 1.5f, 1f);
            float minY = Datum.LocalSeaY + 0.5f;
            if (desired.y < minY) desired.y = minY;

            cam.transform.SetPositionAndRotation(desired, camRot);
            cam.cameraVelocity = cam.followingRB.velocity * Time.timeScale;

            // --- FOV: a little wider at speed ---
            // From the player's external FOV setting, not cam.desiredFOV: the game's bombing and
            // boresight HUD modes reset desiredFOV to the cockpit FOV on weapon switch, even in chase
            // view, which made the camera zoom out on the first switch.
            float fovTarget = PlayerSettings.defaultExternalFoV + cfg.FovSpeedBoost.Value * Mathf.Clamp01(aircraft.speed / Mathf.Max(cfg.FovSpeedRef.Value, 1f));
            baseFov = Mathf.Lerp(baseFov, fovTarget, 1f - Mathf.Exp(-3f * dt));
            Zoom.Tick(dt);
            cam.mainCamera.fieldOfView = Zoom.Apply(baseFov);

            // --- Keep the game's view-switch button working ---
            if (GameManager.flightControlsEnabled)
            {
                if (GameManager.playerInput.GetButtonDown("Center"))
                {
                    // Orbit view would bounce straight back here, so "Center" re-centres the aim instead.
                    MouseAim.Activate(aircraft, MouseAim.ViewMode.Chase, resetAim: true);
                }
                // A tap switches view; holding 1 s opens the game's camera menu (CameraStateManager, 0.35).
                else if (GameManager.playerInput.GetButtonTimedPressUp("Switch View", 0f, 1f))
                {
                    cam.SwitchState(cam.TVState);
                }
            }
            return true;
        }
    }

    /// <summary>
    /// Mouse-aim cockpit view: the game's cockpit camera runs as normal (head position,
    /// shake, G effects, view switching), then the look direction is replaced with the aim.
    /// The camera keeps the aircraft's roll, so the horizon tilts like a real cockpit.
    /// </summary>
    internal static class CockpitCamera
    {
        private static float baseFov = -1f; // the game's own cockpit FOV, before our zoom

        /// <summary>Before the game's cockpit update: hand it back its unzoomed FOV to work from.</summary>
        public static void BeforeGame(CameraStateManager cam)
        {
            if (baseFov > 0f && Zoom.Factor > 1.0001f) cam.mainCamera.fieldOfView = baseFov;
        }

        /// <summary>Undo the zoom (leaving the cockpit).</summary>
        public static void Unzoom(CameraStateManager cam)
        {
            if (baseFov > 0f && cam != null && Zoom.Factor > 1.0001f)
            {
                cam.mainCamera.fieldOfView = baseFov;
                cam.cockpitCamRender.fieldOfView = baseFov;
            }
            baseFov = -1f;
            Zoom.Reset();
        }

        /// <summary>Head rotation relative to the cockpit (smoothed).</summary>
        private static Quaternion head = Quaternion.identity;
        private static float lastHeadYaw;

        public static void Update(CameraStateManager cam)
        {
            if (cam.currentState != cam.cockpitState) return; // the game just switched away
            bool wanted = Plugin.Cfg.CockpitMouseAim.Value;
            if (!wanted || !MouseAim.CanHijack(cam, out Aircraft aircraft))
            {
                if (MouseAim.IsLive && MouseAim.Mode == MouseAim.ViewMode.Cockpit) MouseAim.Deactivate();
                return;
            }

            float dt = Time.unscaledDeltaTime;
            Transform body = aircraft.cockpit.transform;

            if (!MouseAim.IsLive || MouseAim.Aircraft != aircraft || MouseAim.Mode != MouseAim.ViewMode.Cockpit)
            {
                MouseAim.Activate(aircraft, MouseAim.ViewMode.Cockpit);
                head = Quaternion.Inverse(body.rotation) * cam.transform.rotation;
                lastHeadYaw = 0f;
                baseFov = -1f;
                Zoom.Reset();
            }
            MouseAim.MarkAlive();
            if (!GameManager.flightControlsEnabled) return; // the game doesn't move the camera then either

            // Mouse moves the aim the way it moves on screen, even when inverted.
            MouseAim.UpdateFromMouse(dt, body.rotation * head);
            if (GameManager.playerInput.GetButtonDown("Center"))
                MouseAim.Activate(aircraft, MouseAim.ViewMode.Cockpit, resetAim: true);

            // Turn the head (yaw, then pitch) relative to the cockpit, like a pilot's neck.
            // This never degenerates, unlike LookRotation(aim, aircraft.up) when the aim is overhead.
            Vector3 local = body.InverseTransformDirection(MouseAim.AimDir);
            float horiz = new Vector2(local.x, local.z).magnitude;
            float headYaw = horiz > 0.1f ? Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg : lastHeadYaw; // hold yaw near straight up
            lastHeadYaw = headYaw;
            float headPitch = Mathf.Atan2(local.y, horiz) * Mathf.Rad2Deg;
            Quaternion target = Quaternion.Euler(
                -Mathf.Clamp(headPitch + MouseAim.FreeLook.y, -89f, 89f),
                headYaw + MouseAim.FreeLook.x, 0f);

            head = Quaternion.Slerp(head, target, 1f - Mathf.Exp(-Plugin.Cfg.CockpitStiffness.Value * dt));
            cam.transform.rotation = body.rotation * head;

            // Hold-to-zoom on top of the game's FOV (scroll FOV, settings).
            baseFov = cam.mainCamera.fieldOfView;
            Zoom.Tick(dt);
            cam.mainCamera.fieldOfView = Zoom.Apply(baseFov);
            cam.cockpitCamRender.fieldOfView = cam.mainCamera.fieldOfView;
        }
    }
}
