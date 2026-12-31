using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The aces of both sides that are up, read from NO Aces High for the one line that shows them: under the minimap
    /// while flying (<see cref="AcesHud"/>) and at the bottom right while watching (<see cref="AcesLine"/>). Its own
    /// squadron bars show only the squadron that hunts you, and only to someone in an aircraft.
    /// </summary>
    internal static class AcesWatch
    {
        /// <summary>One side's aces, all its squadrons together.</summary>
        internal sealed class Side
        {
            /// <summary>"Our aces", or the side's name for someone who watches without a side; with the squadrons if there are several.</summary>
            public string Label = "";
            /// <summary>Aces up and aces in all, "3/4".</summary>
            public string Reading = "";
            public int Up;
            /// <summary>One squadron: a bar for each ace. Several: a bar for each squadron. left: that ace is leaving.</summary>
            public readonly List<(float health, bool left)> Bars = new List<(float, bool)>();

            internal int Size, Squadrons;
            internal readonly List<(float health, bool left)> Members = new List<(float, bool)>();

            internal void Clear()
            {
                Up = Size = Squadrons = 0;
                Bars.Clear();
                Members.Clear();
            }

            internal void Finish(string name)
            {
                if (Squadrons == 1)
                {
                    Bars.Clear();
                    Bars.AddRange(Members);
                }
                Label = ForeignHudMath.AcesLabel(name, Squadrons);
                Reading = Size > 0 ? $"{Up}/{Size}" : "0";
            }
        }

        private delegate float HealthOf(Aircraft aircraft);

        private const float Every = 0.1f, Stale = 0.25f; // seconds between readings, and how long one counts

        private static bool looked, ok;
        private static MethodInfo live;
        private static FieldInfo eMembers, eEnded, eSide, eHunted, mAlive, mAircraft;
        private static HealthOf health;
        private static Func<Aircraft, bool> retreating;
        private static float next, readAt = -1f;

        /// <summary>Your side, or without one the first by name.</summary>
        public static readonly Side Ours = new Side();
        public static readonly Side Theirs = new Side();

        /// <summary>You have a side, so the two are friend and enemy.</summary>
        public static bool HasSide { get; private set; }

        /// <summary>Reads when it is time to; true while either side has an ace up.</summary>
        public static bool Update()
        {
            float now = Time.unscaledTime;
            if (!Look()) return false;
            if (now >= next)
            {
                next = now + Every;
                try { Read(); readAt = now; }
                catch (Exception e)
                {
                    ok = false;
                    Plugin.Log.LogWarning($"The aces of both sides can't be shown any more: {(e.InnerException ?? e).Message}");
                    return false;
                }
            }
            return now - readAt < Stale && Ours.Up + Theirs.Up > 0;
        }

        private static void Read()
        {
            Ours.Clear();
            Theirs.Clear();
            HasSide = GameManager.GetLocalHQ(out FactionHQ ours) && ours != null;
            FactionHQ theirs = null;
            foreach (object squadron in (IEnumerable)live.Invoke(null, null))
            {
                if ((bool)eEnded.GetValue(squadron)) continue;
                var side = eSide.GetValue(squadron) as FactionHQ;
                var hunted = eHunted.GetValue(squadron) as FactionHQ;
                if (side == null) continue;
                if (ours == null) ours = hunted == null || string.CompareOrdinal(NameOf(side), NameOf(hunted)) <= 0 ? side : hunted;
                if (side != ours) theirs = side;
                else if (theirs == null) theirs = hunted;
                Add(side == ours ? Ours : Theirs, (IEnumerable)eMembers.GetValue(squadron));
            }
            Ours.Finish(HasSide ? "Our aces" : NameOf(ours));
            Theirs.Finish(HasSide ? "Their aces" : NameOf(theirs));
        }

        /// <summary>A squadron with nobody left up is over, so it isn't counted.</summary>
        private static void Add(Side side, IEnumerable members)
        {
            int first = side.Members.Count, up = 0;
            float sum = 0f;
            foreach (object m in members)
            {
                var aircraft = mAircraft.GetValue(m) as Aircraft;
                bool alive = (bool)mAlive.GetValue(m) && aircraft != null && !aircraft.disabled;
                float left = alive ? Mathf.Clamp01(health(aircraft)) : 0f;
                side.Members.Add((left, alive && retreating(aircraft)));
                sum += left;
                if (alive) up++;
            }
            int size = side.Members.Count - first;
            if (up == 0) { side.Members.RemoveRange(first, size); return; }
            side.Up += up;
            side.Size += size;
            side.Squadrons++;
            side.Bars.Add((sum / size, false));
        }

        /// <summary>"Boscali Defense Force" → "BOSCALI".</summary>
        private static string NameOf(FactionHQ hq)
        {
            string name = hq != null && hq.faction != null ? hq.faction.factionName ?? "" : "";
            int space = name.IndexOf(' ');
            return (space > 0 ? name.Substring(0, space) : name).ToUpperInvariant();
        }

        private static bool Look()
        {
            if (looked) return ok;
            looked = true;
            Type encounters = LoadedTypes.Find("NOAcesHigh.Encounters"), encounter = LoadedTypes.Find("NOAcesHigh.ActiveEncounter"),
                member = LoadedTypes.Find("NOAcesHigh.AceMember"), bars = LoadedTypes.Find("NOAcesHigh.SquadronHealth");
            if (encounters == null) return false; // not installed
            live = AccessTools.PropertyGetter(encounters, "Live");
            MethodInfo leaving = AccessTools.Method(encounters, "IsRetreating", new[] { typeof(Aircraft) });
            MethodInfo healthMethod = bars != null ? AccessTools.Method(bars, "Health", new[] { typeof(Aircraft) }) : null;
            if (encounter != null && member != null)
            {
                eMembers = AccessTools.Field(encounter, "Members");
                eEnded = AccessTools.Field(encounter, "Ended");
                eSide = AccessTools.Field(encounter, "EnemyHQ"); // the side its aces fly for: the enemy of those it hunts
                eHunted = AccessTools.Field(encounter, "TargetHQ");
                mAlive = AccessTools.Field(member, "Alive");
                mAircraft = AccessTools.Field(member, "Aircraft");
            }
            ok = live != null && leaving != null && healthMethod != null && eMembers != null && eEnded != null && eSide != null && eHunted != null
                && mAlive != null && mAircraft != null;
            if (ok)
            {
                health = (HealthOf)Delegate.CreateDelegate(typeof(HealthOf), healthMethod);
                retreating = (Func<Aircraft, bool>)Delegate.CreateDelegate(typeof(Func<Aircraft, bool>), leaving);
            }
            else Plugin.Log.LogWarning("The aces of both sides can't be shown: NO Aces High's squadrons can't be read. Only the squadron that hunts you shows.");
            return ok;
        }
    }
}
