using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// How loud the radio is: the "Radio chatter" slider under Settings, Audio, one share for every voice, on top of what
    /// makes them equally loud (<see cref="RadioLevels"/>) and each mod's own volume. Overwatch's calls (<see cref="OverwatchVolume"/>) and the WSO (<see cref="WsoVoice"/>) take it where NOWT
    /// already sets how loud they are; the aces' and Radio Director's lines are turned down here, every frame, so that
    /// the slider is heard while it moves. None of them goes through the game's mixer, so its Master and Interface sliders
    /// leave the radio alone; Radio Director's lines did, which made them quieter than the rest.
    /// </summary>
    internal static class RadioVolume
    {
        private static Voice[] voices = new Voice[0];

        /// <summary>One of the mods that talk on the radio is there, so the slider does something.</summary>
        public static bool Present => ModCompat.Overwatch.Installed || WsoVoice.Present || LeadVoice.Present;

        /// <summary>0 (silent) to 1 (as loud as the quietest of them gets).</summary>
        public static float Share => Mathf.Clamp01(Plugin.Cfg.RadioVolume.Value);

        /// <summary>Once, at startup.</summary>
        internal static void Connect()
        {
            voices = new[]
            {
                new Voice("NO Aces High", LoadedTypes.Find("NOAcesHigh.VoiceLines"), "_source", RadioLevels.Aces),
                new Voice("Radio Director", LoadedTypes.Find("RadioDirector.Speech"), "source", RadioLevels.Director),
            };
        }

        /// <summary>Every frame.</summary>
        internal static void LateUpdate()
        {
            foreach (Voice v in voices) v.Set(Share);
        }

        /// <summary>What a mod plays its lines on. The mod sets its own volume whenever it starts one.</summary>
        private sealed class Voice
        {
            private readonly Func<AudioSource> find;
            private readonly SharedVolume volume = new SharedVolume();
            private readonly float level;

            public Voice(string mod, Type type, string field, float level)
            {
                this.level = level;
                if (type == null) return;
                FieldInfo source = AccessTools.Field(type, field);
                if (source != null && source.IsStatic && source.FieldType == typeof(AudioSource)) find = () => source.GetValue(null) as AudioSource;
                else Plugin.Log.LogWarning($"{mod}'s volume can't be set (renamed in an update?): the radio chatter slider leaves its voices alone.");
            }

            public void Set(float share)
            {
                AudioSource source = find?.Invoke();
                if (!source) return;
                if (source.outputAudioMixerGroup) source.outputAudioMixerGroup = null;
                float now = source.volume, want = volume.Step(now, share * level);
                if (now != want)
                {
                    source.volume = want;
                    volume.Written(source.volume);
                }
            }
        }
    }
}
