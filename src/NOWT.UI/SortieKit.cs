using System;
using System.IO;
using BepInEx;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The "Sortie" look of the UI overhaul (hangar canvas HangarFlow, main menu canvas Sortie boards): black,
    /// wide-spaced Michroma labels, Saira Semi Condensed text, one gold accent. The fonts (SIL Open Font
    /// License, licences next to them in Fonts/) ship inside this DLL; they are written to BepInEx/cache once
    /// and loaded as dynamic TMP fonts. If that fails the game's own font stands in.
    ///
    /// THE FONT RULE, for every screen and the HUD. Two fonts:
    /// - Michroma (Wide): titles, labels, buttons and key names; short, and in capitals unless it is a unit's name.
    /// - Saira Semi Condensed: everything that is read. Text for sentences, TextMedium for names and values, TextBold
    ///   for the one thing on a screen that matters most. The flight HUD uses it for its labels too (Hud).
    /// Make text with <see cref="Label"/>, MenuKit.Label, HudB.Label or the helpers built on them; none of them needs a
    /// font set afterwards. FontRuleTests fails when a screen picks a font itself.
    ///
    /// THE COLOUR RULE. Menus use the colours below and nothing else: gold for what is picked or leads forward, white
    /// for names and values, Body for sentences, Dim for labels, Red for danger, Good for done. The HUD uses the game's
    /// own theme (Ui.HudInk, HudWarning, HudAlert, HudHostile), and so does anything that means a side. LookRuleTests
    /// fails when a screen mixes a colour of its own.
    ///
    /// THE UNIT RULE. Small (lists, tiles, maps): the game's map icon. Large (HUD, spectator): the outline from above
    /// that the pilot has of their own aircraft, damage tinted by TopView.Tint.
    /// Sizes here are in 1920x1080 units: twice the numbers on the design boards (drawn at 960x540).
    /// </summary>
    internal static class SortieKit
    {
        /// <summary>
        /// The Sortie screens draw at this share of the board sizes: their canvases are 1/Scale times 1080
        /// high and as wide as the screen (RefW x RefH; RefW is 1920/Scale up to 16:9), so every element is smaller and the layout still fills the screen.
        /// </summary>
        public const float Scale = 0.7f;
        public const float RefH = WideLayout.BaseHeight / Scale;
        public static float RefW => MenuKit.Wide / Scale;

        public static readonly Color Black = new Color(0f, 0f, 0f, 1f);
        public static readonly Color White = Color.white;
        public static readonly Color Gold = new Color32(0xF2, 0xC1, 0x4E, 255);
        public static readonly Color Body = new Color32(0xB4, 0xB8, 0xBD, 255);
        public static readonly Color Dim = new Color32(0x8C, 0x90, 0x96, 255);
        public static readonly Color Faint = new Color32(0x55, 0x59, 0x5E, 255);
        public static readonly Color Edge = new Color32(0x4A, 0x4D, 0x52, 255);
        public static readonly Color Line = new Color32(0x3A, 0x3D, 0x42, 255);
        public static readonly Color BoxBg = new Color32(0x16, 0x18, 0x1B, 255);
        public static readonly Color Red = new Color32(0xE0, 0x6A, 0x3A, 255);
        public static readonly Color Blue = new Color32(0x6F, 0xA8, 0xDC, 255);
        public static readonly Color Good = new Color32(0x8F, 0xF0, 0xA4, 255);
        /// <summary>Between gold and red, where a scale has a middle step (tactical, with strategic red).</summary>
        public static readonly Color Amber = new Color32(0xE8, 0xA3, 0x3D, 255);
        /// <summary>
        /// Behind pictures and in fields: darker than a box. The game stores a UI colour in 255 linear steps, so between black
        /// and 0x0D there is nothing: a darker grey than this comes out tinted (0x05, 0x08, 0x07 was dark green).
        /// </summary>
        public static readonly Color Inset = new Color32(0x0D, 0x0D, 0x0D, 255);
        /// <summary>A header strip in a box.</summary>
        public static readonly Color Strip = new Color32(0x1E, 0x21, 0x25, 255);
        /// <summary>A row, tile or card under the pointer, and a picked one.</summary>
        public static readonly Color Hover = new Color32(0x22, 0x25, 0x29, 255), Picked = new Color32(0x24, 0x23, 0x1C, 255);
        /// <summary>Text on solid gold.</summary>
        public static readonly Color Ink = new Color32(0x0A, 0x0A, 0x0A, 255);

        public enum Face { Wide, Text, TextMedium, TextBold, Hud, Symbols }

        private static readonly string[] Files =
            { "Michroma-Regular.ttf", "SairaSemiCondensed-Regular.ttf", "SairaSemiCondensed-Medium.ttf", "SairaSemiCondensed-SemiBold.ttf",
              "SairaSemiCondensed-Medium.ttf", // Hud: TextMedium with the line height the HUD was laid out for
              "B612Mono-Regular.ttf" };        // Symbols: never picked for text, it only lends Hud the signs Saira lacks (α, ▸)
        private static readonly TMP_FontAsset[] fonts = new TMP_FontAsset[Files.Length];
        private static readonly Font[] sources = new Font[Files.Length]; // kept alive: the dynamic atlases read from them
        private static readonly bool[] tried = new bool[Files.Length];
        private static readonly bool[] backed = new bool[Files.Length]; // has the game's font for missing characters

        public static TMP_FontAsset FontFor(Face f)
        {
            int i = (int)f;
            if (!tried[i])
            {
                tried[i] = true;
                try { fonts[i] = Load(i); }
                catch (Exception e) { Plugin.Log.LogWarning($"Sortie font {Files[i]}: {e.Message}. Using the game's font."); }
            }
            if (fonts[i] == null) return Ui.Font;
            if (!backed[i] && Ui.Font != null && Ui.FontReady) // the first screens come up before the game's font does
            {
                backed[i] = true;
                fonts[i].fallbackFontAssetTable?.Add(Ui.Font);
            }
            return fonts[i];
        }

        private static TMP_FontAsset Load(int i)
        {
            string file = Files[i];
            using (Stream s = typeof(SortieKit).Assembly.GetManifestResourceStream("NOWT.UI.Fonts." + file))
            {
                if (s == null) { Plugin.Log.LogWarning($"Sortie font {file} is missing from the DLL."); return null; }
                string dir = Path.Combine(Paths.CachePath, "NOWT-fonts");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, file);
                if (!File.Exists(path) || new FileInfo(path).Length != s.Length)
                    using (FileStream o = File.Create(path)) s.CopyTo(o);
                var font = new Font(path); // a path loads the font file itself (Unity's Internal_CreateFontFromPath)
                // The default (1024 atlas, 90 pt, one atlas) holds ~80 glyphs: once full, new characters drew blank.
                // 2048 atlases at 64 pt with multi-atlas on never run out.
                TMP_FontAsset fa = TMP_FontAsset.CreateFontAsset(font, 64, 6, GlyphRenderMode.SDFAA, 2048, 2048,
                    AtlasPopulationMode.Dynamic, true);
                if (fa == null || !fa.HasCharacter('A', false, true))
                {
                    Plugin.Log.LogWarning($"Sortie font {file} didn't load (no glyphs). Using the game's font.");
                    return null;
                }
                fa.name = Path.GetFileNameWithoutExtension(file) + " SDF (NOWT)";
                if (fa.fallbackFontAssetTable == null) fa.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
                if (file.StartsWith("Saira", StringComparison.Ordinal)) EvenDigits(fa);
                if ((Face)i == Face.Hud) FitHud(fa);
                sources[i] = font;
                font.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                fa.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                UnityEngine.Object.DontDestroyOnLoad(font);
                UnityEngine.Object.DontDestroyOnLoad(fa);
                Plugin.Log.LogInfo($"Sortie font loaded: {file}.");
                return fa;
            }
        }

        /// <summary>
        /// Makes all ten digits as wide as the widest, each centred in its place: Saira's own differ (a 1 is a third
        /// narrower than a 0), so a running number would shake and columns wouldn't line up.
        /// </summary>
        private static void EvenDigits(TMP_FontAsset fa)
        {
            if (!fa.TryAddCharacters("0123456789")) return;
            float widest = 0f;
            for (char c = '0'; c <= '9'; c++) widest = Mathf.Max(widest, fa.characterLookupTable[c].glyph.metrics.horizontalAdvance);
            for (char c = '0'; c <= '9'; c++)
            {
                Glyph g = fa.characterLookupTable[c].glyph;
                GlyphMetrics m = g.metrics;
                g.metrics = new GlyphMetrics(m.width, m.height, m.horizontalBearingX + (widest - m.horizontalAdvance) / 2f, m.horizontalBearingY, widest);
            }
        }

        /// <summary>
        /// The HUD was laid out for B612 Mono. Saira's capitals are lower and its line taller, so here it is drawn 8%
        /// bigger on B612's line: every line of the HUD keeps its height and place and only gets narrower.
        /// </summary>
        private static void FitHud(TMP_FontAsset fa)
        {
            const float Bigger = 1.08f, Up = 0.965f, Down = -0.25f; // B612's ascent and descent, in em
            FaceInfo f = fa.faceInfo;
            f.scale = Bigger;
            f.ascentLine = f.pointSize * Up / Bigger;
            f.descentLine = f.pointSize * Down / Bigger;
            f.lineHeight = f.ascentLine - f.descentLine;
            fa.faceInfo = f;
            TMP_FontAsset signs = FontFor(Face.Symbols);
            if (signs != Ui.Font) fa.fallbackFontAssetTable.Add(signs);
        }

        /// <summary>True when the font can draw every one of these characters (arrows and marks).</summary>
        public static bool Has(Face f, string chars)
        {
            TMP_FontAsset fa = FontFor(f);
            if (fa == null) return false;
            foreach (char c in chars) if (!fa.HasCharacter(c, true, true)) return false;
            return true;
        }

        /// <summary>A label placed by its top-left corner. spacing is in em (0.14 = the design's letter-spacing: 0.14em).</summary>
        public static TextMeshProUGUI Label(Transform parent, string name, Face face, float size, Color c,
            float x, float y, float w, float h, float spacing = 0f, TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft)
        {
            var t = Ui.Label(parent, name, size, c, a, false);
            t.font = FontFor(face);
            t.characterSpacing = spacing * 100f;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            Vector2 tl = new Vector2(0, 1);
            Ui.Place(t.rectTransform, tl, tl, new Vector2(x, -y), new Vector2(w, h));
            return t;
        }

        /// <summary>Width the label's text takes.</summary>
        public static float Width(TextMeshProUGUI t, string s = null) => t.GetPreferredValues(s ?? t.text).x;

        /// <summary>A 1-unit-wide outline drawn inside rt (keys, buttons): the design's inset box-shadow.</summary>
        public static GameObject Outline(Transform parent, Color c, float w = 2f) => MenuKit.Frame(parent, c, w);

        /// <summary>
        /// A keyboard key cap with its action after it ("H  HIDE MENU"), h high: the one way NOWT shows a key. Returns
        /// the right edge. The text grows and shrinks with the height unless it has a size of its own.
        /// </summary>
        public static float KeyHint(Transform parent, float x, float y, string key, string what, out RectTransform group, float h = 52f, float textSize = 0f)
        {
            float k = h / 52f, size = textSize > 0f ? textSize : 18f * k, gap = 12f * k;
            group = MenuKit.TL(parent, "Hint", x, y, 10, h);
            var cap = Label(group, "Key", Face.Wide, size, White, 0, 0, 10, h, 0.08f, TextAlignmentOptions.Center);
            cap.text = key;
            float kw = Mathf.Max(68f * k, Width(cap) + 32f * k);
            cap.rectTransform.sizeDelta = new Vector2(kw, h);
            Image box = MenuKit.Box(group, "Cap", 0, 0, kw, h, Color.clear);
            box.transform.SetAsFirstSibling();
            Outline(box.transform, Edge);
            var l = Label(group, "What", Face.Wide, size, Dim, kw + gap, 0, 10, h, 0.18f);
            l.text = what;
            float lw = Width(l);
            l.rectTransform.sizeDelta = new Vector2(lw + 4, h);
            group.sizeDelta = new Vector2(kw + gap + lw, h);
            return x + kw + gap + lw;
        }

        /// <summary>The look of a tab: gold with a gold underline when picked, white under the pointer, else dim.</summary>
        public static void PaintTab(TextMeshProUGUI label, Image underline, bool on, bool hover)
        {
            label.color = on ? Gold : hover ? White : Dim;
            underline.color = on ? Gold : Color.clear;
        }

        /// <summary>0..1 with eased ends.</summary>
        public static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
    }
}
