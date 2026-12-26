using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// Radio lines to add to NO Aces High's built-in ones, from a voice pack's <c>lines.txt</c> (no Unity types, so it is
    /// unit tested). One line a row, fields apart by tabs: the faction that says it ("BDF", "PALA", or "-" for all), the
    /// mod's event ("intro"), and the line as the mod writes it, "AWACS: " and placeholders included. A fourth field
    /// "group" keeps it for a speaker who has somebody to say it to. "#" rows and rows that don't parse are skipped.
    /// </summary>
    internal static class ExtraLines
    {
        internal sealed class Line
        {
            public string Side, Event, Text;
            public bool ToOthers;

            public bool For(string side) => Side == "-" || string.Equals(Side, side, StringComparison.OrdinalIgnoreCase);
        }

        public static List<Line> Parse(IEnumerable<string> rows)
        {
            var lines = new List<Line>();
            foreach (string row in rows)
            {
                string[] f = row.Split('\t');
                if (row.StartsWith("#", StringComparison.Ordinal) || f.Length < 3) continue;
                var line = new Line { Side = f[0].Trim(), Event = f[1].Trim(), Text = f[2].Trim(), ToOthers = f.Length > 3 && f[3].Trim() == "group" };
                if (line.Side.Length > 0 && line.Event.Length > 0 && line.Text.Length > 0) lines.Add(line);
            }
            return lines;
        }
    }
}
