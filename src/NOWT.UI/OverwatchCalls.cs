using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// "Radio Calls": how much Overwatch says without being asked. <see cref="RadioCalls"/> decides, here is where Overwatch
    /// asks: every line it wants to say goes through its queue (<see cref="Queue"/>), and its two busiest calls are stopped
    /// before it puts them together (<see cref="Vector"/>, <see cref="Picture"/>). Overwatch takes a refusal as "not now" and
    /// tries again later. Each patch is found on its own, so a renamed member only brings those calls back.
    /// </summary>
    internal static class OverwatchCalls
    {
        private static readonly RadioCalls calls = new RadioCalls();

        private static bool Thinning => Plugin.Cfg.RadioCalls.Value != RadioCallLevel.Normal && ModCompat.Overwatch.Installed;

        private static bool Missing(string what)
        {
            Plugin.Log.LogWarning($"Overwatch's {what} can't be read (renamed in an update?): \"Radio Calls\" doesn't thin them out.");
            return false;
        }

        private static void Failed(string what, Exception e) =>
            Plugin.Log.LogWarning($"\"Radio Calls\" leaves Overwatch's {what} alone for this session: {(e.InnerException ?? e).Message}");

        [HarmonyPatch]
        internal static class Queue
        {
            private const string What = "calls";
            private static MethodBase target;
            private static string[] names; // of its event types, by value
            private static bool broken;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type director = LoadedTypes.Find("Overwatch.Comms.CommsDirector");
                if (director == null) return false; // not installed
                MethodInfo queue = AccessTools.Method(director, "QueueText");
                ParameterInfo[] p = queue?.GetParameters();
                if (p == null || p.Length < 11 || queue.ReturnType != typeof(bool) || !p[1].ParameterType.IsEnum || p[3].ParameterType != typeof(float)
                    || p[4].ParameterType != typeof(int) || p[7].ParameterType != typeof(bool) || p[10].ParameterType != typeof(uint)) return Missing(What);
                Array values = Enum.GetValues(p[1].ParameterType);
                int max = 0;
                foreach (object v in values) max = Math.Max(max, Convert.ToInt32(v));
                names = new string[max + 1];
                foreach (object v in values) names[Convert.ToInt32(v)] = v.ToString();
                target = queue;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static bool Prefix(object __1, float __3, int __4, bool __7, uint __10, ref bool __result, out RadioCalls.Kind __state)
            {
                __state = RadioCalls.Kind.Always;
                if (broken || __7 || !Thinning) return true; // urgent
                try
                {
                    int type = Convert.ToInt32(__1);
                    RadioCalls.Kind kind = RadioCalls.Of(type >= 0 && type < names.Length ? names[type] : null, __4);
                    if (!calls.Allow(Plugin.Cfg.RadioCalls.Value, kind, __10, __3)) { __result = false; return false; }
                    __state = kind;
                    return true;
                }
                catch (Exception e) { broken = true; Failed(What, e); return true; }
            }

            private static void Postfix(float __3, uint __10, bool __result, RadioCalls.Kind __state)
            {
                if (__result) calls.Said(__state, __10, __3);
            }
        }

        /// <summary>The bearing and range of your selected target, over and over while you fly at it.</summary>
        [HarmonyPatch]
        internal static class Vector
        {
            private const string What = "target vectors";
            private static MethodBase target;
            private static FieldInfo time;
            private static bool broken;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type director = LoadedTypes.Find("Overwatch.Comms.CommsDirector");
                if (director == null) return false; // not installed
                Type snapshot = LoadedTypes.Find("Overwatch.Game.Snapshot");
                time = snapshot != null ? AccessTools.Field(snapshot, "Time") : null;
                MethodInfo detect = AccessTools.Method(director, "DetectVector");
                if (detect == null || time == null || time.FieldType != typeof(float)) return Missing(What);
                target = detect;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static bool Prefix(object __0)
            {
                if (broken || !Thinning) return true;
                try { return calls.Ready(Plugin.Cfg.RadioCalls.Value, RadioCalls.Kind.Contact, (float)time.GetValue(__0)); }
                catch (Exception e) { broken = true; Failed(What, e); return true; }
            }
        }

        /// <summary>
        /// "Here is your picture": the nearest hostile, whatever it is. On Low it only gets to choose from hostile aircraft in
        /// range that it hasn't reported, so a ship nearby neither fills the radio nor hides a new threat.
        /// </summary>
        [HarmonyPatch]
        internal static class Picture
        {
            private const string What = "picture calls";
            private static MethodBase target;
            private static FieldInfo time, contacts, player, playerAt, id, aircraft, at, x, z;
            private static bool broken;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type director = LoadedTypes.Find("Overwatch.Comms.CommsDirector");
                if (director == null) return false; // not installed
                Type snapshot = LoadedTypes.Find("Overwatch.Game.Snapshot"), contact = LoadedTypes.Find("Overwatch.Game.ContactInfo"),
                    pilot = LoadedTypes.Find("Overwatch.Game.PlayerState"), position = LoadedTypes.Find("Overwatch.Game.GPos");
                MethodInfo detect = AccessTools.Method(director, "DetectPicture");
                if (detect == null || snapshot == null || contact == null || pilot == null || position == null) return Missing(What);
                time = AccessTools.Field(snapshot, "Time");
                contacts = AccessTools.Field(snapshot, "Contacts");
                player = AccessTools.Field(snapshot, "Player");
                playerAt = AccessTools.Field(pilot, "Position");
                id = AccessTools.Field(contact, "Id");
                aircraft = AccessTools.Field(contact, "IsAircraft");
                at = AccessTools.Field(contact, "Position");
                x = AccessTools.Field(position, "x");
                z = AccessTools.Field(position, "z");
                if (time == null || contacts == null || player == null || playerAt == null || id == null || aircraft == null || at == null || x == null || z == null
                    || !typeof(IList).IsAssignableFrom(contacts.FieldType)) return Missing(What);
                target = detect;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            /// <summary>Hands it a shorter contact list for this one call; __state keeps the real one.</summary>
            private static bool Prefix(object __0, out object __state)
            {
                __state = null;
                if (broken || !Thinning) return true;
                try
                {
                    float now = (float)time.GetValue(__0);
                    if (!calls.Ready(Plugin.Cfg.RadioCalls.Value, RadioCalls.Kind.Contact, now)) return false;
                    var all = (IList)contacts.GetValue(__0);
                    var news = (IList)Activator.CreateInstance(contacts.FieldType);
                    object own = playerAt.GetValue(player.GetValue(__0));
                    foreach (object c in all)
                        if ((bool)aircraft.GetValue(c) && !calls.Known((uint)id.GetValue(c), now) && Near(own, at.GetValue(c))) news.Add(c);
                    if (news.Count == 0) return false;
                    contacts.SetValue(__0, news);
                    __state = all;
                    return true;
                }
                catch (Exception e) { broken = true; Failed(What, e); return true; }
            }

            private static void Finalizer(object __0, object __state)
            {
                if (__state != null) contacts.SetValue(__0, __state);
            }

            private static bool Near(object a, object b)
            {
                float dx = (float)x.GetValue(a) - (float)x.GetValue(b), dz = (float)z.GetValue(a) - (float)z.GetValue(b);
                return dx * dx + dz * dz <= RadioCalls.PictureRange * RadioCalls.PictureRange;
            }
        }
    }
}
