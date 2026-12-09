namespace NOWT
{
    /// <summary>
    /// UI Plus (github.com/deworadityapanji-ai/UIPlus) is a full HUD overhaul. When it is installed
    /// it owns the HUD: ours never builds, the game's HUD is left alone for UI Plus to restyle, and
    /// our message filters and throttle readout stand down. Mouse aim's crosshair
    /// stay, since UI Plus has nothing that shows the mouse-aim point.
    /// </summary>
    internal static class UiPlusCompat
    {
        /// <summary>UI Plus's plugin ID (its assembly name; the project sets no other GUID).</summary>
        public const string Guid = "UIPlus";

        private static bool? found;

        /// <summary>True when UI Plus is loaded and "Defer To UI Plus" is on: NOWT's HUD and screens stay off.</summary>
        public static bool OwnsHud => Split == UiPlusSplit.UiPlusRunsAll;

        /// <summary>
        /// True when UI Plus is loaded, "Defer To UI Plus" and "Share HUD With UI Plus" are on: UI Plus styles the
        /// game's HUD and NOWT keeps only the parts the player picked (NOWT-UI's "With UI Plus" settings).
        /// </summary>
        public static bool Shared => Split == UiPlusSplit.Shared;

        /// <summary>How the HUD is split between NOWT and UI Plus now.</summary>
        public static UiPlusSplit Split =>
            !NowtCore.Cfg.DeferToUiPlus.Value ? UiPlusSplit.NowtRunsAll // don't even look UI Plus up
            : UiPlusRules.Split(Installed, deferToUiPlus: true, NowtCore.Cfg.ShareHudWithUiPlus.Value);

        /// <summary>Looked up on first use, in a mission, so every plugin has loaded by then.</summary>
        public static bool Installed
        {
            get
            {
                if (found.HasValue) return found.Value;
                var info = Mods.Find(Guid, "UI Plus");
                found = info != null;
                if (info != null)
                    NowtCore.Log.LogInfo($"UI Plus {info.Metadata?.Version} found: " +
                        (!NowtCore.Cfg.DeferToUiPlus.Value ? "'Defer To UI Plus' is off, so both HUDs may draw."
                            : NowtCore.Cfg.ShareHudWithUiPlus.Value ? "sharing the HUD: UI Plus styles the game's HUD, NOWT keeps the parts picked under 'With UI Plus'."
                            : "it runs the HUD; NOWT's HUD, game-HUD hiding, message filters and throttle readout are off. The mouse-aim crosshair stays."));
                return found.Value;
            }
        }
    }
}
