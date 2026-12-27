using System;

namespace NOWT
{
    /// <summary>
    /// Mouse wheel zoom on a model that a camera circles: how far the wheel has gone in, and how close the camera may come.
    /// Zoom 1 is the game's own distance, 0 the closest. In between, the distance shrinks by the same share with every
    /// notch, so it feels alike for a missile and a carrier. Metres, no game or Unity types.
    /// </summary>
    internal static class ZoomMath
    {
        /// <summary>Notches of the wheel from the game's distance to the closest.</summary>
        public const float Notches = 10f;
        /// <summary>The camera's near plane as the game has it.</summary>
        public const float GameNear = 1f;
        private const float MinNear = 0.03f;

        /// <summary>The zoom after the wheel moved by some notches; up is closer, as in the game's orbit view.</summary>
        public static float Step(float zoom, float wheel) => Math.Max(0f, Math.Min(1f, zoom - wheel / Notches));

        /// <summary>
        /// How far a model's surface is from its middle in the direction (x, y, z), taken as a rounded box with these half
        /// sizes. Rounded, because aircraft and ships don't fill the corners of theirs.
        /// </summary>
        public static float Surface(float x, float y, float z, float halfX, float halfY, float halfZ)
        {
            double length = Math.Sqrt(x * x + y * y + z * z);
            if (length <= 0.0) return Math.Max(halfX, Math.Max(halfY, halfZ));
            double sum = Fourth(x / length, halfX) + Fourth(y / length, halfY) + Fourth(z / length, halfZ);
            return (float)Math.Pow(sum, -0.25);
        }

        private static double Fourth(double part, float half) => Math.Pow(part / Math.Max(half, 0.01f), 4);

        /// <summary>The closest the camera may come: off the surface by a tenth of the model's size, never past the game's distance.</summary>
        public static float Closest(float surface, float size, float gameDistance)
            => Math.Min(gameDistance, surface + Math.Max(0.15f, size * 0.1f));

        /// <summary>The camera's distance from the model's middle.</summary>
        public static float Distance(float zoom, float closest, float gameDistance)
        {
            if (gameDistance <= 0f || closest <= 0f) return gameDistance;
            return closest * (float)Math.Pow(gameDistance / closest, zoom);
        }

        /// <summary>A near plane that doesn't cut into the model when the surface is this far from the camera.</summary>
        public static float Near(float gap) => Math.Max(MinNear, Math.Min(GameNear, gap * 0.4f));
    }
}
