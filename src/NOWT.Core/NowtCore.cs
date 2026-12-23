using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// NOWT-Core: the pieces every NOWT module shares. It does nothing visible on its own; install it with
    /// any of NOWT-UI, NOWT-MouseFlight and NOWT-Tweaks. It owns the one update loop the modules hook into
    /// (Hooks), the shared settings (multiplayer, UI Plus, bind conflicts), the bind fixer, the HUD canvas
    /// and the HUD style kit (Ui, SpriteBaker), and Bridge, through which modules see each other's state
    /// without needing each other installed.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(ModCompat.UiPlus.Guid, BepInDependency.DependencyFlags.SoftDependency)] // load after UI Plus when present
    public class NowtCore : BaseUnityPlugin
    {
        public const string Guid = "nowt.core";
        public const string Name = "NOWT-Core";
        /// <summary>One version for every module; they ship together. Keep in step with &lt;Version&gt; in Directory.Build.props.</summary>
        public const string Version = "0.40.0";

        internal static ManualLogSource Log;
        internal static CoreSettings Cfg;

        /// <summary>
        /// True while the mission running is NOWT-UI's main menu background (an offline single-player host
        /// nobody flies in). Every module treats it as "not in a mission".
        /// </summary>
        internal static bool MenuWorld;
        /// <summary>Frame a NOWT screen last handled Esc itself; Esc helpers stand aside around it.</summary>
        internal static int EscOwnedFrame = -10;
        internal static bool EscOwned => Time.frameCount - EscOwnedFrame <= 1;

        /// <summary>True in a single-player or multiplayer mission where the mod may run.</summary>
        /// <summary>Module switches (Mods tab). NOWT-UI and NOWT-Tweaks have none.</summary>
        internal static ModuleSwitch MouseFlight, LockOverhaul;

        /// <summary>NOWT-MouseFlight is installed and switched on (its crosshair replaces the game's).</summary>
        internal static bool MouseFlightActive =>
            BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("nowt.mouseflight") && MouseFlight != null && MouseFlight.On;

        internal static bool AllowedHere()
        {
            if (MenuWorld) return false;
            if (GameManager.gameState == GameState.SinglePlayer) return true;
            return GameManager.gameState == GameState.Multiplayer && Cfg.AllowInMultiplayer.Value;
        }

        private void Awake()
        {
            Log = Logger;
            var upd = ConfigUpdater.Begin(Config, Name); // before binding: binding rewrites the file
            Cfg = new CoreSettings(Config);
            upd.Finish();
            BindFixer.Init(Cfg);
            MouseFlight = new ModuleSwitch(Cfg.MouseFlightModule, "NOWT-MouseFlight");
            LockOverhaul = new ModuleSwitch(Cfg.LockOverhaulModule, "NOWT-LockOverhaul");
            new Harmony(Guid).PatchAll(typeof(NowtCore).Assembly);

            // Our own hidden object for Update/OnGUI, in case the game destroys BepInEx's manager object.
            var go = new GameObject("NOWT.Runner") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
            Hooks.OnLateUpdate("HUD canvas", -100, HudCanvas.Refresh); // screen size and HUD layout settings, before any module lays out
            Hooks.OnLateUpdate("Label shadows", 180, ShadowSync.SyncAll); // after every module has placed its labels

            Log.LogInfo($"{Name} {Version} loaded.");
        }
    }

    /// <summary>
    /// Per-frame callbacks for the modules, run by Core's one runner object in order (lowest first),
    /// so modules that read each other's state each frame see it in a fixed order whatever their load order.
    /// A callback that throws is logged once and keeps being called; it doesn't stop the others.
    /// </summary>
    internal static class Hooks
    {
        // LateUpdate orders: -100 HUD canvas, 0 UI after-camera flush, 100 HUD, 110 spawn screen, 150 crosshair, 180 label shadows, 200 tweaks.
        internal sealed class Entry
        {
            public int Order;
            public string Name;
            public Action Run;
            public bool Logged;
        }

        private static readonly List<Entry> update = new List<Entry>(), lateUpdate = new List<Entry>(), gui = new List<Entry>(), quit = new List<Entry>();

        public static void OnUpdate(string name, int order, Action a) => Add(update, name, order, a);
        public static void OnLateUpdate(string name, int order, Action a) => Add(lateUpdate, name, order, a);
        public static void OnGUI(string name, int order, Action a) => Add(gui, name, order, a);
        public static void OnQuit(string name, int order, Action a) => Add(quit, name, order, a);

        private static void Add(List<Entry> list, string name, int order, Action a)
        {
            list.Add(new Entry { Order = order, Name = name, Run = a });
            list.Sort((x, y) => x.Order.CompareTo(y.Order)); // stable enough: lists are tiny and built at load
        }

        internal static void Run(List<Entry> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                Entry e = list[i];
                try { e.Run(); }
                catch (Exception ex)
                {
                    if (e.Logged) continue;
                    e.Logged = true;
                    NowtCore.Log.LogError($"{e.Name} failed (further errors from it are not logged): {ex}");
                }
            }
        }

        internal static List<Entry> UpdateList => update;
        internal static List<Entry> LateUpdateList => lateUpdate;
        internal static List<Entry> GuiList => gui;
        internal static List<Entry> QuitList => quit;
    }

    [DefaultExecutionOrder(100)] // after the game's camera LateUpdate, so the HUD follows this frame's view
    internal class Runner : MonoBehaviour
    {
        private void Update() => Hooks.Run(Hooks.UpdateList);
        private void LateUpdate() => Hooks.Run(Hooks.LateUpdateList);
        private void OnGUI() => Hooks.Run(Hooks.GuiList);

        private void OnApplicationQuit()
        {
            Hooks.Run(Hooks.QuitList);
            BindFixer.Restore();
        }
    }
}
