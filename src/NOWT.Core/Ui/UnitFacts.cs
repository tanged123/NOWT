using System;
using System.Globalization;

namespace NOWT
{
    /// <summary>
    /// What the modpack's guide says about a ship, vehicle or weapon, as Modpack Balance hands it over
    /// (ModCompat.ModpackBalance). Texts are "" where the guide says nothing or doesn't know the unit.
    /// </summary>
    internal readonly struct UnitFacts
    {
        private readonly string mod, author, kind, note, why, priceBefore;

        private UnitFacts(string mod, string author, string kind, string note, string why, string priceBefore)
        {
            this.mod = mod;
            this.author = author;
            this.kind = kind;
            this.note = note;
            this.why = why;
            this.priceBefore = priceBefore;
        }

        public string Mod => mod ?? "";
        public string Author => author ?? "";
        /// <summary>The guide's class: "Radar SAM", "Destroyer".</summary>
        public string Kind => kind ?? "";
        /// <summary>What a launcher needs next to it.</summary>
        public string Note => note ?? "";
        public string Why => why ?? "";
        /// <summary>Millions, before the balance change; null when it is as its maker made it.</summary>
        public float? PriceBefore =>
            float.TryParse(priceBefore, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : (float?)null;

        public bool Known => Mod.Length > 0;
        public bool Modded => Known && Mod != AircraftFacts.GamesOwn;

        /// <summary>Reads { mod, author, class, note, why, price before }.</summary>
        public static UnitFacts ReadUnit(string[] f) => new UnitFacts(At(f, 0), At(f, 1), At(f, 2), At(f, 3), At(f, 4), At(f, 5));

        /// <summary>Reads { mod, author, why, price before }.</summary>
        public static UnitFacts ReadWeapon(string[] f) => new UnitFacts(At(f, 0), At(f, 1), null, null, At(f, 2), At(f, 3));

        private static string At(string[] f, int i) => f != null && i < f.Length ? f[i] : null;

        /// <summary>Whether a search finds the unit by its name, code, class, mod or author.</summary>
        public bool Matches(string query, string name, string code, string label)
        {
            foreach (string s in new[] { name, code, label, mod, author })
                if (s != null && s.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }
}
