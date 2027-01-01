using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NOWT.UI
{
    /// <summary>
    /// Runs the Modpack Test Range mission (single player only; nothing here happens in any other mission). The mission
    /// file places each area the first time you come near it, which it can do only once. This does the rest: destroyed
    /// targets come back, areas you have left are cleared away until you return, targets have no ammunition unless you
    /// ask for it, and opponents and aces fly in when called from <see cref="TestRangeScreen"/>. The rules are in
    /// <see cref="RangePlan"/>.
    /// </summary>
    internal static class TestRange
    {
        internal const string EnemyFaction = "Primeva";
        private const float TickEvery = 0.25f, AmmoEvery = 0.5f; // s; ammunition often, or a returning gun gets a shot off

        /// <summary>No more opponents than this at once, as many as NO Aces High puts into one squadron.</summary>
        public const int MostBandits = AceRoster.Most;

        /// <summary>No more submarines than this in one hunt: each needs deep water of its own nearby.</summary>
        public const int MostBoats = 4;

        /// <summary>Weapons this good against aircraft (0..1) count as air-to-air.</summary>
        private const float GoodAntiAir = 0.5f;

        /// <summary>An installed aircraft as an opponent.</summary>
        internal sealed class Opponent
        {
            public AircraftDefinition def;
            public RangePlane plane;
            public bool aiFlies, armed;
        }

        private class Target
        {
            public SavedUnit saved;
            public readonly RangeRespawn respawn = new RangeRespawn();
            public bool Alive => saved.Unit != null && !saved.Unit.disabled;
        }

        private class Area
        {
            public string id;
            public Vector2 middle;
            public readonly RangeArea plan = new RangeArea();
            public readonly List<Target> targets = new List<Target>();
        }

        /// <summary>An aircraft of a flight that has been called, and where it was to be at the call.</summary>
        private class Entry
        {
            public bool friendly;
            public AircraftDefinition def;
            public GlobalPosition at;
            public Quaternion facing;
            public Vector3 velocity;
            public float skill, since;
        }

        private static readonly List<Area> areas = new List<Area>();
        private static readonly List<Aircraft> bandits = new List<Aircraft>();
        private static readonly List<Aircraft> friends = new List<Aircraft>();
        private static readonly Queue<Entry> toCome = new Queue<Entry>(); // of either side, on their way in
        private static Mission mission;
        private static MissionManager manager;
        private static float nextTick, nextAmmo;
        private static int called;
        private static bool failed;

        /// <summary>The range is being played and its menu can be opened.</summary>
        public static bool Active => !failed && GameManager.gameState == GameState.SinglePlayer && !NowtCore.MenuWorld
            && MissionManager.CurrentMission != null && MissionManager.CurrentMission.Name == RangePlan.MissionName
            && NetworkSceneSingleton<Spawner>.i != null;

        /// <summary>Destroyed targets come back.</summary>
        public static bool Respawning = true;

        /// <summary>Every enemy target has ammunition and shoots, not only the live-fire site.</summary>
        public static bool LiveDefences { get; private set; }

        public static bool Flying => GameManager.GetLocalAircraft(out Aircraft ac) && !ac.disabled;
        public static bool Fighting => bandits.Any(Up) || friends.Any(Up) || toCome.Count > 0 || RangeShips.Fighting || AcesBridge.AcesFlying;

        private static bool Up(Aircraft a) => a != null && !a.disabled;

        public static void Tick()
        {
            if (!Active)
            {
                if (mission != null) Forget();
                return;
            }
            try
            {
                if (mission != MissionManager.CurrentMission || manager != NetworkSceneSingleton<MissionManager>.i) Begin();
                float now = Time.timeSinceLevelLoad;
                if (now < nextTick) return;
                nextTick = now + TickEvery;
                Run(now);
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Test range error, targets no longer come back this session: {e}");
            }
        }

        private static void Forget()
        {
            mission = null;
            manager = null;
            areas.Clear();
            bandits.Clear();
            friends.Clear();
            toCome.Clear();
            AirStart.Clear();
            RangeSubmarines.Forget();
            RangeShips.Forget();
        }

        private static void Begin()
        {
            Forget();
            mission = MissionManager.CurrentMission;
            manager = NetworkSceneSingleton<MissionManager>.i;
            nextTick = nextAmmo = 0f;
            Respawning = true;
            LiveDefences = false;
            IEnumerable<SavedUnit> units = mission.ships.Cast<SavedUnit>().Concat(mission.vehicles).Concat(mission.buildings);
            foreach (var group in units.GroupBy(u => RangePlan.AreaOf(u.UniqueName)).Where(g => g.Key != null))
            {
                var a = new Area { id = group.Key };
                a.targets.AddRange(group.Select(u => new Target { saved = u }));
                a.middle = new Vector2(group.Average(u => u.globalPosition.x), group.Average(u => u.globalPosition.z));
                areas.Add(a);
            }
            if (AcesBridge.Ready) AcesBridge.SkipNextMission = true; // aces only when called
            Plugin.Log.LogInfo($"Test range: {areas.Count} areas, {areas.Sum(a => a.targets.Count)} targets.");
        }

        private static void Run(float now)
        {
            Vector2? me = null;
            if (GameManager.GetLocalAircraft(out Aircraft ac) && !ac.disabled)
            {
                GlobalPosition p = ac.GlobalPosition();
                me = new Vector2(p.x, p.z);
            }
            bool spawned = false; // one a tick: a whole fleet in one frame would stutter
            foreach (Area a in areas)
            {
                if (a.id != RangePlan.HomeArea && a.targets.All(t => t.saved.HasSpawned))
                {
                    RangeArea.Change c = a.plan.Step(me is Vector2 m ? Vector2.Distance(m, a.middle) : (float?)null, now);
                    if (c == RangeArea.Change.Clear) foreach (Target t in a.targets) Remove(t.saved.Unit);
                    if (c == RangeArea.Change.Return) foreach (Target t in a.targets) t.respawn.AtOnce();
                }
                if (a.plan.Cleared) continue;
                foreach (Target t in a.targets)
                {
                    if (!t.saved.HasSpawned || !t.respawn.Due(t.Alive, Respawning, now) || spawned) continue;
                    if (t.saved.Unit != null) { Object.Destroy(t.saved.Unit.gameObject); continue; } // the wreck first, the new one next tick
                    Respawn(t.saved);
                    spawned = true;
                }
            }
            RangeSubmarines.Step(me, now);
            if (!spawned && toCome.Count > 0) { SendNext(); spawned = true; }
            if (!spawned) RangeShips.Step();
            if (now >= nextAmmo)
            {
                nextAmmo = now + AmmoEvery;
                foreach (Aircraft boat in RangeSubmarines.Boats) SetArmed(boat, LiveDefences);
                foreach (Area a in areas)
                {
                    if (a.id == RangePlan.LiveArea || a.plan.Cleared) continue;
                    foreach (Target t in a.targets) if (t.Alive && t.saved.faction == EnemyFaction) SetArmed(t.saved.Unit, LiveDefences);
                }
            }
            bandits.RemoveAll(b => b == null);
            friends.RemoveAll(f => f == null);
        }

        // ---------- targets ----------

        private static readonly AccessTools.FieldRef<Dictionary<string, Unit>> Names =
            AccessTools.StaticFieldRefAccess<Dictionary<string, Unit>>(AccessTools.Field(typeof(UnitRegistry), "uniqueNameLookup"));

        private static void Respawn(SavedUnit u)
        {
            // the game never takes a destroyed unit's name off its list, and refuses the new unit's while it is there
            if (Names().TryGetValue(u.UniqueName, out Unit old) && old == null) Names().Remove(u.UniqueName);
            NetworkSceneSingleton<Spawner>.i.SpawnSavedUnit(u);
            Physics.SyncTransforms(); // as the game does: until then a new ship is at the origin for the physics
        }

        internal static void Remove(Unit u)
        {
            if (u == null) return;
            u.DisableUnit();
            Object.Destroy(u.gameObject, 2f); // as the game removes units
        }

        private static void SetArmed(Unit u, bool armed)
        {
            for (int i = 0; i < u.weaponStations.Count; i++)
            {
                WeaponStation ws = u.weaponStations[i];
                if (ws == null || ws.Ammo > 0 == armed) continue; // armed: refilled once empty
                float level = armed ? 1f : 0f;
                ws.SetAmmoLevel(level);
                u.RpcSetStationAmmoLevel((byte)i, level);
            }
        }

        public static void SetLiveDefences(bool on)
        {
            LiveDefences = on;
            nextAmmo = 0f;
        }

        /// <summary>Every target in the areas that are up is replaced with a fresh one.</summary>
        public static void ResetTargets()
        {
            foreach (Area a in areas)
            {
                if (a.id == RangePlan.HomeArea || a.plan.Cleared) continue; // not the deck you may be standing on
                foreach (Target t in a.targets)
                {
                    if (!t.saved.HasSpawned || t.saved.faction != EnemyFaction) continue;
                    if (t.Alive) t.saved.Unit.DisableUnit();
                    t.respawn.AtOnce();
                }
            }
            RangeSubmarines.Reset();
        }

        // ---------- fights ----------

        private static readonly RangePicker picker = new RangePicker(new System.Random());

        /// <summary>Every installed aircraft, by hangar group and name.</summary>
        public static List<Opponent> Opponents()
        {
            var list = new List<Opponent>();
            foreach (AircraftDefinition d in Encyclopedia.i.aircraft)
            {
                // NotAllowed, as the hangar asks: the modpack hides variants there while missions may still place them
                if (d == null || d.unitPrefab == null || d.aircraftParameters == null || d.NotAllowed(false)) continue;
                try
                {
                    Loadout load = LoadoutFor(d, null, out _, out bool airToAir);
                    AircraftGroup group = AircraftSorting.GroupOf(d);
                    list.Add(new Opponent
                    {
                        def = d,
                        plane = new RangePlane { key = d.jsonKey, group = group, modded = RangePicker.IsModded(d.jsonKey), airToAir = airToAir },
                        aiFlies = group == AircraftGroup.Subs ? SubHunt.Ready : AiFlies(d),
                        armed = Weapons(load).Any(),
                    });
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Test range: {d.unitName} can't be an opponent: {e.Message}"); } // one broken mod
            }
            return list.OrderBy(o => o.plane.group).ThenBy(o => o.def.unitName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>The game has an AI for its kind of pilot, and it has the autopilot that AI steers with.</summary>
        private static bool AiFlies(AircraftDefinition d)
        {
            Pilot[] pilots = d.unitPrefab.GetComponent<Aircraft>().pilots;
            return pilots != null && pilots.Length > 0 && pilots[0] != null && pilots[0].pilotType != Pilot.PilotType.VTOL
                && d.unitPrefab.GetComponentInChildren<Autopilot>(true) != null;
        }

        private static IEnumerable<WeaponMount> Weapons(Loadout l) =>
            l.mounts.Where(m => m.MountType == MountType.Weapon && m.WeaponMount != null && m.WeaponMount.info != null
                && (m.WeaponMount.info.missile || m.WeaponMount.info.gun || m.WeaponMount.info.bomb || m.WeaponMount.info.energy)).Select(m => m.WeaponMount);

        private static float AntiAir(Loadout l) => Weapons(l).Sum(w => w.info.effectiveness.antiAir);

        /// <summary>
        /// What it carries into a fight: its standard loadout that is best against aircraft, else air-to-air weapons
        /// picked from its own lists (several mods have no standard loadouts), else any standard loadout with weapons,
        /// else nothing. Never nuclear, and with <paramref name="noBigBursts"/> none of the superplanes' burst missiles
        /// either, which fill the sky with light.
        /// </summary>
        internal static Loadout LoadoutFor(AircraftDefinition d, FactionHQ hq, out float fuel, out bool airToAir, bool noBigBursts = false)
        {
            WeaponManager wm = d.unitPrefab.GetComponent<Aircraft>().weaponManager;
            List<StandardLoadout> standard = (d.aircraftParameters.StandardLoadouts ?? new StandardLoadout[0])
                .Where(l => l != null && !l.disabled && l.loadout != null && Weapons(l.loadout).Any() && !Weapons(l.loadout).Any(w => TooBig(w, noBigBursts))
                    && l.loadout.mounts.All(m => m.MountType != MountType.Cargo) && (hq == null || l.AllowedByHQ(wm, hq)))
                .OrderByDescending(l => AntiAir(l.loadout)).ToList();
            fuel = 0.7f;
            airToAir = true;
            StandardLoadout best = standard.FirstOrDefault();
            if (best != null && AntiAir(best.loadout) >= GoodAntiAir) { fuel = Mathf.Max(best.FuelRatio, 0.5f); return best.loadout; }
            Loadout own = AirToAirFrom(wm, hq, noBigBursts);
            if (Weapons(own).Any()) return own;
            airToAir = false;
            if (best == null) return own; // empty pylons
            fuel = Mathf.Max(best.FuelRatio, 0.5f);
            return best.loadout;
        }

        /// <summary>Nuclear or, if asked, a burst missile: the pack's MPBM, whose yield is in kilotons.</summary>
        private static bool TooBig(WeaponMount w, bool noBigBursts) =>
            w.info.nuclear || noBigBursts && (w.name.Contains("MPBM") || (w.info.weaponName ?? "").Contains("kt)"));

        /// <summary>On each pylon the weapon it may carry that is best against aircraft, if any is good.</summary>
        private static Loadout AirToAirFrom(WeaponManager wm, FactionHQ hq, bool noBigBursts)
        {
            HardpointSet[] sets = wm.hardpointSets;
            var load = new Loadout(Enumerable.Repeat(Loadout.Mount.Empty, sets.Length).ToList());
            for (int i = 0; i < sets.Length; i++)
            {
                HardpointSet set = sets[i];
                if (set.BlockedByOtherHardpoint(load)) continue;
                bool blocksOther = false;
                for (int k = 0; k < i; k++) blocksOther |= load.mounts[k].MountType != MountType.Empty && sets[k].precludingHardpointSets.Contains((byte)i);
                if (blocksOther) continue;
                WeaponMount best = set.weaponOptions
                    .Where(w => w != null && w.info != null && !w.Cargo && w.IsAllowed(false) && !TooBig(w, noBigBursts) && (w.info.missile || w.info.gun)
                        && w.info.effectiveness.antiAir >= GoodAntiAir && (hq == null || !hq.restrictedWeapons.Contains(w.name)))
                    .OrderByDescending(w => w.info.effectiveness.antiAir * (w.info.missile ? Mathf.Clamp(w.ammo, 1, 6) : 1)).FirstOrDefault();
                if (best != null) load.mounts[i] = new Loadout.Mount(best);
            }
            return load;
        }

        /// <summary>One aircraft of your choice, some number of times, against you or on your side. Returns why not, or null once they are up.</summary>
        public static string Dogfight(Opponent o, int count, float skill, bool friendly)
        {
            if (!o.aiFlies) return $"The game's AI can't fly the {o.def.unitName}.";
            picker.Note(o.plane.key);
            return SendIn(Enumerable.Repeat(o, count).ToList(), skill, friendly);
        }

        /// <summary>A random flight, against you or on your side. Returns why not, or null once it is up.</summary>
        public static string Dogfight(RangeFight kind, List<Opponent> all, int count, float skill, bool friendly)
        {
            string why = WhyNotNow();
            if (why != null) return why; // before picking, so nothing counts as seen
            List<RangePlane> flight = picker.Fight(kind, count, all.Where(o => o.aiFlies).Select(o => o.plane).ToList());
            if (flight.Count == 0) return "No installed aircraft fits that.";
            return SendIn(flight.Select(p => all.First(o => o.plane == p)).ToList(), skill, friendly);
        }

        /// <summary>A group of enemy warships. Returns why not, or null once it is on its way.</summary>
        public static string NavalFight(NavalGroup kind, float skill)
        {
            string why = WhyNotNow();
            if (why != null) return why;
            GameManager.GetLocalAircraft(out Aircraft me);
            return RangeShips.Call(kind, picker, me, skill);
        }

        private static FactionHQ Theirs => FactionRegistry.HqFromName(EnemyFaction);
        private static FactionHQ Mine => GameManager.GetLocalHQ(out FactionHQ hq) ? hq : null;

        private static string WhyNotNow()
        {
            if (!Flying) return "Take off first.";
            if (Mine == null) return "You are on no side.";
            return Theirs == null ? "The enemy side is missing from this mission." : null;
        }

        /// <summary>Opponents fly in head-on from ahead of you, side by side. Friends come up from behind you, heading your way.</summary>
        private static string SendIn(List<Opponent> flight, float skill, bool friendly)
        {
            const float Spacing = 600f, FriendsBehind = 2000f;
            string why = WhyNotNow();
            if (why != null) return why;
            if (flight.Count > 0 && flight[0].plane.group == AircraftGroup.Subs) return Hunt(flight, skill); // a fight is all boats or none
            if ((friendly ? friends : bandits).Count(Up) + toCome.Count(e => e.friendly == friendly) + flight.Count > MostBandits)
                return friendly ? "Too many friends already. End the fights first." : "Too many opponents already. End the fights first.";
            GameManager.GetLocalAircraft(out Aircraft me);

            Vector3 ahead = Vector3.ProjectOnPlane(me.transform.forward, Vector3.up).normalized;
            if (ahead == Vector3.zero) ahead = Vector3.forward; // nose straight up or down
            Vector3 side = Vector3.Cross(Vector3.up, ahead);
            GlobalPosition at = me.GlobalPosition();
            Vector3 course = friendly ? ahead : -ahead;
            float slowest = flight.Min(o => RangePlan.EntrySpeed(o.def.aircraftParameters.maxSpeed)); // together, whatever leads them
            bool first = toCome.Count == 0;
            for (int i = 0; i < flight.Count; i++)
            {
                AircraftDefinition d = flight[i].def;
                bool helicopter = LikeHelicopter(d);
                (float aside, float behind) = RangePlan.Slot(i, flight.Count, Spacing);
                Vector3 off = side * aside - course * ((friendly ? FriendsBehind : RangePlan.EntryDistance(slowest)) + behind);
                var pos = new GlobalPosition(at.x + off.x, 0f, at.z + off.z);
                pos.y = RangePlan.EntryHeight(at.y, GroundAt(pos), helicopter);
                toCome.Enqueue(new Entry
                {
                    friendly = friendly, def = d, at = pos, facing = Quaternion.LookRotation(course), skill = skill, since = Time.timeSinceLevelLoad,
                    velocity = course * RangePlan.EntrySpeed(d.aircraftParameters.maxSpeed),
                });
            }
            if (first && !SendNext())
            {
                toCome.Clear();
                return "The game refused to launch them.";
            }
            Plugin.Log.LogInfo($"Test range: {(friendly ? "friends" : "dogfight")}, {string.Join(", ", flight.GroupBy(o => o.def).Select(g => $"{g.Count()} x {g.Key.unitName}"))}, skill {skill}.");
            return null;
        }

        // ---------- flying ships ----------

        /// <summary>
        /// Giants that only the computer flies. The first is an aircraft that the hangar hides, so it is none of the
        /// <see cref="Opponents"/>. To the game the others are ships. Aircraft start from and land on the Aigaion.
        /// </summary>
        private static readonly string[] FlyingShipKeys = { "AC91_Palisade", "P1112_Aigaion", "P1113_Kottos", "P1114_Gyges" };

        public static List<UnitDefinition> FlyingShips() => FlyingShipKeys
            .Select(k => Encyclopedia.Lookup.TryGetValue(k, out UnitDefinition u) ? u : null)
            .Where(d => d != null && d.unitPrefab != null && (d is ShipDefinition || d is AircraftDefinition && d.NotAllowed(false))) // one the hangar offers still needs a pilot
            .ToList();

        /// <summary>It is an airfield in the air, so a friendly one is a place to start from.</summary>
        public static bool IsAirfield(UnitDefinition d) => d is ShipDefinition && d.unitPrefab.GetComponent<Airbase>() != null;

        /// <summary>One flying ship, 20 km ahead of you, or 3 km ahead on your side and further for the longest. Returns why not, or null once it is up.</summary>
        public static string CallFlyingShip(UnitDefinition d, float skill, bool friendly)
        {
            const float Enemy = 20000f, Friend = 3000f, FriendlyShip = 6000f, Speed = 150f, Lowest = 3000f;
            string why = WhyNotNow();
            if (why != null) return why;
            if (bandits.Concat(friends).Any(a => Up(a) && a.definition == d) || toCome.Any(e => e.def == d) || RangeShips.Has(d)) return $"A {d.unitName} is up already. End the fights first.";
            GameManager.GetLocalAircraft(out Aircraft me);
            Vector3 ahead = Vector3.ProjectOnPlane(me.transform.forward, Vector3.up).normalized;
            if (ahead == Vector3.zero) ahead = Vector3.forward; // nose straight up or down
            Vector3 course = friendly ? ahead : Vector3.Cross(Vector3.up, ahead); // it crosses your path, and circles from there
            GlobalPosition at = me.GlobalPosition() + ahead * (!friendly ? Enemy : d is ShipDefinition ? FriendlyShip : Friend);
            at.y = 0f;
            at.y = Mathf.Max(me.GlobalPosition().y, Lowest, GroundAt(at) + 2000f);
            if (d is ShipDefinition ship) why = RangeShips.CallFlying(ship, at, Quaternion.LookRotation(course), friendly ? Mine : Theirs, skill);
            else
            {
                bool first = toCome.Count == 0;
                toCome.Enqueue(new Entry
                {
                    friendly = friendly, def = (AircraftDefinition)d, at = at, facing = Quaternion.LookRotation(course), velocity = course * Speed, skill = skill, since = Time.timeSinceLevelLoad,
                });
                if (first && !SendNext()) why = "The game refused to launch it.";
                if (!friendly) foreach (Aircraft a in bandits.Where(b => Up(b) && b.definition == d)) Mine.RpcUpdateTrackingInfo(a.persistentID); // nobody misses it
            }
            if (why == null) Plugin.Log.LogInfo($"Test range: flying ship, {(friendly ? "friendly" : "enemy")} {d.unitName}, skill {skill}.");
            return why;
        }

        private static List<Aircraft> Flyers(FactionHQ side) => UnitRegistry.allUnits.OfType<Aircraft>().Where(a => Up(a) && a.NetworkHQ == side).ToList();

        /// <summary>
        /// One aircraft at a time joins, or a large flight in one frame would stutter: where it would be by now if it had
        /// started with the first.
        /// </summary>
        private static bool SendNext()
        {
            Entry e = toCome.Dequeue();
            try
            {
                FactionHQ hq = e.friendly ? Mine : Theirs, other = e.friendly ? Theirs : Mine;
                Loadout load = LoadoutFor(e.def, hq, out float fuel, out _);
                Aircraft b = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null, e.def.unitPrefab, load, fuel,
                    new LiveryKey(e.def.aircraftParameters.GetRandomLiveryForFaction(hq.faction)), e.at + e.velocity * (Time.timeSinceLevelLoad - e.since),
                    e.facing, e.velocity, null, hq, $"Range {(e.friendly ? "friend" : "opponent")} {++called}", e.skill, 1f);
                if (b == null) return false;
                (e.friendly ? friends : bandits).Add(b);
                // they know where the other side is; yours hears of them only from friends, who have to find them
                foreach (Aircraft a in Flyers(other)) hq.RpcUpdateTrackingInfo(a.persistentID);
                if (friends.Any(Up)) other.RpcUpdateTrackingInfo(b.persistentID);
                return true;
            }
            catch (Exception x) // one broken mod
            {
                Plugin.Log.LogWarning($"Test range: {e.def.unitName} can't join: {x.Message}");
                return false;
            }
        }

        /// <summary>
        /// Submarines, in the deep water nearest to a place ahead of you. They dive at once, so your side is told where they went down.
        /// </summary>
        private static string Hunt(List<Opponent> boats, float skill)
        {
            const float Ahead = 8000f, Spacing = 2500f;
            boats = boats.Take(MostBoats).ToList();
            if (bandits.Count(Up) + toCome.Count(e => !e.friendly) + boats.Count > MostBandits) return "Too many opponents already. End the fights first.";
            GameManager.GetLocalAircraft(out Aircraft me);
            FactionHQ hq = FactionRegistry.HqFromName(EnemyFaction);
            Vector3 ahead = Vector3.ProjectOnPlane(me.transform.forward, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, ahead);
            var taken = new List<Vector3>();
            for (int i = 0; i < boats.Count; i++)
            {
                Vector3 near = me.transform.position + ahead * Ahead + side * RangePlan.SideOffset(i, boats.Count, Spacing);
                if (!SubHunt.FindWater(near, taken, out Vector3 at, out float yaw)) continue;
                Aircraft b = SubHunt.Launch(boats[i].def, hq, at, yaw, $"Range submarine {++called}", skill);
                if (b == null) continue;
                taken.Add(at);
                bandits.Add(b);
                if (me.NetworkHQ != null) me.NetworkHQ.RpcUpdateTrackingInfo(b.persistentID);
            }
            if (taken.Count == 0) return "No deep water within 30 km.";
            Plugin.Log.LogInfo($"Test range: hunting {taken.Count} x {boats[0].def.unitName}, skill {skill}.");
            return null;
        }

        /// <summary>A helicopter or tiltrotor.</summary>
        internal static bool LikeHelicopter(AircraftDefinition d) =>
            d.unitPrefab.GetComponentInChildren<AutopilotHelo>(true) != null || d.unitPrefab.GetComponentInChildren<AutopilotTiltwing>(true) != null;

        /// <summary>The land's height there (m above the sea), 0 over water.</summary>
        internal static float GroundAt(GlobalPosition p)
        {
            Vector3 at = p.ToLocalPosition();
            return Physics.Linecast(at + Vector3.up * 8000f, at, out RaycastHit hit, PhysicsLayers.StaticsMask) ? hit.point.y - Datum.LocalSeaY : 0f;
        }

        /// <summary>
        /// Calls a squadron in, one NO Aces High picks for null, with this many jets or its own number for 0. Returns why
        /// not, or null once it is up. Friendly aces hunt whatever the other side flies, so they need somebody to hunt.
        /// </summary>
        public static string CallAces(object squadron, int size, bool friendly)
        {
            if (!AcesBridge.CanCall) return "NO Aces High can't be asked for a squadron.";
            string why = WhyNotNow();
            if (why != null) return why;
            if (size > 0 && AcesBridge.CanSize) squadron = AcesBridge.Sized(squadron ?? AcesBridge.Pick(friendly ? Mine : Theirs), size);
            if (friendly) return CallFriendlyAces(squadron);
            string said = AcesBridge.Call(squadron);
            Plugin.Log.LogInfo($"Test range: aces: {said}");
            return AcesBridge.AcesFlying ? null : said;
        }

        private static string CallFriendlyAces(object squadron)
        {
            if (!AcesBridge.CanBefriend) return "This version of NO Aces High can't send aces to your side.";
            GameManager.GetLocalAircraft(out Aircraft me);
            Aircraft target = Flyers(Theirs).OrderBy(a => (a.transform.position - me.transform.position).sqrMagnitude).FirstOrDefault();
            if (target == null) return "No enemy aircraft for them to hunt. Start a fight first.";
            bool up = AcesBridge.CallFriends(squadron ?? AcesBridge.Pick(Mine), target, me);
            Plugin.Log.LogInfo($"Test range: friendly aces {(up ? "launched" : "not launched")} against {target.definition.unitName}.");
            return up ? null : "NO Aces High launched nobody.";
        }

        /// <summary>
        /// A squadron of a random modded fighter, or of a superplane at the highest tier, out of the aircraft NO Aces
        /// High's settings let aces fly.
        /// </summary>
        public static string CallRandomAces(bool superplanes, List<Opponent> all, int size, bool friendly)
        {
            if (!Flying) return "Take off first.";
            Opponent o = picker.Fresh(all.Where(x => x.aiFlies && x.plane.modded && AcesBridge.AirframeAllowed(x.def)
                && x.plane.group == (superplanes ? AircraftGroup.Superplanes : AircraftGroup.Fighters)), x => x.plane.key);
            return o == null ? "NO Aces High's settings allow no such aircraft." : CallAces(AcesBridge.NewSquadron(superplanes ? 3 : 0, o.plane.key), size, friendly);
        }

        /// <summary>One of the named squadrons, not one that came lately.</summary>
        public static string CallNamedAces(List<object> named, int size, bool friendly)
        {
            if (!Flying) return "Take off first.";
            object def = picker.Fresh(named, d => "squadron " + AcesBridge.Get<string>(d, "Squadron"));
            return def == null ? "No named squadron can fly here." : CallAces(def, size, friendly);
        }

        /// <summary>Takes every called aircraft, warship and ace away, of both sides.</summary>
        public static void EndFights()
        {
            foreach (Aircraft a in bandits.Concat(friends)) if (Up(a)) Remove(a);
            bandits.Clear();
            friends.Clear();
            toCome.Clear();
            RangeShips.End();
            AcesBridge.EndCalls();
        }
    }

    /// <summary>
    /// The range has a marker for every area. In flight, on the HUD and the minimap, only the nearest few show; the
    /// full-screen map asks for them another way and keeps them all.
    /// </summary>
    [HarmonyPatch(typeof(MissionPosition), nameof(MissionPosition.GetAllPositionsResults), typeof(Unit), typeof(bool), typeof(List<MissionPosition.PositionResult>))]
    internal static class RangeMarkers
    {
        private const int Shown = 3;

        private static void Postfix(bool includeHidden, List<MissionPosition.PositionResult> results)
        {
            if (includeHidden || results.Count <= Shown || !TestRange.Active) return;
            results.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            results.RemoveRange(Shown, results.Count - Shown);
        }
    }
}
