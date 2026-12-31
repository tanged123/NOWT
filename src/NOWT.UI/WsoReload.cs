using System;
using System.Diagnostics;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// WSO Yappinator reads its recordings once, as it loads. When Unity's sound system starts anew after that, the
    /// recordings are lost: the lines still "play", without a sound. That happens when a mod that loads later changes the
    /// sound setup (Theater Command asks for more voices) and when the PC's sound output changes (Steam streaming, a
    /// headset). So the pack is read again once all mods have loaded, after every such change, and also when a line turns
    /// out silent for any other reason.
    /// </summary>
    internal static class WsoReload
    {
        private const float SettleFor = 1f;       // changes come in bursts
        private const float BetweenRepairs = 60f; // for a silence that reading again doesn't cure

        private static readonly LineWatch watch = new LineWatch();
        private static MethodInfo read;
        private static AudioClip line;
        private static float due = float.PositiveInfinity, lastRepair = float.NegativeInfinity;
        private static bool saidHeard;

        /// <summary>Once, at startup.</summary>
        internal static void Connect()
        {
            if (!WsoVoice.Present) return;
            read = AccessTools.Method("WSOYappinator.Plugin:InitializeSet");
            if (read == null || read.GetParameters().Length != 0)
            {
                read = null;
                Plugin.Log.LogWarning("WSO Yappinator's recordings can't be read again (renamed in an update?): it may fall silent when the sound output changes.");
                return;
            }
            AudioSettings.OnAudioConfigurationChanged += Changed;
            due = 0f; // a mod that loaded before NOWT may have changed the setup already
        }

        private static void Changed(bool device)
        {
            Plugin.Log.LogInfo($"The sound {(device ? "output" : "setup")} changed: {AudioSettings.outputSampleRate} Hz, {AudioSettings.speakerMode}.");
            due = Time.unscaledTime + SettleFor;
        }

        internal static void LineStarted(AudioClip clip)
        {
            line = clip;
            watch.Start(clip.length);
        }

        internal static void LineStopped() => watch.Stop();

        /// <summary>Every frame, with what the last line plays on.</summary>
        internal static void LateUpdate(AudioSource source)
        {
            if (read == null) return;
            bool halted = AudioListener.pause || Time.timeScale == 0f || !Application.isFocused;
            bool? heard = watch.Step(source && source.isPlaying && source.timeSamples > 0, halted, Time.unscaledDeltaTime);
            if (heard == true && !saidHeard)
            {
                saidHeard = true;
                Plugin.Log.LogInfo("The WSO's lines are playing.");
            }
            if (heard == false && Time.unscaledTime - lastRepair > BetweenRepairs)
            {
                lastRepair = Time.unscaledTime;
                Plugin.Log.LogWarning($"A line of the WSO made no sound: {(line ? $"{line.name}, {line.length:0.0} s, {line.loadState}" : "its recording is gone")}.");
                due = 0f;
            }
            if (Time.unscaledTime >= due) Read();
        }

        private static void Read()
        {
            due = float.PositiveInfinity;
            saidHeard = false;
            BaseUnityPlugin mod = Chainloader.PluginInfos.TryGetValue(WsoVoice.Guid, out PluginInfo p) ? p.Instance : null;
            if (!mod) return;
            try
            {
                WsoVoice.Stop();
                var clock = Stopwatch.StartNew();
                read.Invoke(mod, null);
                Plugin.Log.LogInfo($"The WSO's recordings were read again in {clock.ElapsedMilliseconds} ms.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"The WSO's recordings couldn't be read again: {(e.InnerException ?? e).Message}"); }
        }
    }
}
