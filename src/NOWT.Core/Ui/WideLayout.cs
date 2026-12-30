using System;

namespace NOWT
{
    /// <summary>
    /// How the full-screen menus use the screen they are on. They are laid out on a canvas 1080 units high; its width
    /// follows the screen, down to 4:3. No game or Unity types.
    /// </summary>
    internal static class WideLayout
    {
        public const float BaseWidth = 1920f, BaseHeight = 1080f;
        /// <summary>4:3, the narrowest shape every menu has to fit. A narrower screen shows that, smaller.</summary>
        public const float LeastWidth = 1440f;

        /// <summary>Canvas width for a screen: 1440 on 4:3, 1728 on 16:10, 1920 on 16:9, 2580 on 3440x1440.</summary>
        public static float Width(int screenW, int screenH)
        {
            if (screenW <= 0 || screenH <= 0) return BaseWidth;
            float w = (float)Math.Round(BaseHeight * screenW / screenH);
            if (Math.Abs(w - BaseWidth) < BaseWidth * 0.005f) return BaseWidth; // 1366x768 and the like are 16:9, rounded
            return Math.Max(LeastWidth, w);
        }

        /// <summary>
        /// True when a canvas designed at refW x refH scales by the screen's height, false for its width: whichever
        /// keeps the whole design on the screen. A pixel of slack, so a rounded resolution still counts as its shape.
        /// </summary>
        public static bool MatchHeight(int screenW, int screenH, float refW, float refH) => screenW >= screenH * (refW / refH) - 1f;

        /// <summary>How many items of this width, with a gap between them, fit in a row; at least min.</summary>
        public static int Columns(float width, float item, float gap, int min) =>
            Math.Max(min, (int)Math.Floor((width + gap) / (item + gap) + 0.001f));

        /// <summary>
        /// A panel that fills what the left column leaves at 16:9 gives the extra width back to the view, twice over,
        /// until it is down to min: on an ultrawide screen it stands at the right and the middle is clear.
        /// </summary>
        public static float SidePanel(float available, float extra, float min) =>
            extra <= 0f ? available : Math.Min(available, Math.Max(min, available - 2f * extra));
    }
}
