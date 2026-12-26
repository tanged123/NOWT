using System;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// How long to keep trying to switch a fresh aircraft to the chase view (game-free, unit tested).
    /// A long frame counts as a short one: the first spawn of a large modded aircraft can freeze the game for
    /// several seconds, and that must not use up the time before the switch was tried even once.
    /// </summary>
    internal sealed class SpawnViewWait
    {
        /// <summary>How long (s) to keep trying.</summary>
        public const float GiveUpAfter = 3f;

        /// <summary>The most a single frame counts (s).</summary>
        public const float LongestFrame = 0.1f;

        private float waited;

        public void Start() => waited = 0f;

        /// <summary>Call once a frame, with how long the last one took (s). True once it has taken too long.</summary>
        public bool RanOut(float frame) => (waited += Math.Min(frame, LongestFrame)) > GiveUpAfter;
    }
}
