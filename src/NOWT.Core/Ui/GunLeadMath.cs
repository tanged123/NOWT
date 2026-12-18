using System;

namespace NOWT
{
    /// <summary>
    /// Gun lead for the third-person gun pip: where to point the gun so its rounds meet a moving target.
    ///
    /// The rounds fly the way the game's own bullets and its first-person pip assume (BulletSim, AimAssist):
    /// they leave at the shooter's velocity plus the muzzle velocity along the barrel, gravity pulls them
    /// down at 9.81 x gravMult, and drag slows them by |v|² x dragCoef / muzzleVelocity. The target is
    /// predicted on a constant acceleration. Game-free (no Unity types), so it is unit tested.
    ///
    /// Solve iterates: guess the time of flight, predict where the target will be, fly a round towards the
    /// current aim point until it reaches the target's range, and move the aim point by however far the round
    /// passed from the predicted target. It converges in a few passes for any gun and range the game uses.
    /// </summary>
    internal static class GunLeadMath
    {
        /// <summary>A plain 3D vector (Unity axes: y is up), so this file needs no Unity types.</summary>
        public readonly struct Vec
        {
            public readonly double X, Y, Z;

            public Vec(double x, double y, double z) { X = x; Y = y; Z = z; }

            public static readonly Vec Zero = new Vec(0, 0, 0);

            public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
            public Vec Normalized { get { double l = Length; return l > 1e-9 ? this / l : Zero; } }

            public static Vec operator +(Vec a, Vec b) => new Vec(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static Vec operator -(Vec a, Vec b) => new Vec(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static Vec operator *(Vec a, double k) => new Vec(a.X * k, a.Y * k, a.Z * k);
            public static Vec operator /(Vec a, double k) => new Vec(a.X / k, a.Y / k, a.Z / k);
            public static double Dot(Vec a, Vec b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

            public override string ToString() => $"({X:0.##}, {Y:0.##}, {Z:0.##})";
        }

        /// <summary>The gun's rounds.</summary>
        public readonly struct Ballistics
        {
            public readonly double MuzzleVelocity, DragCoef, GravMult;

            public Ballistics(double muzzleVelocity, double dragCoef, double gravMult)
            {
                MuzzleVelocity = muzzleVelocity; DragCoef = dragCoef; GravMult = gravMult;
            }
        }

        /// <summary>A lead solution.</summary>
        public readonly struct Solution
        {
            /// <summary>Where to point the gun: the round fired at this point meets the target.</summary>
            public readonly Vec AimPoint;
            /// <summary>Where the target will be when the round gets there.</summary>
            public readonly Vec Intercept;
            /// <summary>Seconds from firing to the meeting.</summary>
            public readonly double TimeOfFlight;

            public Solution(Vec aimPoint, Vec intercept, double timeOfFlight)
            {
                AimPoint = aimPoint; Intercept = intercept; TimeOfFlight = timeOfFlight;
            }
        }

        public const double Gravity = 9.81;

        /// <summary>Passes of the aim correction. Three or four are enough; the rest is margin.</summary>
        public const int Passes = 6;

        /// <summary>Longest time of flight considered: rounds still in the air after this never count.</summary>
        public const double MaxTimeOfFlight = 8.0;

        /// <summary>
        /// The aim point for a round from <paramref name="gun"/> (moving at <paramref name="gunVelocity"/>) to meet a
        /// target at <paramref name="target"/> moving at <paramref name="targetVelocity"/> and accelerating at
        /// <paramref name="targetAccel"/>. False when there is no solution: no muzzle velocity, or the rounds
        /// can't reach the target's range within <see cref="MaxTimeOfFlight"/>.
        /// </summary>
        public static bool Solve(Vec gun, Vec gunVelocity, Vec target, Vec targetVelocity, Vec targetAccel, Ballistics b, out Solution solution)
        {
            solution = default;
            if (!(b.MuzzleVelocity > 1.0)) return false;

            double t = (target - gun).Length / b.MuzzleVelocity;
            Vec intercept = Predict(target, targetVelocity, targetAccel, t);
            Vec aim = intercept;
            for (int pass = 0; pass < Passes; pass++)
            {
                Vec toIntercept = intercept - gun;
                double range = toIntercept.Length;
                if (range < 1.0) { solution = new Solution(intercept, intercept, 0); return true; }
                if (!Fly(gun, gunVelocity, (aim - gun).Normalized, toIntercept / range, range, b, out Vec at, out double tof)) return false;
                t = tof;
                intercept = Predict(target, targetVelocity, targetAccel, t);
                aim = aim + (intercept - at); // move the aim by the miss
            }
            solution = new Solution(aim, intercept, t);
            return true;
        }

        /// <summary>Where a target starting at p with velocity v and acceleration a is after t seconds.</summary>
        public static Vec Predict(Vec p, Vec v, Vec a, double t) => p + v * t + a * (0.5 * t * t);

        /// <summary>
        /// Flies one round fired along <paramref name="dir"/> until it has gone <paramref name="range"/> metres along
        /// <paramref name="along"/> (the line to the target). Returns where it crosses that distance and when.
        /// </summary>
        public static bool Fly(Vec gun, Vec gunVelocity, Vec dir, Vec along, double range, Ballistics b, out Vec at, out double tof)
        {
            Vec pos = gun;
            Vec vel = gunVelocity + dir * b.MuzzleVelocity;
            double g = Gravity * b.GravMult;
            double drag = b.DragCoef / b.MuzzleVelocity;
            // About 60 steps over the expected flight, between 5 ms and 50 ms each.
            double dt = Math.Max(0.005, Math.Min(0.05, range / b.MuzzleVelocity / 60.0));
            double t = 0, done = 0;
            while (t < MaxTimeOfFlight)
            {
                double speed = vel.Length;
                Vec accel = new Vec(0, -g, 0) - vel * (drag * speed);
                Vec next = pos + vel * dt + accel * (0.5 * dt * dt);
                double nextDone = Vec.Dot(next - gun, along);
                if (nextDone >= range)
                {
                    double f = nextDone > done ? (range - done) / (nextDone - done) : 1.0;
                    at = pos + (next - pos) * f;
                    tof = t + dt * f;
                    return true;
                }
                if (nextDone <= done && t > 0.5) break; // the round is no longer closing (dropped away, or too slow)
                vel = vel + accel * dt;
                pos = next;
                done = nextDone;
                t += dt;
            }
            at = pos;
            tof = t;
            return false;
        }
    }
}
