namespace NOWT
{
    /// <summary>Ammo readouts for the HUD (no game types, so it is easy to test on its own).</summary>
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
    }
}
