using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// How loud Overwatch's calls are among the other voices. Friendly pilots, ground units and ships talking among
    /// themselves are background, at "Radio Chatter Volume"; the controller and the tower, who talk to you, keep
    /// Overwatch's own volume. While one of NO Aces High's recorded lines plays, a squadron's intro has the camera, or WSO
    /// Yappinator's back-seater talks, all of it drops to <see cref="RadioText.UnderVoices"/> of that, so they don't talk
    /// over each other. Overwatch eases the change itself. Without Overwatch nothing is patched.
    /// </summary>
    [HarmonyPatch]
    internal static class OverwatchVolume
    {
        private static MethodBase target;
        private static object chatter; // Overwatch's role for units that aren't the controller, the tower or you
        private static Func<bool> aceTalking;

        private static bool Prepare()
        {
            if (target != null) return true;
            Type player = AccessTools.TypeByName("Overwatch.Audio.RadioAudioPlayer");
            if (player == null) return false;
            MethodInfo volume = AccessTools.Method(player, "VolumeForRole");
            ParameterInfo[] args = volume?.GetParameters();
            if (volume == null || volume.ReturnType != typeof(float) || args.Length != 1 || !args[0].ParameterType.IsEnum)
            {
                Plugin.Log.LogWarning("Overwatch's volume can't be set (renamed in an update?): its chatter stays as loud as the rest and doesn't make way for other voices.");
                return false;
            }
            Type role = args[0].ParameterType;
            if (Enum.IsDefined(role, "Game")) chatter = Enum.Parse(role, "Game");
            else Plugin.Log.LogWarning("Overwatch's chatter can't be told from its other calls (renamed in an update?): it stays as loud as the rest.");

            Type voices = AccessTools.TypeByName("NOAcesHigh.VoiceLines");
            MethodInfo until = voices == null ? null : AccessTools.PropertyGetter(voices, "PlayingUntil");
            if (until != null && until.ReturnType == typeof(float))
            {
                var end = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), until);
                aceTalking = () => UnityEngine.Time.unscaledTime < end();
            }
            else if (voices != null) Plugin.Log.LogWarning("Overwatch won't make way for NO Aces High's voices (renamed in an update?).");
            target = volume;
            return true;
        }

        private static MethodBase TargetMethod() => target;

        private static void Postfix(object[] __args, ref float __result)
        {
            if (!ModCompat.Overwatch.Installed) return;
            __result *= RadioText.Share(__args[0].Equals(chatter), Plugin.Cfg.RadioChatterVolume.Value, AceTalking || WsoVoice.Talking);
        }

        private static bool AceTalking =>
            ModCompat.AcesHigh.Installed && ((aceTalking != null && aceTalking()) || ModCompat.AcesHigh.IntroCinematic);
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
