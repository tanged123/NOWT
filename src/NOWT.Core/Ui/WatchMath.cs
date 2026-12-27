using System;

namespace NOWT
{
    /// <summary>
    /// How the movement keys take the orbit camera around the unit it watches. The numbers are those of the RTS mode's
    /// follow camera, so the same key does the same thing in both.
    /// </summary>
    internal static class WatchMath
    {
        public const float DegreesPerSecond = 45f, ZoomPull = 16f, Fast = 2f, MaxTilt = 89f;

        /// <summary>
        /// The view's direction after one frame. right and up are -1 to 1. The camera goes to its own right, so the view
        /// turns the other way; higher up means looking further down, which is what the game counts as more tilt.
        /// </summary>
        public static void Circle(ref float pan, ref float tilt, float right, float up, bool fast, float dt)
        {
            float step = DegreesPerSecond * (fast ? Fast : 1f) * dt;
            pan -= right * step;
            pan -= 360f * (float)Math.Floor((pan + 180f) / 360f); // -180 to 180, as the game keeps it
            tilt = Math.Max(-MaxTilt, Math.Min(MaxTilt, tilt + up * step));
        }

        /// <summary>The game's zoom speed after one frame: forward (1) comes closer. The game slows it down and limits it.</summary>
        public static float Zoom(float speed, float forward, bool fast, float dt) => speed - forward * ZoomPull * (fast ? Fast : 1f) * dt;
    }
}
