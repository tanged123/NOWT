using System;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// How far a held pull key may raise the nose near the stall. Pure maths, no Unity, so it can be unit tested.
    ///
    /// Why it exists: mouse aim holds the angle of attack (AoA) under the stall itself, but a held key goes straight
    /// to the game's fly-by-wire, whose own AoA limiter is up to the aircraft's author. The F-16M's starts at 32 deg,
    /// past its wing's stall, and takes away at most a fifth of the pull. From about 33 deg even full nose-down stick
    /// can't stop its nose rising, so a slow, nose-high pull ended backwards and stalled.
    ///
    /// Signs: + = nose up. Angles in degrees, rates in deg/s.
    /// </summary>
    internal static class KeyStallMath
    {
        /// <summary>The game's limiter stops counting this many degrees past its own angle.</summary>
        public const float LimiterRange = 10f;
        /// <summary>A limiter that can take away less than this share of the pull doesn't protect the aircraft.</summary>
        public const float WeakCut = 0.45f;
        /// <summary>At the limit: nose rate (deg/s) toward it per degree of AoA away from it.</summary>
        public const float HoldGain = 1f;

        /// <summary>
        /// True if the game's own AoA limiter is too weak to stop a held pull. strength = share of the pull it removes
        /// per degree. Every vanilla aircraft removes at least half and is left alone.
        /// </summary>
        public static bool WeakLimiter(float strength) => strength * LimiterRange < WeakCut;

        /// <summary>
        /// The most nose-up stick (-1..1) that keeps the AoA under the limit. Far below the limit it is 1, so the key
        /// does all it did before; at the limit the nose may only follow the flight path; past it, it must come down.
        /// </summary>
        /// <param name="aoa">Angle of attack.</param>
        /// <param name="aoaRate">How fast the AoA is growing.</param>
        /// <param name="noseUpRate">How fast the nose is turning up.</param>
        /// <param name="limit">The AoA to stay under.</param>
        /// <param name="fullRate">Nose rate the fly-by-wire flies at full stick.</param>
        public static float MaxNoseUp(float aoa, float aoaRate, float noseUpRate, float limit, float fullRate)
        {
            // The flight path's own turn, plus a correction toward the limit. The fly-by-wire answers late, so the
            // stick leads by the rate still missing.
            float want = noseUpRate - aoaRate + HoldGain * (limit - aoa);
            float stick = (want + (want - noseUpRate)) / Math.Max(fullRate, 1f);
            return Math.Max(-1f, Math.Min(1f, stick));
        }
    }
}
