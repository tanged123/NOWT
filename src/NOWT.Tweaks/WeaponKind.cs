namespace NOWT.Tweaks
{
    /// <summary>What a weapon is for, as far as the lock rules care.</summary>
    internal enum WeaponKind { Other, AirToAir, Surface }

    /// <summary>Sorts a missile by the game's own ratings of it (unit tested in tests/NOWT.Tests).</summary>
    internal static class MissileKind
    {
        /// <summary>
        /// Surface needs a rating against something on the ground: anti-radar missiles are rated 0 against both air and
        /// surface, and only their radar rating says what they are for. A missile with no such rating is Other, and the
        /// lock rules leave it alone: Star Front's anti-satellite missile has no ratings at all, and its targets fly.
        /// </summary>
        internal static WeaponKind From(float antiAir, float antiSurface, float antiRadar)
        {
            if (antiAir > antiSurface) return WeaponKind.AirToAir;
            return antiSurface > 0f || antiRadar > 0f ? WeaponKind.Surface : WeaponKind.Other;
        }
    }
}
