using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NOWT
{
    /// <summary>Which family of versions the modpack's records put a unit in. Without a family, <see cref="name"/> is null.</summary>
    internal readonly struct FamilyPlace
    {
        /// <summary>The family ("AFV8"), and what this version is called in it, or "" if the unit's own name says it.</summary>
        public readonly string name, version;
        /// <summary>From 0 up. The family goes by the version at 0.</summary>
        public readonly int place;

        public FamilyPlace(string name, string version, int place) { this.name = name; this.version = version ?? ""; this.place = place; }

        /// <summary>Reads what ModpackBalance.HangarInfo.FamilyOf answers: the three above, or null.</summary>
        public static FamilyPlace Read(string[] answer) =>
            answer != null && answer.Length >= 3 && !string.IsNullOrEmpty(answer[0]) && int.TryParse(answer[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int place)
                ? new FamilyPlace(answer[0], answer[1], place)
                : default;
    }

    /// <summary>
    /// Ships and vehicles that are versions of one: a list shows them as one row (ListPlan), whatever they are for. No
    /// game or Unity types. Aircraft have <see cref="AircraftFamilies"/> on top, which also goes by their designations.
    /// </summary>
    internal static class UnitFamilies
    {
        /// <summary>
        /// Gives a list's entries their families and puts the versions of one together, in the family's order, where the
        /// first of them stood. A version whose relatives aren't in the list stays a unit by itself.
        /// </summary>
        public static void Arrange<T>(List<T> entries, Func<T, FamilyPlace> placeOf) where T : ListEntry
        {
            var units = new List<List<(T entry, FamilyPlace at)>>();
            var named = new Dictionary<string, List<(T, FamilyPlace)>>();
            foreach (T e in entries)
            {
                FamilyPlace at = placeOf(e);
                if (at.name == null || !named.TryGetValue(at.name, out List<(T, FamilyPlace)> f))
                {
                    units.Add(f = new List<(T, FamilyPlace)>());
                    if (at.name != null) named[at.name] = f;
                }
                f.Add((e, at));
            }
            entries.Clear();
            foreach (List<(T entry, FamilyPlace at)> unit in units)
            {
                List<(T entry, FamilyPlace at)> f = unit.OrderBy(m => m.at.place).ToList();
                foreach ((T e, FamilyPlace at) in f)
                {
                    bool several = f.Count > 1;
                    e.family = e.title = several ? at.name : null;
                    e.version = several ? VersionName(at, e.name) : null;
                    e.home = several ? f[0].entry.group : -1;
                    entries.Add(e);
                }
            }
        }

        /// <summary>What a version is called under its family's row: "AFV8 EW" is "EW", and one that has no short name keeps its own.</summary>
        public static string VersionName(FamilyPlace at, string unitName)
        {
            if (at.version.Length > 0) return at.version;
            unitName = unitName ?? "";
            return unitName.StartsWith(at.name + " ", StringComparison.OrdinalIgnoreCase) ? unitName.Substring(at.name.Length + 1) : unitName;
        }

        /// <summary>The quiet words after a family's name.</summary>
        public static string Count(int versions) => versions + " versions";
    }
}
