using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// NOWT-Tweaks: gameplay and menu fixes that are neither HUD nor mouse flight: one-target lock rules,
    /// hold-to-unlock, defensive target (select the nearest incoming missile), skip empty weapons, no firing from menu clicks, Esc closes menus, big-map mouse fallback,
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

            BindFixer.Register(Name, Config, Keys, null, Cfg.LockRules, Cfg.OneLock, Cfg.MultiLockKey, Cfg.DefensiveTargetKey);
            Hooks.OnUpdate("Defensive target", 0, DefensiveTarget.Tick);
            PilotSkillGloc.Init();
            BattleSize.Init();
            Hooks.OnUpdate("Battle size", 0, BattleSize.Tick);
            Hooks.OnLateUpdate("Esc closes menus", 200, EscBack.LateUpdate); // after the game's own Update-time Esc handlers

            Log.LogInfo($"{Name} {NowtCore.Version} loaded.");
        }

        private static IEnumerable<KeyCode> Keys()
        {
            if (Cfg.LockRules.Value && Cfg.OneLock.Value) yield return Cfg.MultiLockKey.Value;
            if (Cfg.DefensiveTargetKey.Value != KeyCode.None) yield return Cfg.DefensiveTargetKey.Value;
        }
    }
}
