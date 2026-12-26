using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// Modded helicopters that bring their own flight physics instead of the game's helicopter controls, so nothing
    /// about them says "helicopter". Game-free, so it can be unit tested. See <see cref="Helicopters"/>.
    /// </summary>
    internal static class HelicopterKeys
    {
        /// <summary>Aircraft keys (the definition's jsonKey).</summary>
        private static readonly HashSet<string> OwnPhysics = new HashSet<string>
        {
            "ka50_blackshark", // Ka-50: two rotors on one mast
        };

        public static bool HasOwnPhysics(string jsonKey) => jsonKey != null && OwnPhysics.Contains(jsonKey);
    }
}
