using System;

namespace NOWT.Tweaks
{
    /// <summary>
    /// How the view looks for a given pilot blood pressure (the game's GLOC model: 1 = fine, 0.2 = blacked out).
    /// Pure maths, no Unity, so it can be unit tested.
    ///
    /// The effects come in one after another as blood pressure falls, so you see a G-LOC coming:
    /// first the edges close in (vignette), then the colour drains (grey-out), then the picture dims to black.
    /// Recovery runs the same curve backwards.
    /// </summary>
    internal static class GForceVisionMath
    {
        /// <summary>Blood pressure at and below which the game counts the pilot as blacked out.</summary>
        public const float BlackedOut = 0.2f;

        /// <summary>The game's resting vignette strength (its post-process default).</summary>
        public const float RestVignette = 0.4f;

        // Where each effect starts (no effect above) and where it is full, in blood pressure.
        public const float VignetteFrom = 0.85f, VignetteTo = 0.3f;
        public const float GreyFrom = 0.75f, GreyTo = 0.35f;
        public const float BlackFrom = 0.5f, BlackTo = BlackedOut;
        public const float MuffleFrom = 0.6f, MuffleTo = BlackedOut;

        /// <summary>What to show for one blood pressure value.</summary>
        public struct Vision
        {
            /// <summary>Post-process vignette intensity, RestVignette (none extra) to 1 (tunnel).</summary>
            public float Vignette;
            /// <summary>Colour saturation offset, 0 (full colour) to -100 (grey).</summary>
            public float Saturation;
            /// <summary>Alpha of the black overlay, 0 (clear) to 1 (black).</summary>
            public float Black;
            /// <summary>Low-pass cutoff for the game's audio filter, in Hz: 22000 (open) to 250 (muffled).</summary>
            public float AudioCutoff;
        }

        public static Vision For(float bloodPressure)
        {
            float bp = Clamp01(bloodPressure);
            return new Vision
            {
                Vignette = Lerp(RestVignette, 1f, Ramp(bp, VignetteFrom, VignetteTo)),
                Saturation = Lerp(0f, -100f, Ramp(bp, GreyFrom, GreyTo)),
                Black = Ramp(bp, BlackFrom, BlackTo),
                AudioCutoff = Lerp(22000f, 250f, Ramp(bp, MuffleFrom, MuffleTo)),
            };
        }

        /// <summary>0 at or above from, 1 at or below to, smooth (ease in and out) between.</summary>
        public static float Ramp(float bp, float from, float to)
        {
            if (from <= to) throw new ArgumentException("from must be above to: the effect grows as blood pressure falls");
            float t = Clamp01((from - bp) / (from - to));
            return t * t * (3f - 2f * t);
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
