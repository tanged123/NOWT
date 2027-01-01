using System;
using System.Reflection;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// Radio Director, the modpack's plugin that speaks the missions' stories (github.com/tanged123/maximum-yield,
    /// src/radio-director). Its lines show with the other radio captions, and wait while an ace
    /// (<see cref="AceVoice"/>), the WSO or Overwatch talks.
    /// </summary>
    internal static class StoryVoice
    {
        public const string Guid = "tanged123.radiodirector";

        private static Func<bool> talking;
        private static Func<string, bool> ownVoice; // null in versions before 1.3.0

        /// <summary>One of its lines is being spoken.</summary>
        public static bool Talking => talking != null && talking();

        /// <summary>
        /// Whether the pilot with this callsign ("Viper 2-1") speaks on Overwatch's radio with one of Radio Director's
        /// recorded characters.
        /// </summary>
        public static bool HasOwnVoice(string callsign) => ownVoice != null && callsign != null && ownVoice(callsign);

        /// <summary>Once, at startup.</summary>
        internal static void Connect()
        {
            Type radio = LoadedTypes.Find("RadioDirector.Radio");
            if (radio == null) return;
            MapReports.Connect(radio);
            MethodInfo own = AccessTools.Method(radio, "HasOwnVoice", new[] { typeof(string) });
            if (own?.ReturnType == typeof(bool)) ownVoice = (Func<string, bool>)Delegate.CreateDelegate(typeof(Func<string, bool>), own);
            MethodInfo talks = AccessTools.PropertyGetter(radio, "Talking");
            FieldInfo caption = AccessTools.Field(radio, "Caption"), blocked = AccessTools.Field(radio, "Blocked");
            if (talks?.ReturnType != typeof(bool) || caption?.FieldType != typeof(Action<string, string, bool, float>)
                || blocked?.FieldType != typeof(Func<bool>))
            {
                Plugin.Log.LogWarning("Radio Director is a different version: its lines have no captions of ours, and other voices talk over them.");
                return;
            }
            talking = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), talks);
            caption.SetValue(null, (Action<string, string, bool, float>)Caption);
            blocked.SetValue(null, (Func<bool>)(() => AceVoice.Talking || WsoVoice.Talking || WsoWaits.Waiting || OverwatchWaits.Talking));
        }

        private static void Caption(string speaker, string words, bool enemy, float seconds)
        {
            if (GameMessages.Replacing) RadioCaptions.Add(speaker, words, enemy, seconds + 1f);
            else SceneSingleton<GameplayUI>.i.GameMessage(speaker + ": " + words);
        }
    }

    /// <summary>
    /// Whether a voice that comes first has the radio: an ace or their AWACS, or a mission's story. Overwatch's calls and
    /// the WSO wait for it, and drop under it when it starts over them.
    /// </summary>
    internal static class LeadVoice
    {
        /// <summary>One of the mods with such voices is there.</summary>
        public static bool Present => LoadedTypes.Find("NOAcesHigh.VoiceLines") != null || LoadedTypes.Find("RadioDirector.Radio") != null;

        public static bool Talking => AceVoice.Talking || StoryVoice.Talking;
    }
}
