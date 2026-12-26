using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Films the main menu's battle: one shot after another with hard cuts, from low over the water to behind a
    /// fighter. It opens on the carrier, watches its jets take off, and prefers ships that are being hit. The subject sits in the part of the screen the menu leaves free.
    /// </summary>
    internal static class MenuCamera
    {
        /// <summary>Heights of the menu's bars, of 1080.</summary>
        private const float TopBar = 104f, BottomBar = 288f;

        /// <summary>Never nearer the water than this (m): waves would wash over the lens.</summary>
        private const float LowestOverSea = 4f;

        /// <summary>After what was filmed is gone, the camera stays this long (s) on the spot.</summary>
        private const float Linger = 2.5f;

        private static readonly MenuShotPicker picker = new MenuShotPicker(new System.Random());

        /// <summary>A jet that has just taken off is followed this long (s).</summary>
        private const float AfterTakeoff = 6f;

        /// <summary>With nothing to film for this long (s), the battle has failed.</summary>
        private const float LongestBlind = 5f;

        private static bool opening, running, close; // close: the opening shot, nearer than other orbits
        private static MenuBattle.Launch launch;
        private static float blindSince = -1f, zoom;
        private static MenuShot shot;
        private static Unit subject;
        private static float age, length, side, startAngle, goneAt;
        private static Vector3 toEnemy, course;     // level, for ships; the course a fighter or missile flies, smoothed
        private static GlobalPosition fixedAt, lastSeen, lastCamera;

        public static void Reset()
        {
            running = false;
            opening = true;
            subject = null;
            launch = null;
            blindSince = -1f;
        }

        /// <summary>A new battle: cut to it.</summary>
        public static void Open()
        {
            opening = true;
            running = false;
        }

        /// <summary>Places the camera for this frame. False while there is nothing to film: it stays where it was.</summary>
        public static bool Drive(CameraStateManager cam, MenuBattle.Battle battle)
        {
            age += Time.unscaledDeltaTime;
            if (running && Finished()) running = false;
            if (!running && !Start(cam, battle))
            {
                if (blindSince < 0f) blindSince = Time.unscaledTime;
                if (Time.unscaledTime - blindSince > LongestBlind) MenuBattle.Fail("nothing left to film");
                return false;
            }
            blindSince = -1f;

            Vector3 pos, target;
            // a sinking ship is worth watching to the end of the shot, a fighter or missile is just gone
            bool gone = subject == null || subject.disabled && !(subject is Ship) || shot == MenuShot.Launch && launch.from == null;
            if (!gone && goneAt < 0f)
            {
                Frame(out pos, out target);
                lastSeen = target.ToGlobalPosition();
            }
            else
            {
                if (goneAt < 0f) goneAt = age; // hold the view on where it was
                pos = lastCamera.ToLocalPosition();
                target = lastSeen.ToLocalPosition();
            }
            float fov = shot == MenuShot.Launch ? zoom : Fov(shot);
            pos.y = Mathf.Max(pos.y, Datum.LocalSeaY + LowestOverSea);
            lastCamera = pos.ToGlobalPosition();
            Quaternion look = Quaternion.LookRotation(target - pos, Vector3.up) * Quaternion.Euler(MenuBattlePlan.TiltDown(fov, TopBar, BottomBar), 0f, 0f);
            cam.transform.SetPositionAndRotation(pos, look);
            cam.mainCamera.fieldOfView = fov;
            return true;
        }

        private static bool Finished()
        {
            if (goneAt >= 0f) return age - goneAt > Linger;
            return age > length || shot == MenuShot.Launch && launch.Off && Time.timeSinceLevelLoad - launch.offAt > AfterTakeoff;
        }

        private static float Fov(MenuShot s)
        {
            switch (s)
            {
                case MenuShot.Orbit: return 40f;
                case MenuShot.Bow: return 48f;
                case MenuShot.FlyPast: return 45f;
                case MenuShot.Buzz: return 40f;
                default: return 55f;
            }
        }

        // ---------- choosing ----------

        private static bool Start(CameraStateManager cam, MenuBattle.Battle battle)
        {
            List<Ship> ships = battle.Sides.SelectMany(s => s.ships).Where(MenuBattle.Up).ToList();
            List<Aircraft> planes = battle.Sides.SelectMany(s => s.planes).Where(p => MenuBattle.Up(p) && Near(p, ships, 6000f)).ToList();
            List<Missile> missiles = UnitRegistry.allUnits.OfType<Missile>().Where(m => MenuBattle.Up(m) && WorthFollowing(m, ships)).ToList();
            if (ships.Count == 0) return false;

            launch = MenuBattle.NextOff();
            shot = opening ? picker.Opening() : picker.Next(planes.Count > 0, missiles.Count > 0, launch != null);
            Unit before = subject;
            switch (shot)
            {
                case MenuShot.Chase:
                case MenuShot.Buzz: subject = planes[Random.Range(0, planes.Count)]; break;
                case MenuShot.Missile: subject = missiles[Random.Range(0, missiles.Count)]; break;
                case MenuShot.Launch: subject = launch.plane; break;
                default: subject = opening ? ships[0] : PickShip(ships, before); break; // the first is the left flagship, a carrier
            }
            close = opening;
            if (opening)
            {
                cam.FocusPosition(subject.transform.position, null, 200f); // the game's free camera, with no unit to follow
                opening = false;
            }

            age = 0f;
            goneAt = -1f;
            length = close ? 12f : picker.Length(shot); // by then the first jet should be on deck
            side = Random.value < 0.5f ? -1f : 1f;
            running = true;
            Vector3 velocity = Velocity(subject);
            course = velocity.sqrMagnitude > 100f ? velocity.normalized : subject.transform.forward;
            if (subject is Ship ship) StartOnShip(ship, battle);
            else if (shot == MenuShot.Buzz)
            {
                Vector3 across = Vector3.Cross(Vector3.up, course).normalized;
                Vector3 at = subject.transform.position + velocity * 2.6f + across * (side * 30f) + Vector3.down * 10f;
                at.y = Mathf.Max(at.y, Datum.LocalSeaY + 10f);
                fixedAt = at.ToGlobalPosition();
            }
            return true;
        }

        /// <summary>One that is being hit more likely, the one just shown only if it is the last.</summary>
        private static Ship PickShip(List<Ship> ships, Unit before)
        {
            List<Ship> from = ships.Count > 1 ? ships.Where(s => s != before).ToList() : ships;
            float most = from.Max(s => MenuBattle.Heat(s));
            float Weight(Ship s) => 1f + (most > 0f ? 3f * MenuBattle.Heat(s) / most : 0f) + s.maxRadius / 100f; // big ones look best
            float r = Random.value * from.Sum(Weight);
            foreach (Ship s in from)
            {
                r -= Weight(s);
                if (r <= 0f) return s;
            }
            return from[from.Count - 1];
        }

        private static bool Near(Unit u, List<Ship> ships, float within) =>
            ships.Any(s => (s.transform.position - u.transform.position).sqrMagnitude < within * within);

        /// <summary>On its way to one of the ships, with a few seconds left to fly.</summary>
        private static bool WorthFollowing(Missile m, List<Ship> ships)
        {
            Ship target = ships.FirstOrDefault(s => s.persistentID == m.targetID);
            if (target == null || m.timeSinceSpawn < 1.5f) return false;
            float speed = Velocity(m).magnitude;
            return speed > 80f && (target.transform.position - m.transform.position).magnitude > speed * 3f;
        }

        private static Vector3 Velocity(Unit u) => u.rb != null ? u.rb.linearVelocity : Vector3.zero;

        private static Vector3 Level(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.001f ? v.normalized : Vector3.forward;
        }

        private static float Size(Ship s) => Mathf.Clamp(s.maxRadius, 40f, 220f);

        private static void StartOnShip(Ship ship, MenuBattle.Battle battle)
        {
            Vector3 here = ship.transform.position;
            Ship enemy = battle.Sides.Where(s => !s.ships.Contains(ship)).SelectMany(s => s.ships).Where(MenuBattle.Up)
                .OrderBy(s => (s.transform.position - here).sqrMagnitude).FirstOrDefault();
            toEnemy = enemy != null ? Level(enemy.transform.position - here) : Level(ship.transform.right);
            startAngle = -side * Random.Range(25f, 45f); // the orbit swings through the line to the enemy
            if (shot != MenuShot.FlyPast) return;
            float size = Size(ship);
            Vector3 ahead = Level(ship.transform.forward);
            Vector3 at = here + ahead * (size * 0.8f + Velocity(ship).magnitude * length * 0.55f) + Outward(ahead) * (size * 0.55f);
            at.y = Datum.LocalSeaY + 7f;
            fixedAt = at.ToGlobalPosition();
        }

        /// <summary>Square to the ship's course, on the side away from the enemy: the enemy line is in the background.</summary>
        private static Vector3 Outward(Vector3 ahead)
        {
            Vector3 right = Vector3.Cross(Vector3.up, ahead);
            return Vector3.Dot(right, toEnemy) > 0f ? -right : right;
        }

        // ---------- framing ----------

        private static void Frame(out Vector3 pos, out Vector3 target)
        {
            Vector3 at = subject.transform.position;
            if (shot == MenuShot.Launch)
            {
                BesideDeck(at, out pos);
                target = at;
                return;
            }
            if (subject is Ship ship)
            {
                float size = Size(ship);
                Vector3 ahead = Level(ship.transform.forward);
                switch (shot)
                {
                    case MenuShot.Bow: // ahead and to the outside, looking back along it, falling slowly astern
                        target = at + Vector3.up * (size * 0.12f) + ahead * (size * 0.2f);
                        pos = at + ahead * (size * 1.25f - age * size * 0.02f) + Outward(ahead) * (size * 0.6f);
                        pos.y = Datum.LocalSeaY + 6f + size * 0.05f;
                        return;
                    case MenuShot.FlyPast:
                        target = at + Vector3.up * (size * 0.12f);
                        pos = fixedAt.ToLocalPosition();
                        return;
                    default:
                        float angle = startAngle + side * age * 3.5f;
                        target = at + Vector3.up * (size * 0.1f);
                        pos = at - Quaternion.Euler(0f, angle, 0f) * toEnemy * (size * (close ? 1.35f : 1.6f));
                        pos.y = Datum.LocalSeaY + 10f + size * 0.32f;
                        return;
                }
            }

            Vector3 velocity = Velocity(subject);
            if (velocity.sqrMagnitude > 100f) course = Vector3.Slerp(course, velocity.normalized, 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime));
            if (shot == MenuShot.Buzz)
            {
                pos = fixedAt.ToLocalPosition();
                target = at;
                return;
            }
            float body = Mathf.Clamp(subject.definition != null ? subject.definition.length : 0f, shot == MenuShot.Missile ? 5f : 12f, 40f);
            pos = at - course * (body * 2.3f) + Vector3.up * (body * 0.55f);
            target = at + course * (body * 3f);
        }

        /// <summary>
        /// Off the carrier's port bow, a little over the deck, zoomed in on the jet: a carrier's island is to starboard,
        /// and a jet going off the bow passes close by.
        /// </summary>
        private static void BesideDeck(Vector3 jet, out Vector3 pos)
        {
            Ship carrier = launch.from;
            float size = Size(carrier);
            Vector3 ahead = Level(carrier.transform.forward);
            pos = carrier.transform.position + ahead * (size * 0.75f) - Vector3.Cross(Vector3.up, ahead) * (size * 0.6f)
                  + Vector3.up * (launch.height + 12f);
            zoom = Mathf.Clamp(2f * Mathf.Rad2Deg * Mathf.Atan(26f / Mathf.Max(1f, (jet - pos).magnitude)), 14f, 45f);
        }
    }
}
