using System;
using static NOWT.GunLeadMath;

namespace NOWT
{
    /// <summary>
    /// Where to fly to beam (notch) a radar missile, the same way the game's own cockpit threat cue works it out.
    /// The beam direction is your velocity with its part along the line to the threat removed, so it is exactly
    /// 90 degrees to that line and the smallest turn from your current path. Full 3D, not horizontal only.
    /// </summary>
    internal static class NotchMath
    {
        /// <summary>
        /// The beam direction (unit) for velocity v and the line from you to the threat. Flipped if it would point
        /// behind your nose. False when v is (almost) straight along the line or too slow: no direction is defined,
        /// keep the last one.
        /// </summary>
        public static bool BeamDirection(Vec velocity, Vec toThreat, Vec forward, out Vec dir)
        {
            dir = Vec.Zero;
            Vec l = toThreat.Normalized;
            if (l.Length < 0.5) return false;
            Vec beam = velocity - l * Vec.Dot(velocity, l);
            if (beam.Length < 1.0) return false; // under 1 m/s across the line: parallel or stopped
            dir = beam.Normalized;
            if (Vec.Dot(dir, forward) < 0) dir = dir * -1.0;
            return true;
        }

        /// <summary>Degrees in either direction from the beam the game's cue reads as lined up (NOWT's choice).</summary>
        public const double BeamTolerance = 8.0;

        /// <summary>
        /// True when your velocity is within <paramref name="toleranceDeg"/> of 90 degrees to the line to the threat
        /// (the flight path marker is in the notch box). False when too slow to tell.
        /// </summary>
        public static bool IsBeaming(Vec velocity, Vec toThreat, double toleranceDeg = BeamTolerance)
        {
            double speed = velocity.Length;
            if (speed < 1.0 || toThreat.Length < 1e-6) return false;
            double sin = RadialSpeed(velocity, toThreat) / speed;
            return sin <= Math.Sin(toleranceDeg * Math.PI / 180.0);
        }

        /// <summary>Your speed along the line to the threat in m/s (toward or away): 0 when perfectly beaming.</summary>
        public static double RadialSpeed(Vec velocity, Vec toThreat)
        {
            double r = Vec.Dot(velocity, toThreat.Normalized);
            return r < 0 ? -r : r;
        }
    }
}
