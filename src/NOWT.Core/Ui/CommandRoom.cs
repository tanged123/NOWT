using System;

namespace NOWT
{
    /// <summary>
    /// Where the radio captions and the aces block stand in an RTS mod's command view, on the HUD's board. The mod says
    /// which part of the screen its windows leave free: the captions go to its top left corner, the aces block to the
    /// middle of its top edge, as near the middle of the screen as the captions allow.
    /// </summary>
    internal readonly struct CommandRoom
    {
        private const float Gap = 24f, MinHeight = 90f, MinAcesHeight = 400f;

        /// <summary>False when the captions don't fit: they stay hidden.</summary>
        public readonly bool Fits;
        /// <summary>Is there room for the aces block beside the captions?</summary>
        public readonly bool FitsAces;
        /// <summary>Top left corner of the captions, y down.</summary>
        public readonly float X, Y;
        /// <summary>Left edge of the aces block; it starts at <see cref="Y"/> too.</summary>
        public readonly float AcesX;
        /// <summary>The captions' lines that fit, one under the other.</summary>
        public readonly int Rows;

        private CommandRoom(float x, float y, float acesX, bool fitsAces, int rows)
        {
            Fits = true;
            X = x;
            Y = y;
            AcesX = acesX;
            FitsAces = fitsAces;
            Rows = rows;
        }

        /// <summary>The places for a free part of the board (x and y of its edges, y down) that is width wide.</summary>
        public static CommandRoom Place(float width, float left, float top, float right, float bottom, float acesWidth)
        {
            if (right - left < LeftColumn.W || bottom - top < MinHeight) return default;
            float first = left + LeftColumn.W + Gap, last = right - acesWidth;
            bool aces = last >= first && bottom - top >= MinAcesHeight; // under the large map the selected units have the middle
            float x = aces ? Math.Max(first, Math.Min((width - acesWidth) / 2f, last)) : 0f;
            int rows = Math.Max(1, Math.Min(RadioText.HistoryRows, (int)((bottom - top) / RadioText.CaptionRoom)));
            return new CommandRoom(left, top, x, aces, rows);
        }
    }
}
