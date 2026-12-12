using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Cockpit-screen text for the MFD look, built like the game's target camera screen: in one corner of the
    /// picture, a stack of lines, each bright white on its own see-through dark box that hugs the text and touches the
    /// picture's edge. The font, text colour and box colour are taken from the game's own target camera screen
    /// when it can be found (see <see cref="MfdStyle"/>).
    /// </summary>
    internal sealed class MfdText
    {
        private const float FontSize = 17f, LineH = 24f, Gap = 2f, PadX = 4f;

        private readonly RectTransform root;
        private readonly Image[] boxes;
        private readonly TextMeshProUGUI[] labels;
        private readonly Vector2 corner;
        private readonly string[] shown;
        private int styleVersion = -1;

        /// <param name="corner">(0, 1) top left, (1, 1) top right, (0, 0) bottom left, (1, 0) bottom right.</param>
        public MfdText(Transform parent, string name, Vector2 corner, int maxLines)
        {
            this.corner = corner;
            root = Ui.Fill(Ui.Rect(name, parent));
            boxes = new Image[maxLines];
            labels = new TextMeshProUGUI[maxLines];
            shown = new string[maxLines];
            var align = corner.x == 0 ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
            for (int i = 0; i < maxLines; i++)
            {
                boxes[i] = Ui.Image(root, "Line" + i, MfdStyle.Box);
                float y = corner.y == 1 ? -i * (LineH + Gap) : i * (LineH + Gap);
                Ui.Place(boxes[i].rectTransform, corner, corner, new Vector2(0, y), new Vector2(0, LineH));
                labels[i] = Ui.Label(boxes[i].rectTransform, "Text", FontSize, MfdStyle.Text, align, bold: false);
                if (MfdStyle.Font != null) labels[i].font = MfdStyle.Font;
                labels[i].enableWordWrapping = false;
                labels[i].overflowMode = TextOverflowModes.Overflow;
                Ui.Fill(labels[i].rectTransform, PadX, 0, PadX, 0);
                boxes[i].gameObject.SetActive(false);
            }
        }

        public void SetActive(bool on)
        {
            if (root.gameObject.activeSelf != on) root.gameObject.SetActive(on);
        }

        /// <summary>
        /// Show these lines, first line nearest the corner's top (or, in a bottom corner, the last line at the
        /// bottom). Null or empty lines are left out; lines past maxLines are dropped.
        /// </summary>
        public void Set(params string[] lines)
        {
            if (styleVersion != MfdStyle.Version) Restyle();
            int n = 0;
            foreach (string l in lines)
                if (!string.IsNullOrEmpty(l) && n < labels.Length) n++;
            int slot = 0;
            foreach (string l in lines)
            {
                if (string.IsNullOrEmpty(l) || slot >= n) continue;
                // Bottom corners stack upward: the last line sits on the bottom edge.
                int i = corner.y == 1 ? slot : n - 1 - slot;
                Show(i, l);
                slot++;
            }
            for (int i = n; i < labels.Length; i++)
                if (boxes[i].gameObject.activeSelf) { boxes[i].gameObject.SetActive(false); shown[i] = null; }
        }

        /// <summary>Apply the current MfdStyle (it may be read from the game after these lines were made).</summary>
        private void Restyle()
        {
            styleVersion = MfdStyle.Version;
            for (int i = 0; i < labels.Length; i++)
            {
                boxes[i].color = MfdStyle.Box;
                labels[i].color = MfdStyle.Text;
                if (MfdStyle.Font != null && labels[i].font != MfdStyle.Font) labels[i].font = MfdStyle.Font;
                shown[i] = null; // the font may have changed: measure again
            }
        }

        private void Show(int i, string text)
        {
            if (!boxes[i].gameObject.activeSelf) boxes[i].gameObject.SetActive(true);
            if (shown[i] == text) return;
            shown[i] = text;
            labels[i].text = text;
            float w = labels[i].GetPreferredValues(text).x + 2 * PadX;
            boxes[i].rectTransform.sizeDelta = new Vector2(Mathf.Ceil(w), LineH);
        }
    }

    /// <summary>
    /// Look of the game's target camera screen text. Read once from the first TextMeshPro text under the game's
    /// target camera (its font, its colour, and the colour of the box behind it), else NOWT's stand-ins:
    /// white on a see-through dark box in NOWT's font.
    /// </summary>
    internal static class MfdStyle
    {
        public static TMP_FontAsset Font { get; private set; }
        public static Color Text { get; private set; } = Color.white;
        public static Color Box { get; private set; } = new Color(0.04f, 0.04f, 0.04f, 0.62f); // dark, see-through: grey over a bright picture, near black over a dark one
        private static bool read;

        /// <summary>Goes up each time the style changes, so text made earlier can restyle itself.</summary>
        public static int Version { get; private set; }

        /// <summary>Copy the game's screen text style from this aircraft's target camera, once per session.</summary>
        public static void ReadFrom(Aircraft ac)
        {
            if (read || ac == null || ac.targetCam == null) return;
            read = true;
            try
            {
                TMP_Text t = ac.targetCam.GetComponentInChildren<TMP_Text>(true);
                if (t == null)
                {
                    Plugin.Log.LogInfo("HUD: no text on the game's target camera screen; MFD text uses NOWT's stand-in style.");
                    return;
                }
                Font = t.font;
                Color c = t.color;
                if (c.a > 0.2f) Text = new Color(c.r, c.g, c.b, 1f);
                Graphic bg = t.transform.parent != null ? t.transform.parent.GetComponent<Graphic>() : null;
                if (bg != null && bg.color.a > 0.2f) Box = bg.color;
                Version++;
                Plugin.Log.LogInfo($"HUD: MFD text style from the game's target camera screen (font {(Font != null ? Font.name : "none")}, box {(bg != null ? "found" : "stand-in")}).");
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"HUD: couldn't read the target camera screen's text style: {e.Message}");
            }
        }
    }
}
