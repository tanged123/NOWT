using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Recorded voices for NO Aces High's pilots and controllers, from a pack in <c>BepInEx\plugins\AcesVoices</c>
    /// (<c>voices.txt</c> and its sound files; <see cref="VoicePack"/> has the format). The mod can play recordings
    /// only for a hand-made squadron that lists them in its own file, and then picks any recording of the line,
    /// whoever is talking. This adds the pack's recordings to the ones it has ready, for generated squadrons too, and
    /// picks the one in the speaker's voice. The mod still loads and plays them, so its voice volume and "voice lines"
    /// setting apply, and its radio filter unless the pack's recordings have an effect of their own. Without a pack nothing
    /// is patched.
    /// </summary>
    internal static class AcesVoices
    {
        private static bool looked;
        private static VoicePack pack;
        private static string folder;

        private static IList entries;
        private static Type entryType, trackType;
        private static FieldInfo entryKey, entryTrack, entryClip, trackPath;
        private static FieldInfo current;             // up to 1.6: the one squadron the mod has recordings ready for
        private static FieldInfo entryEncounter, ended; // since 1.7: it keeps several squadrons' recordings, each with its own
        private static MethodInfo load;
        private static Func<MonoBehaviour> host;
        private static Func<bool> wanted;
        private static FieldInfo members, squadronName, callsign, pilotName, lead;

        // the mod's entries made for the pack's lines, and the squadrons in the air, both since it last got ready
        private static readonly Dictionary<VoicePack.Line, object> ready = new Dictionary<VoicePack.Line, object>();
        private static readonly List<object> encounters = new List<object>();
        private static readonly RecentPicks<object> picks = new RecentPicks<object>();

        // not a squadron: the entries of the controllers' lines belong to it for a whole mission
        private static object controllers;

        /// <summary>There is a pack, and the mod's side of it is as expected. Looks once.</summary>
        internal static bool Available
        {
            get
            {
                if (looked) return pack != null;
                looked = true;
                Type voices = LoadedTypes.Find("NOAcesHigh.VoiceLines");
                string dir = Path.Combine(Paths.PluginPath, "AcesVoices"), index = Path.Combine(dir, "voices.txt");
                if (voices == null || !File.Exists(index)) return false;
                try
                {
                    Bind(voices);
                    VoicePack read = VoicePack.Parse(File.ReadAllLines(index));
                    folder = dir;
                    pack = read;
                    Plugin.Log.LogInfo($"Voices for NO Aces High: {read.Lines.Count} recordings.");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"The voices for NO Aces High can't be used ({e.Message}): its pilots stay text only.");
                }
                return pack != null;
            }
        }

        private static void Bind(Type voices)
        {
            T Need<T>(T member, string name) where T : class => member ?? throw new MissingMemberException(name);
            FieldInfo Field(Type t, string name) => Need(AccessTools.Field(t, name), $"{t.Name}.{name}");
            Type Named(string name) => Need(LoadedTypes.Find("NOAcesHigh." + name), name);

            entries = (IList)Need(Field(voices, "Entries").GetValue(null), "Entries");
            entryType = Need(AccessTools.Inner(voices, "Entry"), "Entry");
            entryEncounter = AccessTools.Field(entryType, "Enc");
            entryKey = Field(entryType, entryEncounter != null ? "Ref" : "Key");
            entryTrack = Field(entryType, "Track");
            entryClip = Field(entryType, "Clip");
            trackType = entryTrack.FieldType;
            trackPath = Field(trackType, "Path");
            load = Need(AccessTools.Method(voices, "Load"), "Load");

            Type encounter = Named("ActiveEncounter"), member = Named("AceMember"), plugin = Named("Plugin");
            if (entryEncounter == null) current = Field(voices, "_enc");
            else ended = Field(encounter, "Ended");
            members = Field(encounter, "Members");
            squadronName = Field(encounter, "SquadronName");
            callsign = Field(member, "Callsign");
            pilotName = Field(member, "PilotName");
            lead = Field(member, "Lead");
            if (entryEncounter != null)
            {
                controllers = FormatterServices.GetUninitializedObject(encounter);
                squadronName.SetValue(controllers, "Central Command"); // for the mod's "ready for ..." log line
            }
            var enabled = (BepInEx.Configuration.ConfigEntry<bool>)Need(plugin.GetField("VoiceEnabled", AccessTools.all)?.GetValue(null)
                ?? plugin.GetProperty("VoiceEnabled", AccessTools.all)?.GetValue(null), "VoiceEnabled");
            wanted = () => enabled.Value;
            FieldInfo instance = plugin.GetField("Instance", AccessTools.all);
            MethodInfo getter = plugin.GetProperty("Instance", AccessTools.all)?.GetGetMethod(true);
            if (instance == null && getter == null) throw new MissingMemberException("Plugin.Instance");
            host = () => (MonoBehaviour)(getter != null ? getter.Invoke(null, null) : instance.GetValue(null));
        }

        /// <summary>
        /// A mission starts and the mod dropped all its recordings: have the controllers' loaded now. The controller
        /// announces a squadron the moment it launches, and with the squadron's own recordings, which take over ten
        /// seconds the first time, that line's would always come too late.
        /// </summary>
        internal static void Reset()
        {
            ready.Clear();
            encounters.Clear();
            if (controllers == null || !wanted() || !ModCompat.AcesHigh.Installed) return;
            MonoBehaviour plugin = host();
            if (!plugin || !plugin.isActiveAndEnabled) return; // the game is closing
            Add(pack.Lines.Where(l => l.Speaker == VoicePack.Controller), controllers);
            plugin.StartCoroutine((IEnumerator)load.Invoke(null, new[] { controllers }));
        }

        /// <summary>
        /// The mod got its recordings ready for a new squadron. Up to 1.6 it drops the last one's for that; since 1.7
        /// only those of squadrons that are gone, and of this one if it was ready before.
        /// </summary>
        internal static void Start(object encounter)
        {
            if (entryEncounter == null)
            {
                ready.Clear();
                encounters.Clear();
            }
            else Forget(encounter);
            Join(encounter);
        }

        /// <summary>
        /// Lets go of squadrons that are gone, and of this one if given. Their entries leave the mod's list as well: it
        /// only clears that when a squadron comes for the player's own aircraft.
        /// </summary>
        private static void Forget(object encounter = null)
        {
            bool Dropped(object e) => ReferenceEquals(e, encounter) || (bool)ended.GetValue(e);
            encounters.RemoveAll(Dropped);
            foreach (KeyValuePair<VoicePack.Line, object> r in ready.Where(r => Dropped(entryEncounter.GetValue(r.Value))).ToList())
            {
                ready.Remove(r.Key);
                entries.Remove(r.Value);
            }
        }

        /// <summary>
        /// A squadron says something to the player's side, or the player overhears it (<see cref="AcesOverheard"/>). The mod gets recordings ready only for one that comes for the
        /// player's own aircraft, but others talk too: those sent after another aircraft of the side, as in an RTS match
        /// with nobody in a cockpit. This has theirs loaded with their first words, usually the controller's
        /// announcement, whose recordings are there since the mission started.
        /// </summary>
        internal static void Speaks(object encounter, object audience, bool overheard)
        {
            if (entryEncounter == null || encounter == null || encounters.Contains(encounter) || (bool)ended.GetValue(encounter)) return;
            if (!overheard && (!GameManager.GetLocalHQ(out FactionHQ ours) || !ReferenceEquals(audience, ours))) return;
            Forget();
            Join(encounter);
        }

        /// <summary>A squadron is in the air: have the recordings it can use loaded.</summary>
        internal static void Join(object encounter)
        {
            object now = entryEncounter == null ? current.GetValue(null) : encounter;
            if (encounter == null || now == null || encounters.Contains(encounter) || !wanted() || !ModCompat.AcesHigh.Installed) return;
            encounters.Add(encounter);
            string squadron = squadronName.GetValue(encounter) as string;
            IEnumerable<string> pilots = ((IEnumerable)members.GetValue(encounter)).Cast<object>().Select(p => pilotName.GetValue(p) as string);
            if (Add(pack.Needed(squadron, pilots), encounter)) host().StartCoroutine((IEnumerator)load.Invoke(null, new[] { now }));
        }

        /// <summary>Gives the mod entries to load for the lines that have none yet, in this order; false if all have.</summary>
        private static bool Add(IEnumerable<VoicePack.Line> lines, object encounter)
        {
            int before = ready.Count;
            foreach (VoicePack.Line line in lines)
            {
                if (ready.ContainsKey(line)) continue;
                object track = Activator.CreateInstance(trackType), entry = Activator.CreateInstance(entryType);
                trackPath.SetValue(track, Path.Combine(folder, line.File));
                entryTrack.SetValue(entry, track);
                entryEncounter?.SetValue(entry, encounter);
                entryKey.SetValue(entry, "NOWT"); // no line of the mod's has this key, so it never picks one by itself
                entries.Add(entry);
                ready[line] = entry;
            }
            return ready.Count > before;
        }

        /// <summary>
        /// The loaded recording for a line, or null. With nobody named (the mod asks whether a waiting line has a
        /// recording at all, before it is spoken) any voice's will do.
        /// </summary>
        internal static object Pick(string speaker, string line)
        {
            if (ready.Count == 0 || string.IsNullOrWhiteSpace(line)) return null;
            List<VoicePack.Line> fits;
            if (speaker == null) fits = ready.Keys.Where(l => l.Says(line.Trim())).ToList();
            else
            {
                Find(speaker, out string squadron, out string voice);
                fits = pack.For(squadron, speaker, voice, line);
            }
            fits.RemoveAll(l => !ready.TryGetValue(l, out object e) || !(entryClip.GetValue(e) as AudioClip));
            if (fits.Count == 0) return null;
            // since 1.7 the mod asks twice, for how long a line lasts and then to play it: the same recording both times
            return picks.Get(speaker + "\n" + line, Time.unscaledTime, () => ready[fits[UnityEngine.Random.Range(0, fits.Count)]],
                e => fits.Any(l => ReferenceEquals(ready[l], e)));
        }

        /// <summary>The squadron speaks with recordings of its own, not the pool's voices.</summary>
        internal static bool HasOwn(object encounter) => pack != null && pack.Has(squadronName.GetValue(encounter) as string ?? VoicePack.Shared);

        /// <summary>One of the pack's recordings, and it already sounds like a radio.</summary>
        internal static bool Finished(AudioClip clip) =>
            pack != null && pack.HasRadioEffect && clip && ready.Values.Any(e => ReferenceEquals(entryClip.GetValue(e), clip));

        /// <summary>A speaker's squadron and pool voice. A line signed with the squadron's name is its leader's.</summary>
        private static void Find(string speaker, out string squadron, out string voice)
        {
            squadron = voice = null;
            foreach (object encounter in encounters)
            {
                List<object> pilots = ((IEnumerable)members.GetValue(encounter)).Cast<object>().ToList();
                int leader = Math.Max(0, pilots.FindIndex(p => (bool)lead.GetValue(p)));
                string name = squadronName.GetValue(encounter) as string;
                int who = pilots.FindIndex(p => callsign.GetValue(p) as string == speaker);
                if (who < 0 && name == speaker) who = leader;
                if (who < 0 || pilots.Count == 0) continue;
                squadron = name;
                voice = pack.Cast(pilots.Select(p => pilotName.GetValue(p) as string).ToList(), leader)[who];
                return;
            }
        }
    }

    /// <summary>A mission starts: <see cref="AcesVoices"/> has the controllers' recordings loaded before any squadron comes.</summary>
    [HarmonyPatch]
    internal static class AcesVoicesReset
    {
        private static MethodBase target;

        private static bool Prepare() =>
            AcesVoices.Available && (target ??= AccessTools.Method("NOAcesHigh.VoiceLines:Reset")) != null;

        private static MethodBase TargetMethod() => target;

        private static void Postfix() => AcesVoices.Reset();
    }

    /// <summary>A new squadron comes for the player: <see cref="AcesVoices"/> adds its recordings.</summary>
    [HarmonyPatch]
    internal static class AcesVoicesPrepare
    {
        private static MethodBase target;

        private static bool Prepare() =>
            AcesVoices.Available && (target ??= AccessTools.Method("NOAcesHigh.VoiceLines:Prepare")) != null;

        private static MethodBase TargetMethod() => target;

        private static void Postfix(object[] __args) => AcesVoices.Start(__args[0]);
    }

    /// <summary>Friendly aces come to help: <see cref="AcesVoices"/> adds theirs.</summary>
    [HarmonyPatch]
    internal static class AcesVoicesSupport
    {
        private static MethodBase target;

        private static bool Prepare() =>
            AcesVoices.Available && (target ??= AccessTools.Method("NOAcesHigh.Encounters:AnnounceSupport")) != null;

        private static MethodBase TargetMethod() => target;

        private static void Postfix(object[] __args) => AcesVoices.Join(__args[0]);
    }

    /// <summary>A line goes out on the radio: <see cref="AcesVoices"/> makes sure of the squadron's recordings.</summary>
    [HarmonyPatch]
    internal static class AcesVoicesSpeaks
    {
        private static MethodBase target;
        private static FieldInfo encounter, audience;

        private static bool Prepare()
        {
            if (target != null) return true;
            Type line = LoadedTypes.Find("NOAcesHigh.RadioTransmission"); // since 1.7
            if (line == null || !AcesVoices.Available) return false;
            encounter = AccessTools.Field(line, "Enc");
            audience = AccessTools.Field(line, "Audience");
            MethodBase send = AccessTools.Method("NOAcesHigh.Chatter:Send");
            if (send != null && encounter != null && audience != null) target = send;
            else Plugin.Log.LogWarning("NO Aces High's squadrons are heard only when they come for your own aircraft (renamed in an update?).");
            return target != null;
        }

        private static MethodBase TargetMethod() => target;

        private static void Prefix(object[] __args) => AcesVoices.Speaks(encounter.GetValue(__args[0]), audience.GetValue(__args[0]), AcesOverheard.Hears(__args[0]));
    }

    /// <summary>
    /// The mod plays a recording through its radio filter (high pass, low pass and distortion on the source). On top of a
    /// recording that has a radio effect already that is only noise, so it is off for those.
    /// </summary>
    [HarmonyPatch]
    internal static class AcesVoicesFilter
    {
        private static MethodBase target;
        private static FieldInfo source;

        private static bool Prepare()
        {
            if (target != null) return true;
            if (!AcesVoices.Available) return false;
            Type voices = LoadedTypes.Find("NOAcesHigh.VoiceLines");
            source = voices.GetField("_source", AccessTools.all);
            target = voices.GetMethod("Play", AccessTools.all, null, new[] { typeof(AudioClip), typeof(float), typeof(float) }, null);
            if (target != null && source != null) return true;
            target = null;
            Plugin.Log.LogWarning("NO Aces High's radio filter can't be left out (renamed in an update?): its voices sound harsher.");
            return false;
        }

        private static MethodBase TargetMethod() => target;

        private static void Postfix(object[] __args)
        {
            if (!AcesVoices.Finished(__args[0] as AudioClip) || !(source.GetValue(null) is AudioSource radio) || !radio) return;
            foreach (Behaviour filter in new Behaviour[] { radio.GetComponent<AudioHighPassFilter>(), radio.GetComponent<AudioLowPassFilter>(), radio.GetComponent<AudioDistortionFilter>() })
                if (filter) filter.enabled = false;
        }
    }

    /// <summary>The mod looks for a line's recording: <see cref="AcesVoices"/> has the speaker's. Its own come first.</summary>
    [HarmonyPatch]
    internal static class AcesVoicesFind
    {
        private static MethodBase target;

        private static bool Prepare() =>
            AcesVoices.Available && (target ??= AccessTools.Method("NOAcesHigh.VoiceLines:Find")) != null;

        private static MethodBase TargetMethod() => target;

        /// <summary>Find(key, text) up to 1.6, Find(encounter, reference, speaker, text) since 1.7.</summary>
        private static void Postfix(object[] __args, ref object __result) =>
            __result ??= __args.Length >= 4
                ? AcesVoices.Pick(__args[2] as string, __args[3] as string)
                : AcesVoices.Pick(AcesRadio.Speaking, __args[1] as string);
    }
}
