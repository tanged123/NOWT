using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Bigger air battles: lets each side keep more AI aircraft in the air than the mission allows. The extra ones
    /// are ordinary launches, from the same airbases and paid for from the faction's own aircraft. While the frame
    /// rate is low only the mission's own number is launched; aircraft already flying stay.
    /// Only the host launches AI aircraft, so in multiplayer this does nothing for a client.
    /// </summary>
    internal static class BattleSize
    {
        private const float ReportEvery = 60f;

        private static readonly FrameRateGate Gate = new FrameRateGate();
        private static readonly AccessTools.FieldRef<FactionHQ, List<Aircraft>> Flying =
            AccessTools.FieldRefAccess<FactionHQ, List<Aircraft>>("activeAIAircraft");
        private static float nextReport;

        /// <summary>Every frame: follow the frame rate. A paused or background game says nothing about flying.</summary>
        internal static void Tick()
        {
            if (Time.timeScale <= 0f || !Application.isFocused || !Plugin.AllowedHere()) return;
            Gate.Frame(Time.unscaledDeltaTime, Plugin.Cfg.BattleMinFps.Value);
        }

        private static bool Active => Plugin.Cfg.BattleMultiplier.Value > 1f && Plugin.AllowedHere()
            && !BattleSizeMath.Listed(Plugin.Cfg.BattleSkipMissions.Value, MissionManager.CurrentMission?.Name);

        private static int LimitFor(FactionHQ hq) =>
            BattleSizeMath.Limit(hq.AIAircraftLimit, Plugin.Cfg.BattleMultiplier.Value, Plugin.Cfg.BattleMostPerSide.Value);

        /// <summary>Once a minute, the number of AI aircraft next to the frame time, to see what they cost.</summary>
        private static void Report()
        {
            if (Time.unscaledTime < nextReport) return;
            nextReport = Time.unscaledTime + ReportEvery;

            var line = new StringBuilder("Battle size:");
            foreach (FactionHQ hq in FactionRegistry.GetAllHQs())
                line.Append($" {hq.faction?.factionName} {Flying(hq).Count} AI aircraft (limit {LimitFor(hq)}, mission's own {hq.AIAircraftLimit}),");
            line.Append($" {Gate.FrameTime * 1000f:F1} ms a frame");
            if (!Gate.FastEnough) line.Append(", too slow: no extra launches");
            Plugin.Log.LogInfo(line.ToString());
        }

        /// <summary>
        /// The raised limit is only there while the game (or a mod such as Equalizer, whose prefix runs after this
        /// one) decides on a launch. That way the mission's own number, and any change it makes to it, stay intact.
        /// </summary>
        [HarmonyPatch(typeof(FactionHQ), "DeployAIAircraft")]
        private static class LaunchPatch
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(FactionHQ __instance, out int __state)
            {
                __state = __instance.AIAircraftLimit;
                if (!Active) return;
                Report();
                if (Gate.FastEnough) __instance.AIAircraftLimit = LimitFor(__instance);
            }

            private static void Finalizer(FactionHQ __instance, int __state) => __instance.AIAircraftLimit = __state;
        }
    }
}
