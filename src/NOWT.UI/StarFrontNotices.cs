using System;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// What Star Front writes across the top of the screen while a rocket is on its way, in the game's message font.
    /// • Its countdown ("Primeva rocket on the pad, launch in 6:24") stands over the lines of <see cref="GameMessages"/>.
    /// • Its large orange launch banner stays away: the game message it sends with it says the same.
    /// Theater Command has a line of its own for it in the command view, where the game messages are off. Off with "Game
    /// Messages". If an update renames something, Star Front's own texts stay.
    /// </summary>
    [HarmonyPatch]
    internal static class StarFrontNotices
    {
        private const float Holds = 1.5f; // seconds: it writes its text anew every half second

        private static MethodBase target;
        private static FieldInfo status, banner;

        private static bool Prepare()
        {
            if (target != null) return true;
            Type type = LoadedTypes.Find("StarFront.RaceHud");
            if (type == null) return false; // not installed
            status = AccessTools.Field(type, "status");
            banner = AccessTools.Field(type, "banner");
            MethodInfo redraw = AccessTools.DeclaredMethod(type, "Redraw");
            if (redraw == null || !Text(status) || !Text(banner))
            {
                Plugin.Log.LogWarning("Star Front's rocket countdown keeps its own look (changed in an update?).");
                return false;
            }
            target = redraw;
            return true;
        }

        private static bool Text(FieldInfo f) => f != null && typeof(TextMeshProUGUI).IsAssignableFrom(f.FieldType);

        private static MethodBase TargetMethod() => target;

        private static void Postfix(object __instance)
        {
            if (!GameMessages.Replacing) return;
            var words = status.GetValue(__instance) as TextMeshProUGUI;
            if (words == null) return;
            GameMessages.Stand(words.text, Holds);
            words.enabled = false;
            if (banner.GetValue(__instance) is TextMeshProUGUI large && large != null) large.enabled = false;
        }
    }
}
