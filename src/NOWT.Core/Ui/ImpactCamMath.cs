using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// Game-free rules for the impact cameras: how long a weapon has until it hits, where each panel goes when
    /// several are open, and which panel a new weapon may take when all of them are busy.
    /// </summary>
    internal static class ImpactCamMath
    {
        /// <summary>Panel size at scale 1 (canvas units, 1920x1080 reference). Only the picture scales; text and lines keep their size.</summary>
        private const float DropSpeed = 110f, DropSteepness = 0.5f; // m/s; sine of the angle below the horizon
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
        /// Whether a weapon is dropping rather than flying: slow, and steeply down. That is a torpedo, sonobuoy or
        /// bomb under a parachute, which hides the weapon from a camera behind it.
        /// </summary>
        public static bool Dropping(float speed, float verticalSpeed) =>
            speed > 1f && speed < DropSpeed && -verticalSpeed > speed * DropSteepness;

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

        /// <summary>
        /// Which layout place each open panel takes, so that the ones already on screen move as little as possible
        /// and new ones get what is left. <paramref name="x"/> and <paramref name="y"/> are where each panel is now
        /// (NaN: not placed yet); the result is a place index for <see cref="Layout"/> per panel.
        /// </summary>
        public static int[] AssignPlaces(IReadOnlyList<float> x, IReadOnlyList<float> y)
        {
            int n = x.Count;
            var best = new int[n];
            var trial = new int[n];
            float bestCost = float.PositiveInfinity;
            Try(0, 0, 0f);
            return best;

            void Try(int panel, int taken, float cost)
            {
                if (cost >= bestCost) return;
                if (panel == n) { bestCost = cost; Array.Copy(trial, best, n); return; }
                for (int place = 0; place < n; place++)
                {
                    if ((taken & (1 << place)) != 0) continue;
                    trial[panel] = place;
                    float move = 0f;
                    if (!float.IsNaN(x[panel]))
                    {
                        Layout(n, place, out float px, out float py, out _);
                        move = (px - x[panel]) * (px - x[panel]) + (py - y[panel]) * (py - y[panel]);
                    }
                    Try(panel + 1, taken | (1 << place), cost + move);
                }
            }
        }

        /// <summary>What a panel is doing, for <see cref="PickSlot"/>.</summary>
        public enum SlotUse
        {
            /// <summary>Closed or fading out: free to take.</summary>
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
