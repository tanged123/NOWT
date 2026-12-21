using System;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Three values, one per aircraft axis, in the aircraft's own frame (Unity's: x right, y up, z forward).
    /// For angles: x = pitch, y = yaw, z = roll.
    /// </summary>
    internal struct Axes
    {
        public float X, Y, Z;

        public Axes(float x, float y, float z) { X = x; Y = y; Z = z; }

        public static readonly Axes Zero = new Axes(0f, 0f, 0f);

        public Axes Times(Axes k) => new Axes(X * k.X, Y * k.Y, Z * k.Z);
        public Axes Times(float k) => new Axes(X * k, Y * k, Z * k);

        /// <summary>Each value held within -limit..+limit.</summary>
        public Axes Clamped(float limit)
        {
            limit = Math.Max(0f, limit);
            return new Axes(InertiaMath.Clamp(X, limit), InertiaMath.Clamp(Y, limit), InertiaMath.Clamp(Z, limit));
        }

        public override string ToString() => $"({X:0.###}, {Y:0.###}, {Z:0.###})";
    }

    /// <summary>
    /// The game-free maths behind NOWT's camera inertia (unit tested in tests/NOWT.Tests).
    ///
    /// Head lag: the pilot's head is a mass on a spring. When the aircraft starts to roll, pitch or yaw, the head
    /// keeps pointing where it was for a moment, then catches up; when the turn stops it settles back. So a fast
    /// roll tilts the horizon less at first and the view eases into it. In a steady turn at rate w the head trails
    /// by w x lag time, the same as a critically damped follower of the airframe.
    ///
    /// G shift: the head (or the chase camera) is pushed the opposite way to the aircraft's acceleration: down
    /// under positive G, up under negative G, forward when braking, back under afterburner, sideways when
    /// slipping. 1 G straight and level (sitting still) is the rest position.
    /// </summary>
    internal static class InertiaMath
    {
        /// <summary>Standard gravity, m/s².</summary>
        public const float G = 9.81f;

        /// <summary>The head is never left further behind than this, degrees per axis (keeps the state sane on teleports).</summary>
        public const float MaxLagState = 90f;

        /// <summary>Longest sub-step of the head lag, seconds.</summary>
        public const float MaxSubStep = 1f / 480f;

        /// <summary>Shortest lag/response time the settings allow, seconds.</summary>
        public const float MinTime = 0.02f;

        /// <summary>
        /// Moves value towards target like a critically damped spring that takes about smoothTime to get there,
        /// with no overshoot; velocity carries over between calls. Stable for any dt (closed-form approximation).
        /// </summary>
        public static float Damp(float value, float target, ref float velocity, float smoothTime, float dt)
        {
            if (dt <= 0f) return value;
            float omega = 2f / Math.Max(MinTime, smoothTime);
            float x = omega * dt;
            float decay = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
            float change = value - target;
            float temp = (velocity + omega * change) * dt;
            velocity = (velocity - omega * temp) * decay;
            float result = target + (change + temp) * decay;
            // Never pass the target (the approximation can, a little, on very long steps).
            if (change != 0f && (change < 0f) == (result > target))
            {
                result = target;
                velocity = 0f;
            }
            return result;
        }

        /// <summary>
        /// Head lag. Step it once per frame with the aircraft's turn rate; Angle is then how far the head is
        /// turned relative to the aircraft (opposite to the turn while it lags behind).
        /// </summary>
        internal sealed class HeadLag
        {
            /// <summary>Head angle relative to the aircraft, degrees (x pitch, y yaw, z roll).</summary>
            public Axes Angle;

            private Axes headRate; // the head's own turn rate, deg/s

            public void Reset()
            {
                Angle = Axes.Zero;
                headRate = Axes.Zero;
            }

            /// <param name="bodyRate">The aircraft's turn rate in its own frame, deg/s.</param>
            /// <param name="lagTime">How long the head takes to catch up, seconds.</param>
            /// <param name="dt">Frame time, seconds.</param>
            public Axes Step(Axes bodyRate, float lagTime, float dt)
            {
                if (dt <= 0f) return Angle;
                // Short sub-steps so the result doesn't depend on the frame rate (the aircraft turning and the
                // head following happen together, not one after the other).
                int n = Math.Min(64, (int)Math.Ceiling(dt / MaxSubStep));
                float h = dt / n;
                for (int i = 0; i < n; i++)
                {
                    Angle = new Axes(
                        Axis(Angle.X, ref headRate.X, bodyRate.X, lagTime, h),
                        Axis(Angle.Y, ref headRate.Y, bodyRate.Y, lagTime, h),
                        Axis(Angle.Z, ref headRate.Z, bodyRate.Z, lagTime, h));
                }
                return Angle;
            }

            private static float Axis(float angle, ref float headRate, float bodyRate, float lagTime, float dt)
            {
                angle -= bodyRate * dt;                                  // the aircraft turns under the head...
                angle = Damp(angle, 0f, ref headRate, lagTime, dt);      // ...and the head turns back to it
                if (Math.Abs(angle) > MaxLagState)
                {
                    angle = Clamp(angle, MaxLagState);
                    headRate = bodyRate; // pinned: carried round with the aircraft
                }
                return angle;
            }
        }

        /// <summary>
        /// G shift: an offset that follows the aircraft's acceleration (in G, its own frame) with a short delay,
        /// pushed the opposite way. Offset = -(load - 1 G up) x perG, each axis held within max.
        /// </summary>
        internal sealed class GShift
        {
            public Axes Offset;
            private Axes rate;

            public void Reset()
            {
                Offset = Axes.Zero;
                rate = Axes.Zero;
            }

            /// <param name="load">Felt acceleration in G in the aircraft's frame (1 G up when sitting still).</param>
            /// <param name="perG">Offset per G of change from resting.</param>
            /// <param name="max">Largest offset per axis.</param>
            /// <param name="responseTime">How quickly the offset follows, seconds.</param>
            public Axes Step(Axes load, float perG, float max, float responseTime, float dt)
            {
                if (dt <= 0f) return Offset;
                Axes target = Rested(load).Times(-perG).Clamped(max);
                Offset = new Axes(
                    Damp(Offset.X, target.X, ref rate.X, responseTime, dt),
                    Damp(Offset.Y, target.Y, ref rate.Y, responseTime, dt),
                    Damp(Offset.Z, target.Z, ref rate.Z, responseTime, dt)).Clamped(max);
                return Offset;
            }
        }

        /// <summary>The load minus the 1 G up you feel sitting still: zero in straight and level flight.</summary>
        public static Axes Rested(Axes load) => new Axes(load.X, load.Y - 1f, load.Z);

        /// <summary>
        /// Felt acceleration in G (what a seat or accelerometer measures) from the acceleration in m/s²:
        /// acceleration minus gravity, so 1 G up when not accelerating. World frame, y up.
        /// </summary>
        public static Axes FeltLoad(Axes accelWorld) => new Axes(accelWorld.X / G, (accelWorld.Y + G) / G, accelWorld.Z / G);

        /// <summary>
        /// One step of a first-order low-pass filter (time constant tau). Used on acceleration taken from
        /// velocity changes, which only change on physics steps, so per-frame values come in spikes.
        /// </summary>
        public static float LowPass(float filtered, float raw, float tau, float dt)
        {
            if (dt <= 0f) return filtered;
            if (tau <= 0f) return raw;
            float k = 1f - (float)Math.Exp(-dt / tau);
            return filtered + (raw - filtered) * k;
        }

        /// <summary>The camera's lag offset: head angle times each axis' strength (0..1), each axis held within maxDeg.</summary>
        public static Axes Shaped(Axes lag, Axes strength, float maxDeg) => lag.Times(strength).Clamped(maxDeg);

        public static float Clamp(float v, float limit) => v < -limit ? -limit : v > limit ? limit : v;
    }
}
