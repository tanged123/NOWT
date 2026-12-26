using System;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// The maths of flying a tiltrotor with mouse aim while its rotors still point up. Pure maths, no Unity, so it can
    /// be unit tested.
    ///
    /// A VTOL jet in the hover only needs to stand still, so its nose is held within a few degrees of level. A
    /// tiltrotor is a helicopter until its rotors swing forward: it speeds up, slows down and aims by pitching. So its
    /// nose goes where the mouse points, and it only holds its place while the mouse is near the horizon.
    ///
    /// Angles in degrees (+ = nose up, bank + = right, heading + = right), speeds in m/s.
    /// </summary>
    internal static class TiltrotorMath
    {
        /// <summary>Mouse this close to the horizon asks the aircraft to stand still.</summary>
        public const float HoldZone = 3f;
        /// <summary>Mouse this far from the horizon has full say over the nose.</summary>
        public const float FreeZone = 8f;
        /// <summary>Holding position fades out between these speeds: in forward flight the nose is all the mouse's.</summary>
        public const float HoldSpeed = 15f, FreeSpeed = 30f;
        /// <summary>
        /// Holding position fades out as the thrust leans from the first of these (deg down) to the second: rotors that
        /// are leaning forward are there to speed the aircraft up, and braking with the nose would fight them.
        /// </summary>
        public const float HoldThrustDown = 88f, FreeThrustDown = 78f;
        /// <summary>Steepest nose angle in forward flight.</summary>
        public const float FastPitch = 85f;
        /// <summary>Most of a heading error the pitch axis helps with in a banked turn.</summary>
        public const float MaxTurnLead = 30f;

        /// <summary>
        /// Whether a mod's wing gauge is a tilt, by its upper limit: rotors swing forward to about 90 degrees. The SB-150
        /// Praetor's wings slide out, and its gauge counts to 100 percent; read as a tilt, it hovered with its wings in.
        /// </summary>
        public static bool IsTilt(float upperLimit) => upperLimit >= 80f && upperLimit <= 97f;

        /// <summary>How much the aircraft holds its place instead of following the mouse with its nose, 0..1.</summary>
        public static float HoldShare(float aimElevation, float speed, float thrustDown)
            => (1f - HeliKeysMath.InverseLerp(HoldZone, FreeZone, Math.Abs(aimElevation)))
               * (1f - HeliKeysMath.InverseLerp(HoldSpeed, FreeSpeed, Math.Abs(speed)))
               * HeliKeysMath.InverseLerp(FreeThrustDown, HoldThrustDown, thrustDown);

        /// <summary>
        /// Steepest nose angle the mouse may ask for: maxSlow in the hover, opening up with forward speed and as the
        /// rotors swing forward (rotorShare 1..0).
        /// </summary>
        public static float MaxPitch(float maxSlow, float forwardSpeed, float rotorShare)
            => HeliKeysMath.Lerp(maxSlow, Math.Max(maxSlow, FastPitch), Math.Max(HeliKeysMath.Cruise(forwardSpeed), 1f - rotorShare));

        /// <summary>The nose angle to fly: the mouse's, up to maxPitch, or the one that holds position.</summary>
        public static float NoseTarget(float aimElevation, float maxPitch, float holdNose, float holdShare)
            => HeliKeysMath.Lerp(HeliKeysMath.Clamp(aimElevation, -maxPitch, maxPitch), holdNose, holdShare);

        /// <summary>
        /// How far the nose has to pitch (in the aircraft's own axes) to reach a wanted nose angle, headingLead degrees
        /// to the side. With the wings level and no lead that is just the difference; banked, part of the turn is a pull.
        /// </summary>
        public static float PitchError(float nose, float bank, float targetNose, float headingLead)
        {
            const double rad = Math.PI / 180.0;
            double p = nose * rad, b = bank * rad, e = targetNose * rad, h = headingLead * rad;
            // Target seen in the level frame that shares the nose's heading.
            double x = Math.Cos(e) * Math.Sin(h), y = Math.Sin(e), z = Math.Cos(e) * Math.Cos(h);
            double alongNose = y * Math.Sin(p) + z * Math.Cos(p);
            double alongUp = (y * Math.Cos(p) - z * Math.Sin(p)) * Math.Cos(b) + x * Math.Sin(b);
            return (float)(Math.Atan2(alongUp, alongNose) / rad);
        }
    }
}
