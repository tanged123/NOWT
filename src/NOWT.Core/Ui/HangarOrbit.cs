using System;

namespace NOWT
{
    /// <summary>
    /// Where the game's hangar camera belongs for an aircraft: on a circle around a pivot, looking at the aircraft
    /// (CameraSelectionState.MoveCamera once its easing is over). It depends on the aircraft and the angle of the circle
    /// only, never on what was shown before. Metres and degrees, no game or Unity types.
    /// </summary>
    internal static class HangarOrbit
    {
        /// <summary>The game holds the camera at this many times its own distance figure.</summary>
        public const float Reach = 1.4f;

        /// <param name="angle">The circle's heading as the game has it: 0 is towards +z, 90 towards +x.</param>
        /// <param name="height">How far the camera is raised, as a share of its distance.</param>
        /// <param name="distance">The game's distance figure for the aircraft.</param>
        public static void Eye(float angle, float height, float distance, out float x, out float y, out float z)
        {
            double a = angle * Math.PI / 180.0;
            float reach = distance * Reach;
            x = (float)Math.Sin(a) * reach;
            y = height * reach;
            z = (float)Math.Cos(a) * reach;
        }

        /// <summary>
        /// How far the picture may be moved sideways or up to keep the aircraft on its place while the camera isn't
        /// looking straight at it (1 = half the screen). Moving it further shears the picture until it looks stretched,
        /// so past this the aircraft is off its place instead.
        /// </summary>
        public const float MaxShift = 0.25f;

        public static float Shift(float at) => Math.Max(-MaxShift, Math.Min(MaxShift, at));
    }
}
