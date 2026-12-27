using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The aces' radio for a player who commands or watches, with no aircraft. NO Aces High (1.7) sends a squadron's
    /// words only to the side it hunts, because the hunted pilot is normally the player. Whoever commands the
    /// squadron's own side never heard it, and whoever has no side heard no squadron at all. They hear them now, with
    /// caption and recording. Lines meant for the hunted pilot are left out (<see cref="Overheard"/>), here and in
    /// <see cref="AcesLines"/>' draws. In a cockpit everything is as the mod has it.
    /// </summary>
    [HarmonyPatch]
    internal static class AcesOverheard
    {
        private delegate void Showing(string speaker, Color colour, string text, bool enemy, string voice, int encounter);

        private static MethodBase target;
        private static FieldInfo encounter, audience, line, lineKey, speaker, colour, text, voice, enemy, side, number, squadron;
        private static PropertyInfo playingUntil;
        private static MethodInfo hasVoices;
        private static Showing show;

        /// <summary>The player has no aircraft: in the RTS command view, or watching.</summary>
        internal static bool NoCockpit => !GameManager.GetLocalAircraft(out Aircraft own) || own == null || own.disabled;

        private static bool Prepare()
        {
            if (target != null) return true;
            Type words = LoadedTypes.Find("NOAcesHigh.RadioTransmission"); // since 1.7
            if (words == null) return false;
            try { Bind(words); }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Ace squadrons of your own side can't be heard in the command view: NO Aces High's {e.Message} can't be found (renamed in an update?).");
            }
            return target != null;
        }

        private static void Bind(Type words)
        {
            T Need<T>(T member, string name) where T : class => member ?? throw new MissingMemberException(name);
            FieldInfo Field(Type t, string name) => Need(AccessTools.Field(t, name), $"{t.Name}.{name}");
            MethodInfo Method(string of, string name) => Need(AccessTools.Method($"NOAcesHigh.{of}:{name}"), $"{of}.{name}");

            encounter = Field(words, "Enc");
            audience = Field(words, "Audience");
            line = Field(words, "Line");
            lineKey = Field(line.FieldType, "Key");
            speaker = Field(words, "Speaker");
            colour = Field(words, "Colour");
            text = Field(words, "Text");
            voice = Field(words, "Voice");
            enemy = Field(words, "Enemy");
            side = Field(encounter.FieldType, "EnemyHQ");
            squadron = Field(encounter.FieldType, "Def");
            number = Field(encounter.FieldType, "NetId");
            hasVoices = Method("VoiceLines", "Any");
            playingUntil = Need(AccessTools.Property(LoadedTypes.Find("NOAcesHigh.VoiceLines"), "PlayingUntil"), "VoiceLines.PlayingUntil");
            show = (Showing)Delegate.CreateDelegate(typeof(Showing), Method("Chatter", "ShowLocal"));
            target = Method("Chatter", "Send");
        }

        private static MethodBase TargetMethod() => target;

        /// <summary>
        /// The player hears this only here: a squadron of theirs talks to the side it hunts, or the player has no side.
        /// The controllers' words to the other side stay there.
        /// </summary>
        internal static bool Hears(object words)
        {
            if (target == null || !ModCompat.AcesHigh.Installed || !(bool)enemy.GetValue(words) || !NoCockpit) return false;
            if (!GameManager.GetLocalHQ(out FactionHQ ours) || ours == null) return true;
            return !ReferenceEquals(audience.GetValue(words), ours) && ReferenceEquals(side.GetValue(encounter.GetValue(words)), ours);
        }

        // Before AcesVoicesSpeaks and the mod: a line for the hunted pilot isn't sent, to anybody on this PC.
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(object __0) =>
            !(ModCompat.AcesHigh.Installed && (bool)enemy.GetValue(__0) && NoCockpit
                && Overheard.ToThePilot(line.GetValue(__0) is object l ? lineKey.GetValue(l) as string : null, text.GetValue(__0) as string));

        private static void Postfix(object __0, bool __runOriginal)
        {
            // the other side's aces may be talking already: they are on another channel, and the mod has one voice
            if (!__runOriginal || !Hears(__0) || (float)playingUntil.GetValue(null) > Time.unscaledTime) return;
            object of = encounter.GetValue(__0);
            string recording = (bool)hasVoices.Invoke(null, new[] { squadron.GetValue(of) }) ? voice.GetValue(__0) as string : null;
            show((string)speaker.GetValue(__0), (Color)colour.GetValue(__0), (string)text.GetValue(__0), false, recording, (int)number.GetValue(of));
        }
    }
}
