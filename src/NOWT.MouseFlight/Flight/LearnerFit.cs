namespace NOWT.MouseFlight
{
    /// <summary>
    /// The Learner's least-squares fit of one axis in one speed bin, and the checks that decide whether the
    /// fit is believable. Pure maths, no Unity, so it can be unit tested.
    ///
    /// Model: d(rate)/dt = A * u - B * rate. A = deg/s^2 of angular acceleration per unit of stick,
    /// B = damping (1/s). Steady rate per unit stick = A / B, response time = 1 / B.
    /// </summary>
    internal static class LearnerFit
    {
        public const int Pitch = 0, Roll = 1, Yaw = 2;

        /// <summary>Fewest (forgetting-weighted) samples a bin needs before it is fitted.</summary>
        public const double MinSamples = 150;

        // Bounds on a believable fit, per axis (pitch, roll, yaw).
        //
        // MaxA / MaxB used to be 3000 / 5000 / 300 and 12. Agile aircraft are well past that at speed: the
        // FS-20 rolls with A ~ 8000, B ~ 19 at 400 m/s, the Aryx LightFighter A ~ 5200, B ~ 19 at 325 m/s
        // (both fitted cleanly, steady roll rate 270-430 deg/s). Those fits were thrown away, the controller
        // fell back to a weaker neighbour or the stock default (A 800, B 3), and the roll rate loop then asked
        // for up to ten times the stick the aircraft needed: the wobble on agile planes.
        // The checks that catch the bad fits are MinB and MaxSteady (a tiny or negative B, i.e. weathervaning
        // and roll coupling read as damping), and they stay as they were.
        public static readonly float[] MinA = { 10f, 60f, 15f };
        public static readonly float[] MaxA = { 12000f, 20000f, 300f };
        public static readonly float[] MinB = { 0.2f, 0.8f, 0.8f };
        public const float MaxB = 40f;
        public static readonly float[] MaxSteady = { 1000f, 600f, 120f };

        /// <summary>
        /// Fit A and B from the weighted sums for x = (u, -w), y = dw/dt: Suu = sum u^2, Suw = sum -u w,
        /// Sww = sum w^2, Suy = sum u y, Swy = sum -w y, n = sample weight. False if there is too little data,
        /// the stick hardly moved, input and rate aren't independent enough, or the result isn't believable.
        /// </summary>
        public static bool Solve(int axis, double Suu, double Suw, double Sww, double Suy, double Swy, double n,
            out float A, out float B)
        {
            A = B = 0f;
            if (n < MinSamples || Suu / n < 0.002) return false;
            double det = Suu * Sww - Suw * Suw;
            if (det <= 1e-6 * Suu * Sww) return false;
            double a = (Suy * Sww - Swy * Suw) / det;
            double b = (Suu * Swy - Suw * Suy) / det;
            if (!Believable(axis, a, b)) return false;
            A = (float)a; B = (float)b;
            return true;
        }

        /// <summary>True if A and B look like a real aircraft's response on this axis.</summary>
        public static bool Believable(int axis, double A, double B) =>
            A >= MinA[axis] && A <= MaxA[axis] && B >= MinB[axis] && B <= MaxB && A / B <= MaxSteady[axis];
    }
}
