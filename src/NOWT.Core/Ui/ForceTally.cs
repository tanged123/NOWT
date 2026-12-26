using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>One line of a list on the map's faction panel: what it is, and how many.</summary>
    internal readonly struct ForceRow
    {
        public readonly string Name;
        public readonly int Count;
        public ForceRow(string name, int count) { Name = name; Count = count; }
    }

    /// <summary>Turns unit counts into the lists on the map's faction panel. No game or Unity types.</summary>
    internal static class ForceTally
    {
        /// <summary>
        /// Adds up rows with the same name (variants of one aircraft can share it), leaves out what there is none of,
        /// and puts the most numerous first, then by name.
        /// </summary>
        public static List<ForceRow> Rows(IEnumerable<ForceRow> counts)
        {
            var sum = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (ForceRow r in counts)
            {
                if (r.Count <= 0) continue;
                string name = string.IsNullOrWhiteSpace(r.Name) ? "Other" : r.Name.Trim();
                sum.TryGetValue(name, out int n);
                sum[name] = n + r.Count;
            }
            var rows = new List<ForceRow>(sum.Count);
            foreach (KeyValuePair<string, int> p in sum) rows.Add(new ForceRow(p.Key, p.Value));
            rows.Sort((a, b) => a.Count != b.Count ? b.Count.CompareTo(a.Count) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return rows;
        }

        public static int Total(IEnumerable<ForceRow> rows)
        {
            int n = 0;
            foreach (ForceRow r in rows) n += r.Count;
            return n;
        }

        /// <summary>A readable name for the game's vehicle type codes (VehicleType); an unknown one as it is.</summary>
        public static string VehicleName(string type)
        {
            switch (type)
            {
                case "TRUCK": return "Trucks";
                case "UGV": return "Unmanned vehicles";
                case "LCV": return "Light vehicles";
                case "AFV": return "Armoured vehicles";
                case "MBT": return "Tanks";
                case "ART": return "Artillery";
                case "AAA": return "Anti-air guns";
                case "IR_SAM": return "Infrared SAMs";
                case "R_SAM": return "Radar SAMs";
                case "RDR": return "Radars";
                default: return Plain(type);
            }
        }

        /// <summary>A readable name for the game's building type codes (BuildingType); an unknown one as it is.</summary>
        public static string BuildingName(string type)
        {
            switch (type)
            {
                case "CIV": return "Civilian";
                case "FAC": return "Factories";
                case "RDR": return "Radars";
                case "DEP": return "Depots";
                case "HGR": return "Hangars";
                case "DEF": return "Defences";
                case "AMMO": return "Ammunition";
                default: return Plain(type);
            }
        }

        private static string Plain(string type) => (type ?? "").Replace('_', ' ');

        /// <summary>Lines a list of this many entries takes in this many columns.</summary>
        public static int Lines(int count, int columns) => count <= 0 ? 0 : (count + columns - 1) / columns;

        /// <summary>Where entry i goes when the list reads down the first column, then the next.</summary>
        public static (int column, int line) Slot(int i, int count, int columns)
        {
            int lines = Math.Max(1, Lines(count, columns));
            return (i / lines, i % lines);
        }
    }
}
