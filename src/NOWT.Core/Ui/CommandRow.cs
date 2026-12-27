using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>What a row of the command bar is.</summary>
    internal enum CommandKind { Button, Slider, Weapon, Card, Stock, Text }

    /// <summary>Where on the command bar a row goes.</summary>
    internal enum CommandPlace { Order, More, Slot, Side, Main }

    /// <summary>
    /// One thing the RTS mod wants on the bar of a selected unit: a button, a weapon with its FIRE button, a stock.
    /// The mod hands it over as an array of plain values, because neither mod may contain code of the other.
    /// No game or Unity types.
    /// </summary>
    internal sealed class CommandRow
    {
        /// <summary>kind, place, key, label, enabled, on, tip, value, min, max, text; a slider may add where the unit is now.</summary>
        public const int Fields = 11;

        public CommandKind Kind;
        public CommandPlace Place;
        /// <summary>Names the row when it is clicked or dragged; the same thing keeps the same key.</summary>
        public string Key = "";
        public string Label = "", Tip = "", Text = "";
        public bool Enabled, On;
        public float Value, Min, Max;
        /// <summary>Where the unit is now on a slider's own scale, which need not be in metres; NaN when that isn't known.</summary>
        public float Now = float.NaN;

        /// <summary>
        /// Reads what the mod handed over. Null for a row this version doesn't know, so that a newer mod can add kinds
        /// without breaking the bar; throws when the row isn't built as agreed.
        /// </summary>
        public static CommandRow From(object[] raw)
        {
            if (raw == null || raw.Length < Fields) throw new FormatException($"a command row has {raw?.Length ?? 0} entries, not {Fields}");
            if (!Enum.TryParse((string)raw[0], true, out CommandKind kind) || !Enum.TryParse((string)raw[1], true, out CommandPlace place)) return null;
            return new CommandRow
            {
                Kind = kind, Place = place,
                Key = (string)raw[2] ?? "", Label = (string)raw[3] ?? "",
                Enabled = (bool)raw[4], On = (bool)raw[5],
                Tip = (string)raw[6] ?? "",
                Value = (float)raw[7], Min = (float)raw[8], Max = (float)raw[9],
                Text = (string)raw[10] ?? "",
                Now = raw.Length > Fields ? (float)raw[Fields] : float.NaN,
            };
        }

        /// <summary>How far along a slider's value is, or how full a stock or a weapon is: 0 to 1.</summary>
        public float Share => Max > Min ? Math.Max(0f, Math.Min(1f, (Value - Min) / (Max - Min))) : 0f;

        /// <summary>What is left of all weapons together, 0 to 1; -1 without any. Each kind counts alike.</summary>
        public static float Ammunition(List<CommandRow> rows)
        {
            float sum = 0f;
            int n = 0;
            foreach (CommandRow r in rows)
                if (r.Kind == CommandKind.Weapon && r.Max > 0f) { sum += Math.Min(1f, r.Value / r.Max); n++; }
            return n > 0 ? sum / n : -1f;
        }
    }

    /// <summary>Where things go on the command bar. In the HUD canvas's units, y down. No game or Unity types.</summary>
    internal static class CommandLayout
    {
        public struct Spot { public int Line; public float X, Width; }

        /// <summary>
        /// Sets out the rows of the bar's middle in lines. A stock or a text starts a line and the buttons after it follow
        /// on that line; what doesn't fit goes on to the next. widths: how wide each row wants to be. Returns the number of lines.
        /// </summary>
        public static int Flow(List<CommandRow> rows, List<float> widths, float room, float gap, List<Spot> spots)
        {
            spots.Clear();
            int line = -1;
            float x = 0f;
            for (int i = 0; i < rows.Count; i++)
            {
                float w = Math.Min(widths[i], room);
                bool starts = rows[i].Kind != CommandKind.Button;
                if (line < 0 || starts || x + w > room + 0.01f) { line++; x = 0f; }
                spots.Add(new Spot { Line = line, X = x, Width = w });
                x += w + gap;
            }
            return line + 1;
        }

        /// <summary>
        /// Puts the bar in the free part of the screen: its middle as an offset from the screen's, and its scale. It stays
        /// in the middle of the screen where it fits, moves aside for a window, and shrinks when there is too little room.
        /// </summary>
        public static void Fit(float left, float right, float screen, float width, float margin, out float offset, out float scale)
        {
            left = Math.Max(0f, left) + margin;
            right = Math.Min(screen, right) - margin;
            if (right - left < width * 0.4f) { left = margin; right = screen - margin; } // no room worth the name: the window goes under
            scale = Math.Min(1f, (right - left) / width);
            float half = width * scale / 2f, middle = Math.Max(left + half, Math.Min(right - half, screen / 2f));
            offset = middle - screen / 2f;
        }

        /// <summary>How many things of a list get a place of their own when only so many places are there: the last then says how many are left.</summary>
        public static int Shown(int count, int places) => count <= places ? count : places - 1;
    }
}
