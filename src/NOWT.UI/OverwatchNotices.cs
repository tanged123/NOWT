using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The boxes Overwatch draws in fixed corners of the screen, over NOWT's HUD, as lines of
    /// <see cref="OverwatchPanel"/> instead:
    /// • "RADIO SERVICES" (bottom right, over the minimap and countermeasures): a readout of its recordings, speech
    ///   recognition and microphone that never goes away. Hidden while all is well or still loading; a real problem shows
    ///   in the panel, or in Overwatch's own box when the panel isn't up. The microphone and speech recognition only count
    ///   once push-to-talk has been used: the radio menu and the automatic calls work without them;
    /// • "VOICE TRANSMITTING / PROCESSING" (bottom right): the panel's TX, and a word beside who is talking;
    /// • "COUNTER-BATTERY" (top right, over the missile radar): the panel's last line.
    /// Each is found on its own, so a renamed member leaves only that box as it was. Off with "Restyle Overwatch".
    /// </summary>
    internal static class OverwatchNotices
    {
        private const float Stale = 0.25f, CheckEvery = 2f;

        /// <summary>What is wrong with the radio, or null.</summary>
        internal static string Problem { get; private set; }

        /// <summary>What Overwatch is doing with your voice besides sending it, or null.</summary>
        internal static string Voice => Time.unscaledTime - voiceAt < Stale ? voice : null;

        /// <summary>The counter-battery search under way, or null.</summary>
        internal static string CounterBattery => Time.unscaledTime - searchAt < Stale ? search : null;

        private static string voice, search;
        private static float voiceAt = -1f, searchAt = -1f;
        private static bool talked; // push-to-talk used since the game started

        private static bool Restyling => Plugin.Cfg.HudRestyleOverwatch.Value && ModCompat.Overwatch.Installed;

        private static bool Missing(string box)
        {
            Plugin.Log.LogWarning($"Overwatch's {box} box can't be read (renamed in an update?): it stays where Overwatch draws it.");
            return false;
        }

        private static bool Failed(string box, Exception e)
        {
            Plugin.Log.LogWarning($"Overwatch's {box} box goes back to its own look for this session: {(e.InnerException ?? e).Message}");
            return true;
        }

        [HarmonyPatch]
        internal static class Services
        {
            private const string Box = "radio services";
            private static MethodBase target;
            private static PropertyInfo state, clips, devices;
            private static FieldInfo library, inputError;
            private static float next;
            private static bool broken;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type hud = AccessTools.TypeByName("Overwatch.Audio.SidecarStatusHud");
                if (hud == null) return false; // not installed
                Type supervisor = AccessTools.TypeByName("Overwatch.Speech.SidecarSupervisor");
                Type recordings = AccessTools.TypeByName("Overwatch.Speech.RecordedRadioLibrary");
                Type health = AccessTools.TypeByName("Overwatch.Speech.RadioInputHealth");
                Type microphone = AccessTools.TypeByName("UnityEngine.Microphone");
                MethodInfo draw = AccessTools.Method(hud, "Draw");
                state = supervisor != null ? AccessTools.Property(supervisor, "RecognitionState") : null;
                library = recordings != null ? AccessTools.Field(recordings, "Current") : null;
                clips = recordings != null ? AccessTools.Property(recordings, "Count") : null;
                inputError = health != null ? AccessTools.Field(health, "Error") : null;
                devices = microphone != null ? AccessTools.Property(microphone, "devices") : null;
                if (draw == null || state == null || library == null || clips == null || inputError == null || devices == null) return Missing(Box);
                target = draw;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static bool Prefix(object __0)
            {
                if (broken || !Restyling) { Problem = null; return true; }
                try
                {
                    if (Time.unscaledTime >= next)
                    {
                        next = Time.unscaledTime + CheckEvery;
                        Problem = Check(__0);
                    }
                    return Problem != null && !OverwatchPanel.Showing;
                }
                catch (Exception e) { broken = true; Problem = null; return Failed(Box, e); }
            }

            private static string Check(object supervisor)
            {
                object bank = library.GetValue(null);
                bool noRecordings = ModCompat.Overwatch.Option("Audio", "RecordedRadioEnabled", true)
                                    && (bank == null || (int)clips.GetValue(bank) == 0);
                string recognition = supervisor != null ? state.GetValue(supervisor).ToString() : "";
                string wanted = ModCompat.Overwatch.Option("VoiceCommands", "MicrophoneDevice", "");
                var there = devices.GetValue(null) as string[] ?? new string[0];
                bool microphone = string.IsNullOrEmpty(wanted) ? there.Length > 0 : Array.IndexOf(there, wanted) >= 0;
                return RadioText.Problem(noRecordings, talked && ModCompat.Overwatch.Option("VoiceCommands", "Enabled", true),
                    recognition == "Failed" || recognition == "Offline", microphone, inputError.GetValue(null) as string);
            }
        }

        [HarmonyPatch]
        internal static class VoiceBox
        {
            private const string Box = "voice";
            private static MethodBase target;
            private static PropertyInfo working, waiting, held;
            private static bool broken;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type controller = AccessTools.TypeByName("Overwatch.Speech.VoiceCommandController");
                if (controller == null) return false; // not installed
                Type identity = AccessTools.TypeByName("Overwatch.Comms.PlayerRadioIdentity");
                MethodInfo draw = AccessTools.Method(controller, "DrawGui");
                working = AccessTools.Property(controller, "CurrentWork");
                held = AccessTools.Property(controller, "IsPushToTalkHeld");
                waiting = identity != null ? AccessTools.Property(identity, "Waiting") : null;
                if (draw == null || working == null || waiting == null || held == null) return Missing(Box);
                target = draw;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static bool Prefix(object __instance)
            {
                if (broken) return true;
                try
                {
                    talked |= (bool)held.GetValue(__instance);
                    if (!OverwatchPanel.Showing) return true;
                    voice = (bool)working.GetValue(__instance) ? "PROCESSING" : (bool)waiting.GetValue(null) ? "SYNCHRONIZING" : null;
                    voiceAt = Time.unscaledTime;
                    return false;
                }
                catch (Exception e) { broken = true; return Failed(Box, e); }
            }
        }

        [HarmonyPatch]
        internal static class SearchBox
        {
            private const string Box = "counter-battery";
            private static MethodBase target;
            private static FieldInfo active, phase, requester;
            private static bool broken;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type hud = AccessTools.TypeByName("Overwatch.Game.CounterBatteryHud");
                if (hud == null) return false; // not installed
                MethodInfo draw = AccessTools.Method(hud, "Draw");
                active = AccessTools.Field(hud, "Active");
                phase = AccessTools.Field(hud, "Phase");
                requester = AccessTools.Field(hud, "Requester");
                if (draw == null || active == null || phase == null || requester == null) return Missing(Box);
                target = draw;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static bool Prefix()
            {
                if (broken || !OverwatchPanel.Showing) return true;
                try
                {
                    search = (bool)active.GetValue(null) && ModCompat.Overwatch.Option("Callouts", "MissionHudMarker", true)
                        ? $"COUNTER-BATTERY \u00B7 {phase.GetValue(null)} \u00B7 {requester.GetValue(null)}".ToUpperInvariant() : null;
                    searchAt = Time.unscaledTime;
                    return false;
                }
                catch (Exception e) { broken = true; return Failed(Box, e); }
            }
        }
    }
}
