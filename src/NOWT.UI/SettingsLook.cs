using TMPro;
using UnityEngine;
using UnityEngine.UI;
using F = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The settings screen's neon look (NOWT Screens canvas, the eight Settings boards): Saira for text, Michroma
    /// for caps, dark boxes in lit green tubes (gold when picked), the world clear behind them. This canvas is 1920x1080, so board pixels are about 1.4 units here.
    /// </summary>
    internal static partial class SettingsScreen
    {
        private static float PW => MenuKit.Right - 424f; // option panel width (from 424 to the right edge)
        private static float CX => PW - 322f; // the control column: 300 wide, 22 from the panel's right side
        private static float BindW => MenuKit.Right - 452f - 24f - 404f; // the key list: up to the detail box at the right edge
        internal const float Cut = 56f;      // the panels' 45° bottom-right cut (40 px on the board)

        /// <summary>60% black as it looks: the game blends in linear space, where 0.6 darkens far less.</summary>
        private static float OverMenuShade => QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f - Mathf.Pow(0.4f, 2.2f) : 0.6f;

        internal static readonly Color RowLine = Neon.Faint(0.16f);

        /// <summary>Saira's line height as a share of the font size (its ascent and descent).</summary>
        private const float SairaLine = 1.574f;

        /// <summary>
        /// A Saira label (MenuKit.Label's signature, so the screen's calls stay as they were). TextMeshPro drops the
        /// whole text when one line is taller than its box, so a box that is too short gets the missing height as margin.
        /// </summary>
        internal static TextMeshProUGUI L(Transform p, string name, float size, Color c, float x, float y, float w, float h,
            TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft, bool bold = true)
        {
            var t = MenuKit.Label(p, name, size, c, x, y, w, h, a, false);
            t.font = S.FontFor(F.Text);
            t.fontStyle = FontStyles.Normal;
            float missing = size * SairaLine + 1f - h;
            if (missing > 0f) t.margin = new Vector4(0f, -missing / 2f, 0f, -missing / 2f);
            return t;
        }

        /// <summary>A wrapping Saira label.</summary>
        internal static TextMeshProUGUI P(Transform p, string name, float size, Color c, float x, float y, float w, float h)
        {
            var t = MenuKit.Para(p, name, size, c, x, y, w, h);
            t.font = S.FontFor(F.Text);
            t.fontStyle = FontStyles.Normal;
            t.lineSpacing = -14f;
            return t;
        }

        /// <summary>A Michroma caps label (tabs, titles, button text).</summary>
        internal static TextMeshProUGUI W(Transform p, string name, float size, Color c, float x, float y, float w, float h,
            TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft, float spacing = 0.12f)
            => S.Label(p, name, F.Wide, size, c, x, y, w, h, spacing, a);

        /// <summary>A dark box in a lit green tube, its bottom-right corner cut if asked. The Image is the pointer target.</summary>
        internal static Image NBox(Transform p, string name, float x, float y, float w, float h, out Neon neon, float cut = 0f, bool gold = false, Color? fill = null)
        {
            Image bg = MenuKit.Box(p, name, x, y, w, h, Color.clear);
            neon = Neon.Add(bg.transform, gold, behind: true);
            neon.SetFill(fill ?? S.BoxBg);
            if (cut > 0f) neon.SetCuts(cut, cut);
            return bg;
        }

        /// <summary>An outline-only neon box (buttons, keys, segments): clear inside, a softer glow.</summary>
        internal static Image NBtn(Transform p, string name, float x, float y, float w, float h, out Neon neon, bool gold = false)
        {
            Image bg = MenuKit.Box(p, name, x, y, w, h, Color.clear);
            neon = Neon.Add(bg.transform, gold, behind: true);
            return bg;
        }

        /// <summary>A text field in a green tube, Saira inside.</summary>
        internal static void NeonField(TMP_InputField f)
        {
            if (f == null) return;
            var bg = f.GetComponent<Image>();
            if (bg != null) bg.color = MenuKit.A(S.BoxBg, 0.9f);
            Neon.Add(f.transform, false, behind: true).SetTube(Neon.Green, Neon.GreenCore, 0.5f);
            f.fontAsset = S.FontFor(F.Text);
            foreach (TextMeshProUGUI t in f.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                t.font = S.FontFor(F.Text);
                t.fontStyle = FontStyles.Normal;
            }
            f.caretColor = S.Gold;
            f.selectionColor = MenuKit.A(S.Gold, 0.35f);
        }

        /// <summary>Green, gold or dark tube, with a faint fill on hover.</summary>
        internal static void PaintNeon(Image bg, Neon n, bool gold, bool hover, bool enabled = true, Color? tube = null)
        {
            if (!enabled) { n.SetTube(Neon.Dark, Neon.Dark, 0f); n.SetFill(Color.clear); return; }
            if (tube is Color t) n.SetTube(t, Color.Lerp(t, Color.white, 0.7f));
            else n.SetGold(gold);
            n.SetFill(hover ? MenuKit.A(gold ? S.Gold : S.White, gold ? 0.14f : 0.07f) : Color.clear);
        }
    }
}
