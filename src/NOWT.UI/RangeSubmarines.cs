using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The test range's submarine patrol: two of the Submarine Pack's boats at the mission's marker for them, there while
    /// you are near, like the other areas. The mission file can't place them, because a boat needs a captain that only
    /// the pack's own code starts (<see cref="SubHunt"/>). They are targets: back after a while once sunk, without
    /// ammunition unless targets shoot back, and always known to your side, or you would never find them.
    /// </summary>
    internal static class RangeSubmarines
    {
        private const string Marker = "Area_subs"; // the objective's name in the mission file
        private const int Count = 2;
        private const float Apart = 2500f, TrackEvery = 5f; // m, s

        private class Berth
        {
            public Aircraft boat;
            public readonly RangeRespawn respawn = new RangeRespawn();
            public bool Alive => boat != null && !boat.disabled;
        }

        private static readonly List<MissionPosition.PositionResult> markers = new List<MissionPosition.PositionResult>();
        private static readonly List<Berth> berths = new List<Berth>();
        private static RangeArea plan;
        private static GlobalPosition middle;
        private static List<AircraftDefinition> types;
        private static int launched;
        private static float nextTrack;
        private static bool failed; // no more tries in this mission

        public static IEnumerable<Aircraft> Boats => berths.Where(b => b.Alive).Select(b => b.boat);

        public static void Forget()
        {
            berths.Clear();
            plan = null;
            types = null;
            launched = 0;
            nextTrack = 0f;
            failed = false;
        }

        /// <param name="me">Where you are (x and z), null while you aren't flying.</param>
        public static void Step(Vector2? me, float now)
        {
            if (!(me is Vector2 at) || !SubHunt.Ready || plan == null && !FindMarker()) return;
            RangeArea.Change c = plan.Step(Vector2.Distance(at, new Vector2(middle.x, middle.z)), now);
            if (c == RangeArea.Change.Clear)
                foreach (Berth b in berths) { TestRange.Remove(b.boat); b.boat = null; }
            if (c == RangeArea.Change.Return)
                foreach (Berth b in berths) b.respawn.AtOnce();
            if (plan.Cleared) return;

            for (int i = 0; i < berths.Count; i++)
            {
                Berth b = berths[i];
                if (!b.respawn.Due(b.Alive, TestRange.Respawning, now)) continue;
                if (b.boat != null) Object.Destroy(b.boat.gameObject); // the wreck
                b.boat = Launch(i);
                if (b.boat == null) { plan = null; berths.Clear(); failed = true; return; }
                break; // one a tick
            }
            if (now < nextTrack || !GameManager.GetLocalHQ(out FactionHQ mine)) return;
            nextTrack = now + TrackEvery;
            foreach (Aircraft boat in Boats) mine.RpcUpdateTrackingInfo(boat.persistentID);
        }

        /// <summary>Fresh boats in place of the ones there.</summary>
        public static void Reset()
        {
            if (plan == null || plan.Cleared) return;
            foreach (Berth b in berths)
            {
                if (b.Alive) b.boat.DisableUnit();
                b.respawn.AtOnce();
            }
        }

        private static bool FindMarker()
        {
            if (failed || !GameManager.GetLocalHQ(out FactionHQ mine)) return false;
            MissionPosition.GetAllPositionsResults(mine, default(GlobalPosition), true, markers);
            foreach (MissionPosition.PositionResult r in markers)
            {
                if (r.Objective == null || r.Objective.SavedObjective.UniqueName != Marker) continue;
                types = Encyclopedia.i.aircraft.Where(d => d != null && d.unitPrefab != null && AircraftSorting.GroupOf(d) == AircraftGroup.Subs).ToList();
                if (types.Count == 0) return false;
                middle = r.Position;
                plan = new RangeArea(cleared: true);
                for (int i = 0; i < Count; i++) berths.Add(new Berth());
                return true;
            }
            return false;
        }

        private static Aircraft Launch(int berth)
        {
            FactionHQ hq = FactionRegistry.HqFromName(TestRange.EnemyFaction);
            Vector3 near = middle.ToLocalPosition() + Vector3.right * RangePlan.SideOffset(berth, Count, Apart);
            AircraftDefinition d = types[launched % types.Count]; // another type each time
            Aircraft boat = hq != null && SubHunt.FindWater(near, Boats.Select(b => b.transform.position).ToList(), out Vector3 at, out float yaw)
                ? SubHunt.Launch(d, hq, at, yaw, $"Range patrol {++launched}", 1f) : null;
            if (boat != null) Plugin.Log.LogInfo($"Test range: {d.unitName} on patrol.");
            else Plugin.Log.LogWarning($"Test range: no submarine patrol, {d.unitName} couldn't be launched.");
            return boat;
        }
    }
}
