using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NOWT.UI
{
    /// <summary>
    /// What NOWT's Aces screen reads from and asks of NO Aces High (its types are internal, so by reflection): the
    /// record, medals, squadrons, rivals, difficulty presets and the one-mission switch. All data and saving stay
    /// NO Aces High's; this only calls the same methods its own menu's buttons call. If a member it needs is missing
    /// (renamed in an update), <see cref="Ready"/> is false and the ACES entry opens NO Aces High's own menu.
    /// </summary>
    internal static class AcesBridge
    {
        private static bool looked, ready;
        private static MethodInfo openOwn;
        private static FieldInfo ownOpen;

        private static PropertyInfo statsCurrent, rivalsAll, userFolder, musicFolder;
        private static FieldInfo medals, handmade, failedFiles, skipMission, presetNotes;
        private static MethodInfo resetRecord, mmss, markingFor, inRotation, setInRotation, reload, thumb, forget, rivalEmblem, matching, apply, airframe;
        private static MethodInfo callNow, endAll; // the test range's; the Aces screen works without them
        private static PropertyInfo hasActive;
        private static MethodInfo airframeAllowed, airframeOf;
        private static Type squadronDef;
        private static MethodInfo launch; // aces on your side; without it they only come against you
        private static MethodInfo pickSquadron, rivalEnd; // a size of your own; without them squadrons come with their own
        private static FieldInfo placement, pilots, mostAces;
        private static Type pilotDef;

        private static void Look()
        {
            if (looked) return;
            looked = true;
            if (!ModCompat.AcesHigh.Installed) return;
            Type T(string name) => LoadedTypes.Find("NOAcesHigh." + name);
            Type menu = T("AcesMenu"), stats = T("Stats"), squadrons = T("Squadrons"), sqMenu = T("SquadronMenu"), rivals = T("Rivals"),
                settings = T("SettingsMenu"), preset = T("DifficultyPreset"), check = T("SquadronCheck"), spawner = T("AceSpawner"),
                def = T("SquadronDef"), music = T("Music");
            if (menu != null)
            {
                openOwn = AccessTools.Method(menu, "Open", Type.EmptyTypes);
                ownOpen = AccessTools.Field(menu, "_open");
            }
            if (stats == null || squadrons == null || sqMenu == null || rivals == null || settings == null || preset == null
                || check == null || spawner == null || def == null || music == null || menu == null)
            {
                Plugin.Log.LogWarning("Aces screen: NO Aces High's classes changed, using its own menu.");
                return;
            }
            statsCurrent = AccessTools.Property(stats, "Current");
            medals = AccessTools.Field(stats, "Medals");
            resetRecord = AccessTools.Method(stats, "ResetAll");
            mmss = AccessTools.Method(stats, "Mmss");
            markingFor = AccessTools.Method(stats, "MarkingFor");
            handmade = AccessTools.Field(squadrons, "Handmade");
            inRotation = AccessTools.Method(squadrons, "IsInRotation");
            setInRotation = AccessTools.Method(squadrons, "SetInRotation");
            reload = AccessTools.Method(squadrons, "Reload");
            userFolder = AccessTools.Property(squadrons, "UserFolder");
            musicFolder = AccessTools.Property(music, "Folder");
            failedFiles = AccessTools.Field(check, "FailedFiles");
            thumb = AccessTools.Method(sqMenu, "Thumb");
            airframe = AccessTools.Method(spawner, "InstalledAirframe", new[] { def });
            airframeOf = AccessTools.Method(spawner, "InstalledAirframe", new[] { typeof(List<string>) });
            rivalsAll = AccessTools.Property(rivals, "All");
            forget = AccessTools.Method(rivals, "Forget");
            rivalEmblem = AccessTools.Method(menu, "RivalEmblem");
            skipMission = AccessTools.Field(settings, "SkipThisMission");
            presetNotes = AccessTools.Field(settings, "PresetNotes");
            matching = AccessTools.Method(settings, "Matching");
            apply = AccessTools.Method(settings, "Apply", new[] { preset });
            Type encounters = T("Encounters");
            callNow = encounters == null ? null : AccessTools.Method(encounters, "DebugSpawnNow", new[] { def });
            endAll = encounters == null ? null : AccessTools.Method(encounters, "EndAll", new[] { typeof(bool) });
            hasActive = encounters == null ? null : AccessTools.Property(encounters, "HasActive");
            Type checklist = T("AirframeChecklist");
            airframeAllowed = checklist == null ? null : AccessTools.Method(checklist, "IsAirframeAllowed", new[] { typeof(AircraftDefinition) });
            squadronDef = def;
            pilotDef = T("MemberDef");
            pilots = AccessTools.Field(def, "Members");
            mostAces = AccessTools.Field(settings, "MaxAcesPerSquadron");
            pickSquadron = encounters == null ? null : AccessTools.Method(encounters, "PickSquadron", new[] { typeof(FactionHQ) });
            rivalEnd = AccessTools.Method(rivals, "OnEnd");
            launch = encounters == null ? null : AccessTools.Method(encounters, "Launch",
                new[] { typeof(Aircraft), typeof(FactionHQ), def, typeof(float?), typeof(float?), typeof(bool), typeof(List<Aircraft>), typeof(bool) });
            placement = AccessTools.Field(spawner, "Placement");
            var all = new Dictionary<string, MemberInfo>
            {
                { "Stats.Current", statsCurrent }, { "Stats.Medals", medals }, { "Stats.ResetAll", resetRecord }, { "Stats.Mmss", mmss },
                { "Stats.MarkingFor", markingFor }, { "Squadrons.Handmade", handmade }, { "Squadrons.IsInRotation", inRotation },
                { "Squadrons.SetInRotation", setInRotation }, { "Squadrons.Reload", reload }, { "Squadrons.UserFolder", userFolder },
                { "Music.Folder", musicFolder }, { "SquadronCheck.FailedFiles", failedFiles }, { "SquadronMenu.Thumb", thumb },
                { "AceSpawner.InstalledAirframe", airframe }, { "Rivals.All", rivalsAll }, { "Rivals.Forget", forget },
                { "AcesMenu.RivalEmblem", rivalEmblem }, { "SettingsMenu.SkipThisMission", skipMission },
                { "SettingsMenu.PresetNotes", presetNotes }, { "SettingsMenu.Matching", matching }, { "SettingsMenu.Apply", apply },
            };
            string missing = string.Join(", ", all.Where(m => m.Value == null).Select(m => m.Key));
            ready = missing.Length == 0;
            if (!ready) Plugin.Log.LogWarning($"Aces screen: not found in NO Aces High {ModCompat.AcesHigh.Version}: {missing}. Using its own menu.");
        }

        /// <summary>NO Aces High is there with a menu to show (NOWT's or its own).</summary>
        public static bool HasMenu { get { Look(); return ModCompat.AcesHigh.Installed && (ready || openOwn != null); } }

        /// <summary>Everything NOWT's Aces screen needs was found.</summary>
        public static bool Ready { get { Look(); return ready; } }

        /// <summary>NO Aces High's own menu window is up (IMGUI, over everything): it has the keys, Esc included.</summary>
        public static bool OwnMenuOpen
        {
            get
            {
                try { if (ownOpen != null && (bool)ownOpen.GetValue(null)) ownOpenFrame = Time.frameCount; }
                catch { return false; }
                return Time.frameCount - ownOpenFrame <= 1; // the Esc that closed it, before our Update, isn't for our screens
            }
        }

        private static int ownOpenFrame = -10;

        public static bool CanOpenOwnMenu { get { Look(); return openOwn != null; } }

        public static void OpenOwnMenu()
        {
            if (CanOpenOwnMenu) openOwn.Invoke(null, null);
        }

        // ---------- reading its objects ----------

        private static readonly Dictionary<(Type, string), MemberInfo> members = new Dictionary<(Type, string), MemberInfo>();

        /// <summary>A field or property of one of NO Aces High's objects; default(T) if it is missing or of another type.</summary>
        public static T Get<T>(object o, string name)
        {
            if (o == null) return default;
            var key = (o.GetType(), name);
            if (!members.TryGetValue(key, out MemberInfo m))
            {
                m = (MemberInfo)AccessTools.Field(key.Item1, name) ?? AccessTools.Property(key.Item1, name);
                members[key] = m;
            }
            object v = m is FieldInfo f ? f.GetValue(o) : (m as PropertyInfo)?.GetValue(o, null);
            return v is T t ? t : default;
        }

        /// <summary>One squadron's bad emblem or aircraft leaves that piece out, not the whole screen.</summary>
        private static T Try<T>(Func<T> read) where T : class
        {
            try { return read(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Aces screen: {(e.InnerException ?? e).Message}"); return null; }
        }

        private static Texture2D Frame(object emblem)
        {
            if (emblem == null) return null;
            return AccessTools.Method(emblem.GetType(), "FrameAt")?.Invoke(emblem, new object[] { 0f }) as Texture2D;
        }

        public static object Record => statsCurrent.GetValue(null, null);
        public static object[] Medals => ((IEnumerable)medals.GetValue(null)).Cast<object>().ToArray();
        public static string Mmss(float seconds) => (string)mmss.Invoke(null, new object[] { seconds });
        public static void ResetRecord() => resetRecord.Invoke(null, null);

        /// <summary>The squadrons you have met: name and record, most met first.</summary>
        public static List<(string name, object rec)> MetSquadrons()
        {
            var list = new List<(string name, object rec)>();
            if (Get<IDictionary>(Record, "Squadrons") is IDictionary d)
                foreach (DictionaryEntry e in d) list.Add(((string)e.Key, e.Value));
            return list.OrderByDescending(x => Get<int>(x.rec, "Met")).ThenBy(x => x.name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static Texture2D MetEmblem(string name, object rec) => Try(() => markingFor.Invoke(null, new[] { name, rec }) as Texture2D);

        public static List<object> Squadrons => ((IEnumerable)handmade.GetValue(null)).Cast<object>().ToList();
        public static List<string> FailedFiles => ((IEnumerable<string>)failedFiles.GetValue(null)).ToList();
        public static bool InRotation(object def) => (bool)inRotation.Invoke(null, new[] { def });
        public static void SetInRotation(object def, bool on) => setInRotation.Invoke(null, new[] { def, on });
        public static void ReloadSquadrons() => reload.Invoke(null, null);
        public static string SquadronFolder => (string)userFolder.GetValue(null, null);
        public static string MusicFolder => (string)musicFolder.GetValue(null, null);
        public static Texture2D SquadronEmblem(object def) => Try(() => thumb.Invoke(null, new[] { def }) as Texture2D);

        /// <summary>The installed aircraft this squadron flies, null if none of its choices is installed.</summary>
        public static string Airframe(object def) => Try(() => (airframe.Invoke(null, new[] { def }) as AircraftDefinition)?.unitName);

        /// <summary>Some of its members fly another installed aircraft than <see cref="Airframe"/>.</summary>
        public static bool Mixed(object def) => airframeOf != null && Try(() =>
        {
            object own = airframe.Invoke(null, new[] { def });
            return (Get<IEnumerable>(def, "Members")?.Cast<object>() ?? Enumerable.Empty<object>())
                .Select(m => Get<List<string>>(m, "Aircraft")).Where(a => a != null && a.Count > 0)
                .Select(a => airframeOf.Invoke(null, new object[] { a })).FirstOrDefault(a => a != null && !Equals(a, own));
        }) != null;

        public static List<object> Rivals => ((IEnumerable)rivalsAll.GetValue(null, null)).Cast<object>().ToList();
        public static void Forget(string rival) => forget.Invoke(null, new object[] { rival });
        public static Texture2D RivalEmblem(object rival) => Try(() => Frame(rivalEmblem.Invoke(null, new[] { rival })));

        /// <summary>The difficulty the settings match ("Ace"), or "Custom".</summary>
        public static string Difficulty => matching.Invoke(null, null).ToString();

        /// <summary>The difficulty presets and what each is like, in NO Aces High's order.</summary>
        public static List<(object preset, string name, string note)> Presets()
        {
            var list = new List<(object, string, string)>();
            foreach (DictionaryEntry e in (IDictionary)presetNotes.GetValue(null)) list.Add((e.Key, e.Key.ToString(), (string)e.Value));
            return list;
        }

        public static void ApplyPreset(object preset) => apply.Invoke(null, new[] { preset });

        /// <summary>No aces in the next mission (NO Aces High clears it when that mission ends).</summary>
        public static bool SkipNextMission
        {
            get => (bool)skipMission.GetValue(null);
            set => skipMission.SetValue(null, value);
        }

        /// <summary>Squadrons can be called in and sent away on demand.</summary>
        public static bool CanCall => Ready && callNow != null && endAll != null && hasActive != null;

        /// <summary>A called or rolled squadron still has an ace flying.</summary>
        public static bool AcesFlying => CanCall && (bool)hasActive.GetValue(null, null);

        /// <summary>Launches a squadron at you now, a random one for null. Returns what NO Aces High says about it.</summary>
        public static string Call(object def) => callNow.Invoke(null, new[] { def }) as string ?? "";

        /// <summary>A squadron can be called to fight on your side.</summary>
        public static bool CanBefriend => CanCall && launch != null && pickSquadron != null && placement != null && placement.FieldType == typeof((Vector3, bool)?);

        /// <summary>
        /// Launches a squadron, a random one for null, against the side of <paramref name="target"/>. It starts behind you,
        /// so that you go in together. Returns whether it is up.
        /// </summary>
        public static bool CallFriends(object def, Aircraft target, Aircraft me)
        {
            const float Behind = 4000f; // m
            Vector3 back = Vector3.ProjectOnPlane(me.transform.position - target.transform.position, Vector3.up);
            if (back.sqrMagnitude < 1f) back = -me.transform.forward;
            placement.SetValue(null, ((Vector3, bool)?)(back.normalized, false)); // from there, facing the target
            // target, hunted side, squadron, distance, speed, no intro, listed targets, hunt anyone of that side
            try { return launch.Invoke(null, new object[] { target, target.NetworkHQ, def, back.magnitude + Behind, null, true, null, true }) != null; }
            finally { placement.SetValue(null, null); }
        }

        /// <summary>Its settings let aces fly this aircraft.</summary>
        public static bool AirframeAllowed(AircraftDefinition d) => CanCall && airframeAllowed != null && (bool)airframeAllowed.Invoke(null, new object[] { d });

        /// <summary>
        /// A squadron to call that NO Aces High names and crews: of this tier (1 to 3), 0 to leave that to it, and
        /// flying the aircraft with this key, null to leave that to it too.
        /// </summary>
        public static object NewSquadron(int tier, string aircraft)
        {
            object def = Activator.CreateInstance(squadronDef, true);
            if (tier > 0) AccessTools.Field(squadronDef, "Tier").SetValue(def, (int?)tier);
            if (aircraft != null) AccessTools.Field(squadronDef, "Aircraft").SetValue(def, new List<string> { aircraft });
            return def;
        }

        /// <summary>A squadron can be called with a number of jets of your choice.</summary>
        public static bool CanSize => CanCall && pilotDef != null && pilots != null && pickSquadron != null && rivalEnd != null
            && new[] { "Callsign", "Name", "Lead", "Number", "Vital", "Drones", "Lines", "LinesRaw", "Voice" }.All(f => AccessTools.Field(pilotDef, f) != null);

        /// <summary>The most jets its settings let into one squadron.</summary>
        public static int MostAces => mostAces?.GetValue(null) is BepInEx.Configuration.ConfigEntry<int> e
            ? Mathf.Clamp(e.Value, 1, AceRoster.Most) : AceRoster.Most;

        /// <summary>The squadron NO Aces High would send for this side now.</summary>
        public static object Pick(FactionHQ side) => pickSquadron.Invoke(null, new object[] { side });

        // the squadrons called with a size of your own, for as long as anything still holds them
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> sized =
            new System.Runtime.CompilerServices.ConditionalWeakTable<object, object>();

        /// <summary>A copy of a squadron with this many jets (<see cref="AceRoster"/>); the one in its list stays as it is.</summary>
        public static object Sized(object def, int size)
        {
            MethodInfo clone = AccessTools.Method(typeof(object), "MemberwiseClone");
            void Set(object pilot, string field, object value) => AccessTools.Field(pilotDef, field).SetValue(pilot, value);
            object squadron = clone.Invoke(def, null);
            List<object> own = ((IEnumerable)pilots.GetValue(def))?.Cast<object>().Where(p => p != null).ToList() ?? new List<object>();
            if (own.Count == 0) own.Add(Activator.CreateInstance(pilotDef, true)); // crewed by NO Aces High
            int lead = Math.Max(0, own.FindIndex(p => Get<bool>(p, "Lead")));
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(pilotDef));
            foreach (AceRoster.Place place in AceRoster.Of(own.Select(p => Get<string>(p, "Callsign")).ToList(), lead, size))
            {
                object pilot = clone.Invoke(own[place.pilot], null);
                Set(pilot, "Lead", list.Count == 0);
                if (place.copy) // the same jet and weapons, but somebody else: no name, number or words of the first
                {
                    Set(pilot, "Callsign", place.callsign);
                    foreach (string field in new[] { "Name", "Number", "Drones", "Lines", "LinesRaw", "Voice" }) Set(pilot, field, null);
                    Set(pilot, "Vital", false);
                }
                list.Add(pilot);
            }
            pilots.SetValue(squadron, list);
            sized.Add(squadron, squadron);
            return squadron;
        }

        /// <summary>It was called with a size of your own.</summary>
        public static bool IsSized(object squadron) => squadron != null && sized.TryGetValue(squadron, out _);

        /// <summary>Takes every ace out of the sky.</summary>
        public static void EndCalls() { if (AcesFlying) endAll.Invoke(null, new object[] { true }); }
    }

    /// <summary>
    /// NO Aces High switches aces back on when a mission ends. The 3D world behind NOWT's main menu is a mission to it,
    /// so aces switched off "for the next mission" on the menu came back on as the menu world closed, just before
    /// that mission. This keeps its check from seeing the menu world as a mission.
    /// </summary>
    [HarmonyPatch]
    internal static class AcesSkipKeeper
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = LoadedTypes.Find("NOAcesHigh.SettingsMenu");
            target = t != null ? AccessTools.Method(t, "TickMissionSwitch") : null;
            return target != null;
        }

        private static MethodBase TargetMethod() => target;

        /// <summary>The second case is the frames around the world's start and stop: the main menu scene, not yet (or no longer) in the menu state.</summary>
        private static bool Prefix() =>
            !NowtCore.MenuWorld && (GameManager.gameState == GameState.Menu || SceneManager.GetActiveScene().path != GameScenes.MainMenu);
    }

    /// <summary>
    /// NO Aces High remembers a squadron you met with its largest size and brings it back in later missions. One called
    /// with a size of your own on the test range isn't remembered, or 16 aces could turn up in an ordinary mission.
    /// </summary>
    [HarmonyPatch]
    internal static class AcesSizedForgotten
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = LoadedTypes.Find("NOAcesHigh.Rivals");
            target = t != null ? AccessTools.Method(t, "OnEnd") : null;
            return target != null;
        }

        private static MethodBase TargetMethod() => target;

        private static bool Prefix(object __0) => !AcesBridge.IsSized(AcesBridge.Get<object>(__0, "Def"));
    }
}
