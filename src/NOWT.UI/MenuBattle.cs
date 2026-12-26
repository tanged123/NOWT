using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace NOWT.UI
{
    /// <summary>
    /// The sea battle behind the main menu. It takes the built-in mission's map, clears its units and stages its own
    /// battles there with whatever ships and fighters are installed: two lines of ships a couple of kilometres apart,
    /// one led by a carrier that launches jets, and fighters over them. When one is decided the next is set up out of sight, the camera (<see cref="MenuCamera"/>)
    /// cuts over to it and the old one is cleared away. Who fights and the rules are in <see cref="MenuBattlePlan"/>.
    /// </summary>
    internal static class MenuBattle
    {
        private const string LeftSide = "Boscali", RightSide = "Primeva";

        private const float TickEvery = 0.25f, TrackEvery = 4f, AmmoEvery = 8f, PlaneEvery = 6f, ReportEvery = 60f;

        /// <summary>A new battle's ships come this far apart in time (s), so none is a noticeable hitch. The first battle's come at once, under the curtain.</summary>
        private const float ShipEvery = 1.5f;

        /// <summary>A new battle runs this long (s) out of sight, so the camera finds it already shooting.</summary>
        private const float Settle = 12f;

        /// <summary>Fighters per side.</summary>
        private const int PlanesPerSide = 4;

        /// <summary>Between a carrier's launches (s); its hangars take their own time as well.</summary>
        private const float LaunchEvery = 8f;

        /// <summary>A jet still on deck after this long (s) is stuck: it goes, and its type isn't launched again.</summary>
        private const float StuckAfter = 120f;

        /// <summary>The sides exist about half a second after the world is there; longer than this (s) and something is wrong.</summary>
        private const float LongestWait = 8f;

        /// <summary>Missiles left in a ship's launchers, as a share of a full load: a salvo now and then, not two hundred at once.</summary>
        private const float FewMissiles = 0.06f;

        /// <summary>A menu left open: about two hours of new battles, then the last one's survivors just sail on.</summary>
        private const int MostBattles = 15;

        /// <summary>A new battle is this far (m) from the last. No further if possible: the game's joints strain far from the camera.</summary>
        private const float FarAway = 12000f, TooFar = 22000f;

        /// <summary>Open, deep water on Terrain_naval (x, z in m), east and west; the way there is checked before use.</summary>
        private static readonly Vector2[] Sites =
        {
            new Vector2(40942, -36095), new Vector2(42861, -37289), new Vector2(26196, -40227), new Vector2(21848, -44494), new Vector2(30325, -26970),
            new Vector2(-44692, -36468), new Vector2(-39632, -38577), new Vector2(-45787, -40423), new Vector2(-35019, -34318), new Vector2(-31763, -37661),
        };

        internal sealed class Side
        {
            public FactionHQ hq;
            public float sign; // -1 the left line, 1 the right one
            public Queue<ShipDefinition> toCome;
            public int placed;
            public TestRange.Opponent plane;
            public float nextLaunch;
            public int launched;
            public readonly List<Ship> ships = new List<Ship>();
            public readonly List<Aircraft> planes = new List<Aircraft>();

            public int Afloat => ships.Count(Up);

            /// <summary>Its first ship with a working flight deck, if any.</summary>
            public Ship Carrier => ships.FirstOrDefault(s => Up(s) && s.GetAirbase() != null && !s.GetAirbase().disabled);
        }

        /// <summary>A jet that came up on a carrier's deck.</summary>
        internal sealed class Launch
        {
            public Aircraft plane;
            public Ship from;
            public float at, offAt = -1f, height; // height: over the ship's origin, on deck
            public bool Off => offAt >= 0f;
        }

        internal sealed class Battle
        {
            public string name;
            public Vector2 site;
            public float heading;
            public float nextShip, nextPlane, lastShipAt, shownAt = -1f;
            public Side left, right;

            public IEnumerable<Side> Sides { get { yield return left; yield return right; } }
            public bool Assembled => left.toCome.Count + right.toCome.Count == 0;
            public Vector3 Ahead => Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            public Vector3 Right => Quaternion.Euler(0f, heading, 0f) * Vector3.right;
        }

        private static readonly RangePicker picker = new RangePicker(new System.Random()); // kept, so a menu visit doesn't repeat the last
        private static readonly Queue<Unit> toClear = new Queue<Unit>();
        private static readonly List<Launch> launches = new List<Launch>();
        private static readonly HashSet<string> grounded = new HashSet<string>(); // types that got stuck on a deck
        private static readonly HashSet<Unit> rationed = new HashSet<Unit>();
        private static readonly Dictionary<Unit, float> heat = new Dictionary<Unit, float>();
        private static Battle current, next;
        private static List<TestRange.Opponent> fighters;
        private static float started, nextTick, nextTrack, nextAmmo, nextReport;
        private static int battles, names, frames;

        /// <summary>The battle on screen, null while there is none (yet).</summary>
        internal static Battle Current => current;

        /// <summary>The mission was cleared for a battle, and it hasn't failed.</summary>
        internal static bool Running { get; private set; }

        /// <summary>
        /// It went wrong, so there may be nothing to see but water. MainMenuWorld then loads the game's own mission as it
        /// is, for the rest of the session.
        /// </summary>
        internal static bool Failed { get; private set; }

        internal static void Fail(string why)
        {
            Running = false;
            if (Failed) return;
            Failed = true;
            Plugin.Log.LogError($"Main menu battle failed, the game's own mission takes its place: {why}");
        }

        /// <summary>No battle this time.</summary>
        internal static void Skip() => Running = false;

        /// <summary>The first battle's ships are all there.</summary>
        internal static bool Ready => current != null && current.Assembled;

        internal static bool Up(Unit u) => u != null && !u.disabled;

        // ---------- the mission ----------

        /// <summary>
        /// Empties the mission before it starts: only its map, sides and airbases stay. The mission is this session's
        /// copy, the game's file isn't touched.
        /// </summary>
        public static void Prepare(Mission m)
        {
            Running = false;
            m.aircraft.Clear();
            m.vehicles.Clear();
            m.ships.Clear();
            m.buildings.Clear();
            m.scenery.Clear();
            m.containers.Clear();
            m.missiles.Clear();
            m.pilots.Clear();
            m.unitGroups.Clear();
            m.outcomes.Clear();
            m.objectives.Clear();
            SavedObjective start = SavedObjective.CreateSavedObjective(ObjectiveType.None, MissionObjectivesFactory.MissionStartName);
            start.Hidden = true;
            m.objectives.Add(start);

            m.airbases.RemoveAll(a => a.IsAttached()); // the carriers' decks, gone with them
            // a fighter whose side has no airbase bails out as soon as it runs out of targets
            if (!m.airbases.Any(a => a.faction == LeftSide && !a.Disabled)) GiveAirbase(m, "SW Airbase", LeftSide, new Vector3(-74591.8f, 12.5f, -28639.4f));
            if (!m.airbases.Any(a => a.faction == RightSide && !a.Disabled)) GiveAirbase(m, "SE Airbase", RightSide, new Vector3(74648f, 0f, -28520f));

            foreach (MissionFaction f in m.factions)
            {
                f.AIAircraftLimit = 0; // the game launches none of its own
                f.addAIPerEnemyPlayer = 0f;
                f.startingWarheads = f.reserveWarheads = 0;
                f.supplies.Clear();
            }
            m.missionSettings.nuclearEscalationThreshold = m.missionSettings.strategicEscalationThreshold = 1e9f; // never nuclear
            m.missionSettings.wrecksMaxNumber = 10;
            m.missionSettings.wrecksDecayTime = 60f;

            float[] hours = { 6.8f, 8.5f, 11f, 15f, 17f, 18f }; // no night: the menu's world should be seen
            m.environment.timeOfDay = hours[Random.Range(0, hours.Length)];
            m.environment.timeFactor = 0f;
            m.environment.weatherIntensity = Random.Range(0f, 0.35f);
            Running = true;
        }

        private static void GiveAirbase(Mission m, string name, string side, Vector3 centre)
        {
            m.airbases.RemoveAll(a => a.UniqueName == name);
            var at = new GlobalPosition(centre.x, centre.y, centre.z);
            m.airbases.Add(new SavedAirbase
            {
                IsOverride = true, UniqueName = name, DisplayName = name, faction = side, Capturable = false, Center = at, SelectionPosition = at,
            });
        }

        // ---------- running it ----------

        /// <summary>The world is up.</summary>
        public static void Begin()
        {
            Forget();
            started = Time.unscaledTime;
            nextTick = nextTrack = nextAmmo = 0f;
            nextReport = Time.unscaledTime + ReportEvery;
            frames = Time.frameCount;
        }

        /// <summary>The world is gone, and everything in it.</summary>
        public static void Forget()
        {
            current = next = null;
            fighters = null;
            battles = 0;
            toClear.Clear();
            launches.Clear();
            rationed.Clear();
            heat.Clear();
            MenuCamera.Reset();
        }

        public static void Tick()
        {
            if (!Running || NetworkSceneSingleton<Spawner>.i == null) return;
            try
            {
                if (current == null && !SidesThere())
                {
                    if (Time.unscaledTime - started > LongestWait) Fail("the mission didn't start");
                    return;
                }
                if (current == null) current = Plan(null) ?? throw new InvalidOperationException("no ships or no open water");
                if (!current.Assembled) { PlaceShip(current); return; } // one a frame, still under the curtain
                float now = Time.timeSinceLevelLoad;
                if (now < nextTick) return;
                nextTick = now + TickEvery;
                if (current.shownAt < 0f) current.shownAt = now;
                Run(now);
            }
            catch (Exception e) { Fail(e.ToString()); }
        }

        /// <summary>The mission is under way and both sides are known. The world shows a few frames before that.</summary>
        private static bool SidesThere() => MissionManager.IsRunning
            && FactionRegistry.FactionFromName(LeftSide) != null && FactionRegistry.FactionFromName(RightSide) != null;

        private static void Run(float now)
        {
            if (toClear.Count > 0) TestRange.Remove(toClear.Dequeue());

            if (next == null && battles < MostBattles && MenuBattlePlan.Over(now - current.shownAt, current.left.Afloat, current.right.Afloat))
            {
                next = Plan(current);
                if (next == null) battles = MostBattles; // nowhere to go: stay
            }
            if (next != null)
            {
                if (!next.Assembled)
                {
                    if (now >= next.nextShip) { PlaceShip(next); next.nextShip = now + ShipEvery; next.lastShipAt = now; }
                }
                else if (now - next.lastShipAt > Settle || current.left.Afloat + current.right.Afloat == 0) CutToNext(now);
            }

            WatchDecks(now);
            foreach (Side s in current.Sides) if (now >= s.nextLaunch) LaunchFrom(s, now);
            if (now >= current.nextPlane)
            {
                current.nextPlane = now + PlaneEvery;
                SendPlane(current);
            }
            if (now >= nextTrack)
            {
                nextTrack = now + TrackEvery;
                Track(current);
                if (next != null) Track(next);
                foreach (Unit u in heat.Keys.ToList()) heat[u] *= 0.8f; // what was hit lately counts, not long ago
            }
            if (now >= nextAmmo)
            {
                nextAmmo = now + AmmoEvery;
                foreach (Battle b in new[] { current, next })
                    if (b != null) foreach (Side s in b.Sides) foreach (Ship ship in s.ships) if (Up(ship)) Ration(ship);
            }
            Report();
        }

        private static void CutToNext(float now)
        {
            foreach (Side s in current.Sides)
            {
                foreach (Ship u in s.ships) if (u != null) toClear.Enqueue(u);
                foreach (Aircraft u in s.planes) if (u != null) toClear.Enqueue(u);
            }
            current = next;
            next = null;
            current.shownAt = now;
            launches.Clear();
            rationed.RemoveWhere(u => u == null);
            foreach (Unit gone in heat.Keys.Where(u => u == null).ToList()) heat.Remove(gone);
            MenuCamera.Open();
        }

        // ---------- setting one up ----------

        private static Battle Plan(Battle from)
        {
            Dictionary<string, ShipDefinition> ships = Encyclopedia.i.ships.Where(d => d != null && d.unitPrefab != null && !string.IsNullOrEmpty(d.jsonKey))
                .GroupBy(d => d.jsonKey).ToDictionary(g => g.Key, g => g.First());
            MenuCast cast = MenuBattlePlan.Next(ships.Keys, picker, first: from == null);
            if (cast == null || !FindSite(from, out Vector2 site, out float heading)) return null;
            var b = new Battle { name = cast.name, site = site, heading = heading };
            b.left = NewSide(LeftSide, -1f, cast.left.Select(k => ships[k]));
            b.right = NewSide(RightSide, 1f, cast.right.Select(k => ships[k]));
            battles++;
            Plugin.Log.LogInfo($"Main menu battle {battles}: {cast.name}, {string.Join(", ", cast.left)} against {string.Join(", ", cast.right)}, "
                               + $"at {site.x:0}, {site.y:0} heading {heading:0}");
            return b;
        }

        private static Side NewSide(string faction, float sign, IEnumerable<ShipDefinition> ships)
        {
            FactionHQ hq = FactionRegistry.HqFromName(faction) ?? throw new InvalidOperationException($"no side {faction} in the mission");
            return new Side { hq = hq, sign = sign, toCome = new Queue<ShipDefinition>(ships) };
        }

        /// <summary>A place with deep water all along both lines' way, in some direction.</summary>
        private static bool FindSite(Battle from, out Vector2 site, out float heading)
        {
            foreach (Vector2 at in Sites.OrderBy(p => (from != null && Vector2.Distance(p, from.site) > TooFar ? 1f : 0f) + Random.value * 0.9f))
            {
                if (from != null && Vector2.Distance(at, from.site) < FarAway) continue;
                float first = Random.Range(0, 12) * 30f;
                for (int i = 0; i < 12; i++)
                {
                    float h = (first + i * 30f) % 360f;
                    if (!DeepAlong(at, h)) continue;
                    site = at;
                    heading = h;
                    return true;
                }
            }
            site = default;
            heading = 0f;
            return false;
        }

        private static bool DeepAlong(Vector2 at, float heading)
        {
            const float Behind = 1800f, Before = 7500f, Step = 700f, Aside = MenuBattlePlan.HalfGap + 400f;
            Quaternion turn = Quaternion.Euler(0f, heading, 0f);
            for (float z = -Behind; z <= Before; z += Step)
                for (int side = -1; side <= 1; side++)
                {
                    Vector3 p = turn * new Vector3(side * Aside, 0f, z);
                    if (!Deep(at.x + p.x, at.y + p.z)) return false;
                }
            return true;
        }

        private static bool Deep(float x, float z) =>
            !Physics.Linecast(new GlobalPosition(x, 600f, z).ToLocalPosition(), new GlobalPosition(x, -30f, z).ToLocalPosition(), PhysicsLayers.StaticsMask);

        private static void PlaceShip(Battle b)
        {
            Side s = b.left.toCome.Count >= b.right.toCome.Count ? b.left : b.right; // in turn, the flagships first
            ShipDefinition d = s.toCome.Dequeue();
            MenuBattlePlan.Place(s.placed++, out float along, out float outward);
            Vector3 off = b.Ahead * along + b.Right * (s.sign * (MenuBattlePlan.HalfGap + outward));
            var at = new GlobalPosition(b.site.x + off.x, Mathf.Clamp(d.spawnOffset.y, 0f, 30f), b.site.y + off.z);
            try
            {
                Ship ship = NetworkSceneSingleton<Spawner>.i.SpawnShip(d.unitPrefab, at, Quaternion.Euler(0f, b.heading, 0f), s.hq, NewName(), 1f, holdPosition: false);
                s.ships.Add(ship);
                if (ship.rb != null) ship.rb.linearVelocity = b.Ahead * 10f; // under way, not from a standstill
                Vector3 to = b.Ahead * 9000f;
                ship.UnitCommand.SetDestination(new GlobalPosition(at.x + to.x, 0f, at.z + to.z), playerCommand: false); // else each makes for the enemy
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Main menu battle: {d.unitName} can't take part: {e.Message}"); } // one broken mod
        }

        /// <summary>The game keeps every unit's name for good and refuses one it has seen.</summary>
        private static string NewName() => $"NOWT menu {++names}";

        // ---------- keeping it going ----------

        /// <summary>One more fighter for the side that has fewest, from behind its own line.</summary>
        private static void SendPlane(Battle b)
        {
            foreach (Side side in b.Sides) side.planes.RemoveAll(p => !Up(p));
            // a carrier's side sends its own up from the deck
            Side s = b.Sides.Where(x => x.planes.Count < PlanesPerSide && !Launches(x)).OrderBy(x => x.planes.Count).FirstOrDefault();
            if (s == null) return;
            if (s.plane == null) // one type a side and battle: each new one also loads its paint
            {
                s.plane = picker.Fresh(Fighters.Where(o => o.plane.modded), o => o.plane.key) ?? picker.Fresh(Fighters, o => o.plane.key);
                if (s.plane == null) return;
                Plugin.Log.LogInfo($"Main menu battle: {s.plane.def.unitName} for {s.hq.faction.factionName}");
            }
            AircraftDefinition d = s.plane.def;
            Vector3 away = b.Right * s.sign, middle = MiddleOf(b);
            Vector3 off = middle + away * 5500f + b.Ahead * Random.Range(-1500f, 1500f);
            var at = new GlobalPosition(off.x, 0f, off.z);
            at.y = Mathf.Max(TestRange.GroundAt(at), 0f) + Random.Range(700f, 1300f);
            try
            {
                Loadout load = TestRange.LoadoutFor(d, s.hq, out float fuel, out _, noBigBursts: true);
                Aircraft a = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null, d.unitPrefab, load, fuel,
                    new LiveryKey(d.aircraftParameters.GetRandomLiveryForFaction(s.hq.faction)), at, Quaternion.LookRotation(-away),
                    -away * RangePlan.EntrySpeed(d.aircraftParameters.maxSpeed), null, s.hq, NewName(), 0.8f, 1f);
                if (a != null) s.planes.Add(a);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Main menu battle: {d.unitName} can't take part: {e.Message}");
                fighters.Remove(s.plane);
                s.plane = null;
            }
        }

        private static List<TestRange.Opponent> Fighters =>
            fighters ?? (fighters = TestRange.Opponents().Where(o => o.aiFlies && (o.plane.Fighter || o.plane.Superplane)).ToList());

        // ---------- the carriers' jets ----------

        private static List<TestRange.Opponent> DeckTypes(Ship carrier)
        {
            List<AircraftDefinition> has = carrier.GetAirbase().GetAvailableAircraft();
            return Fighters.Where(o => has.Contains(o.def) && !grounded.Contains(o.plane.key)).ToList();
        }

        private static bool Launches(Side s)
        {
            Ship c = s.Carrier;
            return c != null && DeckTypes(c).Count > 0;
        }

        /// <summary>One jet from the side's carrier, through its hangars as in any mission: the game's own fighters first, then a modded type.</summary>
        private static void LaunchFrom(Side s, float now)
        {
            s.nextLaunch = now + 2f;
            Ship carrier = s.Carrier;
            if (carrier == null || s.planes.Count(Up) >= PlanesPerSide) return;
            Airbase deck = carrier.GetAirbase();
            List<TestRange.Opponent> can = DeckTypes(carrier).Where(o => deck.CanSpawnAircraft(o.def)).ToList();
            if (can.Count == 0) return; // no hangar free
            List<TestRange.Opponent> own = can.Where(o => !o.plane.modded).ToList(), modded = can.Where(o => o.plane.modded).ToList();
            TestRange.Opponent type;
            if (own.Count > 0 && (s.launched < 2 || modded.Count == 0)) type = own[Random.Range(0, own.Count)];
            else
            {
                if (s.plane == null || !modded.Contains(s.plane)) s.plane = picker.Fresh(modded, o => o.plane.key);
                type = s.plane;
            }
            AircraftDefinition d = type.def;
            try
            {
                Loadout load = TestRange.LoadoutFor(d, s.hq, out float fuel, out _, noBigBursts: true);
                if (!deck.TrySpawnAircraft(null, d, new LiveryKey(d.aircraftParameters.GetRandomLiveryForFaction(s.hq.faction)), load, null, fuel).Allowed) return;
                s.launched++;
                s.nextLaunch = now + LaunchEvery;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Main menu battle: {d.unitName} can't launch from the {carrier.definition.unitName}: {e.Message}");
                grounded.Add(type.plane.key);
            }
        }

        /// <summary>Finds the jets that have come up on the decks, notes when they are off, and removes stuck ones.</summary>
        private static void WatchDecks(float now)
        {
            foreach (Aircraft a in UnitRegistry.allAircraft)
            {
                if (a == null || a.disabled || a.NetworkspawningHangar == null || !(a.NetworkspawningHangar.GetUnit() is Ship from)) continue;
                foreach (Side s in current.Sides)
                {
                    if (!s.ships.Contains(from) || s.planes.Contains(a)) continue;
                    s.planes.Add(a);
                    launches.Add(new Launch { plane = a, from = from, at = now, height = a.transform.position.y - from.transform.position.y });
                }
            }
            for (int i = launches.Count - 1; i >= 0; i--)
            {
                Launch l = launches[i];
                if (l.Off || l.from == null || !Up(l.plane)) { launches.RemoveAt(i); continue; }
                Vector3 off = l.plane.transform.position - l.from.transform.position;
                float up = off.y - l.height;
                off.y = 0f;
                if (up > 12f || off.magnitude > l.from.maxRadius * 1.3f)
                {
                    l.offAt = now;
                    Plugin.Log.LogInfo($"Main menu battle: {l.plane.definition.unitName} took off from the {l.from.definition.unitName} after {now - l.at:0} s");
                }
                else if (now - l.at > StuckAfter)
                {
                    Plugin.Log.LogWarning($"Main menu battle: {l.plane.definition.unitName} never left the {l.from.definition.unitName}'s deck, no more of those");
                    grounded.Add(l.plane.definition.jsonKey);
                    TestRange.Remove(l.plane);
                    launches.RemoveAt(i);
                }
            }
        }

        /// <summary>The jet that has been on a deck longest, null with none.</summary>
        internal static Launch NextOff() => launches.FirstOrDefault(l => !l.Off && l.from != null && Up(l.plane));

        /// <summary>The middle of the ships still afloat (x and z of the world, y 0).</summary>
        private static Vector3 MiddleOf(Battle b)
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (Side s in b.Sides)
                foreach (Ship ship in s.ships)
                {
                    if (!Up(ship)) continue;
                    GlobalPosition p = ship.GlobalPosition();
                    sum += new Vector3(p.x, 0f, p.z);
                    n++;
                }
            return n > 0 ? sum / n : new Vector3(b.site.x, 0f, b.site.y);
        }

        /// <summary>Both sides know where the other is, so everyone has something to shoot at.</summary>
        private static void Track(Battle b)
        {
            Tell(b.left.hq, b.right);
            Tell(b.right.hq, b.left);
        }

        private static void Tell(FactionHQ hq, Side about)
        {
            foreach (Ship u in about.ships) if (Up(u)) hq.RpcUpdateTrackingInfo(u.persistentID);
            foreach (Aircraft u in about.planes) if (Up(u)) hq.RpcUpdateTrackingInfo(u.persistentID);
        }

        /// <summary>Guns never run dry. Missiles are few, and come back once they are gone.</summary>
        private static void Ration(Ship u)
        {
            bool first = rationed.Add(u);
            for (int i = 0; i < u.weaponStations.Count; i++)
            {
                WeaponStation ws = u.weaponStations[i];
                if (ws == null || ws.WeaponInfo == null || ws.Cargo) continue;
                bool missile = ws.WeaponInfo.missile || ws.WeaponInfo.bomb;
                float level = missile ? Mathf.Max(FewMissiles, 1f / Mathf.Max(1, ws.FullAmmo)) : 1f; // one at least
                if (missile ? !first && ws.Ammo > 0 : ws.Ammo > ws.FullAmmo / 2) continue;
                ws.SetAmmoLevel(level);
                u.RpcSetStationAmmoLevel((byte)i, level);
            }
        }

        // ---------- hits ----------

        /// <summary>How much a ship has been hit of late: the camera likes those.</summary>
        internal static float Heat(Unit u) => heat.TryGetValue(u, out float h) ? h : 0f;

        /// <summary>The share of a hit on this unit that counts.</summary>
        internal static float Hit(Unit u, float damage)
        {
            if (!Running || !(u is Ship ship)) return 1f;
            Battle b = Has(current, ship) ? current : Has(next, ship) ? next : null;
            if (b == null) return 1f;
            if (damage > 0f) heat[u] = Heat(u) + damage;
            return MenuBattlePlan.DamageShare(b.shownAt < 0f ? 0f : Time.timeSinceLevelLoad - b.shownAt, launching: ship == b.left.ships[0]);
        }

        private static bool Has(Battle b, Ship s) => b != null && (b.left.ships.Contains(s) || b.right.ships.Contains(s));

        // ---------- the log ----------

        private static void Report()
        {
            float now = Time.unscaledTime;
            if (now < nextReport) return;
            nextReport = now + ReportEvery;
            Plugin.Log.LogInfo($"Main menu battle: {now - started:0} s, ships {current.left.Afloat} to {current.right.Afloat}, fighters {current.left.planes.Count(Up)} to "
                               + $"{current.right.planes.Count(Up)}, {UnitRegistry.allUnits.Count} units, {(Time.frameCount - frames) / ReportEvery:0} fps");
            frames = Time.frameCount;
        }
    }

    /// <summary>
    /// In the main menu's battle ships take less damage at first (<see cref="MenuBattlePlan.DamageShare"/>). In every
    /// mission this only checks one flag.
    /// </summary>
    [HarmonyPatch(typeof(UnitPart), nameof(UnitPart.TakeDamage))]
    internal static class MenuBattleDamage
    {
        private static void Prefix(UnitPart __instance, ref float pierceDamage, ref float blastDamage, ref float fireDamage, ref float impactDamage)
        {
            if (!NowtCore.MenuWorld || __instance.parentUnit == null) return;
            float share = MenuBattle.Hit(__instance.parentUnit, pierceDamage + blastDamage);
            if (share >= 1f) return;
            pierceDamage *= share;
            blastDamage *= share;
            fireDamage *= share;
            impactDamage *= share;
        }
    }
}
