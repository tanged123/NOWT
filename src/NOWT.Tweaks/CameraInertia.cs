using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Camera inertia ("4. Camera Inertia"), after JUSTJ7780's Inertia mod (cockpit roll lag) and taken further.
    ///
    /// Cockpit: the view lags behind the aircraft's roll, pitch and yaw like a head with weight
    /// (<see cref="InertiaMath.HeadLag"/>). The game already moves the head with G (its cockpit camera inertia
    /// option), so that part is left to it.
    /// Chase: the camera drifts against the aircraft's acceleration, so the aircraft moves in the frame when you
    /// pull, brake or slip (<see cref="InertiaMath.GShift"/>); NOWT's level-horizon mouse aim chase camera also
    /// sways into rolls.
    ///
    /// Both camera states read the camera's own pose back each frame (the game lerps from the current rotation and
    /// position), so the offset added after a frame's update is taken off again before the next one: the game and
    /// NOWT's mouse aim always see the camera without it. Prefixes run first and postfixes last, after
    /// NOWT-MouseFlight's own camera code.
    /// </summary>
    internal static class CameraInertia
    {
        /// <summary>Time constant of the filter on acceleration taken from physics-step velocity changes, seconds.</summary>
        private const float AccelFilter = 0.05f;

        // --- Cockpit ---
        private static readonly InertiaMath.HeadLag head = new InertiaMath.HeadLag();
        private static Quaternion cockpitApplied = Quaternion.identity; // added to cam.transform.localRotation
        private static bool cockpitOn;

        // --- Chase ---
        private static readonly InertiaMath.HeadLag chaseRoll = new InertiaMath.HeadLag();
        private static readonly InertiaMath.GShift drift = new InertiaMath.GShift();
        private static Vector3 chaseAppliedPos;                       // added to the camera, in the pivot's frame
        private static Quaternion chaseAppliedRot = Quaternion.identity; // added to cam.transform.localRotation
        private static bool chaseOn;
        private static Rigidbody accelBody;
        private static Vector3 velocityPrev, accelFiltered;
        private static bool haveVelocity;

        private static bool Allowed() => Plugin.AllowedHere() && !ModCompat.AcesHigh.IntroCinematic;

        private static bool HeadTracking => PlayerSettings.useTrackIR && PlayerSettings.headTrackerType != 0;

        private static Vector3 ToVector(Axes a) => new Vector3(a.X, a.Y, a.Z);
        private static Axes ToAxes(Vector3 v) => new Axes(v.x, v.y, v.z);

        /// <summary>Small rotation (degrees about the local x, y, z axes) as one quaternion.</summary>
        private static Quaternion Small(Axes deg) =>
            Quaternion.AngleAxis(deg.Z, Vector3.forward) * Quaternion.AngleAxis(deg.X, Vector3.right) * Quaternion.AngleAxis(deg.Y, Vector3.up);

        /// <summary>A body's turn rate in its own frame, deg/s.</summary>
        private static Axes LocalRate(Rigidbody rb, Transform frame) =>
            ToAxes(frame.InverseTransformDirection(rb.angularVelocity) * Mathf.Rad2Deg);

        // ================= Cockpit =================

        [HarmonyPatch(typeof(CameraCockpitState), nameof(CameraCockpitState.UpdateState))]
        internal static class CockpitUpdate
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(CameraStateManager cam) => UndoCockpit(cam);

            [HarmonyPriority(Priority.Last)]
            private static void Postfix(CameraStateManager cam) => ApplyCockpit(cam);
        }

        [HarmonyPatch(typeof(CameraCockpitState), nameof(CameraCockpitState.LeaveState))]
        internal static class CockpitLeave
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(CameraStateManager cam)
            {
                UndoCockpit(cam);
                head.Reset();
            }
        }

        private static void UndoCockpit(CameraStateManager cam)
        {
            if (!cockpitOn || cam == null) return;
            cockpitOn = false;
            Transform t = cam.transform;
            t.localRotation = Quaternion.Inverse(cockpitApplied) * t.localRotation;
            cockpitApplied = Quaternion.identity;
        }

        private static void ApplyCockpit(CameraStateManager cam)
        {
            var cfg = Plugin.Cfg;
            if (cam == null || cam.currentState != cam.cockpitState || CameraStateManager.cameraMode != CameraMode.cockpit
                || !cfg.CockpitInertia.Value || (HeadTracking && !cfg.InertiaWithTrackIR.Value) || !Allowed())
            {
                head.Reset();
                return;
            }
            if (!(cam.followingUnit is Aircraft aircraft) || aircraft.disabled) { head.Reset(); return; }
            Rigidbody rb = aircraft.CockpitRB();
            Transform frame = cam.cameraPivot != null ? cam.cameraPivot : aircraft.cockpit.transform;
            if (rb == null || frame == null) { head.Reset(); return; }

            // Scaled time: the head freezes with a paused game and moves in slow motion with it.
            Axes lag = head.Step(LocalRate(rb, frame), cfg.CockpitLagTime.Value, Time.deltaTime);
            Axes shaped = InertiaMath.Shaped(lag,
                new Axes(cfg.CockpitPitchLag.Value, cfg.CockpitYawLag.Value, cfg.CockpitRollLag.Value),
                cfg.CockpitMaxLagAngle.Value);

            // The camera's local rotation is relative to the pivot, which sits on the cockpit with no rotation of its
            // own, so rotating in the parent frame turns the head relative to the aircraft.
            cockpitApplied = Small(shaped);
            cam.transform.localRotation = cockpitApplied * cam.transform.localRotation;
            cockpitOn = true;
        }

        // ================= Chase =================

        [HarmonyPatch(typeof(CameraChaseState), nameof(CameraChaseState.UpdateState))]
        internal static class ChaseUpdate
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(CameraStateManager cam) => UndoChase(cam);

            // Runs also when NOWT-MouseFlight's prefix replaced the game's chase camera.
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(CameraStateManager cam) => ApplyChase(cam);
        }

        [HarmonyPatch(typeof(CameraChaseState), nameof(CameraChaseState.FixedUpdateState))]
        internal static class ChaseFixed
        {
            private static void Postfix(CameraStateManager cam) => SampleAccel(cam);
        }

        [HarmonyPatch(typeof(CameraChaseState), nameof(CameraChaseState.LeaveState))]
        internal static class ChaseLeave
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(CameraStateManager cam)
            {
                UndoChase(cam);
                ResetChase();
            }
        }

        private static void ResetChase()
        {
            chaseRoll.Reset();
            drift.Reset();
            haveVelocity = false;
            accelFiltered = Vector3.zero;
            accelBody = null;
        }

        /// <summary>Acceleration of the followed body, once per physics step (velocity only changes then).</summary>
        private static void SampleAccel(CameraStateManager cam)
        {
            Rigidbody rb = cam != null ? cam.followingRB : null;
            float dt = Time.fixedDeltaTime;
            if (rb == null || dt <= 0f) { haveVelocity = false; return; }
            Vector3 v = rb.linearVelocity;
            if (!haveVelocity || rb != accelBody)
            {
                accelBody = rb;
                velocityPrev = v;
                accelFiltered = Vector3.zero;
                haveVelocity = true;
                return;
            }
            Vector3 raw = (v - velocityPrev) / dt;
            velocityPrev = v;
            float k = 1f - Mathf.Exp(-dt / AccelFilter);
            accelFiltered += (Vector3.ClampMagnitude(raw, 50f * InertiaMath.G) - accelFiltered) * k;
        }

        private static void UndoChase(CameraStateManager cam)
        {
            if (!chaseOn || cam == null) return;
            chaseOn = false;
            Transform t = cam.transform;
            t.localRotation = t.localRotation * Quaternion.Inverse(chaseAppliedRot);
            if (cam.cameraPivot != null) t.position -= cam.cameraPivot.TransformVector(chaseAppliedPos);
            chaseAppliedRot = Quaternion.identity;
            chaseAppliedPos = Vector3.zero;
        }

        /// <summary>
        /// The drift, cut short so the camera stays out of terrain and buildings and above the sea, the same
        /// protection the game's and NOWT's chase cameras give the undrifted position.
        /// </summary>
        private static Vector3 KeepClear(Vector3 pivot, Vector3 camera, Vector3 drift)
        {
            Vector3 desired = camera + drift;
            Vector3 offset = desired - pivot;
            if (Physics.Linecast(pivot, desired, out RaycastHit hit, PhysicsLayers.StaticsMask))
                desired = pivot + offset.normalized * Mathf.Max(hit.distance - 1.5f, 1f);
            float minY = Mathf.Min(Datum.LocalSeaY + 0.5f, camera.y); // never push it below where it already is
            if (desired.y < minY) desired.y = minY;
            return desired - camera;
        }

        private static void ApplyChase(CameraStateManager cam)
        {
            var cfg = Plugin.Cfg;
            if (cam == null || cam.currentState != cam.chaseState || CameraStateManager.cameraMode != CameraMode.chase
                || !cfg.ChaseInertia.Value || !Allowed())
            {
                ResetChase();
                return;
            }
            Rigidbody rb = cam.followingRB;
            Transform pivot = cam.cameraPivot;
            if (rb == null || pivot == null || !haveVelocity) return;

            float dt = Time.deltaTime, time = cfg.ChaseInertiaTime.Value;
            Transform body = rb.transform;

            // G drift: the felt load in the aircraft's frame pushes the camera the other way, scaled by its distance.
            Vector3 feltWorld = ToVector(InertiaMath.FeltLoad(ToAxes(accelFiltered)));
            Axes load = ToAxes(body.InverseTransformDirection(feltWorld));
            float dist = Vector3.Distance(cam.transform.position, pivot.position);
            Axes off = drift.Step(load, cfg.ChaseDriftPerG.Value * 0.01f, cfg.ChaseMaxDrift.Value * 0.01f, time, dt);
            Vector3 world = body.TransformDirection(ToVector(off)) * dist;

            // Roll sway, only on NOWT's level-horizon mouse aim chase camera (the game's own rolls with the aircraft).
            float sway = 0f;
            if (Bridge.MouseAimLive())
            {
                Axes lag = chaseRoll.Step(LocalRate(rb, body), time, dt);
                sway = InertiaMath.Clamp(-lag.Z * cfg.ChaseRollSway.Value, cfg.ChaseMaxSwayAngle.Value);
            }
            else chaseRoll.Reset();

            Transform t = cam.transform;
            world = KeepClear(pivot.position, t.position, world);
            chaseAppliedPos = pivot.InverseTransformVector(world);
            t.position += world;
            chaseAppliedRot = Quaternion.AngleAxis(sway, Vector3.forward);
            t.localRotation = t.localRotation * chaseAppliedRot;
            chaseOn = true;
        }
    }
}
