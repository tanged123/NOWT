namespace NOWT
{
    /// <summary>
    /// What the main menu's world does next while the game loads it (game-free, unit tested). The game can't cancel a map
    /// load: when another scene opens meanwhile, it goes on loading into that scene. So whatever interrupts a load has to
    /// wait for its end before the host is stopped.
    /// </summary>
    internal static class MenuWorldLoad
    {
        internal enum Step
        {
            /// <summary>Nothing to decide yet.</summary>
            Wait,
            /// <summary>The world is there.</summary>
            Up,
            /// <summary>The load is over and another scene is open: stop the host and go where that scene leads.</summary>
            TakenOver,
            /// <summary>Nothing loads any more and the main menu is still open: stay on the game's own menu.</summary>
            NotStarted
        }

        /// <summary>What the mod loader Blueprinter is doing.</summary>
        internal enum Mods
        {
            /// <summary>Still loading: it hosts a mission of its own for that, so no other may start.</summary>
            Loading,
            /// <summary>Finished, or not installed.</summary>
            Done,
            /// <summary>It gave up. Its message stands on the game's main menu and goes away with that scene.</summary>
            Failed
        }

        /// <param name="state">The name of Blueprinter's state; one that isn't known doesn't hold the menu up.</param>
        public static Mods ModsFrom(string state)
        {
            switch (state)
            {
                case "NotStarted":
                case "LoadingBundles":
                case "ApplyingPatches":
                case "ApplyingOps": return Mods.Loading;
                case "Failed": return Mods.Failed;
                default: return Mods.Done;
            }
        }

        /// <summary>Wait (s) on the main menu before its world may start.</summary>
        public const float BeforeStart = 1f;

        /// <summary>
        /// The world may start. Not while the game still loads: after a mission the main menu's scene is open several
        /// seconds before its load has ended (memory is cleaned up first), and the end of that load would clear the
        /// game's one "loading" mark in the middle of the world's own load.
        /// </summary>
        /// <param name="loading">The game is loading a scene or map.</param>
        /// <param name="onMenu">Seconds since the main menu scene opened.</param>
        public static bool MayStart(bool loading, float onMenu) => !loading && onMenu > BeforeStart;

        /// <summary>Longest wait (s, a frame counts at most <see cref="MenuPatience.LongestFrame"/>) on the main menu while nothing loads.</summary>
        public const float ForHost = 5f;

        /// <summary>Longest wait (s, a frame counts at most 0.1) for the main menu after the host was told to stop, while nothing loads.</summary>
        public const float ForStop = 10f;

        /// <param name="inMainMenu">The game's main menu scene is still the open one.</param>
        /// <param name="worldThere">The mission's scene is up, with its camera.</param>
        /// <param name="loading">The game is loading a scene or map.</param>
        /// <param name="waited">Seconds since the start, long frames counted short.</param>
        public static Step Next(bool inMainMenu, bool worldThere, bool loading, float waited)
        {
            if (inMainMenu) return waited > ForHost && !loading ? Step.NotStarted : Step.Wait;
            if (worldThere) return Step.Up;
            return loading ? Step.Wait : Step.TakenOver;
        }
    }
}
