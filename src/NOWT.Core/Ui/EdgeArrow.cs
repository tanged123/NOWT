using System;

namespace NOWT
{
    /// <summary>
    /// Fits the game's arrows at the edge of the screen beside the text in the corner (game-free, unit tested). Their
    /// tip lies on the edge and shows where to look, so an arrow gets smaller there instead of moving away.
    /// </summary>
    internal static class EdgeArrow
    {
        /// <summary>An arrow never gets smaller than this, so its direction can still be seen.</summary>
        public const float Smallest = 0.4f;

        /// <summary>
        /// How large an arrow can be, 1 being full size, without touching the text. 1 too for an arrow whose tip is in
        /// the text, where no size would help.
        /// </summary>
        /// <param name="arrow">The arrow's box at full size.</param>
        public static float Fit(float tipX, float tipY, ScreenRect arrow, ScreenRect text)
        {
            const float Gap = LabelRoom.Gap;
            float left = tipX - (text.Left - Gap), right = text.Right + Gap - tipX;
            float top = tipY - (text.Top - Gap), bottom = text.Bottom + Gap - tipY;
            if (left > 0f && right > 0f && top > 0f && bottom > 0f) return 1f;

            // clear as soon as the arrow ends before one of the text's sides
            float fit = Math.Max(
                Math.Max(Share(-left, arrow.Right - tipX), Share(-right, tipX - arrow.Left)),
                Math.Max(Share(-top, arrow.Bottom - tipY), Share(-bottom, tipY - arrow.Top)));
            return Math.Max(Smallest, fit);
        }

        /// <summary>How much of the arrow's reach towards a side of the text there is room for.</summary>
        private static float Share(float room, float reach) =>
            room < 0f ? 0f : reach <= room ? 1f : room / reach;
    }
}
