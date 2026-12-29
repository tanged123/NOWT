using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace NOWT.UI
{
    /// <summary>
    /// The sea battle behind the main menu. It takes the built-in mission's map, clears its units and stages its own
    /// battles there with whatever ships and fighters are installed: two lines of ships some 12 km apart,
    /// one led by a carrier that launches jets, and fighters over them. When one is decided the next is set up out of sight, the camera (<see cref="MenuCamera"/>)
    /// cuts over to it and the old one is cleared away. Who fights and the rules are in <see cref="MenuBattlePlan"/>.
    /// </summary>
    internal static class MenuBattle
    {
        private const string LeftSide = "Boscali", RightSide = "Primeva";

        private const float TickEvery = 0.25f, TrackEvery = 4f, AmmoEvery = 6f, PlaneEvery = 6f, FirstReport = 20f, ReportEvery = 60f;

        /// <summary>A new battle's ships come this far apart in time (s), so none is a noticeable hitch. The first battle's come at once, under the curtain.</summary>
        private const float ShipEvery = 1.5f;

        /// <summary>A placed ship has to be where it was put this long (s) after, or it is put back.</summary>
        private const float SettleFor = 0.4f;

        /// <summary>Further than this (m) from there, along or up, and it isn't. Ships move a few metres meanwhile, and bob.</summary>
        private const float Astray = 80f, AstrayUp = 20f;

        /// <summary>Ships that won't stay after this many tries: the battle has failed.</summary>
        private const int MostTries = 3;

        /// <summary>Ships start under way at this speed (m/s), not from a standstill.</summary>
        private const float StartSpeed = 10f;

        /// <summary>Fighters set out this long (s) before the shooting starts, to arrive with it.</summary>
        private const float FlightTime = 15f;

        /// <summary>Between a carrier's launches (s); its hangars take their own time as well.</summary>
        private const float LaunchEvery = 8f;

        /// <summary>A jet still on deck after this long (s) is stuck: it goes, and its type isn't launched again.</summary>
        private const float StuckAfter = 60f;

        /// <summary>Jets of one type lost on one ship's deck before that ship stops launching them.</summary>
        private const int MostDeckLosses = 2;

        /// <summary>Missiles one ship gets at a time, a few in each launcher: a salvo now and then, not two hundred at once.</summary>
        private const int Salvo = 4, PerLauncher = 2;

        /// <summary>How quickly the usual length of a frame follows the last ones: about a second and a half.</summary>
        private const float FrameMemory = 1.5f;

        /// <summary>A menu left open: about two hours of new battles, then the last one's survivors just sail on.</summary>
        private const int MostBattles = 15;

        /// <summary>A new battle's lines are at least this far (m) from the last one's ships, and no further than need be: the game's joints strain far from the camera.</summary>
        private const float FarAway = 8000f, TooFar = 22000f;

        /// <summary>Fighters come in from this far (m) behind their side's ships.</summary>
        private const float PlanesBehind = 4000f;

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
            public AircraftDefinition type;
            public Ship from;
            public float at, offAt = -1f, height; // height: over the ship's origin, on deck
            public float overSea; // when last seen flying (m)
            public float lowestNose = 90f; // past the bow (degrees over the horizon)
            public bool Off => offAt >= 0f;
        }

        /// <summary>Where a ship was put, until it has been seen to be there.</summary>
        private sealed class Berth
        {
            public Ship ship;
            public GlobalPosition at;
            public float since;
            public int tries;
        }

        internal sealed class Battle
        {
            public string name;
            public float gap; // between the lines (m)
            public bool fighting;
            public Vector2 site; // the left line's place; the right one is gap to the right
            public float heading;
            public float nextShip, nextPlane, shownAt = -1f;
            public Side left, right;

            public IEnumerable<Side> Sides { get { yield return left; yield return right; } }
            public bool Assembled => left.toCome.Count + right.toCome.Count == 0;
            public Vector3 Ahead => Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            public Vector3 Right => Quaternion.Euler(0f, heading, 0f) * Vector3.right;
        }

        private static readonly RangePicker picker = new RangePicker(new System.Random()); // kept, so a menu visit doesn't repeat the last
        private static readonly Queue<Unit> toClear = new Queue<Unit>();
        private static readonly List<Launch> launches = new List<Launch>();
        private static readonly Dictionary<string, int> deckLosses = new Dictionary<string, int>(); // by DeckKey
        private static readonly HashSet<string> grounded = new HashSet<string>(); // types that got stuck on a deck or fell into the sea
        private static readonly HashSet<Rigidbody> pushed = new HashSet<Rigidbody>();
        private static readonly Dictionary<Unit, float> heat = new Dictionary<Unit, float>();
        private static readonly List<Berth> berths = new List<Berth>();
        private static Battle current, next;
        private static List<TestRange.Opponent> fighters;
        private static readonly MenuPatience patience = new MenuPatience();
        private static float started, nextTick, nextTrack, nextAmmo, lastReport, nextReport;
        private static int battles, names, frames, viewSince, salvos;
        private static float usualFrame, longestFrame; // s; the longest since the last report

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

        /// <summary>The first battle's ships are all there, each at its place. Stays true while a later battle's ships are placed.</summary>
        internal static bool Ready => current != null && current.Assembled && (current.shownAt >= 0f || berths.Count == 0);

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
            m.missionSettings.wrecksMaxNumber = 4;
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
            patience.Start();
            nextTick = nextTrack = nextAmmo = 0f;
        }

        /// <summary>The world is gone, and everything in it.</summary>
        public static void Forget()
        {
            current = next = null;
            fighters = null;
            battles = 0;
            toClear.Clear();
            berths.Clear();
            launches.Clear();
            heat.Clear();
            MenuCamera.Reset();
        }

        public static void Tick()
        {
            if (!Running) return;
            if (!Ready && patience.RanOut(Time.unscaledDeltaTime, MapThere() || !NetworkManagerNuclearOption.IsLoadingScene)) // a load that ended without a map won't bring one
            {
                Fail(current != null ? "its ships didn't all get to their places" : MapThere() ? "the mission didn't start" : "the map didn't load");
                return;
            }
            if (NetworkSceneSingleton<Spawner>.i == null) return;
            try
            {
                if (current == null && !SidesThere()) return;
                float now = Time.timeSinceLevelLoad;
                if (current == null)
                {
                    current = Plan(null) ?? throw new InvalidOperationException("no ships or no open water");
                    ViewTo(current);
                }
                if (!current.Assembled) // one a frame, still under the curtain
                {
                    if (ViewArrived(current)) PlaceShip(current, now);
                    return;
                }
                if (current.shownAt < 0f)
                {
                    CheckBerths(now);
                    HoldFire(current);
                    if (berths.Count > 0) return;
                }
                float frame = Mathf.Min(Time.unscaledDeltaTime, 0.1f); // one long stall isn't a slow battle
                longestFrame = Mathf.Max(longestFrame, Time.unscaledDeltaTime);
                usualFrame += (frame - usualFrame) * Mathf.Min(frame / FrameMemory, 1f);
                foreach (Launch l in launches) if (Up(l.plane)) Push(l); // every frame, for a smooth run
                if (now < nextTick) return;
                nextTick = now + TickEvery;
                if (current.shownAt < 0f)
                {
                    current.shownAt = now;
                    StartReports();
                }
                Run(now);
            }
            catch (Exception e) { Fail(e.ToString()); }
        }

        /// <summary>The game has loaded the map. Its world shows up seconds before that, still empty.</summary>
        private static bool MapThere()
        {
            LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
            return level != null && level.LoadedMapSettings != null;
        }

        /// <summary>The mission is under way and both sides are known. The world shows a few frames before that.</summary>
        private static bool SidesThere() => MissionManager.IsRunning
            && FactionRegistry.FactionFromName(LeftSide) != null && FactionRegistry.FactionFromName(RightSide) != null;

        /// <summary>
        /// Takes the view to the first battle's place before it has ships: the game then moves its whole world so that the
        /// view is near the origin, which is better done with nothing there yet.
        /// </summary>
        private static void ViewTo(Battle b)
        {
            viewSince = Time.frameCount;
            SceneSingleton<CameraStateManager>.i?.FocusPosition(new GlobalPosition(b.site.x, 150f, b.site.y).ToLocalPosition(), Quaternion.identity, 0f);
        }

        private static bool ViewArrived(Battle b)
        {
            Vector3 at = new GlobalPosition(b.site.x, 0f, b.site.y).ToLocalPosition();
            return at.sqrMagnitude < 2000f * 2000f || Time.frameCount - viewSince > 30; // the ships cope with a far origin too
        }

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
                if (!next.Assembled && now >= next.nextShip) { PlaceShip(next, now); next.nextShip = now + ShipEvery; }
                CheckBerths(now);
                HoldFire(next);
                if (next.Assembled && berths.Count == 0) CutToNext(now); // last: there is no next one after it
            }

            float toFight = current.shownAt + MenuBattlePlan.Calm - now;
            if (toFight > 0f) HoldFire(current);
            else if (!current.fighting)
            {
                current.fighting = true;
                nextTrack = nextAmmo = 0f;
            }

            WatchDecks(now);
            foreach (Side s in current.Sides) if (now >= s.nextLaunch) LaunchFrom(s, now);
            if (toFight < FlightTime && now >= current.nextPlane)
            {
                current.nextPlane = now + PlaneEvery;
                SendPlane(current);
            }
            if (current.fighting && now >= nextTrack)
            {
                nextTrack = now + TrackEvery;
                Track(current);
                foreach (Unit u in heat.Keys.ToList()) heat[u] *= 0.8f; // what was hit lately counts, not long ago
            }
            if (current.fighting && now >= nextAmmo)
            {
                nextAmmo = now + AmmoEvery;
                Rearm(current);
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
            foreach (Unit gone in heat.Keys.Where(u => u == null).ToList()) heat.Remove(gone);
            MenuCamera.Open();
        }

        // ---------- setting one up ----------

        private static Battle Plan(Battle from)
        {
            Dictionary<string, ShipDefinition> ships = Encyclopedia.i.ships.Where(d => d != null && d.unitPrefab != null && !string.IsNullOrEmpty(d.jsonKey))
                .GroupBy(d => d.jsonKey).ToDictionary(g => g.Key, g => g.First());
            MenuCast cast = MenuBattlePlan.Next(ships.Keys, picker, first: from == null);
            if (cast == null) return null;
            Vector2 site = default;
            float heading = 0f, gap = 0f;
            foreach (float wide in MenuBattlePlan.Gaps)
            {
                if (!FindSite(from, wide, out site, out heading)) continue;
                gap = wide;
                break;
            }
            if (gap <= 0f) return null;
            var b = new Battle { name = cast.name, site = site, heading = heading, gap = gap };
            b.left = NewSide(LeftSide, -1f, cast.left.Select(k => ships[k]));
            b.right = NewSide(RightSide, 1f, cast.right.Select(k => ships[k]));
            battles++;
            Plugin.Log.LogInfo($"Main menu battle {battles}: {cast.name}, {string.Join(", ", cast.left)} against {string.Join(", ", cast.right)}, "
                               + $"at {site.x:0}, {site.y:0} heading {heading:0}, lines {gap:0} m apart");
            return b;
        }

        private static Side NewSide(string faction, float sign, IEnumerable<ShipDefinition> ships)
        {
            FactionHQ hq = FactionRegistry.HqFromName(faction) ?? throw new InvalidOperationException($"no side {faction} in the mission");
            return new Side { hq = hq, sign = sign, toCome = new Queue<ShipDefinition>(ships) };
        }

        /// <summary>A place with deep water all along both lines' way, in some direction.</summary>
        private static bool FindSite(Battle from, float gap, out Vector2 site, out float heading)
        {
            foreach (Vector2 at in Sites.OrderBy(p => (from != null && Vector2.Distance(p, from.site) > TooFar ? 1f : 0f) + Random.value * 0.9f))
            {
                float first = Random.Range(0, 12) * 30f;
                for (int i = 0; i < 12; i++)
                {
                    float h = (first + i * 30f) % 360f;
                    if (!DeepAlong(at, h, gap) || from != null && !Clear(from, at, h, gap)) continue;
                    site = at;
                    heading = h;
                    return true;
                }
            }
            site = default;
            heading = 0f;
            return false;
        }

        private static bool DeepAlong(Vector2 at, float heading, float gap)
        {
            const float Behind = 1800f, Before = 7500f, Step = 700f, Aside = 500f;
            Quaternion turn = Quaternion.Euler(0f, heading, 0f);
            for (float z = -Behind; z <= Before; z += Step)
                foreach (float x in new[] { -Aside, gap / 2f, gap + Aside }) // both lines, and no island between them
                {
                    Vector3 p = turn * new Vector3(x, 0f, z);
                    if (!Deep(at.x + p.x, at.y + p.z)) return false;
                }
            return true;
        }

        /// <summary>Both lines would be well away from the ships of the battle still going on.</summary>
        private static bool Clear(Battle from, Vector2 at, float heading, float gap)
        {
            Vector3 left = new Vector3(at.x, 0f, at.y), right = left + Quaternion.Euler(0f, heading, 0f) * Vector3.right * gap;
            foreach (Side s in from.Sides)
                foreach (Ship ship in s.ships)
                {
                    if (!Up(ship)) continue;
                    GlobalPosition g = ship.GlobalPosition();
                    var p = new Vector3(g.x, 0f, g.z);
                    if (Vector3.Distance(p, left) < FarAway || Vector3.Distance(p, right) < FarAway) return false;
                }
            return true;
        }

        private static bool Deep(float x, float z) =>
            !Physics.Linecast(new GlobalPosition(x, 600f, z).ToLocalPosition(), new GlobalPosition(x, -30f, z).ToLocalPosition(), PhysicsLayers.StaticsMask);

        private static void PlaceShip(Battle b, float now)
        {
            Side s = b.left.toCome.Count >= b.right.toCome.Count ? b.left : b.right; // in turn, the flagships first
            ShipDefinition d = s.toCome.Dequeue();
            MenuBattlePlan.Place(s.placed++, out float along, out float outward);
            Vector3 off = b.Ahead * along + b.Right * (s.sign < 0f ? -outward : b.gap + outward);
            var at = new GlobalPosition(b.site.x + off.x, Mathf.Clamp(d.spawnOffset.y, 0f, 30f), b.site.y + off.z);
            try
            {
                Ship ship = NetworkSceneSingleton<Spawner>.i.SpawnShip(d.unitPrefab, at, Quaternion.Euler(0f, b.heading, 0f), s.hq, NewName(), 1f, holdPosition: false);
                s.ships.Add(ship);
                var berth = new Berth { ship = ship, at = at };
                Put(berth, b, now);
                berths.Add(berth);
                Vector3 to = b.Ahead * 9000f;
                ship.UnitCommand.SetDestination(new GlobalPosition(at.x + to.x, 0f, at.z + to.z), playerCommand: false); // else each makes for the enemy
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Main menu battle: {d.unitName} can't take part: {e.Message}"); } // one broken mod
        }

        /// <summary>
        /// Puts a ship at its place, for the physics as well. The game makes a ship at the world's origin and then only
        /// moves its transform, so until the physics is told (as the game does after spawning a mission's units) the ship
        /// is still at the origin there, and is taken back: all of them into one heap.
        /// </summary>
        private static void Put(Berth berth, Battle b, float now)
        {
            berth.since = now;
            Vector3 at = berth.at.ToLocalPosition();
            Quaternion turn = Quaternion.Euler(0f, b.heading, 0f);
            Rigidbody rb = berth.ship.rb;
            berth.ship.transform.SetPositionAndRotation(at, turn);
            if (rb != null)
            {
                rb.position = at;
                rb.rotation = turn;
            }
            Physics.SyncTransforms();
            if (rb == null) return;
            rb.linearVelocity = b.Ahead * StartSpeed;
            rb.angularVelocity = Vector3.zero;
        }

        /// <summary>Sees whether the ships placed last are where they were put, and puts back any that isn't.</summary>
        private static void CheckBerths(float now)
        {
            for (int i = berths.Count - 1; i >= 0; i--)
            {
                Berth berth = berths[i];
                if (!Up(berth.ship)) { berths.RemoveAt(i); continue; }
                Battle b = Has(current, berth.ship) ? current : next;
                Vector3 off = berth.ship.transform.position - berth.at.ToLocalPosition() - b.Ahead * (StartSpeed * (now - berth.since));
                float up = off.y;
                off.y = 0f;
                if (off.magnitude > Astray || Mathf.Abs(up) > AstrayUp)
                {
                    string where = $"{berth.ship.definition.unitName} is {off.magnitude:0} m from its place and {up:0} m up";
                    if (++berth.tries >= MostTries) throw new InvalidOperationException(where);
                    Plugin.Log.LogWarning($"Main menu battle: {where}, putting it back");
                    Put(berth, b, now);
                }
                else if (now - berth.since > SettleFor)
                {
                    Plugin.Log.LogInfo($"Main menu battle: {berth.ship.definition.unitName} in place ({off.magnitude:0} m off, {up:0} m up)");
                    berths.RemoveAt(i);
                }
            }
        }

        /// <summary>The game keeps every unit's name for good and refuses one it has seen.</summary>
        private static string NewName() => $"NOWT menu {++names}";

        // ---------- keeping it going ----------

        /// <summary>One more fighter for the side that has fewest, from behind its own line.</summary>
        private static void SendPlane(Battle b)
        {
            foreach (Side side in b.Sides) side.planes.RemoveAll(p => !Up(p));
            // a carrier's side sends its own up from the deck
            Side s = b.Sides.Where(x => x.planes.Count < MostInTheAir.fighters && !Launches(x)).OrderBy(x => x.planes.Count).FirstOrDefault();
            if (s == null) return;
            if (s.plane == null) // one type a side and battle: each new one also loads its paint
            {
                s.plane = picker.Fresh(Fighters.Where(o => o.plane.modded), o => o.plane.key) ?? picker.Fresh(Fighters, o => o.plane.key);
                if (s.plane == null) return;
                Plugin.Log.LogInfo($"Main menu battle: {s.plane.def.unitName} for {s.hq.faction.factionName}");
            }
            AircraftDefinition d = s.plane.def;
            Vector3 away = b.Right * s.sign;
            Vector3 off = MiddleOf(s, b) + away * PlanesBehind + b.Ahead * Random.Range(-1500f, 1500f);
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
            return Fighters.Where(o => has.Contains(o.def) && !grounded.Contains(o.plane.key)
                && (!deckLosses.TryGetValue(DeckKey(o.def, carrier), out int lost) || lost < MostDeckLosses)).ToList();
        }

        private static bool Launches(Side s)
        {
            Ship c = s.Carrier;
            return c != null && DeckTypes(c).Count > 0;
        }

        private static (int fighters, int missiles) MostInTheAir => MenuBattlePlan.MostInTheAir(usualFrame);

        /// <summary>
        /// One jet from the side's carrier, through its hangars as in any mission. One type a side and battle, because a
        /// type's first jet is a hitch of about 0.3 s: the game's own in a visit's first battle, modded ones after that.
        /// </summary>
        private static void LaunchFrom(Side s, float now)
        {
            s.nextLaunch = now + 2f;
            Ship carrier = s.Carrier;
            if (carrier == null || s.planes.Count(Up) >= MostInTheAir.fighters) return;
            Airbase deck = carrier.GetAirbase();
            List<TestRange.Opponent> types = DeckTypes(carrier);
            if (s.plane == null || !types.Contains(s.plane))
            {
                List<TestRange.Opponent> can = types.Where(o => deck.CanSpawnAircraft(o.def)).ToList();
                bool modded = battles > 1;
                s.plane = picker.Fresh(can.Where(o => o.plane.modded == modded), o => o.plane.key) ?? picker.Fresh(can, o => o.plane.key);
            }
            if (s.plane == null || !deck.CanSpawnAircraft(s.plane.def)) return; // no hangar free
            AircraftDefinition d = s.plane.def;
            try
            {
                Loadout load = TestRange.LoadoutFor(d, s.hq, out float fuel, out _, noBigBursts: true);
                if (!deck.TrySpawnAircraft(null, d, new LiveryKey(d.aircraftParameters.GetRandomLiveryForFaction(s.hq.faction)), load, null, Mathf.Min(fuel, MenuBattlePlan.DeckFuel(d.aircraftParameters.lowFuelThreshold))).Allowed) return;
                s.nextLaunch = now + LaunchEvery;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Main menu battle: {d.unitName} can't launch from the {carrier.definition.unitName}: {e.Message}");
                grounded.Add(s.plane.plane.key);
            }
        }

        /// <summary>Finds the jets that have come up on the decks, notes when they are off, and drops the types that get stuck or fall into the sea.</summary>
        private static void WatchDecks(float now)
        {
            foreach (Aircraft a in UnitRegistry.allAircraft)
            {
                if (a == null || a.disabled || a.NetworkspawningHangar == null || !(a.NetworkspawningHangar.GetUnit() is Ship from)) continue;
                foreach (Side s in current.Sides)
                {
                    if (!s.ships.Contains(from) || s.planes.Contains(a)) continue;
                    s.planes.Add(a);
                    launches.Add(new Launch { plane = a, type = a.definition, from = from, at = now, height = a.transform.position.y - from.transform.position.y });
                }
            }
            for (int i = launches.Count - 1; i >= 0; i--)
            {
                Launch l = launches[i];
                if (l.Off)
                {
                    if (!FollowOut(l, now)) launches.RemoveAt(i);
                    continue;
                }
                if (l.from == null || !Up(l.plane))
                {
                    if (Up(l.from)) LostOnDeck(l);
                    if (l.plane != null) TestRange.Remove(l.plane); // no wreck on the deck for the next one to run into
                    launches.RemoveAt(i);
                    continue;
                }
                Vector3 off = l.plane.transform.position - l.from.transform.position;
                float up = off.y - l.height;
                off.y = 0f;
                // some hangar lifts climb more than that, so it also has to be clear of the deck
                if (up > 12f && l.plane.radarAlt > 5f || off.magnitude > l.from.maxRadius * 1.3f)
                {
                    l.offAt = now;
                    l.overSea = l.plane.transform.position.y - Datum.LocalSeaY;
                    Plugin.Log.LogInfo($"Main menu battle: {l.plane.definition.unitName} took off from the {l.from.definition.unitName} after {now - l.at:0} s, at {l.plane.speed:0} m/s, nose {Nose(l.plane):0} degrees up");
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

        private static string DeckKey(AircraftDefinition d, Ship ship) => d.jsonKey + " on " + ship.definition.jsonKey;

        /// <summary>Some jets never get along with some decks: their pilots eject on the catapult, one after the other.</summary>
        private static void LostOnDeck(Launch l)
        {
            string key = DeckKey(l.type, l.from);
            deckLosses.TryGetValue(key, out int lost);
            deckLosses[key] = ++lost;
            Plugin.Log.LogInfo($"Main menu battle: {l.type.unitName} was lost on the {l.from.definition.unitName}'s deck{(lost >= MostDeckLosses ? ", no more of those there" : "")}");
        }

        /// <summary>
        /// Helps a jet along its take-off run and over the bow, like a catapult. Left to themselves about half of them, the
        /// game's own KR-67 included, are in the sea three seconds after the bow. The ramp turns the nose up, and
        /// from the game's code both the pilot, who still aims along the deck, and the fly-by-wire, which wants no turning,
        /// answer with down elevator. It builds up, and past the bow it is a dive. So it is taken out for as long as the
        /// nose is low, and past the bow the nose is kept up. That goes on for a while after the take-off is over for the
        /// game (75 m up), because some turn for a target or for home at once, and don't have the height for it.
        /// </summary>
        private static void Push(Launch l)
        {
            Aircraft a = l.plane;
            Pilot pilot = a.pilots != null && a.pilots.Length > 0 ? a.pilots[0] : null;
            AircraftParameters par = a.definition.aircraftParameters;
            if (a.rb == null || pilot == null || pilot.AITakeoffState == null || par.verticalLanding) return;
            if (pilot.currentState == pilot.AITakeoffState)
            {
                if (a.GetInputs().throttle < 0.9f) return; // still lining up
            }
            else if (!l.Off || a.transform.position.y - Datum.LocalSeaY > MenuBattlePlan.SafeHeight) return;
            Vector3 v = a.rb.linearVelocity;
            bool onDeck = a.radarAlt < 3f;
            (float ahead, float up) = MenuBattlePlan.LaunchPush(v.magnitude, par.takeoffSpeed, v.y, onDeck);
            if (onDeck || Nose(a) < MenuBattlePlan.NoseUp + 2f) UnwindElevator(a); // or it would dive as soon as the help ends
            Vector3 forward = a.transform.forward, noseUp = Vector3.Cross(forward, Vector3.up).normalized; // the axis it turns up around
            float turn = onDeck ? 0f : MenuBattlePlan.NoseHelp(Nose(a), Vector3.Dot(a.rb.angularVelocity, noseUp), Time.deltaTime);
            if (ahead <= 0f && up <= 0f && turn <= 0f) return;
            Vector3 way = forward;
            way.y = Mathf.Max(way.y, 0f);
            Vector3 add = (way.normalized * ahead + Vector3.up * up) * Time.deltaTime;
            // every part alike, so nothing strains; in simple physics the parts share the aircraft's body
            pushed.Clear();
            pushed.Add(a.rb);
            foreach (UnitPart part in a.partLookup)
                if (part != null && part.rb != null && !part.IsDetached()) pushed.Add(part.rb);
            Vector3 spin = noseUp * turn, centre = a.rb.worldCenterOfMass;
            foreach (Rigidbody body in pushed)
            {
                if (body.isKinematic) continue;
                body.linearVelocity += add + Vector3.Cross(spin, body.worldCenterOfMass - centre);
                body.angularVelocity += spin;
            }
        }

        /// <summary>The nose's angle over the horizon (degrees).</summary>
        private static float Nose(Aircraft a) => Mathf.Asin(Mathf.Clamp(a.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;

        private static readonly System.Reflection.FieldInfo elevator = AccessTools.Field(typeof(ControlsFilter.FlyByWire), "pitchAdjuster"),
            elevatorSum = AccessTools.Field(typeof(ControlsFilter.FlyByWire), "i");

        /// <summary>Takes out the down elevator the fly-by-wire has built up. Up elevator stays.</summary>
        private static void UnwindElevator(Aircraft a)
        {
            ControlsFilter.FlyByWire wire = a.GetControlsFilter()?.GetFlyByWire();
            if (wire == null || elevator == null || elevatorSum == null) return;
            if ((float)elevator.GetValue(wire) > 0f) elevator.SetValue(wire, 0f);
            if ((float)elevatorSum.GetValue(wire) < 0f) elevatorSum.SetValue(wire, 0f);
        }

        /// <summary>Watches a jet that has left the deck until it is safely away. False when there is nothing more to watch.</summary>
        private static bool FollowOut(Launch l, float now)
        {
            bool up = Up(l.plane);
            if (up)
            {
                l.overSea = l.plane.transform.position.y - Datum.LocalSeaY;
                l.lowestNose = Mathf.Min(l.lowestNose, Nose(l.plane));
            }
            float since = now - l.offAt;
            if (!MenuBattlePlan.FellIn(up, l.overSea, since)) return up && since < MenuBattlePlan.ClimbOut;
            AircraftDefinition d = l.type;
            Plugin.Log.LogWarning($"Main menu battle: {d.unitName} went into the sea {since:0} s after leaving the deck, nose down to {l.lowestNose:0} degrees, at {1f / Mathf.Max(Time.smoothDeltaTime, 0.001f):0} fps, no more of those");
            grounded.Add(d.jsonKey);
            return false;
        }

        /// <summary>The jet that has been on a deck longest, null with none.</summary>
        internal static Launch NextOff() => launches.FirstOrDefault(l => !l.Off && l.from != null && Up(l.plane));

        /// <summary>The middle of a side's ships still afloat (x and z of the world, y 0).</summary>
        private static Vector3 MiddleOf(Side s, Battle b)
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (Ship ship in s.ships)
            {
                if (!Up(ship)) continue;
                GlobalPosition p = ship.GlobalPosition();
                sum += new Vector3(p.x, 0f, p.z);
                n++;
            }
            if (n > 0) return sum / n;
            return new Vector3(b.site.x, 0f, b.site.y) + (s.sign < 0f ? Vector3.zero : b.Right * b.gap);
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

        /// <summary>Empty guns and launchers, until the fight starts (<see cref="Rearm"/> fills them). They still train on the enemy.</summary>
        private static void HoldFire(Battle b)
        {
            foreach (Side s in b.Sides)
                foreach (Ship ship in s.ships)
                {
                    if (!Up(ship)) continue;
                    foreach (WeaponStation ws in ship.weaponStations)
                        if (ws != null && ws.WeaponInfo != null && !ws.Cargo && ws.Ammo > 0) ws.SetAmmoLevel(0f);
                }
        }

        /// <summary>
        /// Guns never run dry. Missiles come a few at a time, to one ship after the other, and only while few are in the
        /// air: they and what the other side shoots at them are most of what a battle costs.
        /// </summary>
        private static void Rearm(Battle b)
        {
            List<Ship> ships = b.Sides.SelectMany(s => s.ships).Where(Up).ToList();
            foreach (Ship ship in ships)
                for (int i = 0; i < ship.weaponStations.Count; i++)
                {
                    WeaponStation ws = ship.weaponStations[i];
                    if (Armed(ws) && !OfMissiles(ws) && ws.Ammo <= ws.FullAmmo / 2) Fill(ship, i, 1f);
                }
            if (ships.Count == 0 || MissilesFlying() >= MostInTheAir.missiles) return;
            Ship next = ships[salvos++ % ships.Count];
            int left = Salvo;
            foreach (int i in Enumerable.Range(0, next.weaponStations.Count).OrderBy(x => Random.value))
            {
                WeaponStation ws = next.weaponStations[i];
                if (!Armed(ws) || !OfMissiles(ws) || ws.Ammo > 0) continue;
                Fill(next, i, (float)PerLauncher / Mathf.Max(PerLauncher, ws.FullAmmo));
                if (ws.Ammo <= 0) Fill(next, i, 0.1f); // a launcher of many tubes rounds so small a share down to none
                left -= Mathf.Max(ws.Ammo, 0);
                if (left <= 0) return;
            }
        }

        private static bool Armed(WeaponStation ws) => ws != null && ws.WeaponInfo != null && !ws.Cargo;

        private static bool OfMissiles(WeaponStation ws) => ws.WeaponInfo.missile || ws.WeaponInfo.bomb;

        private static void Fill(Ship ship, int station, float level)
        {
            ship.weaponStations[station].SetAmmoLevel(level);
            ship.RpcSetStationAmmoLevel((byte)station, level);
        }

        private static int MissilesFlying() => UnitRegistry.allUnits.Count(u => u is Missile && Up(u));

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
            return MenuBattlePlan.DamageShare(b.shownAt < 0f ? -1f : Time.timeSinceLevelLoad - b.shownAt - MenuBattlePlan.Calm, launching: ship == b.left.ships.FirstOrDefault());
        }

        private static bool Has(Battle b, Ship s) => b != null && (b.left.ships.Contains(s) || b.right.ships.Contains(s));

        // ---------- the log ----------

        /// <summary>From here on, the first battle on screen: the load before it has frames of several seconds.</summary>
        private static void StartReports()
        {
            started = lastReport = Time.unscaledTime;
            nextReport = started + FirstReport;
            frames = Time.frameCount;
            usualFrame = longestFrame = 0f;
        }

        private static void Report()
        {
            float now = Time.unscaledTime;
            if (now < nextReport) return;
            nextReport = now + ReportEvery;
            Plugin.Log.LogInfo($"Main menu battle: {now - started:0} s, ships {current.left.Afloat} to {current.right.Afloat}, fighters {current.left.planes.Count(Up)} to "
                               + $"{current.right.planes.Count(Up)}, {MissilesFlying()} missiles, {UnitRegistry.allUnits.Count} units, {(Time.frameCount - frames) / (now - lastReport):0} fps, "
                               + $"longest frame {longestFrame * 1000f:0} ms");
            lastReport = now;
            longestFrame = 0f;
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
