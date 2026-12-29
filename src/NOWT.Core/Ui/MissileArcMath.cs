using System;

namespace NOWT
{
    /// <summary>
    /// The missile arcs around your aircraft: where each stands and how loud it is (game-free, unit tested).
    /// Quiet far away, longer, thicker and brighter as the missile comes closer.
    /// </summary>
    internal static class MissileArcMath
    {
        /// <summary>From here on out an arc is at its faintest, and from Near on in at its brightest (metres).</summary>
        public const float Far = 8000f, Near = 1000f;

        public const float FarSpan = 20f, NearSpan = 54f;       // degrees of the circle
        public const float FarWidth = 2f, NearWidth = 4f;       // HUD pixels
        public const float FarAlpha = 0.55f, NearAlpha = 1f;

        /// <summary>0 at Far or beyond, 1 at Near or closer.</summary>
        public static float Closeness(float distance) => Clamp01((Far - distance) / (Far - Near));

        public static float Span(float closeness) => Mix(FarSpan, NearSpan, closeness);
        public static float Width(float closeness) => Mix(FarWidth, NearWidth, closeness);
        public static float Alpha(float closeness) => Mix(FarAlpha, NearAlpha, closeness);

        /// <summary>The closeness at which an arc is fully in the warning colour (about 4 km).</summary>
        public const float WarningAt = 0.55f;

        /// <summary>How far the colour has gone from calm to warning, then from warning to alert (each 0 to 1).</summary>
        public static void Danger(float closeness, out float warning, out float alert)
        {
            warning = Clamp01(closeness / WarningAt);
            alert = Clamp01((closeness - WarningAt) / (1f - WarningAt));
        }

        /// <summary>
        /// Degrees clockwise from the top of the circle: the top is ahead of the view, the bottom behind it, as on the
        /// missile radar. East and north are the offsets to the missile, viewYaw the view's compass heading.
        /// </summary>
        public static float Bearing(float east, float north, float viewYaw)
        {
            double b = (Math.Atan2(east, north) * 180.0 / Math.PI - viewYaw) % 360.0;
            return (float)(b < 0.0 ? b + 360.0 : b);
        }

        /// <summary>How solid the arc is along its length (-1 to 1 from end to end): it fades out toward both ends.</summary>
        public static float Fade(float along) => Clamp01((1f - Math.Abs(along)) * 2.2f);

        private static float Mix(float a, float b, float t) => a + (b - a) * t;
        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
