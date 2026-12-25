using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// Keeps Overwatch from calling you "Falcon 1-1": the callsign is cut from its recordings as they are read (on its
    /// voice thread, nothing on disk changes) and from their captions. <see cref="CallsignCut"/> decides what goes.
    /// Overwatch marks where the callsign is in each recording to put a co-op player's own in its place; this uses the same marks.
    /// Each patch is found on its own, so a renamed member only brings the callsign back where it was.
    /// On with "Radio Says Your Callsign" off.
    /// </summary>
    internal static class OverwatchCallsign
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // Longer than any pause in Overwatch's own clips, so CallsignCut.Silence finds it again.
        private const int SilentCallsign = CallsignCut.Rate / 5;

        private static PropertyInfo assigned;
        private static MethodInfo slotFor;

        private static bool Cutting => !Plugin.Cfg.RadioSaysCallsign.Value && ModCompat.Overwatch.Installed;

        /// <summary>Your number in Falcon flight: 1 unless a co-op host gave you another.</summary>
        private static int Slot
        {
            get
            {
                object name = assigned.GetValue(null);
                return name == null ? 1 : Math.Max(1, (int)slotFor.Invoke(null, new[] { name }));
            }
        }

        private static bool FindSlot()
        {
            Type identity = AccessTools.TypeByName("Overwatch.Comms.PlayerRadioIdentity");
            Type roster = AccessTools.TypeByName("Overwatch.Comms.PlayerCallsignRoster");
            assigned = identity?.GetProperty("Assigned", Members);
            slotFor = roster?.GetMethod("SlotFor", Members, null, new[] { typeof(string) }, null);
            return assigned != null && slotFor != null;
        }

        private static bool Missing(string where)
        {
            Plugin.Log.LogWarning($"Overwatch's {where} can't be read (renamed in an update?): your callsign stays in them.");
            return false;
        }

        private static void Failed(string where, Exception e) =>
            Plugin.Log.LogWarning($"Your callsign stays in Overwatch's {where} for this session: {(e.InnerException ?? e).Message}");

        /// <summary>The recorded lines: whole clips, clips joined from parts (the callsign is in the first), and the tower's.</summary>
        internal static class Recordings
        {
            private const string Where = "recordings";
            private static MethodInfo read, apply, header, resolve;
            private static FieldInfo addresses, spans, spanStart, spanEnd, samples, lineSlot, lineSpans, lineHash, lineText, recipe, recipeHashes, inverno;
            private static bool searched, found;
            private static volatile bool broken;

            private static bool Find()
            {
                if (searched) return found;
                Type library = AccessTools.TypeByName("Overwatch.Speech.RecordedRadioLibrary");
                if (library == null) return false; // not installed
                searched = true;
                Type book = AccessTools.TypeByName("Overwatch.Speech.PlayerAddressBook");
                Type line = AccessTools.TypeByName("Overwatch.Speech.RecordedRadioLine");
                Type clip = AccessTools.TypeByName("Overwatch.Speech.ClipData");
                Type span = book?.GetNestedType("Span", Members);
                Type parts = AccessTools.TypeByName("Overwatch.Speech.ModularRadioRecipe");
                read = library.GetMethod("TryRead", Members);
                resolve = library.GetMethod("TryResolve", Members);
                addresses = library.GetField("_addresses", Members);
                apply = book?.GetMethod("Apply", Members);
                header = book?.GetMethod("HeaderSamples", Members);
                spans = book?.GetField("_spans", Members);
                spanStart = span?.GetField("Start", Members);
                spanEnd = span?.GetField("End", Members);
                samples = clip?.GetField("Samples", Members);
                lineSlot = line?.GetField("PlayerSlot", Members);
                lineSpans = line?.GetField("AddressSpans", Members);
                lineHash = line?.GetField("Sha256", Members);
                lineText = line?.GetField("Text", Members);
                recipe = line?.GetField("Recipe", Members);
                inverno = line?.GetField("Inverno", Members);
                recipeHashes = parts?.GetField("Hashes", Members);
                found = FindSlot() && read != null && resolve != null && addresses != null && apply != null && header != null && spans != null
                        && spanStart != null && spanEnd != null && samples != null && lineSlot != null && lineSpans != null
                        && lineHash != null && lineText != null && recipe != null && inverno != null && recipeHashes != null;
                return found || Missing(Where);
            }

            private static bool Yours(object line) => Math.Max(1, (int)lineSlot.GetValue(line)) == Slot;

            private static CallsignCut.Span[] Callsigns(object library, object line)
            {
                object parts = recipe.GetValue(line);
                string hash = parts != null ? ((string[])recipeHashes.GetValue(parts))[0] : lineHash.GetValue(line) as string;
                var listed = lineSpans.GetValue(line) as IList;
                if (listed == null && hash != null) listed = ((IDictionary)spans.GetValue(addresses.GetValue(library)))[hash] as IList;
                if (listed == null) return CallsignCut.Unlisted(hash);
                var found = new CallsignCut.Span[listed.Count];
                for (int i = 0; i < found.Length; i++)
                    found[i] = new CallsignCut.Span((int)spanStart.GetValue(listed[i]), (int)spanEnd.GetValue(listed[i]));
                return found;
            }

            [HarmonyPatch]
            internal static class Read
            {
                private static bool Prepare() => Find();
                private static MethodBase TargetMethod() => read;

                private static void Postfix(object __instance, bool __result, string __0, string __1, object __2)
                {
                    if (!__result || broken || !Cutting) return;
                    try
                    {
                        var ask = new object[] { __0, __1, null };
                        if (!(bool)resolve.Invoke(__instance, ask) || !Yours(ask[2])) return;
                        object line = ask[2], clip = __2;
                        var pcm = (float[])samples.GetValue(clip);
                        CallsignCut.Span[] callsigns = inverno.GetValue(line) != null
                            ? new[] { CallsignCut.Silence(pcm) } : Callsigns(__instance, line);
                        if (callsigns == null) return;
                        samples.SetValue(clip, CallsignCut.Cut(pcm, CallsignCut.Cuts(lineText.GetValue(line) as string, pcm, callsigns)));
                    }
                    catch (Exception e) { broken = true; Failed(Where, e); }
                }
            }

            /// <summary>Your own co-op callsign isn't put in, so the marks still fit when <see cref="Read"/> cuts.</summary>
            [HarmonyPatch]
            internal static class Apply
            {
                private static bool Prepare() => Find();
                private static MethodBase TargetMethod() => apply;

                private static bool Prefix(object __0, object __1, ref object __result)
                {
                    if (broken || !Cutting || !Yours(__0)) return true;
                    __result = __1;
                    return false;
                }
            }

            /// <summary>The tower's lines are joined around a callsign clip: yours is silent, and <see cref="Read"/> closes the gap.</summary>
            [HarmonyPatch]
            internal static class Header
            {
                private static bool Prepare() => Find();
                private static MethodBase TargetMethod() => header;

                private static bool Prefix(int __1, ref float[] __result)
                {
                    if (broken || !Cutting || __1 != Slot) return true;
                    __result = new float[SilentCallsign];
                    return false;
                }
            }
        }

        /// <summary>The controller's briefings, joined from parts of which the first is "Falcon one-one, Overwatch."</summary>
        [HarmonyPatch]
        internal static class Briefings
        {
            private const string Where = "briefings";
            private static MethodInfo read;
            private static FieldInfo key, hash, samples, rate, color;
            private static volatile bool broken;

            private static bool Prepare()
            {
                if (read != null) return true;
                Type library = AccessTools.TypeByName("Overwatch.Speech.CasComponentLibrary");
                if (library == null) return false; // not installed
                MethodInfo target = library.GetMethod("Read", Members);
                Type part = target?.GetParameters()[0].ParameterType, clip = target?.ReturnType;
                key = part?.GetField("Key", Members);
                hash = part?.GetField("Hash", Members);
                samples = clip?.GetField("Samples", Members);
                rate = clip?.GetField("SampleRate", Members);
                color = clip?.GetField("NativeRadioColor", Members);
                if (!FindSlot() || key == null || hash == null || samples == null || rate == null || color == null) return Missing(Where);
                read = target;
                return true;
            }

            private static MethodBase TargetMethod() => read;

            private static void Postfix(object __0, ref object __result)
            {
                if (broken || !Cutting || __result == null) return;
                try
                {
                    if (key.GetValue(__0) as string != "header/falcon-1-" + Slot) return;
                    CallsignCut.Span[] callsign = CallsignCut.Unlisted(hash.GetValue(__0) as string);
                    if (callsign == null) return;
                    // a copy: Overwatch keeps the original for the next briefing
                    object clip = Activator.CreateInstance(__result.GetType(), true);
                    rate.SetValue(clip, rate.GetValue(__result));
                    color.SetValue(clip, color.GetValue(__result));
                    samples.SetValue(clip, CallsignCut.Cut((float[])samples.GetValue(__result), callsign));
                    __result = clip;
                }
                catch (Exception e) { broken = true; Failed(Where, e); }
            }
        }

        [HarmonyPatch]
        internal static class Captions
        {
            private const string Where = "captions";
            private static MethodInfo begin;
            private static bool broken;

            private static bool Prepare()
            {
                if (begin != null) return true;
                Type model = AccessTools.TypeByName("Overwatch.Audio.RadioCaptionModel");
                if (model == null) return false; // not installed
                MethodInfo target = model.GetMethod("Begin", Members);
                ParameterInfo[] wanted = target?.GetParameters();
                if (!FindSlot() || wanted == null || wanted.Length < 3 || wanted[2].ParameterType != typeof(string)) return Missing(Where);
                begin = target;
                return true;
            }

            private static MethodBase TargetMethod() => begin;

            private static void Prefix(ref string __2)
            {
                if (broken || !Cutting) return;
                try { __2 = CallsignCut.Caption(__2, Slot); }
                catch (Exception e) { broken = true; Failed(Where, e); }
            }
        }
    }
}
