using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>What NO Aces High knows about the ace the spectator watches. Nothing without the mod.</summary>
    internal static class SpectatorAces
    {
        private static MethodInfo encounterOf;
        private static bool looked;

        /// <summary>Finds the mod's method, once.</summary>
        public static void Look()
        {
            if (looked) return;
            looked = true;
            Type t = LoadedTypes.Find("NOAcesHigh.Encounters");
            if (t == null) return; // not installed
            encounterOf = AccessTools.Method(t, "EncounterOf", new[] { typeof(Aircraft) });
            if (encounterOf == null) Plugin.Log.LogWarning("Spectator panel: can't read NO Aces High's squadrons; aces show without one.");
        }

        /// <summary>The ace's squadron line and pilot name; false for any other aircraft.</summary>
        public static bool Read(Aircraft ac, out string line, out string pilot)
        {
            line = pilot = "";
            if (ac == null || !AceUnits.IsAce(ac)) return false;
            Look();
            object encounter = encounterOf?.Invoke(null, new object[] { ac });
            int total = 0, left = 0;
            if (AcesBridge.Get<IEnumerable>(encounter, "Members") is IEnumerable members)
                foreach (object m in members)
                {
                    total++;
                    if (AcesBridge.Get<bool>(m, "Alive")) left++;
                    if (AcesBridge.Get<Aircraft>(m, "Aircraft") != ac) continue;
                    pilot = AcesBridge.Get<string>(m, "PilotName");
                    if (string.IsNullOrEmpty(pilot)) pilot = AcesBridge.Get<string>(m, "Callsign") ?? "";
                }
            line = SpectatorText.Ace(AcesBridge.Get<string>(encounter, "SquadronName"), AcesBridge.Get<int>(encounter, "Tier"), left, total);
            return true;
        }
    }

    /// <summary>
    /// What the commander of an RTS match wants from the watched unit. Theater Command says it through one method made for
    /// this, CommanderUnitReport.TryDescribe; without it there is nothing to show.
    /// </summary>
    internal static class SpectatorOrders
    {
        private delegate bool Describe(Unit unit, out string order, out string work, out float price);

        private static Describe describe;
        private static bool looked;

        /// <summary>Finds the mod's method, once.</summary>
        public static void Look()
        {
            if (looked) return;
            looked = true;
            Type t = LoadedTypes.Find("GroundControlRts.CommanderUnitReport");
            if (t == null) return; // not installed
            MethodInfo m = AccessTools.Method(t, "TryDescribe");
            if (m != null) describe = (Describe)Delegate.CreateDelegate(typeof(Describe), m, false);
            if (describe == null) Plugin.Log.LogWarning("Spectator panel: Theater Command's unit report changed; orders aren't shown.");
        }

        /// <summary>order: "Move, 4.2 km". work: "Fuel Exchange 60%". price: in millions, 0 if unknown. False outside an RTS match.</summary>
        public static bool Read(Unit unit, out string order, out string work, out float price)
        {
            order = work = "";
            price = 0f;
            Look();
            if (describe == null) return false;
            try { return describe(unit, out order, out work, out price); }
            catch (Exception e)
            {
                describe = null; // its fault shouldn't cost the whole panel
                Plugin.Log.LogWarning($"Spectator panel: Theater Command's unit report failed; orders aren't shown: {e}");
                order = work = "";
                price = 0f;
                return false;
            }
        }
    }

    /// <summary>How many units each unit has destroyed in this mission, from the game's kill messages. Missiles don't count.</summary>
    [HarmonyPatch]
    internal static class SpectatorKills
    {
        private static readonly Dictionary<PersistentID, int> kills = new Dictionary<PersistentID, int>();

        public static int Of(Unit unit) => kills.TryGetValue(unit.persistentID, out int n) ? n : 0;

        public static void Clear() => kills.Clear();

        private static MethodBase TargetMethod() => MirageRpc.UserCode(typeof(MessageManager), "RpcKillMessage");

        private static bool Prepare() => TargetMethod() != null;

        private static void Prefix(PersistentID killerID, PersistentID killedID, KillType killedType)
        {
            if (killedType == KillType.Missile || !killerID.IsValid || killerID == killedID) return;
            kills.TryGetValue(killerID, out int n);
            kills[killerID] = n + 1;
        }
    }
}
