using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NOWT.UI
{
    /// <summary>
    /// Groups of enemy warships to fight in the test range, called from its menu. Unlike the range's targets they are
    /// armed, sail for your side and don't come back once sunk. They are ship types the mission already places, so nothing
    /// is used that the range hasn't been set up for, and each type floats at the height the mission gives it. The ships
    /// that fly are called one at a time, for either side.
    /// </summary>
    internal static class RangeShips
    {
        private const int Most = 8; // afloat at once: ships are the costliest units in the game
        private const float Ahead = 15000f, NotNearer = 9000f, Reach = 30000f, FromOthers = 2500f; // m

        private class Kind
        {
            public ShipDefinition def;
            public float height; // of its origin above the sea
            public RangeShip ship;
        }

        private class Order
        {
            public Kind kind;
            public GlobalPosition at;
            public Quaternion facing;
            public float skill;
        }

        private static readonly List<Ship> ships = new List<Ship>();
        private static readonly Queue<Order> toCome = new Queue<Order>();
        private static List<Kind> kinds;
        private static int launched;

        private static bool Up(Ship s) => s != null && !s.disabled;

        public static bool Fighting => toCome.Count > 0 || ships.Any(Up);

        public static void Forget()
        {
            ships.Clear();
            toCome.Clear();
            kinds = null;
        }

        /// <summary>The mission has the ships for it.</summary>
        public static bool Can(NavalGroup kind) =>
            NavalGroups.Pick(kind, Kinds.Select(k => k.ship).ToList(), new RangePicker(new System.Random())).Count > 0;

        /// <summary>The mission's enemy warships that have weapons, none of them nuclear.</summary>
        private static List<Kind> Kinds
        {
            get
            {
                if (kinds != null) return kinds;
                kinds = new List<Kind>();
                foreach (SavedShip s in MissionManager.CurrentMission.ships)
                {
                    if (s.faction != TestRange.EnemyFaction || kinds.Any(k => k.def.jsonKey == s.type)) continue;
                    if (!Encyclopedia.Lookup.TryGetValue(s.type, out UnitDefinition u) || !(u is ShipDefinition d) || d.unitPrefab == null) continue;
                    List<WeaponStation> arms = d.unitPrefab.GetComponent<Ship>()?.weaponStations;
                    if (arms == null || !arms.Exists(w => w?.WeaponInfo != null && !w.Cargo) || arms.Exists(w => w?.WeaponInfo != null && w.WeaponInfo.nuclear)) continue;
                    UnitKind kind = UnitGroups.Ship(ModCompat.ModpackBalance.UnitFactsOf(d.jsonKey).Kind, d.unitName, d.shipType.ToString());
                    kinds.Add(new Kind { def = d, height = s.globalPosition.y, ship = new RangeShip { key = d.jsonKey, group = kind.group } });
                }
                return kinds;
            }
        }

        /// <summary>Orders a group to the deep water nearest to 15 km ahead of you. Returns why not, or null once it is on its way.</summary>
        public static string Call(NavalGroup kind, RangePicker picker, Aircraft me, float skill)
        {
            if (ships.Count(Up) + toCome.Count + NavalGroups.Size(kind) > Most) return "Too many ships already. End the fights first.";
            Vector3 mine = me.transform.position;
            Vector3 ahead = Vector3.ProjectOnPlane(me.transform.forward, Vector3.up).normalized;
            if (ahead == Vector3.zero) ahead = Vector3.forward;
            int size = NavalGroups.Size(kind);
            List<Vector3> others = UnitRegistry.allUnits.OfType<Ship>().Where(Up).Select(s => s.transform.position).ToList();
            bool Usable(Vector3 p)
            {
                if (Flat(p, mine) < NotNearer) return false;
                Quaternion f = Facing(p, mine);
                return Enumerable.Range(0, size).Select(i => Station(p, f, i))
                    .All(at => DeepWater.Around(at, 500f) && others.All(o => Flat(o, at) > FromOthers));
            }
            if (!DeepWater.Find(mine + ahead * Ahead, Reach, Usable, out Vector3 middle)) return "No room for ships near here.";

            List<RangeShip> group = NavalGroups.Pick(kind, Kinds.Select(k => k.ship).ToList(), picker);
            if (group.Count == 0) return "This mission has no ships for that.";
            Quaternion facing = Facing(middle, mine);
            for (int i = 0; i < group.Count; i++)
            {
                Kind k = Kinds.First(x => x.ship == group[i]);
                GlobalPosition at = Station(middle, facing, i).ToGlobalPosition();
                at.y = k.height;
                toCome.Enqueue(new Order { kind = k, at = at, facing = facing, skill = skill });
            }
            Plugin.Log.LogInfo($"Test range: naval group, {string.Join(", ", toCome.GroupBy(o => o.kind).Select(g => $"{g.Count()} x {g.Key.def.unitName}"))}, "
                + $"{Flat(middle, mine) / 1000f:0} km away, skill {skill}.");
            return null;
        }

        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        private static Quaternion Facing(Vector3 from, Vector3 to) => Quaternion.LookRotation(Vector3.ProjectOnPlane(to - from, Vector3.up));

        private static Vector3 Station(Vector3 middle, Quaternion facing, int i)
        {
            NavalGroups.Station(i, out float side, out float ahead);
            return middle + facing * new Vector3(side, 0f, ahead);
        }

        public static bool Has(UnitDefinition d) => ships.Any(s => Up(s) && s.definition == d);

        /// <summary>Puts one of the ships that fly in the air at once. Returns why not, or null once it is up.</summary>
        public static string CallFlying(ShipDefinition d, GlobalPosition at, Quaternion facing, FactionHQ side, float skill)
        {
            try
            {
                Ship ship = Launch(d, at, facing, side, "Range flying ship", skill);
                if (GameManager.GetLocalHQ(out FactionHQ mine) && side != mine) mine.RpcUpdateTrackingInfo(ship.persistentID);
                return null;
            }
            catch (Exception e) // one broken mod
            {
                Plugin.Log.LogWarning($"Test range: {d.unitName} can't join: {e}");
                return "The game refused to launch it.";
            }
        }

        private static Ship Launch(ShipDefinition d, GlobalPosition at, Quaternion facing, FactionHQ side, string name, float skill)
        {
            Ship ship = NetworkSceneSingleton<Spawner>.i.SpawnShip(d.unitPrefab, at, facing, side, $"{name} {++launched}", skill, holdPosition: false);
            ships.Add(ship);
            Physics.SyncTransforms(); // until then a new ship is at the origin for the physics
            return ship;
        }

        /// <summary>One ship at a time joins, or a whole group in one frame would stutter.</summary>
        public static void Step()
        {
            ships.RemoveAll(s => s == null);
            if (toCome.Count == 0) return;
            Order o = toCome.Dequeue();
            try
            {
                Ship ship = Launch(o.kind.def, o.at, o.facing, FactionRegistry.HqFromName(TestRange.EnemyFaction), "Range warship", o.skill);
                if (GameManager.GetLocalHQ(out FactionHQ mine)) mine.RpcUpdateTrackingInfo(ship.persistentID);
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Test range: {o.kind.def.unitName} can't join: {e.Message}"); } // one broken mod
        }

        /// <summary>Takes them all away, wrecks too.</summary>
        public static void End()
        {
            toCome.Clear();
            foreach (Ship s in ships)
                if (Up(s)) TestRange.Remove(s);
                else if (s != null) Object.Destroy(s.gameObject);
            ships.Clear();
        }
    }
}
