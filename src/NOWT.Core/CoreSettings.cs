using BepInEx.Configuration;

namespace NOWT
{
    /// <summary>Settings shared by every module (BepInEx/config/nowt.core.cfg).</summary>
    internal class CoreSettings
    {
        public ConfigEntry<bool> AllowInMultiplayer, DeferToUiPlus, FixBindConflicts, LimitHudWidth, GroundControlIntegration, AcesHighIntegration, OverwatchIntegration, AceCombatReloadsIntegration,
            MouseFlightModule, LockOverhaulModule;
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
                "With Theater Command or Ground Control (RTS) installed: NOWT stands down in its command view (no menus, mouse aim, HUD, Esc, map or camera handling), " +
                "leaves its Toggle Commander key to it when a NOWT key is the same (F5 in Theater Command, F8 in Ground Control), and has a COMMAND button on the airbase screen in place of its CMD button.");
            AceCombatReloadsIntegration = cfg.Bind(m, "Ace Combat Reloads Integration", true,
                "With Ace Combat Reloads installed: NOWT's weapons and countermeasure line shows each reserve (\"12+24\") and RLD while one reloads, " +
                "which the mod otherwise draws only on the game's own HUD that NOWT replaces.");
            AcesHighIntegration = cfg.Bind(m, "NO Aces High Integration", true,
                "With NO Aces High installed: its Aces menu is an entry on NOWT's main menu, in NOWT's style, and its threat gauge and squadron health bars are part of NOWT's HUD (\"Restyle NO Aces High\" in nowt.ui.cfg; " +
                "with that off, NOWT's panels move clear of them wherever its own config puts them). While its cinematic squadron intro has the camera, NOWT's HUD, crosshair and throttle readout stand down. " +
                "NO Aces High's own settings only change when you change them on the Aces screen.");

            OverwatchIntegration = cfg.Bind(m, "Overwatch Integration", true,
                "With Overwatch (the radio mod) installed: its captions and radio panel are part of NOWT's HUD (\"Restyle Overwatch\" in nowt.ui.cfg), it stays quiet behind NOWT's main menu, " +
                "NOWT's flight telemetry leaves its radio menu key to it (F10 by default for both), and with NO Aces High too, the two share the radio: Overwatch lowers its voice while an ace talks, " +
                "and NO Aces High's AWACS goes by Central Command, so there is one AWACS.");

            const string mo = "4. Modules";
            MouseFlightModule = cfg.Bind(mo, "Mouse Flight", true,
                "NOWT-MouseFlight: mouse aim, the wheel throttle and afterburner key, hold-to-zoom, free look and the crosshair. " +
                "Off: the module does nothing and the game's own controls work as unmodded (for flight sticks). " +
                "Changes apply straight away in menus, or once you leave your aircraft. No restart needed.");
            LockOverhaulModule = cfg.Bind(mo, "Lock Overhaul", true,
                "NOWT-LockOverhaul: missiles need a lock before they fire, flares and ground cover, and the radar lock warning. " +
                "Off: the game's own missile firing. Changes apply straight away in menus, or once you leave your aircraft. No restart needed.");
        }
    }
}
