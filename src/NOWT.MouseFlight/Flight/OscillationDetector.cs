using System;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Oscillation guard for one axis. Pure maths, no Unity, so it can be unit tested.
    ///
    /// Aircraft with very strong controls (agile mods, vectored thrust, reaction jets) can rock under gains
    /// tuned for stock aircraft. Count fast reversals of the axis rate; while they keep coming (more than
    /// <see cref="FlipLimit"/> inside the ~1.5 s memory, i.e. faster than about 1 Hz) turn that axis down,
    /// then recover slowly once it is calm.
    /// </summary>
    internal sealed class OscillationDetector
    {
        /// <summary>Reversals counted inside the memory that mean "rocking".</summary>
        public const float FlipLimit = 3f;
        /// <summary>Memory of the reversal count (s).</summary>
        public const float Memory = 1.5f;
        /// <summary>Lowest gain factor the guard turns an axis down to.</summary>
        public const float MinGain = 0.25f;
        /// <summary>How fast the gain falls while rocking (1/s, exponential).</summary>
        public const float BackOff = 1.2f;
        /// <summary>How fast the gain recovers while calm (per second, linear: ~40 s from the floor).</summary>
        public const float Recover = 0.02f;

        private readonly float threshold;
        private float last;

        /// <summary>A detector that counts reversals of rates faster than threshold (deg/s) either way.</summary>
        public OscillationDetector(float threshold) { this.threshold = threshold; }

        /// <summary>Reversals inside the memory (decays with time).</summary>
        public float Flips { get; private set; }

        /// <summary>Gain factor for the axis, MinGain..1.</summary>
        public float Gain { get; private set; } = 1f;

        /// <summary>True while the axis is rocking.</summary>
        public bool Rocking => Flips > FlipLimit;

        /// <summary>
        /// One tick. active = mouse aim is steering (reversals while the player flies don't count).
        /// enabled = false resets the gain to 1. Returns Gain.
        /// </summary>
        public float Update(float dt, float rate, bool active, bool enabled = true)
        {
            if (!enabled || dt <= 0f) { Gain = 1f; Flips = 0f; return Gain; }
            Flips *= (float)Math.Exp(-dt / Memory);
            bool big = Math.Abs(rate) > threshold;
            if (active && big && Math.Abs(last) > threshold && Math.Sign(rate) != Math.Sign(last)) Flips += 1f;
            if (big) last = rate;

            Gain = Rocking
                ? Math.Max(MinGain, Gain * (float)Math.Exp(-dt * BackOff))
                : Math.Min(1f, Gain + dt * Recover);
            return Gain;
        }
    }
}
