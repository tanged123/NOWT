using System;

namespace NOWT
{
    /// <summary>
    /// Game-free rules for the impact cameras: how long a weapon has until it hits, where each panel goes when
    /// several are open, and which panel a new weapon may take when all of them are busy.
    /// </summary>
    internal static class ImpactCamMath
    {
        /// <summary>Panel size before scaling (canvas units, 1920x1080 reference).</summary>
        public const float PanelW = 420f, PanelH = 238f;

        /// <summary>Scale of a panel when it is the only one open, and when two or more share the top centre.</summary>
        public const float SoloScale = 0.9f, SharedScale = 0.6f;

        /// <summary>Space between panels (canvas units).</summary>
        public const float Gap = 8f;

        /// <summary>Seconds until a weapon closing at <paramref name="closingSpeed"/> covers <paramref name="distance"/>; infinity when it isn't closing.</summary>
        public static float TimeToTarget(float distance, float closingSpeed)
        {
            if (distance <= 0f) return 0f;
            return closingSpeed > 1f ? distance / closingSpeed : float.PositiveInfinity;
        }

        /// <summary>
        /// Seconds until a free-falling weapon <paramref name="height"/> metres above the ground, climbing at
        /// <paramref name="verticalSpeed"/> (negative while falling), reaches the ground. Drag is ignored, so this is
        /// a little early for a bomb; good enough to decide when to open the camera.
        /// </summary>
        public static float TimeToGround(float height, float verticalSpeed, float gravity = 9.81f)
        {
            if (height <= 0f) return 0f;
            if (gravity <= 0f) return verticalSpeed < -0.1f ? height / -verticalSpeed : float.PositiveInfinity;
            // height + vy t - g/2 t^2 = 0, the positive root.
            float disc = verticalSpeed * verticalSpeed + 2f * gravity * height;
            return (verticalSpeed + (float)Math.Sqrt(disc)) / gravity;
        }

        /// <summary>
        /// Where panel <paramref name="index"/> of <paramref name="count"/> open panels sits, relative to the top
        /// centre (x right, y up, so y is 0 or negative), and its scale. One panel: centred at full size. Two: side
        /// by side, smaller. Three or four: a two-by-two grid (a lone panel on the last row is centred).
        /// </summary>
        public static void Layout(int count, int index, out float x, out float y, out float scale)
        {
            if (count <= 1) { x = 0f; y = 0f; scale = SoloScale; return; }
            scale = SharedScale;
            float w = PanelW * scale, h = PanelH * scale;
            int row = index / 2, col = index % 2;
            bool alone = col == 0 && index == count - 1; // last panel, nothing to its right
            x = alone ? 0f : (col - 0.5f) * (w + Gap);
            y = -row * (h + Gap);
        }

        /// <summary>What a panel is doing, for <see cref="PickSlot"/>.</summary>
        public enum SlotUse
        {
            /// <summary>Closed or sliding away: free to take.</summary>
            Idle,
            /// <summary>Showing the end of a miss, or the impact of an unguided weapon that killed nothing.</summary>
            MissHold,
            /// <summary>The gun kill camera.</summary>
            Gun,
            /// <summary>Following a hit or kill down.</summary>
            HitHold,
            /// <summary>Following a weapon in flight: never taken.</summary>
            Following,
        }

        /// <summary>How long a hit or kill stays on screen before a new weapon may take its panel (seconds).</summary>
        public const float MinHitShow = 2f;

        /// <summary>
        /// The panel a newly wanted weapon takes, or -1: the first free one, else the first showing a miss, else the
        /// gun camera, else a hit that has been on screen at least <see cref="MinHitShow"/>. A panel following a
        /// weapon is never taken. Only the first <paramref name="max"/> panels count.
        /// </summary>
        public static int PickSlot(SlotUse[] uses, float[] holdAges, int max)
        {
            int n = Math.Min(max, uses.Length);
            int best = -1, bestRank = int.MaxValue;
            for (int i = 0; i < n; i++)
            {
                int rank;
                switch (uses[i])
                {
                    case SlotUse.Idle: rank = 0; break;
                    case SlotUse.MissHold: rank = 1; break;
                    case SlotUse.Gun: rank = 2; break;
                    case SlotUse.HitHold: rank = holdAges[i] >= MinHitShow ? 3 : int.MaxValue; break;
                    default: rank = int.MaxValue; break;
                }
                if (rank < bestRank) { bestRank = rank; best = i; }
            }
            return best;
        }
    }
}
