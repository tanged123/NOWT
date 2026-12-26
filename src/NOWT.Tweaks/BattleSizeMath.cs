using System;

namespace NOWT.Tweaks
{
    /// <summary>
    /// How many AI aircraft a side may have in the air for a given battle size. Pure maths, no Unity, so it can be
    /// unit tested.
    /// </summary>
    internal static class BattleSizeMath
    {
        /// <summary>
        /// The mission's own limit times <paramref name="multiplier"/>, but at most <paramref name="mostPerSide"/>.
        /// Never below the mission's limit, and a limit of 0 (a mission without AI launches) stays 0.
        /// </summary>
        public static int Limit(int missionLimit, float multiplier, int mostPerSide)
        {
            if (missionLimit <= 0) return missionLimit;
            int raised = (int)Math.Round(missionLimit * (double)multiplier, MidpointRounding.AwayFromZero);
            return Math.Max(missionLimit, Math.Min(raised, mostPerSide));
        }

        /// <summary>The most the game's own Customize Mission slider allows.</summary>
        public const int GameMost = 16;

        /// <summary>
        /// A number the player picked in NOWT's Customize Mission is flown as it is, but while the game runs too slowly
        /// only this many launch: the number without the multiplier in it, and no more than the game itself allows.
        /// At least 1, unless the player wants none.
        /// </summary>
        public static int WhileSlow(int picked, float multiplier)
        {
            if (picked <= 0) return picked;
            int own = (int)Math.Round(picked / (double)Math.Max(1f, multiplier), MidpointRounding.AwayFromZero);
            return Math.Max(1, Math.Min(own, GameMost));
        }

        /// <summary>Is <paramref name="mission"/> one of the comma-separated <paramref name="names"/>? Ignores case.</summary>
        public static bool Listed(string names, string mission)
        {
            if (string.IsNullOrEmpty(names) || string.IsNullOrEmpty(mission)) return false;
            foreach (string name in names.Split(','))
                if (string.Equals(name.Trim(), mission.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }

    /// <summary>
    /// Says whether the game runs fast enough for extra aircraft. Follows the frame time over a few seconds, so one
    /// stutter doesn't count, and once too slow it wants some headroom before it says yes again.
    /// </summary>
    internal sealed class FrameRateGate
    {
        /// <summary>Seconds the average takes to follow a change.</summary>
        public const float FollowTime = 5f;
        /// <summary>Longer frames are loading, not flying, and are ignored.</summary>
        public const float LongestFrame = 0.5f;
        /// <summary>After being too slow, the frame rate must reach this many times the minimum.</summary>
        public const float Headroom = 1.15f;

        /// <summary>Average seconds per frame, 0 until the first frame.</summary>
        public float FrameTime { get; private set; }
        public bool FastEnough { get; private set; } = true;

        public void Frame(float seconds, float minimumFps)
        {
            if (seconds <= 0f || seconds > LongestFrame) return;
            FrameTime = FrameTime <= 0f ? seconds
                : FrameTime + (seconds - FrameTime) * (1f - (float)Math.Exp(-seconds / FollowTime));

            if (minimumFps <= 0f) FastEnough = true;
            else if (FastEnough) FastEnough = FrameTime <= 1f / minimumFps;
            else FastEnough = FrameTime <= 1f / (minimumFps * Headroom);
        }
    }
}
