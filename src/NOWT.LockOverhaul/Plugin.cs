using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace NOWT.LockOverhaul
{
    /// <summary>
    /// NOWT-LockOverhaul: heat-seeking and radar missiles need a lock before they fire.
    /// Its own DLL so players can leave it out (delete NOWT.LockOverhaul.dll) and keep the game's firing.
    /// A big seeker circle shows round the nose; Fire starts a lock (small circle slides onto the target,
    /// buzz), a finished lock beeps, and Fire again launches. Client-side only: it decides when the missile
    /// may fire and which target it is sent at; guidance itself stays the game's (server-side).
    /// </summary>
    [BepInPlugin(Guid, Name, NowtCore.Version)]
    [BepInDependency(NowtCore.Guid)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "nowt.lockoverhaul";
        public const string Name = "NOWT-LockOverhaul";

        internal static ManualLogSource Log;
        internal static Settings Cfg;

        internal static bool AllowedHere() => NowtCore.LockOverhaul.On && NowtCore.AllowedHere();

        private void Awake()
        {
            Log = Logger;
            var upd = ConfigUpdater.Begin(Config, Name);
            Cfg = new Settings(Config);
            upd.Finish();
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);

            BindFixer.Register(Name, Config, Keys, null, Cfg.Enabled, Cfg.NarrowKey, Cfg.ToggleKey); // frees a clashing game bind
            Hooks.OnLateUpdate("Lock overhaul", 160, Seeker.Tick); // after the crosshair (150): same camera state
            Hooks.OnUpdate("Lock overhaul AI flares", 0, AiFlares.Tick);
            Bridge.RadarLocksOnMe = LockWarning.Get;
            Bridge.KeepPlayerSelection = Seeker.KeepPlayerSelection;
            Hooks.OnQuit("Lock overhaul", 0, LockTones.Stop);

            Log.LogInfo($"{Name} {NowtCore.Version} loaded.");
        }

        private static System.Collections.Generic.IEnumerable<UnityEngine.KeyCode> Keys()
        {
            if (NowtCore.LockOverhaul.On && Cfg.Enabled.Value && Cfg.NarrowKey.Value != UnityEngine.KeyCode.None) yield return Cfg.NarrowKey.Value;
            if (NowtCore.LockOverhaul.On && Cfg.ToggleKey.Value != UnityEngine.KeyCode.None) yield return Cfg.ToggleKey.Value; // works while off too
        }
    }
}
