using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Places a panel that another mod opens beside a window of its own (<see cref="CargoPicker"/>,
    /// <see cref="LoadoutPicker"/>): that mod gives the free part of the screen in pixels with y from the top, the panel
    /// lies on a MenuKit canvas of <see cref="SortieKit.Scale"/>.
    /// </summary>
    internal static class PanelRoom
    {
        public const float MaxW = 1614f, MaxH = 1386f, MinW = 1080f, MinH = 860f;

        public static float PixelsPerUnit() =>
            WideLayout.MatchHeight(Screen.width, Screen.height, MenuKit.Wide / SortieKit.Scale, WideLayout.BaseHeight / SortieKit.Scale)
                ? Screen.height * SortieKit.Scale / WideLayout.BaseHeight : Screen.width * SortieKit.Scale / MenuKit.Wide;

        public static bool Fits(Rect room) => room.width / PixelsPerUnit() >= MinW && room.height / PixelsPerUnit() >= MinH;

        /// <summary>The panel's size in this room, in units of its canvas.</summary>
        public static Vector2 Size(Rect room) =>
            new Vector2(Mathf.Floor(Mathf.Min(MaxW, room.width / PixelsPerUnit())), Mathf.Floor(Mathf.Min(MaxH, room.height / PixelsPerUnit())));

        public static void Place(RectTransform panel, Rect room) =>
            panel.anchoredPosition = new Vector2(room.x / PixelsPerUnit(), -room.y / PixelsPerUnit());

        /// <summary>The part of the screen under the panel, in pixels with y from the top.</summary>
        public static Rect Covered(RectTransform panel)
        {
            float k = PixelsPerUnit();
            Vector2 at = panel.anchoredPosition;
            return new Rect(at.x * k, -at.y * k, panel.sizeDelta.x * k, panel.sizeDelta.y * k);
        }
    }
}
