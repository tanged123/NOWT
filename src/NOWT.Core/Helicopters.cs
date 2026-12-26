namespace NOWT
{
    /// <summary>The one test for "is this a helicopter", shared by the flight controls and the HUD.</summary>
    internal static class Helicopters
    {
        /// <summary>
        /// True for the game's helicopter controls (which the VL-49 Tarantula has too) and for modded helicopters
        /// with their own physics.
        /// </summary>
        public static bool Is(Aircraft ac) => ac != null && (ac.GetControlsFilter() is HeloControlsFilter || HasOwnPhysics(ac));

        /// <summary>
        /// A modded helicopter that flies on its own physics: the stick tips the rotor directly, and its hover hold adds
        /// to the stick instead of the game's.
        /// </summary>
        public static bool HasOwnPhysics(Aircraft ac) => ac != null && ac.definition != null && HelicopterKeys.HasOwnPhysics(ac.definition.jsonKey);
    }
}
