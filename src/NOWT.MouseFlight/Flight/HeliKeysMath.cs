using System;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// The maths of the easy helicopter keys (see <see cref="HeliKeys"/>). Pure maths, no Unity, so it can be unit tested.
    ///
    /// In the game a held pitch or roll key asks a helicopter for a turning rate, and letting go only stops the
    /// turning: the lean stays, so the aircraft keeps sliding until you lean it back by hand. With keys, which are
    /// all or nothing, that is a constant balancing act. Here a held key asks for a lean angle and letting go levels.
    ///
    /// Signs are intent signs: pitch + = nose up, roll + = bank right, key + = nose up / bank right; angles in degrees,
    /// rates in deg/s, speeds in m/s. The outputs are wanted rates, which the game's fly-by-wire then flies.
    /// </summary>
    internal static class HeliKeysMath
    {
        /// <summary>Up to this forward speed letting go of the pitch key levels and stops the aircraft.</summary>
        public const float SlowSpeed = 15f;
        /// <summary>From this forward speed on letting go of the pitch key keeps the nose where it is.</summary>
        public const float FastSpeed = 35f;
        /// <summary>Lean against drift with the keys released: degrees per m/s.</summary>
        public const float DriftLean = 1.2f;
        /// <summary>Most the aircraft leans by itself to stop (deg).</summary>
        public const float MaxDriftLean = 12f;
        /// <summary>How fast the learned hover lean builds up: deg/s per m/s of drift.</summary>
        public const float TrimRate = 0.08f;
        /// <summary>Most the learned hover lean may be (deg).</summary>
        public const float MaxTrim = 6f;
        /// <summary>Only learn the hover lean below this drift (m/s): while still braking there is nothing to learn, and it would overshoot.</summary>
        public const float TrimSpeed = MaxTrim / DriftLean;
        /// <summary>Key or stick input below this counts as released.</summary>
        public const float Released = 0.05f;

        internal static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        internal static float Lerp(float a, float b, float t) => a + (b - a) * Clamp(t, 0f, 1f);
        internal static float InverseLerp(float a, float b, float v) => Clamp((v - a) / (b - a), 0f, 1f);

        /// <summary>0 = hovering or slow, 1 = in forward flight.</summary>
        public static float Cruise(float forwardSpeed) => InverseLerp(SlowSpeed, FastSpeed, forwardSpeed);

        /// <summary>
        /// How far down (deg) a tilt wing's thrust points: 90 = rotors up, 0 = rotors forward. The wing gauge counts
        /// the other way round from the nozzle gauge: its upper limit is rotors forward.
        /// </summary>
        public static float TiltThrustDown(float wingAngle, float upperLimit) => upperLimit - wingAngle;

        /// <summary>How much a tilting aircraft is still a helicopter, 1..0, by how far down its thrust points.</summary>
        public static float RotorShare(float thrustDown) => InverseLerp(20f, 45f, thrustDown);

        /// <summary>The lean (deg) that stops a drift: against it, plus the learned trim.</summary>
        public static float StopLean(float drift, float trim) => Clamp(drift * DriftLean, -MaxDriftLean, MaxDriftLean) + trim;

        /// <summary>One step of the learned lean the aircraft needs to stand still (rotor mast angle, tilted nacelles).</summary>
        public static float Trim(float trim, float drift, float dt)
            => Math.Abs(drift) > TrimSpeed ? trim : Clamp(trim + drift * TrimRate * dt, -MaxTrim, MaxTrim);

        /// <summary>
        /// Wanted pitch rate. Slow: the key sets the nose angle up to maxSlow; released, the nose goes to restAngle.
        /// Fast: the key turns the nose at up to keyRate until maxFast; released, the nose stays where it is, so a
        /// helicopter keeps cruising.
        /// </summary>
        public static float PitchRate(float key, float pitch, float restAngle, float cruise, float maxSlow, float maxFast, float response, float keyRate)
        {
            bool released = Math.Abs(key) < Released;
            float slow = response * ((released ? restAngle : key * maxSlow) - pitch);
            float fast = 0f;
            if (!released)
            {
                fast = key * keyRate;
                float room = response * ((key > 0f ? maxFast : -maxFast) - pitch);
                fast = key > 0f ? Math.Min(fast, room) : Math.Max(fast, room);
            }
            return Lerp(slow, fast, cruise);
        }

        /// <summary>
        /// Wanted roll rate: the key sets the bank angle, up to maxSlow in the hover and maxFast in forward flight;
        /// released, the aircraft goes back to restAngle (level in forward flight).
        /// </summary>
        public static float RollRate(float key, float bank, float restAngle, float cruise, float maxSlow, float maxFast, float response)
        {
            float target = Math.Abs(key) < Released ? Lerp(restAngle, 0f, cruise) : key * Lerp(maxSlow, maxFast, cruise);
            return response * (target - bank);
        }

        /// <summary>Stick (-1..1) for a wanted rate, given the rate full stick asks for and the damping on the rate itself.</summary>
        public static float Stick(float wantRate, float rate, float fullStickRate, float damping)
            => Clamp((wantRate - damping * rate) / Math.Max(fullStickRate, 1f), -1f, 1f);
    }
}
