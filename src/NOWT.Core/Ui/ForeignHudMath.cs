using System;

namespace NOWT
{
    /// <summary>
    /// Where other mods' HUD pieces sit, as fractions of the screen height measured from the bottom, and how far
    /// NOWT's panels move to clear them. Game-free, unit tested. The pixel sizes are those the mods draw at
    /// 1080p; they scale with the screen height and the mod's own scale setting.
    /// </summary>
    internal static class ForeignHudMath
    {
        /// <summary>NO Aces High health bars: name line plus the first row of bars, 1080p px (its layout box).</summary>
        public const float AcesHealthHeight = 46f;
        /// <summary>NO Aces High health bars: each further row of 8 bars, 1080p px.</summary>
        public const float AcesHealthRowStep = 22f;
        /// <summary>NO Aces High threat gauge: half its height, 1080p px (drawn centred on its anchor).</summary>
        public const float AcesThreatHalfHeight = 19f;
        /// <summary>NO Aces High title card: seconds it takes to fade out after the intro's camera shots end.</summary>
        public const float AcesCardFade = 0.7f;

        /// <summary>
        /// True while a NO Aces High intro covers the screen as a cinematic: it is playing, it cut the camera away
        /// to the aces (single player, or its multiplayer cinematic option), and its shots and the title card's
        /// fade haven't finished. A title-card-only intro (no camera cut) plays over normal flight, so NOWT's
        /// HUD stays for it. When the cut ends early (danger nearby), NO Aces High clears the cut flag.
        /// </summary>
        public static bool AcesIntroCovers(bool playing, bool cameraCut, float clock, float cameraEnd)
        {
            return playing && cameraCut && clock < cameraEnd + AcesCardFade;
        }

        /// <summary>Gap kept between another mod's piece and NOWT's panels, reference px.</summary>
        public const float Margin = 8f;

        /// <summary>
        /// Top of NO Aces High's health bars, as a fraction of the screen height from the bottom. The bars hang
        /// upward from their anchor (y = fraction from the bottom).
        /// </summary>
        public static float AcesHealthTop(float y, float scale, int rows)
        {
            rows = Math.Max(1, rows);
            float h = (AcesHealthHeight + AcesHealthRowStep * (rows - 1)) * Math.Max(0.05f, scale);
            return y + h / HudLayoutMath.RefHeight;
        }

        /// <summary>Bottom of NO Aces High's threat gauge, as a fraction of the screen height from the bottom.</summary>
        public static float AcesThreatBottom(float y, float scale)
        {
            return y - AcesThreatHalfHeight * Math.Max(0.05f, scale) / HudLayoutMath.RefHeight;
        }

        /// <summary>Top of NO Aces High's threat gauge, as a fraction of the screen height from the bottom.</summary>
        public static float AcesThreatTop(float y, float scale)
        {
            return y + AcesThreatHalfHeight * Math.Max(0.05f, scale) / HudLayoutMath.RefHeight;
        }

        /// <summary>
        /// How far (reference px) NOWT's bottom-docked panels rise so they clear a foreign piece whose top is at
        /// topFraction of the screen height. Zero when nothing is there or the piece isn't in the bottom band
        /// (bandFraction, e.g. 0.25 = the lowest quarter): something placed higher doesn't touch the panels.
        /// </summary>
        public static float BottomInset(float topFraction, float bandFraction, float canvasHeight)
        {
            if (!(topFraction > 0f) || topFraction > bandFraction) return 0f;
            return topFraction * canvasHeight + Margin;
        }

        /// <summary>
        /// How far (reference px) NOWT's top-docked panels drop so they clear a foreign piece whose bottom is at
        /// bottomFraction of the screen height (from the bottom). Zero unless the piece is in the top band.
        /// </summary>
        public static float TopInset(float bottomFraction, float bandFraction, float canvasHeight)
        {
            if (!(bottomFraction < 1f) || bottomFraction < 1f - bandFraction) return 0f;
            return (1f - bottomFraction) * canvasHeight + Margin;
        }

        /// <summary>
        /// Splits a NO Aces High threat gauge text into its lead word and the rest, for a small key label and the
        /// reading: "ACES INBOUND  ·  AIST  4/4" → "ACES", "INBOUND · AIST 4/4"; "ACE THREAT  62%" → "ACE THREAT",
        /// "62%". Double spaces close up; any other text has no key.
        /// </summary>
        public static void AcesThreatKey(string text, out string key, out string rest)
        {
            text = (text ?? "").Trim();
            key = text.StartsWith("ACE THREAT", StringComparison.Ordinal) ? "ACE THREAT"
                : text.StartsWith("ACES", StringComparison.Ordinal) ? "ACES" : "";
            rest = text.Substring(key.Length).Trim();
            if (rest.StartsWith("\u00B7", StringComparison.Ordinal)) rest = rest.Substring(1).Trim();
            while (rest.Contains("  ")) rest = rest.Replace("  ", " ");
        }
    }
}
