using System;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// When to switch a fresh aircraft to the chase view, and when to stop trying (game-free, unit tested).
    /// A long frame counts as a short one: the first spawn of a large modded aircraft can freeze the game for
    /// several seconds, and that must not use up the time before the switch was tried even once.
    /// </summary>
    internal sealed class SpawnViewWait
    {
        /// <summary>Frames to let the game finish setting up the aircraft before the first try.</summary>
        public const int DelayFrames = 3;

        /// <summary>How long (s) to keep trying.</summary>
        public const float GiveUpAfter = 3f;

        /// <summary>The most a single frame counts (s).</summary>
        public const float LongestFrame = 0.1f;

        public enum Step { Wait, Try, GiveUp }

        private int frames;
        private float waited;

        public void Start()
        {
            frames = 0;
            waited = 0f;
        }

        /// <summary>Call once a frame, with how long the last one took (s).</summary>
        public Step Next(float frame)
        {
            waited += Math.Min(frame, LongestFrame);
            if (++frames <= DelayFrames) return Step.Wait;
            return waited > GiveUpAfter ? Step.GiveUp : Step.Try;
        }
    }
}
