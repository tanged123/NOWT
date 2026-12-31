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
    /// WSO Yappinator reads its recordings once, when the game starts. When the PC's sound output changes later (Steam
    /// streaming connects, a headset is plugged in), Unity starts its sound system again, and recordings read from files
    /// can be lost: the lines still "play", without a sound. So the pack is read again after such a change, and also
    /// when a line turns out silent for any other reason.
    /// </summary>
    internal static class WsoReload
    {
        private const float SettleFor = 1f;       // changes come in bursts
        private const float BetweenRepairs = 60f; // for a silence that reading again doesn't cure

        private static readonly LineWatch watch = new LineWatch();
        private static MethodInfo read;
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
        }

        private static void Changed(bool device)
        {
            Plugin.Log.LogInfo($"The sound {(device ? "output" : "setup")} changed: {AudioSettings.outputSampleRate} Hz, {AudioSettings.speakerMode}.");
            due = Time.unscaledTime + SettleFor;
        }

        internal static void LineStarted(float length) => watch.Start(length);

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
                Plugin.Log.LogWarning("A line of the WSO made no sound.");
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
