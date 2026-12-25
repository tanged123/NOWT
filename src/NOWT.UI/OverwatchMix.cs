using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Every voice on one radio: while one of NO Aces High's recorded lines plays, a squadron's intro has the camera, or
    /// WSO Yappinator's back-seater talks, Overwatch's calls drop to <see cref="RadioText.UnderVoices"/> of their volume,
    /// so they don't talk over each other. Overwatch eases the change itself. Needs Overwatch and at least one of the
    /// other two; otherwise it isn't patched.
    /// </summary>
    [HarmonyPatch]
    internal static class OverwatchUnderVoices
    {
        private static MethodBase target;
        private static Func<bool> aceTalking;

        private static bool Prepare()
        {
            if (target != null) return true;
            Type player = AccessTools.TypeByName("Overwatch.Audio.RadioAudioPlayer");
            Type voices = AccessTools.TypeByName("NOAcesHigh.VoiceLines");
            if (player == null || (voices == null && !WsoVoice.Present)) return false;
            MethodInfo volume = AccessTools.Method(player, "VolumeForRole");
            if (volume == null || volume.ReturnType != typeof(float))
            {
                Plugin.Log.LogWarning("Overwatch won't make way for other mods' voices (renamed in an update?).");
                return false;
            }
            MethodInfo busy = voices == null ? null : AccessTools.PropertyGetter(voices, "Busy");
            if (busy != null) aceTalking = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), busy);
            else if (voices != null) Plugin.Log.LogWarning("Overwatch won't make way for NO Aces High's voices (renamed in an update?).");
            target = volume;
            return true;
        }

        private static MethodBase TargetMethod() => target;

        private static void Postfix(ref float __result)
        {
            if (ModCompat.Overwatch.Installed && (AceTalking || WsoVoice.Talking)) __result *= RadioText.UnderVoices;
        }

        private static bool AceTalking =>
            ModCompat.AcesHigh.Installed && ((aceTalking != null && aceTalking()) || ModCompat.AcesHigh.IntroCinematic);
    }

    /// <summary>
    /// Notes when WSO Yappinator (github.com/nikkorap/NO-WSO-Yappinator) plays one of its back-seater's lines, for
    /// <see cref="OverwatchUnderVoices"/>. A new line cuts off the last one, so the newest one's length is what counts.
    /// </summary>
    [HarmonyPatch]
    internal static class WsoVoice
    {
        private static MethodBase target;
        private static float until;

        public const string Guid = "com.nikkorap.WSOYappinator";

        /// <summary>WSO Yappinator is loaded.</summary>
        public static bool Present => AccessTools.TypeByName("WSOYappinator.AudioPlayer") != null;

        /// <summary>One of its lines is playing now.</summary>
        public static bool Talking => Time.unscaledTime < until;

        private static bool Prepare()
        {
            if (target != null) return true;
            if (!Present) return false;
            target = AccessTools.Method("WSOYappinator.AudioPlayer:TryPlay", new[] { typeof(AudioClip) });
            if (target == null) Plugin.Log.LogWarning("Overwatch won't make way for WSO Yappinator's voice (renamed in an update?).");
            return target != null;
        }

        private static MethodBase TargetMethod() => target;

        private static void Postfix(object[] __args)
        {
            if (__args[0] is AudioClip clip && clip) until = Time.unscaledTime + clip.length;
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
