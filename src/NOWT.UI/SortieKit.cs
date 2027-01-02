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
    /// THE LOOK of NOWT's menus: plain, with room. Text in Saira Semi Condensed on flat dark panels, white for what
    /// matters and grey for the rest. The fonts (SIL Open Font License, licences next to them in Fonts/) ship inside this
    /// DLL; they are written to BepInEx/cache once and loaded as dynamic TMP fonts. If that fails the game's own font
    /// stands in.
    ///
    /// THE LOOK RULE, for every menu:
    /// - No frames, no cut corners, no coloured bars, no boxes in boxes, no lines between rows. Room keeps things apart.
    /// - Words as in a sentence: "Fuel and check". Capitals, like gold, are for the one button that leads on, such as
    ///   NEXT: LOADOUT. A page has one of those at most.
    /// - What is picked has a lighter plate (<see cref="Picked"/>) and white text; a button has <see cref="Button"/>.
    /// - Every fact and filter stays, but the details come after the thing itself: smaller, or grey.
    ///
    /// THE FONT RULE. Saira for everything: Text for sentences, TextMedium for names, values, titles and buttons. The flight
    /// HUD uses it too (Hud). Michroma (Wide) is left to the HUD's few labels and the game's name while it starts.
    /// Make text with <see cref="Label"/>, MenuKit.Label, HudB.Label or the helpers built on them; none of them needs a
    /// font set afterwards. FontRuleTests fails when a screen picks a font itself.
    ///
    /// THE COLOUR RULE. Menus use the colours below and nothing else: White for names, values and what is picked, Body for
    /// sentences, Dim for the rest, Red for danger, Good for done. The HUD uses the game's own theme (Ui.HudInk,
    /// HudWarning, HudAlert, HudHostile), and so does anything that means a side. LookRuleTests fails when a screen mixes
    /// a colour of its own.
    ///
    /// THE UNIT RULE. Small (lists, tiles, maps): the game's map icon. Large (HUD, spectator): the outline from above
    /// that the pilot has of their own aircraft, damage tinted by TopView.Tint.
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
        public static readonly Color Body = new Color32(0xC9, 0xCC, 0xD0, 255);
        public static readonly Color Dim = new Color32(0x9A, 0x9E, 0xA4, 255);
        public static readonly Color Faint = new Color32(0x62, 0x66, 0x6B, 255);
        public static readonly Color Edge = new Color32(0x4A, 0x4D, 0x52, 255);
        public static readonly Color Line = new Color32(0x3A, 0x3D, 0x42, 255);
        public static readonly Color BoxBg = new Color32(0x14, 0x16, 0x19, 255);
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
        /// <summary>
        /// A menu's panel. Barely clear: the game blends in linear light, where a bright sky shows through a fill of 93%
        /// as if it were 70%.
        /// </summary>
        public static readonly Color Panel = new Color32(0x14, 0x16, 0x19, 251);
        /// <summary>On a panel: a button, one under the pointer, one that is switched on; a row or tile under the pointer, a picked one; a field.</summary>
        public static readonly Color Button = new Color32(0x2C, 0x2E, 0x30, 255), ButtonHot = new Color32(0x3A, 0x3C, 0x3F, 255), ButtonOn = new Color32(0x52, 0x55, 0x59, 255),
            Hover = new Color32(0x22, 0x24, 0x27, 255), Picked = new Color32(0x35, 0x37, 0x3A, 255), Field = new Color32(0x25, 0x27, 0x2A, 255);
        /// <summary>The spots that show a dimmer text inside a label, for rich text.</summary>
        public const string DimTag = "<color=#9A9EA4>";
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

        /// <summary>Gives a text that the game made one of the faces; without the font file it keeps its own.</summary>
        public static void SetFace(TextMeshProUGUI text, Face face)
        {
            TMP_FontAsset font = FontFor(face);
            if (font != null) text.font = font;
        }

        /// <summary>The same for a text of Unity's older kind, which other mods still use. Its box no longer cuts it: Saira's line is higher.</summary>
        public static void SetFace(Text text, Face face)
        {
            FontFor(face);
            if (sources[(int)face] == null) return;
            text.font = sources[(int)face];
            text.verticalOverflow = VerticalWrapMode.Overflow;
        }

        /// <summary>
        /// Keeps a label to one line and ends it with "…" where its box does. Use this for every such label, with a Midline
        /// or Center alignment: in this mode TextMeshPro draws nothing at all when the line is taller than the box, and Saira's
        /// line is 1.57 times the font size. The equal margins give it that height without moving the text.
        /// </summary>
        public static void CutLine(TextMeshProUGUI t)
        {
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.margin = new Vector4(0f, -t.fontSize, 0f, -t.fontSize);
        }

        /// <summary>Width the label's text takes.</summary>
        public static float Width(TextMeshProUGUI t, string s = null) => t.GetPreferredValues(s ?? t.text).x;

        /// <summary>A thin outline drawn inside rt, for a drawing such as the cargo bay; panels and buttons have none.</summary>
        public static GameObject Outline(Transform parent, Color c, float w = 2f) => MenuKit.Frame(parent, c, w);

        /// <summary>
        /// A key with its action after it ("H  Hide panels"), h high: the one way NOWT shows a key. Returns the right edge.
        /// The text grows and shrinks with the height unless it has a size of its own.
        /// </summary>
        public static float KeyHint(Transform parent, float x, float y, string key, string what, out RectTransform group, float h = 52f, float textSize = 0f)
        {
            float size = textSize > 0f ? textSize : 24f * h / 52f, gap = size * 0.4f;
            group = MenuKit.TL(parent, "Hint", x, y, 10, h);
            TextMeshProUGUI k = Label(group, "Key", Face.TextMedium, size, White, 0, 0, 10, h);
            k.text = key;
            float kw = Width(k) + 2f;
            k.rectTransform.sizeDelta = new Vector2(kw, h);
            TextMeshProUGUI l = Label(group, "What", Face.Text, size, Dim, kw + gap, 0, 10, h);
            l.text = what;
            float lw = Width(l) + 2f;
            l.rectTransform.sizeDelta = new Vector2(lw, h);
            group.sizeDelta = new Vector2(kw + gap + lw, h);
            return x + kw + gap + lw;
        }

        /// <summary>The look of a tab: white when picked or under the pointer, else dim.</summary>
        public static void PaintTab(TextMeshProUGUI label, bool on, bool hover) => label.color = on || hover ? White : Dim;

        /// <summary>0..1 with eased ends.</summary>
        public static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
    }
}
