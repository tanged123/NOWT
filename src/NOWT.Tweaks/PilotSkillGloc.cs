using HarmonyLib;
using NuclearOption.Networking;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Pilot skill: a level from rookie to ace sets how much G your pilot takes (<see cref="PilotSkills"/>). It scales the
    /// G handed to the game's G model, so mods that change that model for one aircraft still do. Only your own pilot has
    /// a G model: AI pilots never black out, and neither does an aircraft without a pilot.
    /// In someone else's multiplayer game the game's own pilot flies, so nobody has an edge over the other players.
    /// </summary>
    internal static class PilotSkillGloc
    {
        private static readonly AccessTools.FieldRef<Player, float[]> Thresholds = AccessTools.FieldRefAccess<Player, float[]>("rankThresholds");
        private static PilotSkill? logged;

        internal static void Init()
        {
            Bridge.PilotSkillPick = () => Plugin.Cfg.PilotSkill.Value;
            Bridge.PickPilotSkill = pick => { if (Plugin.Cfg.PilotSkill.Value != pick) Plugin.Cfg.PilotSkill.Value = pick; };
            Bridge.PilotLevel = LevelOf;
        }

        /// <summary>The level the local player flies at right now.</summary>
        private static PilotSkill LevelOf(Player player)
        {
            if (player == null || !Plugin.AllowedHere()) return PilotSkills.Default;
            if (GameManager.gameState == GameState.Multiplayer && !player.IsServer) return PilotSkills.Default;
            return PilotSkills.Level(Plugin.Cfg.PilotSkill.Value, player.PlayerRank, Thresholds(player).Length - 1);
        }

        [HarmonyPatch(typeof(GLOC), nameof(GLOC.SimulateGLOC))]
        private static class FeltGPatch
        {
            private static void Prefix(ref float gForce)
            {
                GameManager.GetLocalPlayer(out Player player);
                PilotSkill level = LevelOf(player);
                if (level != logged)
                {
                    logged = level;
                    Plugin.Log.LogInfo($"Pilot skill: {PilotSkills.Short(level)} (picked {Plugin.Cfg.PilotSkill.Value})");
                }
                gForce /= PilotSkills.Tolerance(level);
            }
        }
    }
}
