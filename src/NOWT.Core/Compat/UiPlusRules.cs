namespace NOWT
{
    /// <summary>How NOWT and UI Plus split the HUD (game-free, unit tested).</summary>
    internal enum UiPlusSplit
    {
        /// <summary>UI Plus isn't there, or "Defer To UI Plus" is off: NOWT runs everything it has turned on.</summary>
        NowtRunsAll,
        /// <summary>UI Plus runs the HUD; NOWT's HUD and screens are off (the mouse-aim crosshair stays).</summary>
        UiPlusRunsAll,
        /// <summary>UI Plus styles the game's HUD; NOWT runs only the parts the player kept.</summary>
        Shared,
    }

    internal static class UiPlusRules
    {
        public static UiPlusSplit Split(bool uiPlusInstalled, bool deferToUiPlus, bool shareHud)
        {
            if (!uiPlusInstalled || !deferToUiPlus) return UiPlusSplit.NowtRunsAll;
            return shareHud ? UiPlusSplit.Shared : UiPlusSplit.UiPlusRunsAll;
        }

        /// <summary>Does NOWT run a part whose "keep while sharing" setting is keepWhenShared?</summary>
        public static bool NowtRuns(UiPlusSplit split, bool keepWhenShared)
        {
            switch (split)
            {
                case UiPlusSplit.UiPlusRunsAll: return false;
                case UiPlusSplit.Shared: return keepWhenShared;
                default: return true;
            }
        }
    }
}
