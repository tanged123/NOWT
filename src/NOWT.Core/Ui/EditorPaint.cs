using System;

namespace NOWT
{
    /// <summary>What a flat plate in the mission editor becomes. The Unity side turns these into the look rule's colours.</summary>
    internal enum PlateLook
    {
        /// <summary>Stays as the game has it: a dimmed screen behind a popup, a picture, a coloured mark.</summary>
        Keep,
        /// <summary>Goes, and only its room stays: a box in a box, a line, a frame.</summary>
        Clear,
        Panel, Button, ButtonOn, Field, Gold,
        /// <summary>The part of a slider or scroll bar that is dragged.</summary>
        Knob
    }

    internal enum TextLook { White, Body, Dim, Faint, Red, Amber, Ink }

    /// <summary>What the game's editor draws something on or in.</summary>
    internal enum EditorPart { None, Button, Field, Dropdown, Toggle, Slider, ScrollBar }

    /// <summary>One plate of the game's editor, as the rule sees it.</summary>
    internal struct EditorPlate
    {
        /// <summary>The game's sprite; null or empty for a plain rectangle.</summary>
        public string sprite;
        public float r, g, b, a;
        /// <summary>The control whose own plate this is.</summary>
        public EditorPart of;
        /// <summary>The control it lies in, if it isn't that one's own plate.</summary>
        public EditorPart inside;
        /// <summary>It shows that a switch is on, or how far a slider is.</summary>
        public bool mark;
        /// <summary>A panel already lies behind it.</summary>
        public bool onPanel;
        /// <summary>It covers all of what holds it.</summary>
        public bool stretched;
    }

    /// <summary>
    /// The rule that gives the game's mission editor NOWT's look (SortieKit): flat dark panels, no boxes in boxes, no
    /// frames or lines, gold only on the button that leads on. It goes by what a plate is for, not by its name, so it also
    /// covers windows that a game update adds. No game or Unity types.
    /// </summary>
    internal static class EditorPaint
    {
        /// <summary>The text size from which a line is a heading.</summary>
        private const float HeadingFrom = 20.5f;

        // the game's own plates and frames; any other sprite is a picture or an icon
        private static readonly string[] plates = { "UISprite", "Background", "InputFieldBackground", "panel-background", "outline" };

        public static bool IsPlate(string sprite) => string.IsNullOrEmpty(sprite) || Array.IndexOf(plates, sprite) >= 0;

        public static PlateLook Plate(EditorPlate p)
        {
            if (!IsPlate(p.sprite)) return PlateLook.Keep;
            bool coloured = Colourful(p.r, p.g, p.b), plain = string.IsNullOrEmpty(p.sprite);
            if (p.sprite == "outline") return coloured ? PlateLook.Keep : PlateLook.Clear;
            if (p.mark) return PlateLook.ButtonOn;
            switch (p.of)
            {
                case EditorPart.Button:
                    if (p.a < 0.02f) return PlateLook.Clear; // a word to click
                    return p.a > 0.5f && p.g - p.r > 0.35f ? PlateLook.Gold : PlateLook.Button;
                case EditorPart.Toggle: return PlateLook.Button;
                case EditorPart.Field: case EditorPart.Dropdown: return PlateLook.Field;
                case EditorPart.Slider: case EditorPart.ScrollBar: return PlateLook.Knob;
            }
            if (p.a < 0.2f) return PlateLook.Clear;
            switch (p.inside)
            {
                case EditorPart.Button when Spread(p.r, p.g, p.b) > 0.4f: return PlateLook.Keep; // the counts of warnings and errors
                case EditorPart.Field: case EditorPart.Dropdown: return PlateLook.Field;
                case EditorPart.Slider: return PlateLook.Button; // its track
                case EditorPart.ScrollBar: case EditorPart.Button: case EditorPart.Toggle: return PlateLook.Clear;
            }
            if (plain)
            {
                if (coloured || p.r > 0.6f) return PlateLook.Keep;            // a mark, or where a picture comes
                if (p.r + p.g + p.b < 0.01f && p.stretched) return PlateLook.Keep; // the dimmed screen behind a popup
                if (p.onPanel) return PlateLook.Clear;
                return p.stretched ? PlateLook.Keep : PlateLook.Panel;        // the backdrop of the whole editor
            }
            if (p.onPanel) return PlateLook.Clear;
            return p.stretched ? PlateLook.Clear : PlateLook.Panel;           // a window's own shade over the whole screen goes
        }

        public static TextLook Text(float r, float g, float b, float size, EditorPart inside, bool placeholder, bool onGold)
        {
            if (onGold) return TextLook.Ink;
            if (inside == EditorPart.Field) return placeholder ? TextLook.Faint : TextLook.White;
            if (Colourful(r, g, b))
            {
                if (r > 1.35f * g) return TextLook.Red;
                if (r > 0.8f && b < 0.6f * r) return TextLook.Amber;
                return TextLook.White; // the game's green headings
            }
            if (inside != EditorPart.None || Heading(size)) return TextLook.White;
            return r > 0.3f && r < 0.6f ? TextLook.Dim : TextLook.Body;
        }

        public static bool Heading(float size) => size >= HeadingFrom;

        /// <summary>The few sizes of the look rule instead of the editor's many.</summary>
        public static float Size(float size, EditorPart inside)
        {
            if (Heading(size) && inside == EditorPart.None) return 18f;
            return size >= 15f ? 16f : size >= 13f ? 15f : 14f;
        }

        /// <summary>A line of Saira is this many times as high as its text size; the game's font needed 1.17.</summary>
        public const float SairaLine = 1.57f;

        /// <summary>How far one line sticks out above, and as far below, a box of that height; 0 if it fits.</summary>
        public static float LineRoom(float size, float boxHeight) => Math.Max(0f, (float)Math.Ceiling((size * SairaLine - boxHeight) / 2f));

        /// <summary>
        /// Map tiles that fit a box, as many to a row as keeps them largest. A tile is <paramref name="shape"/> times as
        /// wide as it is high.
        /// </summary>
        public static (int perRow, float width, float height) Tiles(int count, float boxW, float boxH, float gap, float shape)
        {
            (int perRow, float w, float h) best = (1, 0f, 0f);
            for (int n = 1; n <= Math.Max(1, count); n++)
            {
                int rows = (Math.Max(1, count) + n - 1) / n;
                float w = Math.Min((boxW - (n - 1) * gap) / n, (boxH - (rows - 1) * gap) / rows * shape);
                if (w > best.w) best = (n, w, w / shape);
            }
            return best;
        }

        private static bool Colourful(float r, float g, float b) => Spread(r, g, b) > 0.15f;

        private static float Spread(float r, float g, float b) => Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
    }
}
