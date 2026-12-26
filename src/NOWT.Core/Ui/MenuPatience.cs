using System;

namespace NOWT
{
    /// <summary>
    /// How long the main menu's battle waits for the game before it gives up (game-free, unit tested). Loading the map
    /// has its own, long limit, because that takes as long as the PC needs. After it a long frame counts as a short
    /// one: with many mods single frames of several seconds are normal while a world starts, and nothing is wrong then.
    /// </summary>
    internal sealed class MenuPatience
    {
        /// <summary>Longest wait (s) for the map.</summary>
        public const float ForMap = 60f;

        /// <summary>Longest wait (s) from the map to the battle being ready, usually about a second.</summary>
        public const float AfterMap = 10f;

        /// <summary>The most a single frame counts (s).</summary>
        public const float LongestFrame = 0.1f;

        private float loading, starting;

        public void Start() => loading = starting = 0f;

        /// <summary>Call once a frame while waiting. True once it has taken too long.</summary>
        public bool RanOut(float frame, bool mapThere)
        {
            if (!mapThere) return (loading += frame) > ForMap;
            return (starting += Math.Min(frame, LongestFrame)) > AfterMap;
        }
    }
}
