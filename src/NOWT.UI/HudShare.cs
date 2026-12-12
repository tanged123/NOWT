using BepInEx.Configuration;

namespace NOWT.UI
{
    /// <summary>
    /// Which parts of NOWT's HUD and screens run. Normally all of them (each with its own on/off setting).
    /// With UI Plus installed: none while it runs the HUD (ModCompat.UiPlus.OwnsHud), or, with "Share HUD With
    /// UI Plus" on, only the parts ticked under "4. With UI Plus" while UI Plus styles the game's HUD.
    /// </summary>
    internal static class HudShare
    {
        /// <summary>UI Plus styles the game's HUD and NOWT draws only the kept parts.</summary>
        public static bool Sharing => ModCompat.UiPlus.Shared;

        /// <summary>True if NOWT runs this part: not handed to UI Plus, or kept while sharing.</summary>
        public static bool Runs(ConfigEntry<bool> keepWhenSharing) => UiPlusRules.NowtRuns(ModCompat.UiPlus.Split, keepWhenSharing.Value);

        /// <summary>True if NOWT draws any HUD part at all.</summary>
        public static bool AnyHud
        {
            get
            {
                var c = Plugin.Cfg;
                return Runs(c.KeepFlightData) || Runs(c.KeepWeapons) || Runs(c.KeepMinimap) || Runs(c.KeepTargetCam) || Runs(c.KeepMissileCam) ||
                       Runs(c.KeepFeeds) || Runs(c.KeepMissileRadar) || Runs(c.KeepObjectives);
            }
        }
    }
}
