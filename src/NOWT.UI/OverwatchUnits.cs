using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// Makes the units on Overwatch's radio the same person from their first call to their last: each callsign speaks at
    /// its own pitch (<see cref="UnitVoice"/>), a lost unit keeps its callsign on the radio instead of becoming
    /// "Friendly unit", and a unit that is destroyed while it talks says nothing more. Overwatch lets a pilot shot down
    /// in mid-sentence call the ejection after that, so one pilot was heard twice.
    /// NO Aces High's aces stay out of it: they have voices and a name of their own ("Ochre II"), and on the player's side
    /// Overwatch had them call as "Hornet 6-1" too.
    /// Each patch is found on its own, so a renamed member only brings back Overwatch's own way in that one thing.
    /// </summary>
    internal static class OverwatchUnits
    {
        // By Overwatch's number for the unit; numbers are used again in the next mission.
        private static readonly Dictionary<uint, string> names = new Dictionary<uint, string>();
        private static readonly HashSet<uint> finished = new HashSet<uint>();
        private static readonly HashSet<uint> aces = new HashSet<uint>(); // stays one after the aircraft is gone

        private static MethodInfo callsign;
        private static FieldInfo registry, subject, receipt;

        private static bool Missing(string what)
        {
            Plugin.Log.LogWarning($"Overwatch's {what} can't be reached (renamed in an update?): that part of its radio stays as it is.");
            return false;
        }

        private static Type Player => LoadedTypes.Find("Overwatch.Audio.RadioAudioPlayer");
        private static Type Playback => LoadedTypes.Find("Overwatch.Comms.GroundSpeechPlayback");

        /// <summary>The unit a waiting call belongs to: a clip's receipt, and the unit's number in that.</summary>
        private static bool FindReceipt()
        {
            if (receipt != null && subject != null) return true;
            Type clip = LoadedTypes.Find("Overwatch.Audio.ReadyClip");
            receipt = clip == null ? null : AccessTools.Field(clip, "GroundReceipt");
            subject = receipt == null ? null : AccessTools.Field(receipt.FieldType, "SubjectId");
            return subject != null && subject.FieldType == typeof(uint);
        }

        private static bool FindNames()
        {
            if (registry != null && callsign != null) return true;
            Type units = LoadedTypes.Find("Overwatch.Game.FriendlyTacticalRegistry");
            if (units == null) return false;
            registry = AccessTools.Field(units, "Current");
            callsign = AccessTools.Method(units, "UnitCallsign", new[] { typeof(uint) });
            return registry != null && callsign != null && callsign.ReturnType == typeof(string);
        }

        /// <summary>The unit's number for one of Overwatch's waiting calls, 0 for a call that belongs to no unit.</summary>
        private static uint Unit(object clip)
        {
            object r = receipt.GetValue(clip);
            return r == null ? 0u : (uint)subject.GetValue(r);
        }

        /// <summary>The unit's callsign: Overwatch's while it lists the unit, after that the last one it had.</summary>
        private static string Name(uint unit)
        {
            if (unit == 0u) return null;
            object units = registry.GetValue(null);
            var name = units == null ? null : callsign.Invoke(units, new object[] { unit }) as string;
            if (!string.IsNullOrEmpty(name)) names[unit] = name;
            else names.TryGetValue(unit, out name);
            return name;
        }

        private static bool Ace(uint unit)
        {
            if (unit == 0u) return false;
            if (aces.Contains(unit)) return true;
            if (!UnitRegistry.TryGetUnit(new PersistentID { Id = unit }, out Unit u) || !AceUnits.IsAce(u)) return false;
            aces.Add(unit);
            return true;
        }

        /// <summary>
        /// Overwatch asks for an aircraft's callsign: an ace has none, and without one its pilots neither talk nor are
        /// talked about.
        /// </summary>
        [HarmonyPatch]
        internal static class AcesHaveTheirOwn
        {
            private static MethodBase target;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type units = LoadedTypes.Find("Overwatch.Game.FriendlyTacticalRegistry");
                if (units == null) return false;
                MethodInfo name = AccessTools.Method(units, "AirCallsign", new[] { typeof(uint) });
                if (name == null || name.ReturnType != typeof(string)) return Missing("aircraft callsigns");
                target = name;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static void Postfix(uint __0, ref string __result)
            {
                if (__result != null && Ace(__0)) __result = null;
            }
        }

        /// <summary>Its small talk names an aircraft by its type when it has no callsign: none about an ace.</summary>
        [HarmonyPatch]
        internal static class NoSmallTalkForAces
        {
            private static MethodBase target;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type chatter = LoadedTypes.Find("Overwatch.Comms.BattlefieldChatterFeed");
                if (chatter == null) return false;
                MethodInfo add = AccessTools.Method(chatter, "AddCandidate");
                ParameterInfo[] args = add?.GetParameters();
                if (args == null || args.Length == 0 || args[0].ParameterType != typeof(uint) || add.ReturnType != typeof(void)) return Missing("small talk");
                target = add;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static bool Prefix(uint __0) => !Ace(__0);
        }

        /// <summary>A new mission, or a restart.</summary>
        [HarmonyPatch]
        internal static class NewMission
        {
            private static MethodBase target;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type memory = LoadedTypes.Find("Overwatch.Comms.PilotEventMemory");
                if (memory == null) return false; // not installed
                target = AccessTools.Method(memory, "Reset");
                return target != null || Missing("start of a mission");
            }

            private static MethodBase TargetMethod() => target;

            private static void Postfix()
            {
                names.Clear();
                finished.Clear();
                aces.Clear();
            }
        }

        /// <summary>A call is written for a unit: the time to learn its callsign, before it may be lost.</summary>
        [HarmonyPatch]
        internal static class Learn
        {
            private static MethodBase target;

            private static bool Prepare()
            {
                if (target != null) return true;
                if (Playback == null) return false;
                MethodInfo plan = AccessTools.Method(Playback, "Plan");
                ParameterInfo[] args = plan?.GetParameters();
                if (args == null || args.Length == 0 || args[0].ParameterType != typeof(uint) || !FindNames()) return Missing("callsigns of lost units");
                target = plan;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static void Postfix(uint __0) => Name(__0);
        }

        /// <summary>Who is talking, for the captions and the radio panel.</summary>
        [HarmonyPatch]
        internal static class KeepName
        {
            private const string Nobody = "Friendly unit"; // what Overwatch says of a unit it no longer lists
            private static MethodBase target;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type panel = LoadedTypes.Find("Overwatch.Game.RadioNetPanel");
                if (panel == null) return false;
                MethodInfo speaker = AccessTools.Method(panel, "SpeakerName");
                ParameterInfo[] args = speaker?.GetParameters();
                if (args == null || args.Length != 4 || args[3].ParameterType != typeof(uint) || speaker.ReturnType != typeof(string) || !FindNames())
                    return Missing("speakers' names");
                target = speaker;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static void Postfix(uint __3, ref string __result)
            {
                if (__result == Nobody) __result = Name(__3) ?? __result;
            }
        }

        /// <summary>Asked only about a unit that is destroyed while it talks: that call was its last.</summary>
        [HarmonyPatch]
        internal static class LastCall
        {
            private static MethodBase target;

            private static bool Prepare()
            {
                if (target != null) return true;
                if (Playback == null) return false;
                MethodInfo burst = AccessTools.Method(Playback, "ShouldUseDeathBurst");
                if (burst == null || burst.GetParameters().Length != 1 || !FindReceipt()) return Missing("calls of destroyed units");
                target = burst;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static void Postfix(object __0)
            {
                if (__0 != null) finished.Add((uint)subject.GetValue(__0));
            }
        }

        /// <summary>A call starts: dropped when the unit has made its last one.</summary>
        [HarmonyPatch]
        internal static class NothingAfterwards
        {
            private static MethodBase target;

            private static bool Prepare()
            {
                if (target != null) return true;
                if (Player == null) return false;
                target = AccessTools.Method(Player, "PlayClip");
                if (target != null && target.GetParameters().Length == 1 && FindReceipt()) return true;
                target = null;
                return Missing("calls after a loss");
            }

            private static MethodBase TargetMethod() => target;

            private static bool Prefix(object[] __args)
            {
                if (finished.Count == 0) return true;
                uint unit = Unit(__args[0]);
                return unit == 0u || !finished.Contains(unit);
            }
        }

        /// <summary>
        /// The samples of a call as it starts: at the pitch of the unit that makes it. Radio Director's pilots are
        /// different people already and sound as recorded.
        /// </summary>
        [HarmonyPatch]
        internal static class OwnPitch
        {
            private static MethodBase target;

            private static bool Prepare()
            {
                if (target != null) return true;
                if (Player == null) return false;
                MethodInfo samples = AccessTools.Method(Player, "PlaybackSamples");
                if (samples == null || samples.ReturnType != typeof(float[]) || samples.GetParameters().Length != 1 || !FindReceipt() || !FindNames())
                    return Missing("units' voices");
                target = samples;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static void Postfix(object[] __args, ref float[] __result)
            {
                uint unit = Unit(__args[0]);
                if (unit == 0u) return;
                string name = Name(unit);
                if (!StoryVoice.HasOwnVoice(name)) __result = UnitVoice.AtPitch(__result, UnitVoice.Pitch(name));
            }
        }
    }
}
