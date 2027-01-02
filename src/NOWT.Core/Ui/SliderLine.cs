using System;

namespace NOWT
{
    /// <summary>Which part of a slider's line is lit: from its left end, or from zero where the setting also goes below it. Places are 0 to 1.</summary>
    internal static class SliderLine
    {
        /// <summary>Where zero stands on a slider; its left end when nothing is below zero.</summary>
        public static float Zero(float min, float max) => min < 0f && max > 0f ? -min / (max - min) : 0f;

        /// <summary>The lit part, for a grip at <paramref name="at"/>: nothing when it stands on zero.</summary>
        public static (float from, float to) Lit(float at, float zero) => (Math.Min(at, zero), Math.Max(at, zero));
    }
}
