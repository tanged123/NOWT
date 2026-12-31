using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Which of WSO Yappinator's voice packs talks: read and set through the mod's own options, so F1 and its cfg file
    /// agree with NOWT's settings screen. The mod lists every pack folder next to its DLL when the game starts, and
    /// loads another one as soon as the option changes.
    /// </summary>
    internal static class WsoPacks
    {
        private const string Section = "General";

        private static AudioSource sample;
        private static AudioClip clip;

        private static BaseUnityPlugin Mod =>
            Chainloader.PluginInfos.TryGetValue(WsoVoice.Guid, out PluginInfo p) ? p.Instance : null;

        private static ConfigEntry<T> Option<T>(string key) =>
            Mod != null && Mod.Config.TryGetEntry(Section, key, out ConfigEntry<T> e) ? e : null;

        private static ConfigEntry<bool> On => Option<bool>("Enable Mod");
        private static ConfigEntry<string> Pack => Option<string>("Voiceline Set");
        private static ConfigEntry<int> VolumeEntry => Option<int>("Voiceline Volume");

        /// <summary>The installed packs' folders, as the mod names them. Empty without the mod or without packs.</summary>
        public static string[] All =>
            On != null && Pack?.Description?.AcceptableValues is AcceptableValueList<string> l ? l.AcceptableValues : new string[0];

        /// <summary>The pack in use as its place in <see cref="All"/>; -1 when the WSO is off.</summary>
        public static int Current
        {
            get => On.Value ? Array.IndexOf(All, Pack.Value) : -1;
            set
            {
                if (value >= 0) Pack.Value = All[value];
                On.Value = value >= 0;
                if (value < 0) WsoVoice.Stop();
            }
        }

        /// <summary>0 to 1. The mod's option goes to 200, but nothing gets louder above 100.</summary>
        public static float Volume
        {
            get => VolumeEntry != null ? Mathf.Clamp01(VolumeEntry.Value / 100f) : 1f;
            set { if (VolumeEntry != null) VolumeEntry.Value = Mathf.RoundToInt(value * 100f); }
        }

        public static bool HasVolume => VolumeEntry != null;

        /// <summary>One of a pack's lines, picked at random, whether the pack is in use or not. False if none could be played.</summary>
        public static bool Hear(int pack, float volume)
        {
            try
            {
                string folder = Path.Combine(Path.GetDirectoryName(Mod.Info.Location), All[pack]);
                MethodInfo load = AccessTools.Method("WSOYappinator.UnityWebRequestAudioLoader:LoadClip", new[] { typeof(string) });
                List<string> files = WsoPackNames.Samples(Directory.GetFiles(folder).Where(IsRecording));
                if (load == null || files.Count == 0) return false;
                var next = load.Invoke(null, new object[] { files[UnityEngine.Random.Range(0, files.Count)] }) as AudioClip;
                if (!next) return false;
                if (!sample)
                {
                    sample = Plugin.Instance.gameObject.AddComponent<AudioSource>();
                    sample.playOnAwake = false;
                    sample.ignoreListenerPause = true; // the pause menu has the settings too
                }
                WsoVoice.Stop();
                sample.Stop();
                if (clip) UnityEngine.Object.Destroy(clip);
                sample.clip = clip = next;
                sample.volume = volume * RadioLevels.Wso * RadioVolume.Share;
                sample.Play();
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"WSO voice sample: {e.Message}");
                return false;
            }
        }

        private static bool IsRecording(string file)
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            return ext == ".wav" || ext == ".ogg" || ext == ".mp3";
        }
    }
}
