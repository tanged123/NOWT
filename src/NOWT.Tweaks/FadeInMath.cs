using System;

namespace NOWT.Tweaks
{
    /// <summary>The loudness curve of <see cref="EngineReturn"/>. Pure maths, no Unity, so it can be unit tested.</summary>
    internal static class FadeInMath
    {
        /// <summary>
        /// Never quite zero: a source turned all the way down would look the same as one the game itself turned off.
        /// </summary>
        public const float Floor = 0.0001f;

        /// <summary>How loud a sound is, 0..1, this many seconds after it came back. Slow at first, so there is no audible start.</summary>
        public static float Gain(float elapsed, float duration)
        {
            if (duration <= 0f || elapsed >= duration) return 1f;
            float t = Math.Max(0f, elapsed) / duration;
            return Math.Max(Floor, t * t);
        }
    }
}
