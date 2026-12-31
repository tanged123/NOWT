using System;
using System.Collections.Generic;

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
        /// <summary>
        /// True while a NO Aces High intro has cut the camera away to the aces: it is playing, it chose a camera cut
        /// (single player, or its multiplayer cinematic option) and the game's camera is on the intro's own camera
        /// state. The title card fades in before the cut and out after it, over normal flight, and NOWT's HUD stays
        /// up for those moments; the intro dips to black around both jumps, which covers the HUD switching. A
        /// title-card-only intro (no camera cut) plays over normal flight, so NOWT's HUD stays for it too.
        /// </summary>
        public static bool AcesIntroCovers(bool playing, bool cameraCut, bool cameraOnAces)
        {
            return playing && cameraCut && cameraOnAces;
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
        /// Splits a NO Aces High threat gauge text into the parts NOWT's aces line shows apart: what is going on,
        /// a detail that may be cut short, and a short reading that never is.
        /// "ACES ENGAGED  ·  MISTER X  1/4  ·  +2 MORE" → "ACES ENGAGED", "MISTER X", "1/4 +2";
        /// "ACE THREAT  62%" → "ACE THREAT", "", "62%";
        /// "ACE THREAT  ·  HIGH  ·  ACES MAY LAUNCH" → "ACE THREAT", "ACES MAY LAUNCH", "HIGH".
        /// Any other text is all state.
        /// </summary>
        public static void AcesThreatParts(string text, out string state, out string detail, out string reading)
        {
            detail = reading = "";
            var parts = new List<string>();
            foreach (string p in (text ?? "").Split('\u00B7')) parts.Add(p.Trim());
            state = parts[0];

            if (state == "ACES ENGAGED" || state == "ACES INBOUND")
            {
                string more = "";
                int last = parts.Count - 1;
                if (last >= 2 && parts[last].StartsWith("+", StringComparison.Ordinal) && parts[last].EndsWith(" MORE", StringComparison.Ordinal))
                {
                    more = " " + parts[last].Substring(0, parts[last].Length - " MORE".Length);
                    parts.RemoveAt(last);
                }
                detail = string.Join(" \u00B7 ", parts.GetRange(1, parts.Count - 1)); // a squadron's name may hold a dot of its own
                int sp = detail.LastIndexOf(' ');
                if (sp >= 0 && detail.IndexOf('/', sp) >= 0) // the aces left, "3/4"
                {
                    reading = detail.Substring(sp + 1);
                    detail = detail.Substring(0, sp).Trim();
                }
                reading = (reading + more).Trim();
                return;
            }

            const string threat = "ACE THREAT";
            if (!state.StartsWith(threat, StringComparison.Ordinal)) { state = (text ?? "").Trim(); return; }
            reading = state.Substring(threat.Length).Trim();
            state = threat;
            if (reading.Length == 0 && parts.Count > 1) { reading = parts[1]; parts.RemoveAt(1); }
            detail = string.Join(" \u00B7 ", parts.GetRange(1, parts.Count - 1));
        }

        /// <summary>Another mod's words in capitals as a sentence: "ACES INBOUND" → "Aces inbound".</summary>
        public static string Sentence(string text) =>
            string.IsNullOrEmpty(text) ? "" : char.ToUpperInvariant(text[0]) + text.Substring(1).ToLowerInvariant();

        /// <summary>A side's name on the aces line, with its squadrons once there are several: "Their aces", "Their aces x3".</summary>
        public static string AcesLabel(string side, int squadrons) => squadrons > 1 ? $"{side} x{squadrons}" : side;

        /// <summary>Aces side by side in one row of NOWT's aces block; more wrap onto further rows.</summary>
        public const int AcesPerRow = 8;

        /// <summary>
        /// Where bar i of count goes in a block this wide: rows of up to <see cref="AcesPerRow"/>, every row's bars
        /// as wide as the first row's, the first row on top.
        /// </summary>
        public static void AcesBar(int i, int count, float width, float gap, out int row, out float x, out float w)
        {
            int cols = Math.Min(Math.Max(count, 1), AcesPerRow);
            row = i / AcesPerRow;
            w = (width - gap * (cols - 1)) / cols;
            x = (i % AcesPerRow) * (w + gap);
        }

        /// <summary>Rows of bars for this many aces (at least one).</summary>
        public static int AcesRows(int count) => Math.Max(1, (count + AcesPerRow - 1) / AcesPerRow);
    }
}
