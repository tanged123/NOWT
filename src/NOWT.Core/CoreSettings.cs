using BepInEx.Configuration;

namespace NOWT
{
    /// <summary>Settings shared by every module (BepInEx/config/nowt.core.cfg).</summary>
    internal class CoreSettings
    {
        public ConfigEntry<bool> AllowInMultiplayer, DeferToUiPlus, FixBindConflicts, LimitHudWidth, GroundControlIntegration,
            AceCombatReloadsIntegration, AcesHighIntegration, ShareHudWithUiPlus;
        public ConfigEntry<float> HudScale, MaxHudAspect;

        public CoreSettings(ConfigFile cfg)
        {
            const string g = "1. General";
            AllowInMultiplayer = cfg.Bind(g, "Allow In Multiplayer", true,
                "If off, none of the NOWT modules run in multiplayer sessions (the game behaves as unmodded).");
            DeferToUiPlus = cfg.Bind(g, "Defer To UI Plus", true,
                "If the UI Plus mod is installed, it runs the HUD: NOWT-UI's HUD, its hiding of game HUD parts, its message filters and NOWT-MouseFlight's throttle readout all turn off. " +
                "The mouse-aim crosshair stays. Turn off to use NOWT's HUD alongside UI Plus.");
            FixBindConflicts = cfg.Bind(g, "Fix Bind Conflicts", true,
                "While flying, unbind game actions that use the same keys as the NOWT modules (free look, afterburner, zoom, mouse wheel, multi-lock, HUD keys). " +
                "Only in memory: your game binds come back when you open the game's controls menu. The log lists what was unbound.");

            const string l = "2. HUD Layout";
            HudScale = cfg.Bind(l, "HUD Scale", 1f,
                new ConfigDescription("Size of the NOWT HUD. 1 = as designed, sized so the 1920x1080 layout fits any screen shape. " +
                    "Below 1 makes it smaller and moves the panels further apart.",
                    new AcceptableValueRange<float>(HudLayoutMath.MinHudScale, HudLayoutMath.MaxHudScale)));
            LimitHudWidth = cfg.Bind(l, "Limit HUD Width", false,
                "On screens wider than Max HUD Aspect (ultrawide), keep the HUD in a centred area of that shape so the corner panels stay near the centre of view. " +
                "Off: the HUD spreads to the screen edges.");
            MaxHudAspect = cfg.Bind(l, "Max HUD Aspect", 2.3889f,
                new ConfigDescription("Widest shape the HUD area takes when Limit HUD Width is on, as width / height: 1.7778 = 16:9, 2.3889 = 21:9 (3440x1440), 3.5556 = 32:9. Never narrower than 16:9.",
                    new AcceptableValueRange<float>(HudLayoutMath.RefAspect, 4f)));

            const string m = "3. Mod Compatibility";
            GroundControlIntegration = cfg.Bind(m, "Ground Control Integration", true,
                "With Ground Control (RTS) installed: NOWT stands down in its Commander view (no mouse aim, HUD, Esc, map or camera handling) " +
                "and leaves Ground Control's Toggle Commander key to it when a NOWT key is the same (F8 by default for both).");
            AceCombatReloadsIntegration = cfg.Bind(m, "Ace Combat Reloads Integration", true,
                "With Ace Combat Reloads installed: NOWT's weapons panel shows each weapon's and countermeasure's reload reserve (\"12+24\") " +
                "and a reload progress bar, which the mod otherwise draws only on the game's own HUD that NOWT replaces.");
            ShareHudWithUiPlus = cfg.Bind(m, "Share HUD With UI Plus", false,
                "With UI Plus installed and Defer To UI Plus on: instead of turning NOWT's HUD and screens off entirely, UI Plus styles the game's HUD and NOWT keeps " +
                "only the parts ticked under '4. With UI Plus' in nowt.ui.cfg (by default its spawn and hangar screens). Hide whatever you keep from NOWT in UI Plus's layout editor so it isn't drawn twice.");
            AcesHighIntegration = cfg.Bind(m, "NO Aces High Integration", true,
                "With NO Aces High installed: while its squadron health bars show along the bottom, NOWT's bottom panels (weapons, minimap, action log...) rise above them, " +
                "and while its threat gauge shows at the top centre, NOWT's target camera moves below it. While its cinematic squadron intro has the camera, NOWT's HUD, crosshair and G effects stand down. NO Aces High's own settings are not changed.");
        }
    }
}
