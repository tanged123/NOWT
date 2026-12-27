using System.Text.RegularExpressions;

namespace NOWT
{
    /// <summary>Ammo readouts for the HUD (game-free, unit tested).</summary>
    internal static class AmmoText
    {
        /// <summary>Relative size of the "+reserve" suffix (TextMeshPro rich text).</summary>
        public const string ReserveSize = "65%";

        /// <summary>
        /// "12" or, when a reload mod tracks a reserve for the weapon, "12+24" with the reserve smaller.
        /// A tracked reserve of 0 still shows ("12+0"): the weapon reloads, but the reserve is spent.
        /// Negative numbers (never valid) show as 0.
        /// </summary>
        public static string Format(int ammo, bool hasReserve, int reserve)
        {
            if (ammo < 0) ammo = 0;
            if (!hasReserve) return ammo.ToString();
            if (reserve < 0) reserve = 0;
            return ammo + "<size=" + ReserveSize + ">+" + reserve + "</size>";
        }

        private static readonly Regex Yield = new Regex(@"\s*\((?:\d+x )?[\d.]+ ?[km]t\)$", RegexOptions.IgnoreCase);

        /// <summary>The same in a short name, where the game also writes "TBM 20kt".</summary>
        private static readonly Regex OwnYield = new Regex(@"\s*\(?(?:\d+x )?[\d.]+ ?[km]t\)?$", RegexOptions.IgnoreCase);

        /// <summary>
        /// The weapon's name on the HUD: the short one in capitals. A nuclear weapon keeps the yield that its full name ends
        /// with, so "B61" and "B61 (340kt)" give "B61 (340kt)".
        /// </summary>
        public static string WeaponName(string shortName, string fullName)
        {
            fullName = fullName ?? "";
            string name = string.IsNullOrEmpty(shortName) ? fullName : shortName;
            Match yield = Yield.Match(fullName);
            if (!yield.Success) return name.ToUpperInvariant();
            return OwnYield.Replace(name, "").ToUpperInvariant() + " " + yield.Value.Trim();
        }
    }
}
