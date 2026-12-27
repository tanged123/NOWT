using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Whether one of NO Aces High's recorded lines plays, an ace's or its AWACS's, or a squadron's intro has the camera.
    /// Those come first on the radio: Overwatch's calls wait (<see cref="OverwatchWaits"/>), the WSO keeps quiet
    /// (<see cref="WsoWaits"/>), a mission's story waits too (<see cref="StoryVoice"/>), and a line either was in the middle of drops under theirs.
    /// </summary>
    internal static class AceVoice
    {
        private static bool looked;
        private static Func<float> until;

        public static bool Talking
        {
            get
            {
                if (!looked) Look();
                return ModCompat.AcesHigh.Installed && ((until != null && Time.unscaledTime < until()) || ModCompat.AcesHigh.IntroCinematic);
            }
        }

        private static void Look()
        {
            looked = true;
            Type voices = LoadedTypes.Find("NOAcesHigh.VoiceLines");
            if (voices == null) return;
            MethodInfo end = AccessTools.PropertyGetter(voices, "PlayingUntil");
            if (end != null && end.ReturnType == typeof(float)) until = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), end);
            else Plugin.Log.LogWarning("Other voices won't make way for NO Aces High's (renamed in an update?).");
        }
    }
}
