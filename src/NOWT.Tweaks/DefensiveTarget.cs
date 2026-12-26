using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Defensive target: one key drops every target and selects the nearest missile flying at you, so a heat
    /// or radar missile can be sent at it without finding it on screen first. Press again after firing and it
    /// takes the next nearest missile that none of your missiles is on yet (DefensiveTargetMath.Pick).
    /// Controllers: with "Double Tap Lock For Defensive Target" on, a double tap of the lock button ("Select")
    /// does the same while a missile is coming at you; otherwise the taps lock as normal.
    /// Only missiles the game's own missile warning knows about can be picked (seen, or tracked by your side).
    /// With "Switch To Counter Weapon" on, it also selects the best weapon on board for shooting the missile down
    /// (a short range heat seeker first); the pilot still fires.
    /// </summary>
    internal static class DefensiveTarget
    {
        private static readonly DefensiveTargetMath.DoubleTap selectTaps = new DefensiveTargetMath.DoubleTap();

        /// <summary>When the lock button last went down (unscaled seconds), to tell a tap from a hold.</summary>
        private static float selectDownAt = float.NegativeInfinity;

        /// <summary>Update hook: the keyboard key, and when the lock button goes down.</summary>
        public static void Tick()
        {
            if (GameManager.playerInput != null && GameManager.playerInput.GetButtonDown("Select")) selectDownAt = Time.unscaledTime;
            KeyCode key = Plugin.Cfg.DefensiveTargetKey.Value;
            if (key == KeyCode.None || Cursor.visible || !Input.GetKeyDown(key)) return;
            if (!Plugin.AllowedHere() || !GameManager.flightControlsEnabled) return;
            Select(message: true);
        }

        /// <summary>
        /// Called on each release of the lock button. True if it completed a double tap and a missile was
        /// selected, so the game's own lock for that release must be skipped.
        /// </summary>
        public static bool OnSelectRelease()
        {
            // Only short taps count: not the release that ends an unlock hold or a hold-to-paint.
            bool tap = Time.unscaledTime - selectDownAt <= Plugin.Cfg.DoubleTapTime.Value;
            if (!Plugin.Cfg.DoubleTapLock.Value || !Plugin.AllowedHere() || DynamicMap.mapMaximized || HoldUnlock.SwallowRelease || !tap)
            {
                selectTaps.Reset();
                return false;
            }
            if (!selectTaps.Press(Time.unscaledTime, Plugin.Cfg.DoubleTapTime.Value)) return false;
            return Select(message: false);
        }

        /// <summary>Select the incoming missile to shoot at. False if no missile is coming at you.</summary>
        private static bool Select(bool message)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            Aircraft ac = hud != null ? hud.aircraft : null;
            if (ac == null || ac.disabled || ac.weaponManager == null) return false;
            MissileWarning warning = ac.GetMissileWarningSystem();
            Missile pick = warning != null ? Pick(ac, warning.knownMissiles) : null;
            if (pick == null)
            {
                if (message) SceneSingleton<GameplayUI>.i?.GameMessage("No incoming missiles");
                return false;
            }

            if (Plugin.Cfg.CounterWeapon.Value) SwitchToCounterWeapon(ac);

            // Lock rules: a ground-attack weapon can't hold an air target, so leave the current targets alone.
            if (Plugin.Cfg.LockRules.Value
                && LockRules.Classify(ac.weaponManager.currentWeaponStation?.WeaponInfo) == WeaponKind.Surface)
            {
                if (message) SceneSingleton<GameplayUI>.i?.GameMessage("Select an air-to-air weapon to target missiles");
                return false;
            }

            Bridge.KeepPlayerSelection(); // a launch this frame must not put the old selection back over this pick
            IReadOnlyList<Unit> list = hud.TargetList;
            if (list.Count == 1 && list[0] == pick) return true; // already the one
            hud.DeselectAll();
            if (!hud.MarkerExists(pick)) hud.CreateMarker(pick.persistentID);
            hud.SelectUnit(pick);
            if (!ac.weaponManager.GetTargetList().Contains(pick)) return false; // something refused the missile
            Plugin.Log.LogInfo($"Defensive target: {pick.unitName} at {Vector3.Distance(pick.transform.position, ac.transform.position):0} m.");
            return true;
        }

        private static readonly AccessTools.FieldRef<WeaponManager, System.Action> StationChanged =
            AccessTools.FieldRefAccess<WeaponManager, System.Action>("OnStationChanged");
        private static readonly List<DefensiveTargetMath.CounterOption> options = new List<DefensiveTargetMath.CounterOption>();
        private static readonly Dictionary<WeaponInfo, bool> infrared = new Dictionary<WeaponInfo, bool>();

        /// <summary>
        /// Select the weapon station best suited to shooting down a missile (DefensiveTargetMath.PickCounterWeapon):
        /// short range heat seekers first. Keeps the current weapon if nothing on board suits. Only selects; firing
        /// stays with the pilot.
        /// </summary>
        private static void SwitchToCounterWeapon(Aircraft ac)
        {
            WeaponManager wm = ac.weaponManager;
            var stations = ac.weaponStations;
            if (stations == null || stations.Count < 2) return;
            options.Clear();
            foreach (WeaponStation s in stations)
            {
                WeaponInfo w = s?.WeaponInfo;
                options.Add(w == null || s.Cargo ? default : new DefensiveTargetMath.CounterOption
                {
                    AirMissile = w.missile && !w.bomb && LockRules.Classify(w) != WeaponKind.Surface,
                    Infrared = IsInfrared(w),
                    AntiMissile = w.effectiveness.antiMissile,
                    AntiAir = w.effectiveness.antiAir,
                    MaxRange = w.targetRequirements.maxRange,
                    Ammo = s.Ammo,
                });
            }
            int current = wm.currentWeaponStation != null ? stations.IndexOf(wm.currentWeaponStation) : -1;
            int pick = DefensiveTargetMath.PickCounterWeapon(options, current);
            if (pick < 0 || pick == current) return;

            // As the game's own next/previous weapon does, plus its station-changed event for the 3D HUD.
            WeaponStation station = stations[pick];
            wm.currentWeaponStation = station;
            ac.SetActiveStation((byte)pick);
            SceneSingleton<CombatHUD>.i?.ShowWeaponStation(station);
            StationChanged(wm)?.Invoke();
            Plugin.Log.LogInfo($"Defensive target: switched to {station.WeaponInfo.weaponName} to counter the missile.");
        }

        /// <summary>True if the weapon's missile has a heat seeker (the game's IRSeeker or a mod's seeker built on it).</summary>
        private static bool IsInfrared(WeaponInfo w)
        {
            if (w == null || !w.missile) return false;
            if (infrared.TryGetValue(w, out bool ir)) return ir;
            ir = w.weaponPrefab != null && w.weaponPrefab.GetComponentInChildren<MissileSeeker>(true) is IRSeeker;
            infrared[w] = ir;
            return ir;
        }

        private static readonly List<Missile> alive = new List<Missile>();
        private static readonly List<float> distances = new List<float>();
        private static readonly List<bool> engaged = new List<bool>();

        private static Missile Pick(Aircraft ac, List<Missile> incoming)
        {
            alive.Clear();
            distances.Clear();
            engaged.Clear();
            if (incoming == null) return null;
            foreach (Missile m in incoming)
            {
                if (m == null || m.disabled || m.targetID != ac.persistentID) continue;
                alive.Add(m);
                distances.Add(Vector3.Distance(m.transform.position, ac.transform.position));
                engaged.Add(false);
            }
            if (alive.Count == 0) return null;

            // Which of them one of your own missiles is already flying at.
            foreach (Unit u in UnitRegistry.allUnits)
            {
                if (!(u is Missile mine) || mine.disabled || mine.ownerID != ac.persistentID) continue;
                for (int i = 0; i < alive.Count; i++)
                    if (mine.targetID == alive[i].persistentID) engaged[i] = true;
            }
            int at = DefensiveTargetMath.Pick(distances, engaged);
            return at >= 0 ? alive[at] : null;
        }
    }

    /// <summary>Double tap of the lock button: select the incoming missile instead of the game's lock.</summary>
    [HarmonyPatch(typeof(CombatHUD), "TargetSelect")]
    internal static class DefensiveDoubleTapPatch
    {
        private static bool Prefix(bool paint) => paint || !DefensiveTarget.OnSelectRelease();
    }
}
