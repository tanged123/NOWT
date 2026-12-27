using System;
using System.Globalization;

namespace NOWT
{
    /// <summary>
    /// What the modpack's guide says about an aircraft, as Modpack Balance hands it over (ModCompat.ModpackBalance): the
    /// mod it comes from, whether the AI flies it, and what was changed for balance and why. Texts are "" where the guide
    /// says nothing. An aircraft the guide doesn't know has no facts at all.
    /// </summary>
    internal struct AircraftFacts
    {
        /// <summary>What the guide calls the game's own aircraft.</summary>
        public const string GamesOwn = "Vanilla";

        private string[] read;

        private string At(int i) => read != null && i < read.Length ? read[i] ?? "" : "";
        private float? NumberAt(int i) =>
            float.TryParse(At(i), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : (float?)null;

        public bool Known => read != null;
        public string Mod => At(0);
        public string Author => At(1);
        public string AiUse => At(2);
        public string Why => At(3);
        public string Note => At(4);
        /// <summary>Before the balance change, or null when it is as its maker made it. The price is in millions.</summary>
        public float? PriceBefore => NumberAt(5);
        public float? RankBefore => NumberAt(6);
        public float? RcsBefore => NumberAt(7);

        public bool Modded => Mod.Length > 0 && Mod != GamesOwn;
        public bool Rebalanced => PriceBefore != null || RankBefore != null || RcsBefore != null;

        /// <summary>Reads { mod, author, ai use, why, note, price before, rank before, rcs before }; null is an unknown aircraft.</summary>
        public static AircraftFacts Read(string[] facts) => new AircraftFacts { read = facts };
    }
}
