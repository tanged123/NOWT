using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Overwatch's radio captions at the side of NOWT's HUD, instead of its own boxes over the bottom panels. Overwatch
    /// still decides what is captioned, for how long and page by page with the voice; each frame this asks it for that
    /// frame's captions the way its own canvas does, hides the canvas, and <see cref="RadioCaptions"/> draws them
    /// first: what you have to say into the microphone (only with "Radio Speaking Prompts" on), then who is talking.
    /// Whenever NOWT's messages aren't on screen (in a headset, "Restyle Overwatch"
    /// or "Game Messages" off) Overwatch draws them itself as before; under a NOWT menu
    /// nobody does (<see cref="MenuCover"/>). Without Overwatch nothing is patched.
    /// </summary>
    [HarmonyPatch]
    internal static class OverwatchCaptions
    {
        /// <summary>One line to show: an instruction to answer, or somebody talking.</summary>
        internal struct Line
        {
            public string Speaker, Text;
            public float Alpha;
        }

        private const float Stale = 0.25f;               // Overwatch stopped ticking: drop what it said last
        private const float Width = RadioCaptions.WordsW, Font = RadioCaptions.Size; // what Overwatch cuts its pages to
        private const int MaxPrompts = 2, MaxCards = 2;

        private static readonly List<Line> lines = new List<Line>();
        private static float readAt = -1f;
        private static bool looked, ok, broken;
        private static MethodBase tick;
        private static MethodInfo frame, hide;
        private static FieldInfo canvas, cards, prompts;
        private static FieldInfo cNet, cSpeaker, cText, cMonitored, cAlpha, pText, pLabel;
        private static PropertyInfo headset;

        /// <summary>Finds what the captions are read from; false (nothing patched) if a part is missing.</summary>
        internal static bool Look()
        {
            if (looked) return ok;
            looked = true;
            Type overlay = LoadedTypes.Find("Overwatch.Audio.SubtitleOverlay");
            if (overlay == null) return false; // not installed
            Type view = LoadedTypes.Find("Overwatch.Audio.RadioCaptionCanvas");
            Type data = LoadedTypes.Find("Overwatch.Audio.RadioCaptionFrame");
            Type card = LoadedTypes.Find("Overwatch.Audio.RadioCaptionCard");
            Type prompt = LoadedTypes.Find("Overwatch.Audio.RadioCaptionPrompt");
            Type surface = LoadedTypes.Find("Overwatch.Game.HeadsetRadioSurface");
            if (view != null && data != null && card != null && prompt != null && surface != null)
            {
                tick = AccessTools.Method(overlay, "Tick", new[] { typeof(float) });
                frame = AccessTools.Method(overlay, "Frame", new[] { typeof(float), typeof(float), typeof(float), typeof(int) });
                canvas = AccessTools.Field(overlay, "_canvas");
                hide = AccessTools.Method(view, "Hide");
                cards = AccessTools.Field(data, "Cards");
                prompts = AccessTools.Field(data, "Prompts");
                cNet = AccessTools.Field(card, "Net");
                cSpeaker = AccessTools.Field(card, "Speaker");
                cText = AccessTools.Field(card, "Text");
                cMonitored = AccessTools.Field(card, "Monitored");
                cAlpha = AccessTools.Field(card, "Alpha");
                pText = AccessTools.Field(prompt, "Text");
                pLabel = AccessTools.Field(prompt, "Label");
                headset = AccessTools.Property(surface, "Active");
                ok = tick != null && frame != null && canvas != null && hide != null && cards != null && prompts != null
                     && cNet != null && cSpeaker != null && cText != null && cMonitored != null && cAlpha != null
                     && pText != null && pLabel != null && headset != null;
            }
            if (!ok) Plugin.Log.LogWarning("Overwatch's captions can't be read (renamed in an update?): they keep their own look.");
            return ok;
        }

        /// <summary>True while NOWT's radio captions are on screen to show the captions.</summary>
        private static bool Replacing =>
            ok && !broken && Plugin.Cfg.HudRestyleOverwatch.Value && ModCompat.Overwatch.Installed
            && GameMessages.Replacing && Feeds.Visible && !(bool)headset.GetValue(null);

        /// <summary>The captions for this frame, instructions first; empty when nobody is talking or Overwatch draws them itself.</summary>
        internal static List<Line> Current
        {
            get
            {
                if (lines.Count > 0 && Time.unscaledTime - readAt > Stale) lines.Clear();
                return lines;
            }
        }

        private static bool Prepare() => Look();

        private static MethodBase TargetMethod() => tick;

        /// <summary>Overwatch's own caption drawing, once a frame: skipped when the lines are taken.</summary>
        private static bool Prefix(object __instance, float __0)
        {
            lines.Clear();
            try
            {
                if (MenuCover.Active) // nothing over a NOWT menu, whoever draws the captions in flight
                {
                    hide.Invoke(canvas.GetValue(__instance), null);
                    return false;
                }
                if (!Replacing || !ModCompat.Overwatch.Option("General", "SubtitlesEnabled", true)) return true;
                Read(frame.Invoke(__instance, new object[] { __0, Width, Font, MaxCards }));
                hide.Invoke(canvas.GetValue(__instance), null);
                readAt = Time.unscaledTime;
                return false;
            }
            catch (Exception e)
            {
                broken = true;
                lines.Clear();
                Plugin.Log.LogWarning($"Overwatch's captions go back to its own look for this session: {(e.InnerException ?? e).Message}");
                return true;
            }
        }

        private static void Read(object data)
        {
            foreach (object p in (IEnumerable)prompts.GetValue(data))
            {
                if (lines.Count == MaxPrompts || !Plugin.Cfg.RadioSpeakPrompts.Value) break;
                lines.Add(new Line { Speaker = pLabel.GetValue(p) as string, Text = pText.GetValue(p) as string, Alpha = 1f });
            }
            foreach (object c in (IEnumerable)cards.GetValue(data))
                lines.Add(new Line
                {
                    Speaker = RadioText.Speaker(cSpeaker.GetValue(c) as string, RadioText.Net(Convert.ToInt32(cNet.GetValue(c))), (bool)cMonitored.GetValue(c)),
                    Text = cText.GetValue(c) as string,
                    Alpha = (float)cAlpha.GetValue(c)
                });
        }

        /// <summary>
        /// Overwatch's plain text fallback, which it draws in OnGUI whenever its canvas is hidden: skipped while the
        /// lines are ours.
        /// </summary>
        [HarmonyPatch]
        internal static class Fallback
        {
            private static MethodBase target;

            private static bool Prepare()
            {
                if (!Look()) return false;
                target = AccessTools.Method(tick.DeclaringType, "Draw", new[] { typeof(float) });
                return target != null;
            }

            private static MethodBase TargetMethod() => target;

            private static bool Prefix() => Time.unscaledTime - readAt > Stale || !Replacing;
        }
    }
}
