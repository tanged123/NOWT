using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Bigger air battles: lets each side keep more AI aircraft in the air than the mission allows. The extra ones
    /// are ordinary launches, from the same airbases and paid for from the faction's own aircraft. While the frame
    /// rate is low only the mission's own number is launched; aircraft already flying stay.
    /// A number picked on NOWT's Customize Mission page counts as it is.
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

        internal static void Init()
        {
            Bridge.AiAircraftLimit = (mission, limit) => IsPicked(mission) ? limit : Raised(mission, limit);
            Bridge.AiAircraftWhileSlow = picked => BattleSizeMath.WhileSlow(picked, Plugin.Cfg.BattleMultiplier.Value);
        }

        /// <summary>
        /// The copy the Customize Mission screen writes, when NOWT's page wrote it: its limits are what the player wants
        /// in the air. The key survives a restart of the mission; no other mission is saved under it.
        /// </summary>
        private static bool IsPicked(Mission mission) =>
            Bridge.AiLimitsPicked && mission?.LoadKey is MissionKey key && key.Group is MissionGroup.TempGroup && key.Key == "CurrentMission";

        private static int Raised(Mission mission, int limit) =>
            BattleSizeMath.Listed(Plugin.Cfg.BattleSkipMissions.Value, mission?.Name) ? limit
                : BattleSizeMath.Limit(limit, Plugin.Cfg.BattleMultiplier.Value, Plugin.Cfg.BattleMostPerSide.Value);

        /// <summary>This side flies the number the player picked. Not once a mission script has changed its limit.</summary>
        private static bool FliesPicked(FactionHQ hq)
        {
            Mission mission = MissionManager.CurrentMission;
            return IsPicked(mission) && hq.faction != null && mission.TryGetFaction(hq.faction.factionName, out MissionFaction side)
                && side.AIAircraftLimit == hq.AIAircraftLimit;
        }

        /// <summary>The limit for the next launch, from the mission's own (<see cref="FactionHQ.AIAircraftLimit"/>, not raised yet).</summary>
        private static int LimitFor(FactionHQ hq, bool fastEnough)
        {
            int own = hq.AIAircraftLimit;
            if (FliesPicked(hq)) return fastEnough ? own : BattleSizeMath.WhileSlow(own, Plugin.Cfg.BattleMultiplier.Value);
            return fastEnough ? Raised(MissionManager.CurrentMission, own) : own;
        }

        /// <summary>Once a minute, the number of AI aircraft next to the frame time, to see what they cost.</summary>
        private static void Report()
        {
            if (Time.unscaledTime < nextReport) return;
            nextReport = Time.unscaledTime + ReportEvery;

            var line = new StringBuilder("Battle size:");
            foreach (FactionHQ hq in FactionRegistry.GetAllHQs())
                line.Append($" {hq.faction?.factionName} {Flying(hq).Count} AI aircraft (limit {LimitFor(hq, true)}, {(FliesPicked(hq) ? "picked" : "mission's own")} {hq.AIAircraftLimit}),");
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
                if (!Plugin.AllowedHere()) return;
                Report();
                __instance.AIAircraftLimit = LimitFor(__instance, Gate.FastEnough);
            }

            private static void Finalizer(FactionHQ __instance, int __state) => __instance.AIAircraftLimit = __state;
        }
    }
}
