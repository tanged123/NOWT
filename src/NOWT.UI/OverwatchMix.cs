using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// How loud Overwatch's calls are among the other voices. Friendly pilots, ground units and ships talking among
    /// themselves are background, at "Radio Background Volume"; the controller and the tower, who talk to you, keep
    /// Overwatch's own volume. While WSO Yappinator's back-seater talks all of it drops to <see cref="RadioText.UnderWso"/>
    /// of that, and to <see cref="RadioText.UnderAces"/> when an ace or a mission's story starts
    /// over it, so they don't talk over each other. All of it takes its
    /// <see cref="RadioVolume"/>. Overwatch eases the change itself. Without Overwatch nothing is patched.
    /// </summary>
    [HarmonyPatch]
    internal static class OverwatchVolume
    {
        private static MethodBase target;
        private static object chatter; // Overwatch's role for units that aren't the controller, the tower or you

        private static bool Prepare()
        {
            if (target != null) return true;
            Type player = LoadedTypes.Find("Overwatch.Audio.RadioAudioPlayer");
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

            target = volume;
            return true;
        }

        private static MethodBase TargetMethod() => target;

        private static void Postfix(object[] __args, ref float __result)
        {
            if (!ModCompat.Overwatch.Installed) return;
            __result *= RadioLevels.Overwatch * RadioVolume.Share * RadioText.Share(__args[0].Equals(chatter), Plugin.Cfg.RadioChatterVolume.Value, LeadVoice.Talking, WsoVoice.Talking);
        }
    }

    /// <summary>
    /// Overwatch starts no call while an ace or a mission's story has the radio (<see cref="LeadVoice"/>), or while the WSO
    /// talks or is next (<see cref="WsoWaits"/>): it waits in Overwatch's own queue, where chatter that gets old is
    /// dropped. Missile warnings don't wait.
    /// </summary>
    [HarmonyPatch]
    internal static class OverwatchWaits
    {
        private static MethodBase target;
        private static FieldInfo type;
        private static object missile;
        private static FieldInfo calls, sound;
        private static IList playing; // Overwatch's list of the calls on the air
        private static int checkedAt = -1;
        private static bool talking;

        /// <summary>One of Overwatch's calls is being heard.</summary>
        public static bool Talking
        {
            get
            {
                if (playing == null || checkedAt == Time.frameCount) return talking;
                checkedAt = Time.frameCount;
                talking = false;
                for (int i = 0; i < playing.Count && !talking; i++)
                    talking = sound.GetValue(playing[i]) is AudioSource source && source && source.isPlaying;
                return talking;
            }
        }

        private static bool Prepare()
        {
            if (target != null) return true;
            Type player = LoadedTypes.Find("Overwatch.Audio.RadioAudioPlayer");
            if (player == null || !(LeadVoice.Present || WsoVoice.Present)) return false;
            MethodInfo can = AccessTools.Method(player, "CanPlayNow");
            ParameterInfo[] args = can?.GetParameters();
            if (args?.Length == 1 && can.ReturnType == typeof(bool)) type = AccessTools.Field(args[0].ParameterType, "Type");
            if (type == null || !type.FieldType.IsEnum)
            {
                Plugin.Log.LogWarning("Overwatch's calls can't wait for the aces and the missions' stories (renamed in an update?): they only get quieter.");
                return false;
            }
            if (Enum.IsDefined(type.FieldType, "MissileThreat")) missile = Enum.Parse(type.FieldType, "MissileThreat");
            calls = AccessTools.Field(player, "_activeSources");
            if (calls != null && calls.FieldType.IsGenericType) sound = AccessTools.Field(calls.FieldType.GetGenericArguments()[0], "Source");
            if (sound == null) Plugin.Log.LogWarning("Other voices can't wait for Overwatch's calls (renamed in an update?): they talk over them.");
            target = can;
            return true;
        }

        private static MethodBase TargetMethod() => target;

        private static void Postfix(object __instance, object[] __args, ref bool __result)
        {
            if (sound != null) playing = calls.GetValue(__instance) as IList; // asked before any call, so it is known in time
            if (__result && (LeadVoice.Talking || WsoVoice.Talking || WsoWaits.Waiting) && !type.GetValue(__args[0]).Equals(missile)) __result = false;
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
            Type t = LoadedTypes.Find("Overwatch.Game.GameAdapter");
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
