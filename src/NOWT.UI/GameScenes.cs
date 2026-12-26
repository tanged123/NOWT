using HarmonyLib;
using NuclearOption.SceneLoading;

namespace NOWT.UI
{
    /// <summary>
    /// The game's menu scene paths. Since 0.35 they live on the MapLoader asset (MapLoader.i), which the
    /// menu loads on start; MapLoader.i logs an error when asked too early, so this checks first.
    /// </summary>
    internal static class GameScenes
    {
        private static MapLoader loader;
        private static readonly ResourcesAsyncLoader<MapLoader> asyncLoader =
            AccessTools.Field(typeof(MapLoader), "loader")?.GetValue(null) as ResourcesAsyncLoader<MapLoader>;

        /// <summary>The MapLoader, or null while the game hasn't loaded it yet.</summary>
        public static MapLoader Loader
        {
            get
            {
                if (loader == null && asyncLoader != null && asyncLoader.IsLoaded) loader = MapLoader.i;
                return loader;
            }
        }

        public static string MainMenu => Loader?.MainMenu;
        public static string MissionsMenu => Loader?.MissionsMenu;
        public static string MultiplayerMenu => Loader?.MultiplayerMenu;
    }
}
