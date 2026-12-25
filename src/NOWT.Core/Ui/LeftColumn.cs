using System;

namespace NOWT
{
    /// <summary>
    /// The top left corner of the HUD, a column of three parts that make room for each other, in board pixels from the top
    /// (no Unity types, so it is unit tested): Overwatch's radio panel, the radio captions, then the kill feed. Without
    /// the first two the kill feed has the corner. The column ends above the throttle and the damage display.
    /// </summary>
    internal static class LeftColumn
    {
        public const float X = 32f, Top = 32f, W = 360f, End = 412f;

        /// <summary>Where the kill feed stays while the radio panel is up, so an ordinary caption or two doesn't move it.</summary>
        public const float KillsUnderRadio = 232f;

        /// <summary>The flight block: left edge of the diagram, right edge of the speed, and its ends without extra readings.</summary>
        public const float FlightLeft = 60f, FlightRight = 470f, FlightTop = End, FlightBottom = 674f;

        private const float Gap = 8f;

        /// <summary>Top of the captions. panelBottom: 0 with no radio panel.</summary>
        public static float CaptionsTop(float panelBottom) => panelBottom > 0f ? panelBottom + Gap : Top;

        /// <summary>Top of the kill feed. Longer captions than usual push it down.</summary>
        public static float KillsTop(float panelBottom, float captionsHeight)
        {
            float under = captionsHeight > 0f ? CaptionsTop(panelBottom) + captionsHeight + Gap : Top;
            return Math.Max(under, panelBottom > 0f ? KillsUnderRadio : Top);
        }

        /// <summary>
        /// How far right a label has to move to stay out of the column's text: 0 when it is clear of it, else enough to
        /// start just past it. In board pixels from the top left corner of the screen.
        /// </summary>
        /// <param name="bottom">Where the column's text ends now; Top or less while it is empty.</param>
        public static float ShiftClear(float bottom, float left, float right, float top, float labelBottom)
        {
            bool over = bottom > Top && right > X - Gap && left < X + W + Gap && labelBottom > Top - Gap && top < bottom + Gap;
            return over ? X + W + 2f * Gap - left : 0f;
        }

        /// <summary>
        /// The same for the flight block under the column: the damage diagram, its readings, the throttle and the speed,
        /// down to bottom (0 while it isn't showing).
        /// </summary>
        public static float ShiftClearFlight(float bottom, float left, float right, float top, float labelBottom)
        {
            bool over = bottom > 0f && right > FlightLeft - Gap && left < FlightRight + Gap && labelBottom > FlightTop && top < bottom + Gap;
            return over ? FlightRight + 2f * Gap - left : 0f;
        }

        /// <summary>How many rows fit from there to the end of the column: at least one, at most max.</summary>
        public static int Rows(float top, float rowHeight, int max) =>
            Math.Max(1, Math.Min(max, (int)Math.Floor((End - top) / rowHeight + 0.01f)));
    }
}
