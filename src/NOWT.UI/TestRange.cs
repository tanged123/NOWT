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

        /// <summary>No more opponents than this at once: each new type also loads its textures and weapons.</summary>
        private const int MostBandits = 8;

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

        private static readonly List<Area> areas = new List<Area>();
        private static readonly List<Aircraft> bandits = new List<Aircraft>();
        private static Mission mission;
        private static MissionManager manager;
        private static float nextTick, nextAmmo;
        private static int banditCount;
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
        public static bool Fighting => bandits.Any(Up) || RangeShips.Fighting || AcesBridge.AcesFlying;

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

        /// <summary>One aircraft of your choice, some number of times. Returns why not, or null once they are up.</summary>
        public static string Dogfight(Opponent o, int count, float skill)
        {
            if (!o.aiFlies) return $"The game's AI can't fly the {o.def.unitName}.";
            picker.Note(o.plane.key);
            return SendIn(Enumerable.Repeat(o, count).ToList(), skill);
        }

        /// <summary>A random fight. Returns why not, or null once they are up.</summary>
        public static string Dogfight(RangeFight kind, List<Opponent> all, int count, float skill)
        {
            string why = WhyNotNow();
            if (why != null) return why; // before picking, so nothing counts as seen
            List<RangePlane> flight = picker.Fight(kind, count, all.Where(o => o.aiFlies).Select(o => o.plane).ToList());
            if (flight.Count == 0) return "No installed aircraft fits that.";
            return SendIn(flight.Select(p => all.First(o => o.plane == p)).ToList(), skill);
        }

        /// <summary>A group of enemy warships. Returns why not, or null once it is on its way.</summary>
        public static string NavalFight(NavalGroup kind, float skill)
        {
            string why = WhyNotNow();
            if (why != null) return why;
            GameManager.GetLocalAircraft(out Aircraft me);
            return RangeShips.Call(kind, picker, me, skill);
        }

        private static string WhyNotNow()
        {
            if (!Flying) return "Take off first.";
            return FactionRegistry.HqFromName(EnemyFaction) == null ? "The enemy side is missing from this mission." : null;
        }

        /// <summary>Opponents fly in head-on from ahead of you, side by side.</summary>
        private static string SendIn(List<Opponent> flight, float skill)
        {
            const float Spacing = 600f;
            string why = WhyNotNow();
            if (why != null) return why;
            if (flight.Count > 0 && flight[0].plane.group == AircraftGroup.Subs) return Hunt(flight, skill); // a fight is all boats or none
            if (bandits.Count(Up) + flight.Count > MostBandits) return "Too many opponents already. End the fights first.";
            GameManager.GetLocalAircraft(out Aircraft me);
            FactionHQ hq = FactionRegistry.HqFromName(EnemyFaction);

            Vector3 ahead = Vector3.ProjectOnPlane(me.transform.forward, Vector3.up).normalized;
            if (ahead == Vector3.zero) ahead = Vector3.forward; // nose straight up or down
            Vector3 side = Vector3.Cross(Vector3.up, ahead);
            GlobalPosition at = me.GlobalPosition();
            Quaternion facing = Quaternion.LookRotation(-ahead);
            float slowest = flight.Min(o => RangePlan.EntrySpeed(o.def.aircraftParameters.maxSpeed)); // together, whatever leads them
            int up = 0;
            for (int i = 0; i < flight.Count; i++)
            {
                AircraftDefinition d = flight[i].def;
                bool helicopter = LikeHelicopter(d);
                Vector3 off = ahead * RangePlan.EntryDistance(slowest) + side * RangePlan.SideOffset(i, flight.Count, Spacing);
                var pos = new GlobalPosition(at.x + off.x, 0f, at.z + off.z);
                pos.y = RangePlan.EntryHeight(at.y, GroundAt(pos), helicopter);
                float speed = RangePlan.EntrySpeed(d.aircraftParameters.maxSpeed);
                Loadout load = LoadoutFor(d, hq, out float fuel, out _);
                Aircraft b = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null, d.unitPrefab, load, fuel,
                    new LiveryKey(d.aircraftParameters.GetRandomLiveryForFaction(hq.faction)), pos, facing, -ahead * speed, null, hq,
                    $"Range opponent {++banditCount}", skill, 1f);
                if (b == null) continue;
                bandits.Add(b);
                up++;
            }
            if (up == 0) return "The game refused to launch them.";
            hq.RpcUpdateTrackingInfo(me.persistentID); // they know where you are
            Plugin.Log.LogInfo($"Test range: dogfight, {string.Join(", ", flight.GroupBy(o => o.def).Select(g => $"{g.Count()} x {g.Key.unitName}"))}, skill {skill}.");
            return null;
        }

        /// <summary>
        /// Submarines, in the deep water nearest to a place ahead of you. They dive at once, so your side is told where they went down.
        /// </summary>
        private static string Hunt(List<Opponent> boats, float skill)
        {
            const float Ahead = 8000f, Spacing = 2500f;
            if (bandits.Count(Up) + boats.Count > MostBandits) return "Too many opponents already. End the fights first.";
            GameManager.GetLocalAircraft(out Aircraft me);
            FactionHQ hq = FactionRegistry.HqFromName(EnemyFaction);
            Vector3 ahead = Vector3.ProjectOnPlane(me.transform.forward, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, ahead);
            var taken = new List<Vector3>();
            for (int i = 0; i < boats.Count; i++)
            {
                Vector3 near = me.transform.position + ahead * Ahead + side * RangePlan.SideOffset(i, boats.Count, Spacing);
                if (!SubHunt.FindWater(near, taken, out Vector3 at, out float yaw)) continue;
                Aircraft b = SubHunt.Launch(boats[i].def, hq, at, yaw, $"Range submarine {++banditCount}", skill);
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

        /// <summary>Calls a squadron in, one NO Aces High picks for null. Returns why not, or null once it is up.</summary>
        public static string CallAces(object squadron)
        {
            if (!AcesBridge.CanCall) return "NO Aces High can't be asked for a squadron.";
            if (!Flying) return "Take off first.";
            string said = AcesBridge.Call(squadron);
            Plugin.Log.LogInfo($"Test range: aces: {said}");
            return AcesBridge.AcesFlying ? null : said;
        }

        /// <summary>
        /// A squadron of a random modded fighter, or of a superplane at the highest tier, out of the aircraft NO Aces
        /// High's settings let aces fly.
        /// </summary>
        public static string CallRandomAces(bool superplanes, List<Opponent> all)
        {
            if (!Flying) return "Take off first.";
            Opponent o = picker.Fresh(all.Where(x => x.aiFlies && x.plane.modded && AcesBridge.AirframeAllowed(x.def)
                && x.plane.group == (superplanes ? AircraftGroup.Superplanes : AircraftGroup.Fighters)), x => x.plane.key);
            return o == null ? "NO Aces High's settings allow no such aircraft." : CallAces(AcesBridge.NewSquadron(superplanes ? 3 : 0, o.plane.key));
        }

        /// <summary>One of the named squadrons, not one that came lately.</summary>
        public static string CallNamedAces(List<object> named)
        {
            if (!Flying) return "Take off first.";
            object def = picker.Fresh(named, d => "squadron " + AcesBridge.Get<string>(d, "Squadron"));
            return def == null ? "No named squadron can fly here." : CallAces(def);
        }

        /// <summary>Takes every opponent, warship and ace away.</summary>
        public static void EndFights()
        {
            foreach (Aircraft b in bandits) if (Up(b)) Remove(b);
            bandits.Clear();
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
