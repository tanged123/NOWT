using System;

namespace NOWT.MouseFlight
{
    /// <summary>What mouse aim does once the aircraft is deep in a stall.</summary>
    internal enum StallRecoveryMode
    {
        /// <summary>Mouse aim stops chasing the mark and flies the recovery: push to unload, stop the spin, then hand back.</summary>
        Auto,
        /// <summary>Mouse aim lets go of the stick (neutral) until the aircraft is flying again; keys and stick still work.</summary>
        Release,
        /// <summary>No recovery: mouse aim keeps chasing the mark (the old behaviour).</summary>
        Off,
    }

    /// <summary>
    /// Angle-of-attack maths and the stall recovery state. Pure maths, no Unity, so it can be unit tested.
    ///
    /// Why it exists: the AoA limits in both controllers only ran while the aircraft moved forward faster than
    /// 20 m/s, and the instructor read the AoA as 0 below 1 m/s of forward speed. Past ~70 deg of AoA at stall
    /// speeds the forward component of the velocity drops under that, so the protection switched itself off
    /// exactly when it was needed, and mouse aim kept holding the nose on the mark: a deep stall it never left.
    ///
    /// The guard works on the full-range AoA (valid at any attitude, -180..180), so it sees a stall at 94 deg
    /// or a tail slide at 170 deg. Past the AoA limit plus a margin it takes over; once the AoA is back under
    /// the limit for a moment it hands control back smoothly.
    ///
    /// Signs: + AoA = the air comes from below the nose (nose above the flight path). Outputs are in
    /// "intent" signs like the controllers: + = nose up / roll right / nose right.
    /// </summary>
    internal sealed class StallGuard
    {
        /// <summary>Below this airspeed (m/s) the AoA is too noisy to start a recovery on.</summary>
        public const float MinSpeed = 8f;
        /// <summary>The stall must last this long (s) before the guard takes over (ignores one-tick spikes).</summary>
        public const float EnterDelay = 0.1f;
        /// <summary>The AoA must stay under the limit this long (s) before control is handed back.</summary>
        public const float ExitDelay = 0.4f;
        /// <summary>Time (s) the takeover blends in over.</summary>
        public const float BlendIn = 0.1f;
        /// <summary>Time (s) control blends back to mouse aim over after the recovery.</summary>
        public const float BlendOut = 0.6f;

        /// <summary>Recovery push: full nose-down stick this many degrees past the recovery target AoA.</summary>
        public const float FullPushError = 15f;
        /// <summary>Recovery pitch damping: stick per deg/s of nose rate (keeps the push from tumbling it over).</summary>
        public const float PitchDamping = 0.01f;
        /// <summary>Recovery roll damping: stick per deg/s of roll rate. Wings are not rolled while stalled.</summary>
        public const float RollDamping = 0.01f;
        /// <summary>Recovery yaw damping (anti-spin rudder): stick per deg/s of yaw rate.</summary>
        public const float YawDamping = 0.03f;

        private float enterTimer, exitTimer;

        /// <summary>True while the aircraft is in a stall the guard is recovering from.</summary>
        public bool Stalled { get; private set; }

        /// <summary>How much the recovery owns the stick, 0 (mouse aim) .. 1 (recovery). Blends in and out.</summary>
        public float Weight { get; private set; }

        /// <summary>
        /// Full-range angle of attack (deg, -180..180) from the velocity in the body frame: forward (along the
        /// nose) and up (out of the canopy). 0 when the aircraft is not moving.
        /// </summary>
        public static float AngleOfAttack(float vForward, float vUp)
        {
            if (vForward * vForward + vUp * vUp < 1e-6f) return 0f;
            return (float)(Math.Atan2(-vUp, vForward) * 180.0 / Math.PI);
        }

        /// <summary>Signed difference b - a between two angles (deg), wrapped to -180..180.</summary>
        public static float DeltaAngle(float a, float b)
        {
            float d = (b - a) % 360f;
            if (d > 180f) d -= 360f;
            else if (d < -180f) d += 360f;
            return d;
        }

        /// <summary>The AoA past which the guard starts a recovery: the controller's AoA limit plus the margin.</summary>
        public static float TriggerAoA(float aoaLimit, float margin) => Math.Max(aoaLimit, 5f) + Math.Max(margin, 0f);

        /// <summary>Forget everything (new aircraft, guard switched off).</summary>
        public void Reset() { Stalled = false; Weight = 0f; enterTimer = exitTimer = 0f; }

        /// <summary>
        /// One physics tick. active = false where a stall can't be judged (ground, hover, helicopter, guard off):
        /// the guard lets go. Returns Weight.
        /// </summary>
        public float Update(float dt, float aoa, float speed, float aoaLimit, float margin, bool active)
        {
            if (dt <= 0f) return Weight;
            if (!active) { Stalled = false; enterTimer = exitTimer = 0f; }
            else
            {
                float absAoa = Math.Abs(aoa);
                float trigger = TriggerAoA(aoaLimit, margin);
                if (!Stalled)
                {
                    enterTimer = speed >= MinSpeed && absAoa > trigger ? enterTimer + dt : 0f;
                    if (enterTimer >= EnterDelay) { Stalled = true; exitTimer = 0f; }
                }
                else
                {
                    // Recovered once the wing is flying again: AoA back under the controller's own limit. At
                    // near-zero airspeed the AoA means nothing, so a tail slide stays a stall until it gets going.
                    exitTimer = speed >= MinSpeed && absAoa < Math.Max(aoaLimit, 5f) ? exitTimer + dt : 0f;
                    if (exitTimer >= ExitDelay) { Stalled = false; enterTimer = 0f; }
                }
            }

            float rate = Stalled ? dt / BlendIn : -dt / BlendOut;
            Weight = Clamp(Weight + rate, 0f, 1f);
            return Weight;
        }

        /// <summary>
        /// Pitch stick (+ = nose up) for the recovery: push the nose toward the flight path until the AoA is
        /// down at the target, damped by the nose rate. Full push is allowed: unloading is the recovery.
        /// </summary>
        public static float RecoveryPitch(float aoa, float noseUpRate, float targetAoA)
        {
            float target = aoa >= 0f ? targetAoA : -targetAoA;
            float push = -(aoa - target) / FullPushError;
            return Clamp(push - PitchDamping * noseUpRate, -1f, 1f);
        }

        /// <summary>Roll stick (+ = right) for the recovery: only stop the roll; banking a stalled wing drops it.</summary>
        public static float RecoveryRoll(float rollRightRate) => Clamp(-RollDamping * rollRightRate, -1f, 1f);

        /// <summary>Rudder (+ = nose right) for the recovery: oppose the yaw rate, so a stall doesn't turn into a spin.</summary>
        public static float RecoveryYaw(float yawRightRate) => Clamp(-YawDamping * yawRightRate, -1f, 1f);

        internal static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
