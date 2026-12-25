using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// NO Aces High's radio lines (the aces' and controllers' chatter) with NOWT's radio captions. It writes them straight
    /// into the game's message box (MessageUI), past the GameplayUI calls <see cref="GameMessageRedirect"/> takes, so
    /// they stayed in the game's grey box. This notes who is talking while it shows a line, and
    /// <see cref="AcesRadioRedirect"/> takes the line it then sends to the box. Its recorded voices, its "show subtitles"
    /// setting and its UI Plus subtitles work as before. With "Game Messages" or "Restyle NO Aces High" off, the
    /// lines stay in the game's box. With Overwatch installed, NO Aces High's "AWACS" goes by Overwatch's name.
    /// </summary>
    [HarmonyPatch]
    internal static class AcesRadio
    {
        private static MethodBase target;
        private static bool talking, enemy;
        private static string speaker, line;

        private static bool Prepare()
        {
            Type t = AccessTools.TypeByName("NOAcesHigh.Chatter");
            if (t == null) return false;
            // speaker, colour, text, enemy; 1.7 has two more after them
            Type[] known = { typeof(string), typeof(Color), typeof(string), typeof(bool) };
            target = AccessTools.GetDeclaredMethods(t).Find(m => m.Name == "ShowLocal"
                && m.GetParameters().Select(p => p.ParameterType).Take(known.Length).SequenceEqual(known));
            if (target == null) Plugin.Log.LogWarning("NO Aces High's radio lines can't be read: they stay in the game's message box.");
            return target != null;
        }

        private static MethodBase TargetMethod() => target;

        private static void Prefix(object[] __args)
        {
            speaker = __args[0] as string;
            line = __args[2] as string;
            enemy = (bool)__args[3];
            talking = true;
        }

        private static void Finalizer() => talking = false;

        /// <summary>Who NO Aces High is showing a line of right now, as it names them; null while it shows none.</summary>
        internal static string Speaking => talking ? speaker ?? "" : null;

        /// <summary>Shows the line NO Aces High is sending to the game's box right now; false if there is none to take.</summary>
        internal static bool Take()
        {
            if (!talking || !GameMessages.Replacing || !Plugin.Cfg.HudRestyleAces.Value || !NowtCore.Cfg.AcesHighIntegration.Value) return false;
            RadioCaptions.Add(ModCompat.Overwatch.Installed ? RadioText.Controller(speaker) : speaker, line, enemy);
            return true;
        }
    }

    /// <summary>The message box half of <see cref="AcesRadio"/>.</summary>
    [HarmonyPatch(typeof(MessageUI), nameof(MessageUI.GameMessage))]
    internal static class AcesRadioRedirect
    {
        private static bool Prefix() => !AcesRadio.Take();
    }
}
