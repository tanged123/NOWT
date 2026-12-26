using System;
using System.Reflection;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// Keeps Overwatch's tower and carrier control from repeating themselves:
    /// • <see cref="NoSurface"/>: with no runway or pad to give you it said "hold position" again on every update. That is
    ///   any jet on a catapult: catapults come from another mod, and Overwatch only knows the deck's runways, too short for
    ///   it. Now it says nothing by itself until it has one for you;
    /// • <see cref="Repeats"/>: whatever else the tower says by itself goes through <see cref="TowerRepeats"/>.
    /// What you ask it for (radio menu or voice) is always answered. Each patch is found on its own, so a renamed member
    /// only brings that behaviour back.
    /// </summary>
    internal static class OverwatchTower
    {
        /// <summary>True while Overwatch runs the tower by itself, false while it answers you.</summary>
        private static bool automatic;

        private static Type Director => LoadedTypes.Find("Overwatch.Comms.CommsDirector");

        private static bool Missing(string what)
        {
            Plugin.Log.LogWarning($"Overwatch's {what} can't be read (renamed in an update?): its tower may repeat itself.");
            return false;
        }

        private static void Failed(string what, Exception e) =>
            Plugin.Log.LogWarning($"Overwatch's {what} is left alone for this session, its tower may repeat itself: {(e.InnerException ?? e).Message}");

        [HarmonyPatch]
        internal static class Automatic
        {
            private static MethodBase target;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type director = Director;
                if (director == null) return false; // not installed
                target = AccessTools.Method(director, "UpdateProcedure");
                return target != null || Missing("tower update");
            }

            private static MethodBase TargetMethod() => target;
            private static void Prefix() => automatic = true;
            private static void Finalizer() => automatic = false;
        }

        [HarmonyPatch]
        internal static class NoSurface
        {
            private const string What = "deck procedure";
            private static MethodBase target;
            private static MethodInfo findBase, begin;
            private static FieldInfo session, stage, player;
            private static bool broken;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type director = Director;
                if (director == null) return false; // not installed
                Type procedure = LoadedTypes.Find("Overwatch.Comms.DeckPadProcedureSession");
                Type snapshot = LoadedTypes.Find("Overwatch.Game.Snapshot");
                MethodInfo respond = AccessTools.Method(director, "RespondDeckPad");
                findBase = AccessTools.Method(director, "TryDeckPadBase");
                session = AccessTools.Field(director, "_deckPad");
                begin = procedure != null ? AccessTools.Method(procedure, "Begin") : null;
                stage = procedure != null ? AccessTools.Field(procedure, "Stage") : null;
                player = snapshot != null ? AccessTools.Field(snapshot, "Player") : null;
                if (respond == null || findBase == null || session == null || begin == null || stage == null || player == null) return Missing(What);
                target = respond;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            /// <summary>Starts the procedure as the original would. If that isn't possible, there is nothing to say.</summary>
            private static bool Prefix(object __instance, object __0, bool __2)
            {
                if (broken || !automatic) return true;
                try
                {
                    object deck = session.GetValue(__instance);
                    if (stage.GetValue(deck) != null) return true;
                    var args = new[] { __0, null };
                    return (bool)findBase.Invoke(__instance, args)
                           && (bool)begin.Invoke(deck, new[] { player.GetValue(__0), args[1], (object)__2 });
                }
                catch (Exception e) { broken = true; Failed(What, e); return true; }
            }
        }

        [HarmonyPatch]
        internal static class Repeats
        {
            private const string What = "radio queue";
            private static readonly TowerRepeats repeats = new TowerRepeats();
            private static MethodBase target;
            private static int tower;
            private static bool broken;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type director = Director;
                if (director == null) return false; // not installed
                MethodInfo queue = AccessTools.Method(director, "QueueText");
                ParameterInfo[] p = queue?.GetParameters();
                if (p == null || p.Length < 8 || !p[0].ParameterType.IsEnum || !Enum.IsDefined(p[0].ParameterType, "Tower")
                    || p[2].ParameterType != typeof(string) || p[3].ParameterType != typeof(float) || p[7].ParameterType != typeof(bool)
                    || queue.ReturnType != typeof(bool)) return Missing(What);
                tower = Convert.ToInt32(Enum.Parse(p[0].ParameterType, "Tower"));
                target = queue;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static int Aircraft => GameManager.GetLocalAircraft(out Aircraft ac) && ac != null ? ac.GetInstanceID() : 0;

            /// <summary>A repeat counts as sent, so the procedure moves on instead of trying again.</summary>
            private static bool Prefix(object __0, string __2, float __3, bool __7, ref bool __result, out bool __state)
            {
                __state = false;
                if (broken || !automatic) return true;
                try
                {
                    if (Convert.ToInt32(__0) != tower) return true;
                    __state = repeats.Allow(Aircraft, __2, __3, __7);
                    if (!__state) __result = true;
                    return __state;
                }
                catch (Exception e) { broken = true; Failed(What, e); return true; }
            }

            private static void Postfix(string __2, float __3, bool __7, bool __result, bool __state)
            {
                if (__state && __result) repeats.Said(Aircraft, __2, __3, __7);
            }
        }
    }
}
