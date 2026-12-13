using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The frame both camera panels share (docs/hud-layout.md, zone TC Cameras): an open frame (no fill) with a 4 px border
    /// round the picture (clear, so only the picture shows), a "No feed" note under it and open light-blue corner brackets.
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
            // Dark ground only under the picture (no visible border), framed by open corner brackets.
            Image inner = Ui.Image(box.rectTransform, "Inner", Ink);
            Ui.Fill(inner.rectTransform, Border, Border, Border, Border);
            RectTransform area = Ui.Fill(Ui.Rect("Area", inner.rectTransform));
            Ui.Brackets(inner.rectTransform, Ui.HudLine);

            view = Ui.Rect("View", area).gameObject.AddComponent<RawImage>();
            view.raycastTarget = false;
            Ui.Fill(view.rectTransform);

            noFeed = Ui.Label(area, "NoFeed", 13, Ui.HudLabel, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(noFeed.rectTransform);
            noFeed.text = "No feed";

            return area;
        }
    }
}
