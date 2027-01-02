using System;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using NuclearOption.SceneLoading;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NOWT.UI
{
    /// <summary>
    /// Main menu with a 3D world behind it (experimental). When the game's main menu scene is up, this starts
    /// an offline single-player host on a built-in mission (Carrier Duel), the same way the game's
    /// single-player menu does, but nobody joins a side: the game's mission UI is hidden, every NOWT module sees
    /// NowtCore.MenuWorld and stays off. MenuBattle stages sea battles there and MenuCamera films them; should that fail,
    /// the world starts again with the mission as the game has it, and the camera circles its carrier. The menu (MainMenuScreen) is drawn over it.
    ///
    /// Picking an entry stops the host (the game then loads its own main menu scene, as after any mission) and,
    /// once that scene is up, runs the game's own MainMenu action for it (missions, multiplayer, encyclopedia ...).
    /// "Classic menu" stops it and stays on the game's main menu until the player leaves it.
    /// </summary>
    internal static class MainMenuWorld
    {
        private enum Phase { Idle, Starting, InWorld, Leaving }
        internal enum Dest { None, Missions, Multiplayer, Encyclopedia, Editor, Settings, Workshop, Classic, ControlChanges, Roadmap, MissionStart, MissionCustomize, EditorStart }

        private static Phase phase;
        private static Dest pending;
        private static bool failureShown; // the player has had the menu with Blueprinter's message once
        private static bool classicThisVisit; // stay on the game's menu until the main menu scene is left
        private static bool failed;
        private static float menuSince = -1f, startedAt;
        private static float waited; // s since the start, a long frame counts as a short one

        private static Ship carrier;
        private static float orbit;
        private static int lastCarrierSearch;

        public static bool InWorld => phase == Phase.InWorld;

        // ---------- boot curtain (BootCurtain hides the game's menu while this loads) ----------

        private static float inWorldSince, cameraSince = -1f;

        /// <summary>The game's own main menu would show now but shouldn't: the world is on its way, or a pick is being carried out.</summary>
        internal static bool WantsCurtain
        {
            get
            {
                if (failed) return false;
                switch (phase)
                {
                    case Phase.Starting:
                    case Phase.Leaving:
                        return true;
                    case Phase.InWorld: // until the camera is on the carrier and has settled
                        if (MenuBattle.Running && !MenuBattle.Ready) return true; // still an empty sea; the battle gives up by itself
                        float t = Time.unscaledTime;
                        return (MenuBattle.Running || t - inWorldSince < 4f) && (cameraSince < 0f || t - cameraSince < 0.6f);
                    default:
                        if (EditorScreen.HandingOff) return true;
                        if (MissionsScreen.HandingOff) return true; // a mission picked on the NOWT screen is being started in the game's
                        if (SceneManager.GetActiveScene().path != GameScenes.MainMenu) return false;
                        if (pending != Dest.None) return true;
                        return !classicThisVisit && Plugin.Cfg.MainMenuWorld.Value;
                }
            }
        }

        /// <summary>0 the game preloading, 1 the world loading, 2 ready or leaving.</summary>
        internal static int CurtainStage =>
            phase == Phase.InWorld || phase == Phase.Leaving ? 2
            : phase == Phase.Starting || MainMenu.State == MainMenu.LoadingState.Loaded ? 1 : 0;

        private static Dest loadingDest; // the menu last picked, named on the curtain until the world starts again

        internal static string CurtainCaption =>
            $"<cspace=0.14em>LOADING {(MainMenu.State != MainMenu.LoadingState.Loaded ? "GAME DATA" : Restarting ? "MISSION" : DestName(loadingDest))}</cspace>";

        private static string DestName(Dest d)
        {
            switch (d)
            {
                case Dest.Missions: return "MISSIONS";
                case Dest.MissionStart: return "MISSION";
                case Dest.MissionCustomize: return "CUSTOMIZE MISSION";
                case Dest.Multiplayer: return "MULTIPLAYER";
                case Dest.Encyclopedia: return "ENCYCLOPEDIA";
                case Dest.Editor:
                case Dest.EditorStart: return "MISSION EDITOR";
                case Dest.Settings: return "SETTINGS";
                case Dest.Workshop: return "WORKSHOP";
                case Dest.Classic: return "CLASSIC MENU";
                case Dest.ControlChanges: return "CONTROL CHANGES";
                case Dest.Roadmap: return "DEVELOPMENT ROADMAP";
                default: return "MAIN MENU";
            }
        }

        /// <summary>Stay on the game's own main menu until the player leaves it.</summary>
        internal static void KeepClassic() => classicThisVisit = true;

        /// <summary>What was picked came to nothing: start the world again.</summary>
        internal static void ComeBack() => classicThisVisit = false;

        // ---------- per frame ----------

        public static void LateUpdate()
        {
            PutSettingsCanvasAway();
            if (failed) { StopOnceLoaded(); return; }
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                NowtCore.MenuWorld = false;
                if (phase != Phase.Idle) stopDue = true; // out of the half-made world, to the game's own menu
                Plugin.Log.LogError($"Main menu world error, turning it off for this session: {e}");
            }
        }

        private static void Tick()
        {
            bool inMainMenu = SceneManager.GetActiveScene().path == GameScenes.MainMenu;
            if (inMainMenu) { if (menuSince < 0f) menuSince = Time.unscaledTime; }
            else { menuSince = -1f; if (phase == Phase.Idle) classicThisVisit = false; }

            switch (phase)
            {
                case Phase.Idle:
                    NowtCore.MenuWorld = false;
                    if (inMainMenu) WatchPopup();
                    if (!inMainMenu || !MenuReady()) return;
                    if (pending != Dest.None) { RunPending(); return; }
                    if (classicThisVisit || !Plugin.Cfg.MainMenuWorld.Value) return;
                    if (!failureShown && BlueprinterCompat.State() == MenuWorldLoad.Mods.Failed)
                    {
                        failureShown = true;
                        Plugin.Log.LogWarning("Main menu world: Blueprinter could not load its mods. Showing the game's main menu, where its message stands; restart the game to try again");
                        Fallback();
                        return;
                    }
                    Start();
                    return;

                case Phase.Starting:
                    waited += Mathf.Min(Time.unscaledDeltaTime, MenuPatience.LongestFrame);
                    MenuWorldLoad.Step step = LoadStep(inMainMenu);
                    if (step == MenuWorldLoad.Step.TakenOver) { GiveWay(); return; }
                    if (step == MenuWorldLoad.Step.Up)
                    {
                        phase = Phase.InWorld;
                        inWorldSince = Time.unscaledTime;
                        cameraSince = -1f;
                        carrier = null;
                        lastCarrierSearch = -999;
                        orbit = 30f;
                        uiListed = false;
                        MenuBattle.Begin();
                        Plugin.Log.LogInfo($"Main menu world: loaded in {Time.unscaledTime - startedAt:0.0}s");
                        try { MusicManager.i?.PlayMenuMusic(); } catch { /* not important */ }
                        return;
                    }
                    if (step == MenuWorldLoad.Step.NotStarted)
                    {
                        Plugin.Log.LogWarning("Main menu world: host did not start, showing the game's main menu");
                        stopDue = true; // it may be half up
                        StopOnceLoaded();
                        Fallback();
                    }
                    return;

                case Phase.InWorld:
                    if (inMainMenu) { phase = Phase.Idle; MenuBattle.Forget(); return; } // host stopped some other way
                    if (LoadStep(false) != MenuWorldLoad.Step.Up) // another scene opened over the world
                    {
                        if (!NetworkManagerNuclearOption.IsLoadingScene) GiveWay();
                        return;
                    }
                    HideGameUi();
                    ListOtherUi();
                    MenuBattle.Tick();
                    DriveCamera();
                    if (staged && MenuBattle.Failed) StartAgain();
                    return;

                case Phase.Leaving:
                    StopOnceLoaded();
                    if (inMainMenu && !NetworkActive()) { phase = Phase.Idle; NowtCore.MenuWorld = false; MenuBattle.Forget(); return; }
                    if (!NetworkManagerNuclearOption.IsLoadingScene && (stopping += Mathf.Min(Time.unscaledDeltaTime, 0.1f)) > MenuWorldLoad.ForStop)
                    {
                        stopping = 0f;
                        Plugin.Log.LogWarning("Main menu world: the host did not stop, opening the game's main menu");
                        MenuBattle.Forget();
                        pending = Dest.None;
                        Fallback();
                        if (!inMainMenu) SceneManager.LoadScene(GameScenes.MainMenu);
                    }
                    return;
            }
        }

        private static MenuWorldLoad.Step LoadStep(bool inMainMenu) => MenuWorldLoad.Next(inMainMenu,
            GameManager.gameState == GameState.SinglePlayer && SceneSingleton<CameraStateManager>.i != null,
            NetworkManagerNuclearOption.IsLoadingScene, waited);

        /// <summary>
        /// Something opened another scene while the world loaded. Out through the main menu, as with any pick, and on to the
        /// menu that was opened; without this the curtain would stay up for ever.
        /// </summary>
        private static void GiveWay()
        {
            string scene = SceneManager.GetActiveScene().path;
            Plugin.Log.LogWarning($"Main menu world: '{scene}' opened while it loaded.");
            LeaveFor(scene == GameScenes.MissionsMenu ? Dest.Missions
                : scene == GameScenes.MultiplayerMenu ? Dest.Multiplayer : Dest.Classic);
        }

        /// <summary>The game's main menu scene has finished its own start (preloads, Steam, game setup).</summary>
        private static bool MenuReady()
        {
            if (MainMenu.State != MainMenu.LoadingState.Loaded || GameManager.gameState != GameState.Menu) return false;
            if (NetworkActive() || Restarting) return false;
            if (BlueprinterCompat.State() == MenuWorldLoad.Mods.Loading) return false; // however long a pause in its loading lasts
            return menuSince >= 0f && MenuWorldLoad.MayStart(NetworkManagerNuclearOption.IsLoadingScene, Time.unscaledTime - menuSince);
        }

        private static readonly System.Reflection.FieldInfo restartRunning = AccessTools.Field(typeof(MissionManager), "restartRunning");

        /// <summary>
        /// The game is restarting a mission. It goes through the main menu scene for that and stays a second or more after a
        /// big mission; a world started there takes the host the mission needs, and the game waits on its loading screen for ever.
        /// </summary>
        private static bool Restarting => restartRunning != null && (bool)restartRunning.GetValue(null);

        private static bool NetworkActive()
        {
            var nm = NetworkManagerNuclearOption.i;
            return nm != null && (nm.Server.Active || nm.Client.Active);
        }

        private static void Fallback()
        {
            phase = Phase.Idle;
            NowtCore.MenuWorld = false;
            classicThisVisit = true;
        }

        // ---------- start / leave ----------

        private static void Start()
        {
            string name = BackgroundMission;
            if (!FindMission(name, out Mission mission))
            {
                Fallback();
                return;
            }
            try
            {
                if (Plugin.Cfg.MenuBattle.Value && !MenuBattle.Failed) MenuBattle.Prepare(mission);
                else MenuBattle.Skip();
            }
            catch (Exception e)
            {
                MenuBattle.Fail($"it can't be set up: {e}");
                if (!FindMission(name, out mission)) { Fallback(); return; } // a fresh copy, that one is half cleared
            }
            Plugin.Log.LogInfo($"Main menu world: starting '{name}' on {mission.MapKey}");
            MenuQuiet.Install();
            NowtCore.MenuWorld = true;
            loadingDest = Dest.None;
            phase = Phase.Starting;
            startedAt = Time.unscaledTime;
            waited = 0f;
            staged = MenuBattle.Running;
            MissionManager.SetMission(mission, checkIfSame: false);
            NetworkManagerNuclearOption.i.StartHost(new HostOptions(SocketType.Offline, GameState.SinglePlayer, mission.MapKey));
        }

        private static bool staged; // this world was cleared for a battle

        /// <summary>The battle failed: back through the game's main menu scene, under the curtain, to the mission as it is.</summary>
        private static void StartAgain()
        {
            staged = false;
            Leave(Dest.None);
        }

        private static bool FindMission(string name, out Mission mission)
        {
            mission = null;
            var group = MissionGroup.BuiltIn;
            MissionKey key = group.GetMissions().FirstOrDefault(k => string.Equals(k.Name, name, StringComparison.OrdinalIgnoreCase));
            if (key.Name == null)
            {
                Plugin.Log.LogWarning($"Main menu world: no built-in mission '{name}'. Built-in missions: "
                                      + string.Join(", ", group.GetMissions().Select(k => k.Name)));
                return false;
            }
            if (!MissionSaveLoad.TryLoad(key, out mission, out string error) || mission == null)
            {
                Plugin.Log.LogWarning($"Main menu world: could not load '{name}': {error}");
                return false;
            }
            return true;
        }

        /// <summary>The menu screen is up: in the world, nothing over it.</summary>
        internal static bool MenuVisible => WorldShown && settings == null && !MissionsScreen.IsOpen && !EditorScreen.IsOpen && !WorkshopScreen.IsOpen && !AcesScreen.IsOpen;

        /// <summary>The world is up with nothing loading over it: menu screens can draw.</summary>
        internal static bool WorldShown => phase == Phase.InWorld && !failed && !WantsCurtain;

        /// <summary>Leave the world for one of the game's menus (MainMenuScreen's entries).</summary>
        internal static void Go(Dest dest) => Leave(dest);

        /// <summary>The built-in mission whose map the menu's battles are on.</summary>
        private const string BackgroundMission = "Carrier Duel";

        private static void Leave(Dest dest)
        {
            if (phase == Phase.InWorld) LeaveFor(dest);
        }

        private static void LeaveFor(Dest dest)
        {
            Plugin.Log.LogInfo($"Main menu world: leaving for {dest}");
            pending = dest;
            loadingDest = dest;
            phase = Phase.Leaving;
            if (settings != null) UnityEngine.Object.Destroy(settings);
            stopDue = true;
            stopping = 0f;
            StopOnceLoaded();
        }

        private static bool stopDue; // the host still has to be stopped
        private static float stopping; // s since then with nothing loading

        /// <summary>
        /// Stops the host, but never during a map load: the game can't cancel one and would go on loading into the main menu.
        /// </summary>
        private static void StopOnceLoaded()
        {
            if (!stopDue || NetworkManagerNuclearOption.IsLoadingScene) return;
            stopDue = false;
            if (NetworkActive()) NetworkManagerNuclearOption.i.Stop(setDisconnectReason: true); // no "Disconnected" notice on the menu
        }

        /// <summary>Back on the game's main menu after leaving: do what was picked with the game's own MainMenu.</summary>
        private static void RunPending()
        {
            Dest d = pending;
            pending = Dest.None;
            var menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
            if (menu == null) return;
            ownPick = true;
            try { Run(d, menu); }
            finally { ownPick = false; }
        }

        private static bool ownPick; // RunPending is opening the menu

        /// <summary>
        /// The game's menu buttons do nothing under the curtain. It takes the mouse, but the game keeps its Missions button
        /// selected, so Enter, Space or a controller button would open the missions menu in the middle of the world's load.
        /// </summary>
        internal static bool RefusesPicks => !ownPick && (stopDue || WantsCurtain);

        private static void Run(Dest d, MainMenu menu)
        {
            switch (d)
            {
                case Dest.Missions: menu.SelectMissions(); break;
                case Dest.MissionStart:
                case Dest.MissionCustomize: menu.SelectMissions(); break; // MissionsScreen picks the mission in the game's picker
                case Dest.Multiplayer: classicThisVisit = true; menu.SelectMultiplayer(); break; // stays here if Steam is down
                case Dest.Encyclopedia: menu.SelectEncyclopedia(); break;
                case Dest.EditorStart: classicThisVisit = true; EditorScreen.Launch(); break;
                case Dest.Editor: // the game's own window, if NOWT's screen is broken
                    classicThisVisit = true;
                    menu.SelectMissionEditor();
                    Watch(Traverse.Create(menu).Field("openMissionEditorMenu").GetValue<Component>()?.gameObject, backdrop: true);
                    break;
                case Dest.Settings: classicThisVisit = true; WatchNewOverlay(menu, menu.SelectSettings); break;
                case Dest.Workshop: classicThisVisit = true; WatchNewOverlay(menu, menu.SelectWorkshop); break;
                case Dest.Classic: classicThisVisit = true; break;
                case Dest.ControlChanges: classicThisVisit = true; ShowPanel(menu, "controlChangesPanel"); break;
                case Dest.Roadmap: classicThisVisit = true; ShowPanel(menu, "roadmapPanel"); break;
            }
        }

        // ---------- the game's popups on its own main menu: back to the world when they close ----------

        private static GameObject watched, backdrop;
        private static bool watching;

        /// <summary>One of the game's main menu popups is up (it only exists in that scene): when it closes, the world comes back.</summary>
        private static void Watch(GameObject popup, bool backdrop)
        {
            if (popup == null) { Plugin.Log.LogWarning("Main menu world: the game's popup was not found, staying on its menu"); return; }
            watched = popup;
            watching = true;
            if (backdrop) AddBackdrop(popup);
        }

        /// <summary>Settings and Workshop are instantiated into the menu's overlay layer: watch the new child.</summary>
        private static void WatchNewOverlay(MainMenu menu, Action open)
        {
            Transform layer = Traverse.Create(menu).Field("overlayMenuLayer").GetValue<Transform>();
            int before = layer != null ? layer.childCount : 0;
            open();
            Watch(layer != null && layer.childCount > before ? layer.GetChild(layer.childCount - 1).gameObject : null, backdrop: false);
        }

        /// <summary>A dark backdrop just under the popup, inside its own canvas: the old menu doesn't show or take clicks around it.</summary>
        private static void AddBackdrop(GameObject popup)
        {
            try
            {
                Transform parent = popup.transform.parent;
                if (parent == null) return;
                var img = Ui.Image(parent, "NOWT.PopupBackdrop", new Color(8 / 255f, 10 / 255f, 12 / 255f, 0.92f));
                RectTransform rt = img.rectTransform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(-4000, -4000); rt.offsetMax = new Vector2(4000, 4000);
                img.raycastTarget = true;
                img.transform.SetSiblingIndex(popup.transform.GetSiblingIndex());
                backdrop = img.gameObject;
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Main menu world: popup backdrop: {e.Message}"); }
        }

        private static void WatchPopup()
        {
            if (!watching) return;
            if (watched != null && watched.activeInHierarchy) return;
            watching = false;
            watched = null;
            if (backdrop != null) UnityEngine.Object.Destroy(backdrop);
            backdrop = null;
            if (NetworkActive()) return; // the popup started something (the editor): the game takes it from here
            Plugin.Log.LogInfo("Main menu world: the game's popup closed, back to the NOWT menu");
            classicThisVisit = false;
        }

        private static void ShowPanel(MainMenu menu, string field)
        {
            GameObject panel = Traverse.Create(menu).Field(field).GetValue<GameObject>();
            if (panel != null) { panel.SetActive(true); Watch(panel, backdrop: true); }
            else Plugin.Log.LogWarning($"Main menu world: no {field} on the game's menu");
        }

        // ---------- the world ----------

        private static void HideGameUi()
        {
            var ui = SceneSingleton<GameplayUI>.i;
            if (ui != null)
            {
                if (ui.enabled) ui.enabled = false; // its Update opens the pause menu on Esc
                if (ui.menuCanvas != null && ui.menuCanvas.enabled) ui.menuCanvas.enabled = false;
                if (ui.gameplayCanvas != null && ui.gameplayCanvas.enabled) ui.gameplayCanvas.enabled = false;
                if (ui.chatCanvas != null && ui.chatCanvas.enabled) ui.chatCanvas.enabled = false; // the kill feed and messages
            }
            FlightHud.EnableCanvas(enable: false);
            if (DynamicMap.mapMaximized) SceneSingleton<DynamicMap>.i?.Minimize();
            if (!Cursor.visible) CursorManager.SetFlag(CursorFlags.GameMenu, value: true);
        }

        private static bool uiListed;

        /// <summary>Once per visit, the canvases on screen that aren't NOWT's: the log then names anything else that shows.</summary>
        private static void ListOtherUi()
        {
            if (uiListed || Time.unscaledTime - inWorldSince < 15f) return;
            uiListed = true;
            var names = UnityEngine.Object.FindObjectsOfType<Canvas>()
                .Where(c => c.isRootCanvas && c.enabled && c.renderMode != RenderMode.WorldSpace && !c.name.StartsWith("NOWT", StringComparison.Ordinal)
                            && c.GetComponentsInChildren<UnityEngine.UI.Graphic>().Any(g => g.enabled && g.color.a > 0f))
                .Select(c => c.name).ToList();
            Plugin.Log.LogInfo($"Main menu world: other UI that may show: {(names.Count > 0 ? string.Join(", ", names) : "none")}");
        }

        /// <summary>Places the view after the game's camera each frame: the battle's camera, or without a battle a slow circle around a ship.</summary>
        private static void DriveCamera()
        {
            var cam = SceneSingleton<CameraStateManager>.i;
            if (cam == null) return;
            if (MenuBattle.Running)
            {
                if (!MenuBattle.Ready) return; // under the curtain
                if (MenuCamera.Drive(cam, MenuBattle.Current) && cameraSince < 0f) cameraSince = Time.unscaledTime;
                return;
            }
            if (staged) return; // it failed: the world is about to start again

            if (carrier == null || carrier.disabled)
            {
                if (Time.frameCount - lastCarrierSearch < 30) return;
                lastCarrierSearch = Time.frameCount;
                carrier = UnitRegistry.allUnits.OfType<Ship>().FirstOrDefault(s => s != null && !s.disabled && s.GetAirbase() != null)
                          ?? UnitRegistry.allUnits.OfType<Ship>().FirstOrDefault(s => s != null && !s.disabled); // no carrier: any ship
                if (carrier == null) return;
                Plugin.Log.LogInfo($"Main menu world: camera on {carrier.definition?.unitName ?? carrier.name}");
                cam.FocusPosition(carrier.transform.position, null, 200f); // free camera, unparented, no unit to follow
                if (cameraSince < 0f) cameraSince = Time.unscaledTime;
            }

            float size = Mathf.Max(carrier.maxRadius, 60f);
            float radius = size * 2.4f, height = size * 0.55f;
            orbit = (orbit + Time.unscaledDeltaTime * 2.5f) % 360f;
            Vector3 center = carrier.transform.position + Vector3.up * (size * 0.12f);
            Vector3 pos = center + Quaternion.Euler(0f, orbit, 0f) * (Vector3.back * radius) + Vector3.up * height;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(center - pos, Vector3.up));
            cam.mainCamera.fieldOfView = 45f;
        }

        // ---------- settings, over the world ----------

        private static GameObject settingsCanvas, settings;

        /// <summary>The game's settings menu on our own canvas, the world still running behind it.</summary>
        internal static void OpenSettings()
        {
            if (settings != null || GameAssets.i == null || GameAssets.i.settingsMenu == null) { Leave(Dest.Settings); return; }
            if (settingsCanvas == null) settingsCanvas = MenuKit.Canvas("NOWT.MenuWorldSettings", 150, follow: true);
            settingsCanvas.SetActive(true);
            settings = UnityEngine.Object.Instantiate(GameAssets.i.settingsMenu, settingsCanvas.transform);
        }

        /// <summary>
        /// The settings menu destroys itself when it closes and leaves our canvas behind. An active canvas counts as an
        /// open menu (<see cref="MenuMark"/>), which would keep an RTS mod's command view shut in every later mission.
        /// </summary>
        private static void PutSettingsCanvasAway()
        {
            if (settings == null && settingsCanvas != null && settingsCanvas.activeSelf) settingsCanvas.SetActive(false);
        }

        // ---------- placeholder menu ----------

        private static GUIStyle title, button;

        public static void OnGUI()
        {
            if (!MainMenuScreen.Failed || !MenuVisible) return; // the plain list only if the real menu screen failed
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = 44, fontStyle = FontStyle.Bold };
                title.normal.textColor = Color.white;
                button = new GUIStyle(GUI.skin.button) { fontSize = 20, alignment = TextAnchor.MiddleLeft };
                button.padding.left = 18;
            }

            float s = Screen.height / 1080f;
            var m = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float x = 80f, y = 300f, w = 320f, h = 46f, gap = 8f;
            GUI.Label(new Rect(x, y - 90f, 800f, 70f), "NUCLEAR OPTION", title);
            if (GUI.Button(new Rect(x, y, w, h), "Missions", button)) Leave(Dest.Missions); y += h + gap;
            if (GUI.Button(new Rect(x, y, w, h), "Multiplayer", button)) Leave(Dest.Multiplayer); y += h + gap;
            if (GUI.Button(new Rect(x, y, w, h), "Mission Editor", button)) Leave(Dest.Editor); y += h + gap;
            if (GUI.Button(new Rect(x, y, w, h), "Encyclopedia", button)) Leave(Dest.Encyclopedia); y += h + gap;
            if (GUI.Button(new Rect(x, y, w, h), "Workshop", button)) Leave(Dest.Workshop); y += h + gap;
            if (GUI.Button(new Rect(x, y, w, h), "Settings", button)) OpenSettings(); y += h + gap;
            if (GUI.Button(new Rect(x, y, w, h), "Classic Menu", button)) Leave(Dest.Classic); y += h + gap;
            if (GUI.Button(new Rect(x, y, w, h), "Quit", button)) Application.Quit();
            GUI.matrix = m;
        }
    }

    /// <summary>The game's own menu entries are off while the curtain hides them.</summary>
    [HarmonyPatch]
    internal static class MainMenuPickPatch
    {
        private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
        {
            nameof(MainMenu.SelectMissions), nameof(MainMenu.SelectMultiplayer), nameof(MainMenu.SelectEncyclopedia),
            nameof(MainMenu.SelectMissionEditor), nameof(MainMenu.SelectSettings), nameof(MainMenu.SelectWorkshop),
            nameof(MainMenu.QuitGame)
        }.Select(name => (System.Reflection.MethodBase)AccessTools.Method(typeof(MainMenu), name)).Where(m => m != null);

        private static bool Prefix(System.Reflection.MethodBase __originalMethod)
        {
            if (!MainMenuWorld.RefusesPicks) return true;
            Plugin.Log.LogInfo($"Main menu world: {__originalMethod.Name} ignored, the menu is still loading.");
            return false;
        }
    }

    /// <summary>A disconnect notice on the game's main menu (failed join, kicked ...) keeps the classic menu so it can be read.</summary>
    [HarmonyPatch(typeof(MainMenu), "Awake")]
    internal static class MainMenuAwakePatch
    {
        private static void Prefix()
        {
            if (GameManager.disconnectInfo?.ShowReason ?? false) MainMenuWorld.KeepClassic();
        }
    }
}
