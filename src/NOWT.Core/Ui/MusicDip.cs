using System;

namespace NOWT
{
    /// <summary>
    /// How loud the music is while somebody talks over it: it goes down quickly, stays down through the short gaps of a
    /// conversation and comes back slowly (game-free, unit tested).
    /// </summary>
    internal sealed class MusicDip
    {
        /// <summary>The music's share of its own volume under a voice: about 6 dB less.</summary>
        public const float Low = 0.5f;

        /// <summary>How long it takes to go down and to come back (s).</summary>
        public const float DownSeconds = 0.25f, UpSeconds = 1.5f;

        /// <summary>How long it stays down after the last word (s): pilots answer each other after about half a second.</summary>
        public const float HoldSeconds = 1f;

        private float held;

        /// <summary>The share of its own volume the music plays at now.</summary>
        public float Gain { get; private set; } = 1f;

        /// <summary>One frame, <paramref name="seconds"/> long, with somebody talking or not.</summary>
        public float Step(bool talking, float seconds)
        {
            held = talking ? HoldSeconds : Math.Max(0f, held - seconds);
            float span = 1f - Low;
            Gain = held > 0f
                ? Math.Max(Low, Gain - span * seconds / DownSeconds)
                : Math.Min(1f, Gain + span * seconds / UpSeconds);
            return Gain;
        }
    }
}
