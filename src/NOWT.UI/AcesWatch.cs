using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The ace squadron that hunts your side, read from NO Aces High for the command view. Its own squadron bars ask for
    /// a player in an aircraft, so without one <see cref="AcesHud"/> gets the same readings from here.
    /// </summary>
    internal static class AcesWatch
    {
        private delegate float HealthOf(Aircraft aircraft);

        private const float Every = 0.1f; // seconds between readings; AcesHud drops older ones than 0.25

        private static bool looked, ok;
        private static MethodInfo focus;
        private static FieldInfo eName, eMembers, eEnded, mAlive, mAircraft;
        private static HealthOf health;
        private static Func<Aircraft, bool> retreating;
        private static float next;
        private static readonly object[] args = new object[2];
        private static readonly List<(float health, bool left)> members = new List<(float, bool)>();

        public static void Update()
        {
            if (!Look() || Time.unscaledTime < next || !AcesHud.Restyling) return;
            next = Time.unscaledTime + Every;
            if (GameManager.GetLocalAircraft(out Aircraft own) && own != null && !own.disabled) return; // NO Aces High draws its own
            if (!GameManager.GetLocalHQ(out FactionHQ hq) || hq == null) return;
            try { Read(hq); }
            catch (Exception e)
            {
                ok = false;
                Plugin.Log.LogWarning($"Ace squadrons can't be shown in the command view: {(e.InnerException ?? e).Message}");
            }
        }

        private static void Read(FactionHQ hq)
        {
            args[0] = hq;
            args[1] = 0;
            object squadron = focus.Invoke(null, args);
            if (squadron == null || (bool)eEnded.GetValue(squadron)) return;
            members.Clear();
            foreach (object m in (IEnumerable)eMembers.GetValue(squadron))
            {
                var aircraft = mAircraft.GetValue(m) as Aircraft;
                bool alive = (bool)mAlive.GetValue(m) && aircraft != null;
                members.Add((alive ? health(aircraft) : 0f, alive && retreating(aircraft)));
            }
            if (members.Count > 0) AcesHud.Take(eName.GetValue(squadron) as string, members);
        }

        private static bool Look()
        {
            if (looked) return ok;
            looked = true;
            Type encounters = LoadedTypes.Find("NOAcesHigh.Encounters"), encounter = LoadedTypes.Find("NOAcesHigh.ActiveEncounter"),
                member = LoadedTypes.Find("NOAcesHigh.AceMember"), bars = LoadedTypes.Find("NOAcesHigh.SquadronHealth");
            if (encounters == null || !AcesHud.Look()) return false; // not installed, or its readings changed (already logged)
            focus = AccessTools.Method(encounters, "FocusAgainst");
            MethodInfo leaving = AccessTools.Method(encounters, "IsRetreating", new[] { typeof(Aircraft) });
            MethodInfo healthMethod = bars != null ? AccessTools.Method(bars, "Health", new[] { typeof(Aircraft) }) : null;
            if (encounter != null && member != null)
            {
                eName = AccessTools.Field(encounter, "SquadronName");
                eMembers = AccessTools.Field(encounter, "Members");
                eEnded = AccessTools.Field(encounter, "Ended");
                mAlive = AccessTools.Field(member, "Alive");
                mAircraft = AccessTools.Field(member, "Aircraft");
            }
            ok = focus != null && leaving != null && healthMethod != null && eName != null && eMembers != null && eEnded != null && mAlive != null && mAircraft != null;
            if (ok)
            {
                health = (HealthOf)Delegate.CreateDelegate(typeof(HealthOf), healthMethod);
                retreating = (Func<Aircraft, bool>)Delegate.CreateDelegate(typeof(Func<Aircraft, bool>), leaving);
            }
            else Plugin.Log.LogWarning("Ace squadrons can't be shown in the command view: NO Aces High's squadrons can't be read.");
            return ok;
        }
    }
}
