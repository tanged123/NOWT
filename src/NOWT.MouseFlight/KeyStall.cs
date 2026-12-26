using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Stall protection for jets flown with the keys, where the game's own limiter is too weak to give any (see
    /// <see cref="KeyStallMath"/>). Only the player's pull is held back, and only near the stall. Switching the aircraft's
    /// Stability Assist off switches this off too: that is asking for the full pull.
    /// </summary>
    internal static class KeyStall
    {
        private const float MinSpeed = 15f, RateSmoothing = 0.05f;

        private static Aircraft last;
        private static float lastTick, prevAoa, aoaRate;

        /// <summary>Limits a held pull. pitch is the player's stick in the game's sign (+ = nose down).</summary>
        public static void Apply(Aircraft ac, bool jetFlight, ref float pitch)
        {
            if (!Plugin.Cfg.KeyStallProtection.Value || !jetFlight || !ac.flightAssist || ac.speed < MinSpeed) return;
            ControlsFilter cf = ac.GetControlsFilter();
            Telemetry.FbwInfo fi = Telemetry.Fbw(ac, cf, cf != null ? cf.GetFlyByWire() : null);
            if (fi == null || !fi.Enabled || !KeyStallMath.WeakLimiter(fi.AlphaLimiterStrength)) return;

            Transform t = ac.cockpit.transform;
            Vector3 v = t.InverseTransformDirection(ac.rb.velocity);
            float noseUpRate = -t.InverseTransformDirection(ac.rb.angularVelocity).x * Mathf.Rad2Deg;
            float aoa = StallGuard.AngleOfAttack(v.z, v.y);

            float dt = Time.fixedDeltaTime;
            if (ac != last || Time.fixedTime - lastTick > dt * 1.5f) { last = ac; aoaRate = 0f; }
            else aoaRate = Mathf.Lerp(aoaRate, StallGuard.DeltaAngle(prevAoa, aoa) / dt, 1f - Mathf.Exp(-dt / RateSmoothing));
            prevAoa = aoa;
            lastTick = Time.fixedTime;

            float fullRate = Telemetry.FbwPitchK(fi, ac.speed, ac.GetAirDensity(), assist: true);
            float noseUp = KeyStallMath.MaxNoseUp(aoa, aoaRate, noseUpRate, Instructor.ComputeAoaLimit(ac, fi), fullRate);
            pitch = Mathf.Max(pitch, -noseUp);
        }
    }
}
