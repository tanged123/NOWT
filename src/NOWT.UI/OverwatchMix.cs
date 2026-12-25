using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// Overwatch and NO Aces High on one radio: while one of the aces' recorded lines plays, or a squadron's intro has
    /// the camera, Overwatch's calls drop to <see cref="RadioText.UnderAces"/> of their volume, so the two don't talk
    /// over each other. Overwatch eases the change itself. Needs both mods; otherwise it isn't patched.
    /// </summary>
    [HarmonyPatch]
    internal static class OverwatchUnderAces
    {
        private static MethodBase target;
        private static Func<bool> aceTalking;

        private static bool Prepare()
        {
            if (target != null) return true;
            Type player = AccessTools.TypeByName("Overwatch.Audio.RadioAudioPlayer");
            Type voices = AccessTools.TypeByName("NOAcesHigh.VoiceLines");
            if (player == null || voices == null) return false;
            MethodInfo busy = AccessTools.PropertyGetter(voices, "Busy");
            MethodInfo volume = AccessTools.Method(player, "VolumeForRole");
            if (busy == null || volume == null || volume.ReturnType != typeof(float))
            {
                Plugin.Log.LogWarning("Overwatch won't make way for NO Aces High's voices (renamed in an update?).");
                return false;
            }
            aceTalking = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), busy);
            target = volume;
            return true;
        }

        private static MethodBase TargetMethod() => target;

        private static void Postfix(ref float __result)
        {
            if (ModCompat.Overwatch.Installed && ModCompat.AcesHigh.Installed && (aceTalking() || ModCompat.AcesHigh.IntroCinematic))
                __result *= RadioText.UnderAces;
        }
    }

    /// <summary>
    /// The battle behind NOWT's main menu is a real mission to the game, so Overwatch would work it: calls and captions
    /// over the menu. While that world is up Overwatch is told the game is in the menu, as it is without NOWT.
    /// </summary>
    [HarmonyPatch]
    internal static class OverwatchQuietInMenu
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = AccessTools.TypeByName("Overwatch.Game.GameAdapter");
            if (t == null) return false;
            target = AccessTools.Method(t, "ReadMode");
            if (target == null) Plugin.Log.LogWarning("Overwatch can't be kept quiet behind the main menu (renamed in an update?).");
            return target != null;
        }

        private static MethodBase TargetMethod() => target;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            MethodInfo state = AccessTools.PropertyGetter(typeof(GameManager), nameof(GameManager.gameState));
            foreach (CodeInstruction ci in code)
            {
                yield return ci;
                if (ci.Calls(state)) yield return CodeInstruction.Call(typeof(OverwatchQuietInMenu), nameof(Seen));
            }
        }

        /// <summary>The game state Overwatch should see.</summary>
        public static GameState Seen(GameState state) =>
            NowtCore.MenuWorld && ModCompat.Overwatch.Installed ? GameState.Menu : state;
    }
}
