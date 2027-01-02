using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// NOWT-UI: the HUD (throttle, weapons, flight data, minimap, missile radar, kill feed,
    /// status cards, sights, objective markers, target camera), the spawn screen, hiding the game's HUD parts
    /// it replaces, and HUD message filters. The mouse-aim crosshair is NOWT-MouseFlight's.
    /// </summary>
    [BepInPlugin(Guid, Name, NowtCore.Version)]
    [BepInDependency(NowtCore.Guid)]
    [BepInDependency(ModCompat.UiPlus.Guid, BepInDependency.DependencyFlags.SoftDependency)] // load after UI Plus when present
    [BepInDependency(ModCompat.AcesHigh.Guid, BepInDependency.DependencyFlags.SoftDependency)] // patched at startup, so their types must be there
    [BepInDependency(ModCompat.Overwatch.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ModCompat.GroundControl.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ModCompat.GroundControl.TheaterCommandGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("jp.nuclearoption.mercatorvtol", BepInDependency.DependencyFlags.SoftDependency)] // MercatorTankerHint
    [BepInDependency(WsoVoice.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(StoryVoice.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("tanged123.droneorders", BepInDependency.DependencyFlags.SoftDependency)] // DroneRows
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "nowt.ui";
        public const string Name = "NOWT-UI";

        internal static ManualLogSource Log;
        internal static Plugin Instance;
        internal static Settings Cfg;

        internal static bool AllowedHere() => NowtCore.AllowedHere();

        private void Awake()
        {
            Log = Logger;
            Instance = this;
            var upd = ConfigUpdater.Begin(Config, Name); // before binding: binding rewrites the file
            Cfg = new Settings(Config);
            Cfg.CarrySpectatorKeys(upd);
            upd.Finish();
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);
            StoryVoice.Connect();
            DroneRows.Connect();
            WsoReload.Connect();
            RadioVolume.Connect();

            Bridge.HudVisible = () => HudRoot.Visible;
            Bridge.HeliNoseShown = () => HudRoot.Visible && HeliHud.Active;
            Bridge.HeliNoseReach = HeliHud.ReachToward;
            Bridge.GunBoresight = () => HudRoot.Visible ? GunPip.Boresight : null;
            Bridge.CantFire = () => HudRoot.Visible && RangeBar.CantFire;
            Bridge.SpawnScreenBlocksMapDrag = () => SpawnScreen.BlocksMapDrag;

            BindFixer.Register(Name, Config, Keys, null,
                Cfg.ObjectiveMarkersKey, Cfg.HideHudKey, Cfg.MinimapZoomKey, Cfg.NewHud, Cfg.HudMinimapV2);

            Hooks.OnUpdate(Name, 0, HotkeysTick);
            Hooks.OnUpdate("Test range", 10, TestRange.Tick);
            Hooks.OnUpdate("Chase-view weapon sights", 5, ChaseFlatWeapons.Tick); // flat sight outside the cockpit, 3D one inside
            Hooks.OnLateUpdate("HUD after-camera flush", 0, AfterCamera.Flush); // game HUD passes held back until the camera has moved
            Hooks.OnLateUpdate("Menu width", 80, MenuKit.Tick); // before every menu
            Hooks.OnLateUpdate("HUD around the big map", 94, MapHud.LateUpdate); // before the feeds: they follow its column
            Hooks.OnLateUpdate("Radio and aces in the command view", 94, CommandHud.LateUpdate); // before the feeds too
            Hooks.OnLateUpdate("Radio reports on the map", 94, MapReports.LateUpdate);
            Hooks.OnLateUpdate("Map faction panels", 94, FactionPanel.LateUpdate);
            Hooks.OnLateUpdate("Hide HUD key", 90, HudToggle.LateUpdate); // before anything draws its HUD
            Hooks.OnLateUpdate("Kill feed + game messages", 95, Feeds.LateUpdate); // before the HUD: it lifts the damage diagram above the messages
            Hooks.OnLateUpdate("WSO under the aces", 96, WsoVoice.LateUpdate);
            Hooks.OnLateUpdate("Radio volume", 96, RadioVolume.LateUpdate);
            Hooks.OnLateUpdate("HUD", 100, HudRoot.LateUpdate);
            Hooks.OnLateUpdate("Spectator panel", 105, SpectatorPanel.LateUpdate);
            Hooks.OnLateUpdate("Spectator's map header", 106, SpectatorMap.LateUpdate);
            Hooks.OnLateUpdate("Spawn screen", 110, SpawnScreen.LateUpdate);
            Hooks.OnLateUpdate("Hangar screen", 115, HangarScreen.LateUpdate);
            Hooks.OnLateUpdate("Cargo panel", 115, CargoPicker.LateUpdate); // opened by the RTS mode
            Hooks.OnLateUpdate("Weapon picker", 115, LoadoutPicker.LateUpdate); // opened by the RTS mode
            Hooks.OnLateUpdate("Faction screen", 116, FactionScreen.LateUpdate);
            Hooks.OnLateUpdate("Pause menu", 117, PauseScreen.LateUpdate);
            Hooks.OnLateUpdate("Test range screen", 118, TestRangeScreen.LateUpdate); // over the pause menu
            Hooks.OnLateUpdate("Main menu world", 120, MainMenuWorld.LateUpdate); // after the game's camera: it places the view
            Hooks.OnGUI("Main menu world", 0, MainMenuWorld.OnGUI); // plain fallback list only
            Hooks.OnLateUpdate("Main menu screen", 122, MainMenuScreen.LateUpdate);
            Hooks.OnLateUpdate("Server browser", 122, ServersScreen.LateUpdate);
            Hooks.OnLateUpdate("Missions screen", 123, MissionsScreen.LateUpdate);
            Hooks.OnLateUpdate("Customize Mission", 124, CustomizeScreen.LateUpdate); // over the Missions screen
            Hooks.OnLateUpdate("Host a game", 124, HostDialog.LateUpdate); // over the Missions screen
            Hooks.OnLateUpdate("Mission editor screen", 124, EditorScreen.LateUpdate);
            Hooks.OnLateUpdate("Mission editor look", 124, EditorLook.LateUpdate);
            Hooks.OnLateUpdate("Workshop screen", 124, WorkshopScreen.LateUpdate);
            Hooks.OnLateUpdate("Aces screen", 124, AcesScreen.LateUpdate);
            Hooks.OnLateUpdate("Encyclopedia screen", 126, EncyclopediaScreen.LateUpdate);
            Hooks.OnLateUpdate("Settings screen", 125, SettingsScreen.LateUpdate);
            Hooks.OnLateUpdate("Game notices", 127, GameNotices.LateUpdate); // after the menus: the game's popups they cover
            Hooks.OnLateUpdate("Menu clicks", 128, MenuClicks.LateUpdate);
            Hooks.OnLateUpdate("Menu cover", 129, MenuCover.LateUpdate); // after the menus: other mods' HUD pieces go while one is up
            Hooks.OnLateUpdate("Loading screen", 130, LoadingLook.LateUpdate);
            Hooks.OnLateUpdate("Boot curtain", 130, BootCurtain.LateUpdate); // after the menu world has moved on this frame
            Hooks.OnLateUpdate("Typing guard", 140, TypingGuard.LateUpdate); // game binds off while a NOWT text field has the cursor
            Hooks.OnLateUpdate("Memory watch", 150, MemoryWatch.LateUpdate);

            Log.LogInfo($"{Name} {NowtCore.Version} loaded.");
        }

        private static IEnumerable<KeyCode> Keys()
        {
            yield return Cfg.ObjectiveMarkersKey.Value;
            yield return Cfg.HideHudKey.Value;
            if (Cfg.NewHud.Value && Cfg.HudMinimapV2.Value) yield return Cfg.MinimapZoomKey.Value;
        }

        /// <summary>Hotkeys. Not named Update: Unity would also call that on this MonoBehaviour.</summary>
        private static void HotkeysTick()
        {
            var cfg = Cfg;
            HudToggle.Hotkey();
            if (cfg.HudDumpKey.Value != KeyCode.None && Input.GetKeyDown(cfg.HudDumpKey.Value) && !SettingsScreen.IsOpen) CornerDump.Run();
            if (cfg.ObjectiveMarkersKey.Value != KeyCode.None && Input.GetKeyDown(cfg.ObjectiveMarkersKey.Value)
                && !Cursor.visible && !ModCompat.GroundControl.CommanderActive && (GameManager.gameState == GameState.SinglePlayer || GameManager.gameState == GameState.Multiplayer))
            {
                cfg.ShowObjectiveMarkers.Value = !cfg.ShowObjectiveMarkers.Value;
                string msg = cfg.ShowObjectiveMarkers.Value ? "Objective markers on" : "Objective markers off";
                Log.LogInfo(msg);
                SceneSingleton<GameplayUI>.i?.GameMessage(msg);
            }
        }
    }
}
