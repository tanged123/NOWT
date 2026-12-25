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
        private static string readFolder;   // the pack the captions below are for
        private static CaptionFile captions;

        /// <summary>WSO Yappinator is loaded.</summary>
        public static bool Present => AccessTools.TypeByName("WSOYappinator.AudioPlayer") != null;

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
            Type plugin = AccessTools.TypeByName("WSOYappinator.Plugin"), manager = AccessTools.TypeByName("WSOYappinator.AudioSetManager");
            instance = plugin?.GetProperty("I", AccessTools.all);
            sets = plugin?.GetField("_setManager", AccessTools.all);
            folder = manager?.GetProperty("AudioSetFolder", AccessTools.all);
            if (instance == null || sets == null || folder == null)
                Plugin.Log.LogWarning("WSO Yappinator's voice pack can't be found (renamed in an update?): its lines have no captions.");
            return true;
        }

        private static MethodBase TargetMethod() => target;

        private static void Postfix(object[] __args)
        {
            if (!(__args[0] is AudioClip clip) || !clip) return;
            until = Time.unscaledTime + clip.length;
            if (!GameMessages.Replacing) return;
            string words = Captions()?.Words(clip.name);
            if (words != null) RadioCaptions.Add("WSO", words, false, clip.length + 1f);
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
}
