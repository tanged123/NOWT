using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// WSO Yappinator (github.com/nikkorap/NO-WSO-Yappinator) playing one of its back-seater's lines: Overwatch makes way
    /// for it (see <see cref="OverwatchVolume"/>), and its words show with the other radio captions when the voice
    /// pack's folder has a <c>captions.txt</c> (<see cref="CaptionFile"/> has the format; packs don't come with one).
    /// A new line cuts off the last one, so the newest one's length is what counts.
    /// </summary>
    [HarmonyPatch]
    internal static class WsoVoice
    {
        public const string Guid = "com.nikkorap.WSOYappinator";

        private static MethodBase target;
        private static FieldInfo sets;
        private static PropertyInfo instance, folder;
        private static float until;
        private static FieldInfo sourceOf;
        private static AudioSource source;  // what the line plays on, and the volume it started with
        private static float loud;
        private static string readFolder;   // the pack the captions below are for
        private static CaptionFile captions;

        /// <summary>WSO Yappinator is loaded.</summary>
        public static bool Present => LoadedTypes.Find("WSOYappinator.AudioPlayer") != null;

        /// <summary>One of its lines is playing now.</summary>
        public static bool Talking => Time.unscaledTime < until;

        private static bool Prepare()
        {
            if (target != null) return true;
            if (!Present) return false;
            target = AccessTools.Method("WSOYappinator.AudioPlayer:TryPlay", new[] { typeof(AudioClip) });
            if (target == null)
            {
                Plugin.Log.LogWarning("WSO Yappinator's voice can't be followed (renamed in an update?): no captions, and Overwatch won't make way for it.");
                return false;
            }
            Type plugin = LoadedTypes.Find("WSOYappinator.Plugin"), manager = LoadedTypes.Find("WSOYappinator.AudioSetManager");
            sourceOf = AccessTools.Field(target.DeclaringType, "_source");
            if (sourceOf == null) Plugin.Log.LogWarning("WSO Yappinator's line can't get quieter under an ace's (renamed in an update?).");
            instance = plugin?.GetProperty("I", AccessTools.all);
            sets = plugin?.GetField("_setManager", AccessTools.all);
            folder = manager?.GetProperty("AudioSetFolder", AccessTools.all);
            if (instance == null || sets == null || folder == null)
                Plugin.Log.LogWarning("WSO Yappinator's voice pack can't be found (renamed in an update?): its lines have no captions.");
            return true;
        }

        private static MethodBase TargetMethod() => target;

        private static void Postfix(object __instance, object[] __args)
        {
            if (!(__args[0] is AudioClip clip) || !clip) return;
            until = Time.unscaledTime + clip.length;
            source = sourceOf?.GetValue(__instance) as AudioSource;
            if (source)
            {
                loud = source.volume * RadioLevels.Wso;
                source.volume = loud * RadioVolume.Share;
            }
            WsoReload.LineStarted(clip);
            if (!GameMessages.Replacing) return;
            string words = Captions()?.Words(clip.name);
            if (words != null) RadioCaptions.Add("WSO", words, false, clip.length + 1f);
        }

        /// <summary>Every frame: the line drops under an ace or a story that starts over it, and comes back after.</summary>
        internal static void LateUpdate()
        {
            WsoReload.LateUpdate(source);
            if (!Talking || !source) return;
            float want = loud * RadioVolume.Share * (LeadVoice.Talking ? RadioText.UnderAces : 1f);
            if (source.volume != want) source.volume = Mathf.MoveTowards(source.volume, want, loud * 6f * Time.unscaledDeltaTime);
        }

        /// <summary>Cut the line off that is playing, if any.</summary>
        internal static void Stop()
        {
            if (Talking && source) source.Stop();
            until = 0f;
            WsoReload.LineStopped();
        }

        /// <summary>The captions of the voice pack in use, read when the pack changes; null without any.</summary>
        private static CaptionFile Captions()
        {
            if (folder == null || instance == null || sets == null) return null;
            try
            {
                object plugin = instance.GetValue(null), manager = plugin != null ? sets.GetValue(plugin) : null;
                string pack = manager != null ? folder.GetValue(manager) as string : null;
                if (pack == readFolder) return captions;
                readFolder = pack;
                captions = null;
                string path = pack != null ? Path.Combine(pack, CaptionFile.FileName) : null;
                if (path == null || !File.Exists(path)) return null;
                captions = CaptionFile.Parse(File.ReadAllLines(path));
                Plugin.Log.LogInfo($"Captions for the WSO: {captions.Count} lines.");
            }
            catch (Exception e)
            {
                captions = null;
                Plugin.Log.LogWarning($"The WSO's captions can't be read: {e.Message}");
            }
            return captions;
        }
    }

    /// <summary>
    /// The WSO starts no line while an ace or a mission's story has the radio (<see cref="LeadVoice"/>). To WSO Yappinator
    /// it is a line that didn't come up: whatever still calls for one tries again.
    /// </summary>
    [HarmonyPatch]
    internal static class WsoWaits
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            if (target != null) return true;
            Type director = AccessTools.TypeByName("WSOYappinator.VoicelineDirector");
            if (director == null || !LeadVoice.Present) return false;
            MethodInfo play = AccessTools.Method(director, "TryPlay");
            if (play != null && play.ReturnType == typeof(bool)) target = play;
            else Plugin.Log.LogWarning("The WSO can't wait for the aces and the missions' stories (renamed in an update?).");
            return target != null;
        }

        private static MethodBase TargetMethod() => target;

        private static bool Prefix(ref bool __result)
        {
            if (!LeadVoice.Talking) return true;
            __result = false;
            return false;
        }
    }
}
