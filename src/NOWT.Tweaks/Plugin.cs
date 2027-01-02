using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// NOWT-Tweaks: gameplay and menu fixes that are neither HUD nor mouse flight: one-target lock rules,
    /// hold-to-unlock, defensive target (select the nearest incoming missile), skip empty weapons, flares and ECM together and a sound for each, radar lock warning, no firing from menu clicks, Esc closes menus, big-map mouse fallback,
    /// G effects that build up gradually in every view, pilot skill (how much G you take), camera inertia in the cockpit and chase views, bigger AI air battles.
    /// </summary>
    [BepInPlugin(Guid, Name, NowtCore.Version)]
    [BepInDependency(NowtCore.Guid)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "nowt.tweaks";
        public const string Name = "NOWT-Tweaks";

        internal static ManualLogSource Log;
        internal static Settings Cfg;

        internal static bool AllowedHere() => NowtCore.AllowedHere();

        private void Awake()
        {
            Log = Logger;
            var upd = ConfigUpdater.Begin(Config, Name); // before binding: binding rewrites the file
            Cfg = new Settings(Config);
            upd.Finish();
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);

            BindFixer.Register(Name, Config, Keys, null, Cfg.LockRules, Cfg.OneLock, Cfg.MultiLockKey, Cfg.DefensiveTargetKey,
                Cfg.BothCountermeasuresKey, Cfg.BothCountermeasuresToggleKey);
            Hooks.OnUpdate("Defensive target", 0, DefensiveTarget.Tick);
            PilotSkillGloc.Init();
            Bridge.BothCountermeasures = Countermeasures.BothActive;
            Hooks.OnUpdate("Countermeasures", 0, Countermeasures.Tick);
            Bridge.RadarLocksOnMe = LockWarning.Get;
            Bridge.LetGoKey = () => WatchCamera.LetGoKey;
            Hooks.OnUpdate("Watched unit", 0, WatchCamera.Tick);
            Hooks.OnLateUpdate("Engine sound return", 200, EngineReturn.LateTick);
            BattleSize.Init();
            Hooks.OnUpdate("Battle size", 0, BattleSize.Tick);
            Hooks.OnLateUpdate("Esc closes menus", 200, EscBack.LateUpdate); // after the game's own Update-time Esc handlers

            Log.LogInfo($"{Name} {NowtCore.Version} loaded.");
        }

        /// <summary>
        /// The keys taken from the game's own actions while flying. Not the Let Go Key: it only works without an aircraft,
        /// and Space may well fire something.
        /// </summary>
        private static IEnumerable<KeyCode> Keys()
        {
            if (Cfg.LockRules.Value && Cfg.OneLock.Value) yield return Cfg.MultiLockKey.Value;
            if (Cfg.DefensiveTargetKey.Value != KeyCode.None) yield return Cfg.DefensiveTargetKey.Value;
            yield return Cfg.BothCountermeasuresKey.Value;
            yield return Cfg.BothCountermeasuresToggleKey.Value;
        }
    }
}
