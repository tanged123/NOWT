using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The frame both camera panels share (docs/hud-layout.md, zone TC Cameras): an open frame (no fill) with a 4 px border
    /// round the picture, a "No feed" note under it and four thin light-blue corner marks.
    /// </summary>
    internal static class CameraFrame
    {
        public const float Border = 4f;

        /// <summary>Opaque ink for text on an orange badge.</summary>
        public static readonly Color Ink = new Color(Ui.HudInk.r, Ui.HudInk.g, Ui.HudInk.b, 1f);

        /// <summary>Builds the frame filling <paramref name="panel"/>; returns the picture area.</summary>
        public static RectTransform Build(RectTransform panel, out RawImage view, out TextMeshProUGUI noFeed)
        {
            Image box = Ui.Image(panel, "Box", Ui.HudOpen);
            Ui.Fill(box.rectTransform);
            Image inner = Ui.Image(box.rectTransform, "Inner", Ink);
            RectTransform area = Ui.Fill(inner.rectTransform, Border, Border, Border, Border);

            view = Ui.Rect("View", area).gameObject.AddComponent<RawImage>();
            view.raycastTarget = false;
            Ui.Fill(view.rectTransform);

            noFeed = Ui.Label(area, "NoFeed", 13, Ui.HudLabel, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(noFeed.rectTransform);
            noFeed.text = "No feed";

            foreach (var c in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) })
            {
                Vector2 p = new Vector2(c.x == 0 ? 8 : -8, c.y == 0 ? 8 : -8);
                Ui.Place(Ui.Image(area, "MarkH", Ui.HudLine).rectTransform, c, c, p, new Vector2(16, 2));
                Ui.Place(Ui.Image(area, "MarkV", Ui.HudLine).rectTransform, c, c, p, new Vector2(2, 16));
            }
            return area;
        }
    }
}
