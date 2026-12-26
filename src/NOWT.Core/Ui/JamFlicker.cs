namespace NOWT
{
    /// <summary>
    /// What the game's jamming effect on HUD unit markers is allowed to do. While you're jammed, the game
    /// (HUDUnitMarker.JammingDistortion) shakes each marker and sets its alpha to 1 - strength * random every frame,
    /// with strength up to 4. On each jamming pulse (every 0.2 s) a strong jammer pushes strength past 1, and most
    /// markers go fully see-through for a frame: the "markers vanish for a blink" Eddie saw on Dec 26.
    /// </summary>
    internal enum JamFlicker
    {
        /// <summary>Markers still shake and flicker, but never drop below <see cref="JamFlickerMath.DimFloor"/> alpha.</summary>
        Dim,
        /// <summary>The game's own effect, markers can vanish.</summary>
        Vanish,
        /// <summary>No jamming effect on markers at all (no shake, no flicker).</summary>
        Off,
    }

    internal static class JamFlickerMath
    {
        /// <summary>Lowest alpha a jammed marker gets with <see cref="JamFlicker.Dim"/>.</summary>
        public const float DimFloor = 0.5f;

        /// <summary>False when the game's jamming effect on markers should be skipped entirely.</summary>
        public static bool RunGameEffect(JamFlicker mode) => mode != JamFlicker.Off;

        /// <summary>The alpha to keep after the game's effect has set <paramref name="jammedAlpha"/>.</summary>
        public static float MarkerAlpha(JamFlicker mode, float jammedAlpha)
        {
            if (mode == JamFlicker.Dim && !(jammedAlpha >= DimFloor)) return DimFloor; // also catches NaN
            return jammedAlpha;
        }
    }
}
