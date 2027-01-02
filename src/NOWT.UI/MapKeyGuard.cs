using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// The game's map key does nothing while there is no map to show. The game reads the key as soon as the world's scene is
    /// open, seconds before the map itself has loaded; a big map opened then throws an error every frame until it has, which
    /// Blueprinter reports as an "Error flood". That goes for every loading screen: a mission's, the main menu's world, and
    /// the mission Blueprinter hosts for itself while it loads its mods. Behind the main menu the key stays off for good:
    /// there is no side to show a map for.
    /// </summary>
    [HarmonyPatch(typeof(ExtraUiInput), "Update")]
    internal static class MapKeyGuard
    {
        private static bool Prefix()
        {
            if (!NowtCore.MenuWorld && MapLoaded) return true;
            if (GameManager.playerInput != null && GameManager.playerInput.GetButtonDown("Map"))
                Plugin.Log.LogInfo($"Map key ignored, {(MapLoaded ? "the main menu is up" : "the map is still loading")}.");
            return false; // the rest of it is for selected units and targets, and there are none either
        }

        /// <summary>The game sets this right before it gives the big map its picture and grid.</summary>
        private static bool MapLoaded
        {
            get
            {
                LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
                return level != null && level.LoadedMapSettings != null;
            }
        }
    }
}
