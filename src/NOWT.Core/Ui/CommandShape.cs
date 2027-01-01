using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// How large the bar of a selected unit is in the command view, and where its columns are: only as wide and as high as
    /// what the unit has to show. Worked out once when a unit is selected, so that the bar keeps its size while it stays
    /// selected. In the HUD canvas's units, y down from the bar's top. No game or Unity types.
    /// </summary>
    internal sealed class CommandShape
    {
        public const float Pad = 18f, X0 = 166f, Ring = 148f;          // the margin, the first column, the damage picture
        public const float RowY = 62f, CardY = 50f, StockY = 52f;      // the readings; the cards of several units; a building's stocks
        public const float FootH = 56f, OrderW = 108f, SlotW = 240f;   // the row of orders, one button, the slider
        public const float Gap = 20f, ButtonGap = 8f;
        public const float GunY = 10f, GunRow = 26f;
        public const float CardH = 50f, CardGap = 6f;
        public const float StoreX = X0 + 140f;                         // a building's stocks begin after its condition
        public const int CardColumns = 4;
        /// <summary>What a line of the middle needs: a stock with its three buttons, or a few words and what can be done about them.</summary>
        public const float LineW = 688f;

        public const float HeadGap = 24f;                              // between the name and what stands beside it
        public const float AceY = 57f, AceH = 20f;                     // an ace's squadron, on a line of its own below the type

        /// <summary>The most a name may widen the bar to; what is longer than that is cut.</summary>
        private const float HeadMax = 640f;
        private const float Low = 122f, Narrow = 420f, Least = 176f, ReadH = 52f, GunGap = 28f, CardMin = 200f, CardMax = 224f, ButtonsW = 548f;

        /// <summary>The bar's width, and the height above its row of orders.</summary>
        public float W { get; private set; }
        public float FootY { get; private set; } = Low;
        /// <summary>Where the readings end; the name and what is beside it end there too.</summary>
        public float HeadEnd { get; private set; }
        /// <summary>Where the readings begin: lower under an ace, whose squadron has a line above them.</summary>
        public float ReadY { get; private set; } = RowY;
        /// <summary>The weapons' column; 0 without one.</summary>
        public float GunX { get; private set; }
        public float Right => W - Pad;
        /// <summary>Without orders it ends below the readings, but not above the words under the damage picture.</summary>
        public float H => hasFoot ? FootY + FootH : Math.Max(FootY + 8f, Least);

        public int Columns { get; private set; } = CardColumns;
        public float CardW { get; private set; }

        private bool hasFoot;
        private float[] cells = new float[0];

        /// <summary>Where a reading starts and how wide it is; the last of several has what room is left.</summary>
        public float CellX(int i)
        {
            float x = X0;
            for (int j = 0; j < i; j++) x += cells[j] + Gap;
            return x;
        }

        public float CellW(int i) => cells[i];

        /// <summary>One unit. readings: how wide each wants to be. guns: rows of weapons, gunsW their width. foot: see <see cref="Foot"/>. lines: it has lines of its own below the readings. head: see <see cref="Head"/>. ace: its squadron stands above the readings.</summary>
        public static CommandShape One(IReadOnlyList<float> readings, int guns, float gunsW, float foot, bool lines = false, float head = 0f, bool ace = false)
        {
            var s = new CommandShape { cells = new List<float>(readings).ToArray() };
            float wants = -Gap;
            foreach (float w in s.cells) wants += w + Gap;
            float side = guns > 0 ? GunGap + gunsW : 0f;
            float inner = Math.Max(Math.Max(Math.Max(wants, head) + side, foot), lines ? LineW : Narrow);
            if (s.cells.Length > 1) s.cells[s.cells.Length - 1] += inner - side - wants;
            s.Close(inner);
            s.HeadEnd = s.Right - side;
            if (guns > 0) s.GunX = s.HeadEnd + GunGap;
            if (ace) s.ReadY += AceH;
            s.FootY = Math.Max(Low + s.ReadY - RowY, guns > 0 ? GunY + guns * GunRow + 4f : 0f);
            s.hasFoot = foot > 0f;
            if (!s.hasFoot && !lines) s.ReadY += (s.H - s.ReadY - ReadH) / 3f; // they share what room the orders left
            return s;
        }

        /// <summary>Several units: a card for each type.</summary>
        public static CommandShape Several(int cards, float foot)
        {
            var s = new CommandShape { Columns = Math.Max(1, Math.Min(CardColumns, cards)) };
            float gaps = (s.Columns - 1) * ButtonGap;
            float inner = Math.Max(s.Columns * CardMin + gaps, foot);
            s.CardW = Math.Min(CardMax, (inner - gaps) / s.Columns);
            s.Close(inner);
            int lines = (cards + s.Columns - 1) / s.Columns;
            s.FootY = Math.Max(Low, CardY + lines * (CardH + CardGap) + 4f);
            s.hasFoot = foot > 0f;
            return s;
        }

        /// <summary>A building with things of its own to do beside its condition. stocks: it has a store with buttons after it.</summary>
        public static CommandShape Store(bool stocks, float foot)
        {
            var s = new CommandShape { cells = new[] { StoreX - X0 - Gap } };
            s.Close(Math.Max(StoreX - X0 + (stocks ? LineW : ButtonsW), foot));
            s.hasFoot = foot > 0f;
            return s;
        }

        /// <summary>
        /// The width the lines above the readings need so that none runs into another: the name with what is beside it, the
        /// line under it, an ace's squadron. 0 for a text that isn't there.
        /// </summary>
        public static float Head(float name, float beside, float who, float squadron) =>
            Math.Min(HeadMax, Math.Max(Math.Max(name + (beside > 0f ? HeadGap + beside : 0f), who), squadron));

        private void Close(float inner)
        {
            W = X0 + inner + Pad;
            HeadEnd = Right;
        }

        /// <summary>The width the lowest row needs for its orders, and for the slider or words beside them (0 without).</summary>
        public static float Foot(int orders, float slot) =>
            Math.Max(0f, orders * (OrderW + ButtonGap) - ButtonGap) + (slot > 0f ? slot + 2 * ButtonGap : 0f);
    }
}
