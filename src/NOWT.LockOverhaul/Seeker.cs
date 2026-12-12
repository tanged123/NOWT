using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOWT.LockOverhaul
{
    /// <summary>
    /// The lock state machine for the selected missile.
    ///   Off       - not a missile this handles (or turned off): firing is the game's own.
    ///   Armed     - seeker circle shown; Fire picks the best heat source inside it and starts locking.
    ///   Searching - the target must stay in the circle for "Lock Time"; the small circle slides onto it (buzz).
    ///   Locked    - small circle on the target (beep); Fire launches at it. The lock stays for the next shot.
    ///   Distracted - the target fired flares while locking/locked: for "Flare Distraction Time" the small circle
    ///               chases the flares (combined, distorted tone). Fire now wastes the missile (launched with no
    ///               target). Afterwards the seeker finds the target again, halfway to a lock.
    /// Radar missiles use the same machine, but lock only the target you have selected (if it is in the circle),
    /// ignore flares, and feel ground clutter by Doppler (a low target flying across your line of sight hides).
    /// While CNO-EVIL is active it owns radar, so radar missiles fire the game's way (ModCompat.CnoEvil).
    /// While a handled missile is selected, the game only sees "Fire" on the frame a locked shot is released.
    /// </summary>
    internal static class Seeker
    {
        private enum State { Off, Armed, Searching, Locked, Distracted }
        internal enum Kind { Other, IR, Radar }

        private static State state;
        private static Unit target;
        private static float progress;
        private static WeaponStation station;
        private static Kind kind;              // what the selected station is
        private static float cover = 1f;       // ground cover lock-time multiplier this frame (1 = clear)
        private static float coneNow = -1f;    // the seeker circle's current angle (eases between wide and narrow)
        private static int coneFrame = -1;
        private static Vector2 smallPos;       // where the small circle was drawn last
        private static Vector2? slideFrom;     // where a lock slides from (null = the seeker circle's centre)

        // Flares (Distracted).
        private static readonly List<IRSource> flares = new List<IRSource>();
        private static float distractedUntil, hopAt;
        private static Vector2 hopTo;
        private static List<Unit> restoreTargets;  // the selection, put back after a wasted shot

        // Fire button bookkeeping (see FilterFire).
        private static int fireFrame = -1;
        private static bool lastRaw, lastOut;

        private static readonly Dictionary<WeaponInfo, Kind> kinds = new Dictionary<WeaponInfo, Kind>();
        private static readonly AccessTools.FieldRef<CombatHUD, List<HUDUnitMarker>> Markers =
            AccessTools.FieldRefAccess<CombatHUD, List<HUDUnitMarker>>("markers");

        private static readonly Color BigColor = new Color(1f, 1f, 1f, 0.5f);

        // ---- per frame ---------------------------------------------------------------------------

        public static void Tick()
        {
            var hud = SceneSingleton<CombatHUD>.i;
            Aircraft ac = hud != null ? hud.aircraft : null;
            WeaponStation ws = ac != null && ac.weaponManager != null ? ac.weaponManager.currentWeaponStation : null;
            if (restoreTargets != null && ac != null) RestoreSelection(ac);
            var csm = SceneSingleton<CameraStateManager>.i;
            Camera cam = csm != null ? csm.mainCamera : null;

            Kind k = ws != null ? KindOf(ws.WeaponInfo) : Kind.Other;
            bool handled = Plugin.Cfg.Enabled.Value && Plugin.AllowedHere() && ac != null && !ac.disabled
                && (k == Kind.IR || (k == Kind.Radar && Plugin.Cfg.RadarLocks.Value && !ModCompat.CnoEvil.Active)) && cam != null && ac.cockpit != null;
            if (!handled)
            {
                if (state != State.Off) Reset(State.Off);
                LockHud.Hide();
                LockTones.Stop();
                return;
            }
            if (state == State.Off || ws != station) { station = ws; kind = k; Reset(State.Armed); }

            Transform ct = ac.cockpit.transform;
            Vector3 origin = ct.position, fwd = ct.forward;
            float cone = Cone();

            // Flares: the seeker is dazzled until they stop coming, then it finds the target again.
            if (state == State.Distracted)
            {
                flares.RemoveAll(f => f == null || f.transform == null || f.intensity <= 0f);
                if (!Valid(ac, ws, target, origin)) Reset(State.Armed);
                else if (Time.time >= distractedUntil)
                {
                    flares.Clear();
                    state = State.Searching;
                    progress = 0.5f;
                    slideFrom = smallPos;
                }
            }

            // Lock progress.
            if (state == State.Searching || state == State.Locked)
            {
                // A radar lock also follows your selection: selecting someone else (or nobody) drops it.
                bool valid = Valid(ac, ws, target, origin) && (kind != Kind.Radar || IsSelected(ac, target));
                bool inCone = valid && Vector3.Angle(fwd, target.transform.position - origin) <= cone;
                if (!valid) Reset(State.Armed);
                else
                {
                    cover = kind == Kind.Radar ? GroundCover.RadarMultiplier(target, origin, out bool blocked)
                                               : GroundCover.Multiplier(target, origin, out blocked);
                    if (state == State.Searching)
                    {
                        float rate = Time.deltaTime / Mathf.Max(Plugin.Cfg.LockTime.Value * cover, 0.05f);
                        if (!inCone) progress = Mathf.Clamp01(progress - rate);
                        else if (blocked) progress = Mathf.MoveTowards(progress, 0.6f, rate); // hides in the ground clutter
                        else progress = Mathf.Clamp01(progress + rate);
                        if (progress >= 1f) { state = State.Locked; slideFrom = null; }
                        else if (!inCone && progress <= 0f) Reset(State.Armed); // drifted off and lost it
                    }
                    else if (!inCone) { state = State.Searching; progress = 0.7f; } // slipped out: lock again
                    else if (blocked) { state = State.Searching; progress = 0.6f; } // dived into the clutter: lost it
                }
            }
            if (state != State.Searching && state != State.Locked) cover = 1f;

            // Menus and the big map: keep the state, but no circles or tones.
            if (Cursor.visible || DynamicMap.mapMaximized || GameplayUI.GameIsPaused)
            {
                LockHud.Hide();
                LockTones.Stop();
                return;
            }

            LockTones.Play(state == State.Searching ? LockTones.Tone.Searching
                : state == State.Locked ? LockTones.Tone.Locked
                : state == State.Distracted ? LockTones.Tone.Distracted : LockTones.Tone.None);
            Draw(cam, origin, fwd, cone);
        }

        /// <summary>
        /// The seeker circle's angle this frame: "Seeker Circle Angle", or "Narrow Circle Angle" while the narrow
        /// key is held (to pick one plane out of a crowd). Eases between the two in about a tenth of a second.
        /// </summary>
        private static float Cone()
        {
            bool narrow = !Cursor.visible && Input.GetKey(Plugin.Cfg.NarrowKey.Value);
            float wide = kind == Kind.Radar ? Plugin.Cfg.RadarAngle.Value : Plugin.Cfg.SeekerAngle.Value;
            float want = narrow ? Mathf.Min(Plugin.Cfg.NarrowAngle.Value, wide) : wide;
            if (coneNow < 0f) coneNow = want;
            if (Time.frameCount != coneFrame)
            {
                coneFrame = Time.frameCount;
                coneNow = Mathf.Lerp(coneNow, want, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 25f));
                if (Mathf.Abs(coneNow - want) < 0.01f) coneNow = want;
            }
            return coneNow;
        }

        private static void Draw(Camera cam, Vector3 origin, Vector3 fwd, float cone)
        {
            if (!HudCanvas.WorldToCanvas(cam, origin + fwd * 2000f, out Vector2 center))
            {
                LockHud.Hide(); // nose behind the camera (looking back)
                return;
            }
            float halfH = HudCanvas.Rect.rect.height / 2f;
            float radius = Mathf.Tan(cone * Mathf.Deg2Rad) / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * halfH;
            LockHud.Big(center, radius, BigColor);

            if (state != State.Searching && state != State.Locked && state != State.Distracted) { LockHud.Small(false, default, default); return; }
            Vector2 tp = HudCanvas.WorldToCanvas(cam, target.transform.position, out Vector2 p) ? p : center;
            if (state == State.Distracted)
            {
                // Freaking out: hops between the flares (and now and then back to the target), shaking.
                if (Time.unscaledTime >= hopAt)
                {
                    hopAt = Time.unscaledTime + Random.Range(0.06f, 0.16f);
                    int n = flares.Count;
                    int pick = Random.Range(0, n + 1); // n = the target itself
                    Vector3 w = pick < n ? flares[pick].transform.position : target.transform.position;
                    hopTo = HudCanvas.WorldToCanvas(cam, w, out Vector2 fp) ? fp : tp;
                }
                Vector2 shake = Random.insideUnitCircle * 7f;
                smallPos = Vector2.Lerp(smallPos, hopTo, Mathf.Clamp01(Time.unscaledDeltaTime * 25f));
                bool flick = (int)(Time.unscaledTime * 16f) % 2 == 0;
                LockHud.Small(true, smallPos + shake, flick ? Ui.Orange : Ui.Amber, Random.Range(0.85f, 1.2f));
            }
            else if (state == State.Locked)
            {
                float pulse = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f * 4f);
                smallPos = tp;
                LockHud.Small(true, tp, Ui.Orange, pulse);
            }
            else
            {
                float e = 1f - (1f - progress) * (1f - progress); // ease out: quick start, settles on the target
                smallPos = Vector2.Lerp(slideFrom ?? center, tp, e);
                // Ground clutter: the circle wanders, more the harder the lock.
                float wob = Mathf.Min((cover - 1f) * 4f, 12f);
                Vector2 off = wob > 0f
                    ? new Vector2(Mathf.PerlinNoise(Time.unscaledTime * 6f, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, Time.unscaledTime * 6f) - 0.5f) * 2f * wob
                    : Vector2.zero;
                LockHud.Small(true, smallPos + off, Ui.Amber);
            }
        }

        private static void Reset(State s)
        {
            state = s;
            target = null;
            progress = 0f;
            slideFrom = null;
            flares.Clear();
        }

        /// <summary>The target fired a flare (Harmony postfix on Unit.AddIRSource, runs on every client).</summary>
        public static void OnIRSource(Unit unit, IRSource source)
        {
            if (source == null || !source.flare || unit == null || unit != target || kind != Kind.IR) return;
            if (state != State.Searching && state != State.Locked && state != State.Distracted) return;
            flares.Add(source);
            if (state != State.Distracted) hopAt = 0f; // jump straight away
            state = State.Distracted;
            distractedUntil = Time.time + Plugin.Cfg.FlareDistraction.Value; // each new flare keeps it going
        }

        // ---- fire button -------------------------------------------------------------------------

        /// <summary>
        /// The game's raw "Fire" (after NOWT-Tweaks' FireGuard) in, what the game should see out.
        /// Evaluated once per frame; a press (raw going down) drives the lock.
        /// </summary>
        public static bool FilterFire(bool raw)
        {
            if (state == State.Off) { lastRaw = raw; return raw; }
            if (Time.frameCount == fireFrame) return lastOut;
            fireFrame = Time.frameCount;

            bool menu = Cursor.visible || DynamicMap.mapMaximized || GameplayUI.GameIsPaused;
            bool press = raw && !lastRaw && !menu;
            lastRaw = raw;
            lastOut = press && OnPress();
            return lastOut;
        }

        /// <summary>Fire was pressed. True = let this frame's Fire through (a locked shot).</summary>
        private static bool OnPress()
        {
            var hud = SceneSingleton<CombatHUD>.i;
            Aircraft ac = hud != null ? hud.aircraft : null;
            if (ac == null || station == null) return false;

            switch (state)
            {
                case State.Armed:
                    Transform ct = ac.cockpit.transform;
                    Unit best = Pick(hud, ac, station, ct.position, ct.forward, Cone());
                    if (best == null) { LockTones.Error(); return false; }
                    target = best;
                    slideFrom = null;
                    progress = 0f;
                    state = State.Searching;
                    if (kind == Kind.IR) AiFlares.OnLockStart(target);
                    return false;
                case State.Locked:
                    SendTarget(hud, ac, target);
                    return true;
                case State.Distracted:
                    WasteShot(ac);
                    return true;
                default:
                    return false; // still locking
            }
        }

        /// <summary>
        /// Fired while the seeker chases flares: the missile goes out with no target (unguided). The target list
        /// is emptied for the launch only (the game fires in Update); the selection is put back in LateUpdate,
        /// so the markers never change.
        /// </summary>
        private static void WasteShot(Aircraft ac)
        {
            List<Unit> list = ac.weaponManager.GetTargetList();
            if (list.Count == 0) return;
            restoreTargets = new List<Unit>(list);
            list.Clear();
            ac.weaponManager.TargetListChanged();
        }

        private static void RestoreSelection(Aircraft ac)
        {
            List<Unit> list = ac.weaponManager.GetTargetList();
            if (list.Count == 0)
            {
                foreach (Unit u in restoreTargets) if (u != null && !u.disabled) list.Add(u);
                if (list.Count > 0) ac.weaponManager.TargetListChanged();
            }
            restoreTargets = null;
        }

        /// <summary>Makes the locked unit the one target the weapon fires at (index 0 of the target list).</summary>
        private static void SendTarget(CombatHUD hud, Aircraft ac, Unit u)
        {
            List<Unit> list = ac.weaponManager.GetTargetList();
            if (list.Count == 1 && list[0] == u) return;
            bool had = list.Contains(u);
            foreach (Unit other in list)
            {
                if (other == null || other == u) continue;
                if (hud.TryGetMarker(other, out HUDUnitMarker m) && m != null) m.DeselectMarker();
                SceneSingleton<DynamicMap>.i?.DeselectIcon(other);
            }
            list.Clear();
            list.Add(u);
            if (!had && hud.TryGetMarker(u, out HUDUnitMarker mk) && mk != null) mk.SelectMarker();
            ac.weaponManager.TargetListChanged();
        }

        // ---- targets -----------------------------------------------------------------------------

        /// <summary>
        /// The heat source to lock. A target you have selected wins if it is in the cone and lockable (newest
        /// selection first), so in a furball you choose who gets it. Otherwise: nearest the nose, with a bonus
        /// for seeing its tail.
        /// </summary>
        private static Unit Pick(CombatHUD hud, Aircraft ac, WeaponStation ws, Vector3 origin, Vector3 fwd, float cone)
        {
            List<Unit> sel = ac.weaponManager.GetTargetList();
            if (kind == Kind.Radar) // radar: only the target you selected (the newest one)
            {
                Unit u = sel.Count > 0 ? sel[0] : null;
                return u != null && Vector3.Angle(fwd, u.transform.position - origin) <= cone && Valid(ac, ws, u, origin) ? u : null;
            }
            foreach (Unit u in sel)
                if (u != null && Vector3.Angle(fwd, u.transform.position - origin) <= cone && Valid(ac, ws, u, origin))
                    return u;

            List<HUDUnitMarker> markers = Markers(hud);
            if (markers == null) return null;
            Unit best = null;
            float bestScore = float.MaxValue;
            foreach (HUDUnitMarker m in markers)
            {
                Unit u = m != null ? m.unit : null;
                if (u == null) continue;
                Vector3 to = u.transform.position - origin;
                float angle = Vector3.Angle(fwd, to);
                if (angle > cone) continue;
                if (ws.CalcOpportunityThreat(u.definition, ac).opportunity <= 0f) continue; // not a target for this weapon
                if (!Valid(ac, ws, u, origin)) continue;
                float tail = Mathf.Clamp01(Vector3.Dot(u.transform.forward, to.normalized)); // 1 = right behind it
                float score = angle * (1f - 0.3f * tail);
                if (score < bestScore) { bestScore = score; best = u; }
            }
            return best;
        }

        /// <summary>
        /// Could the missile be launched at it: alive, hostile, hot (heat seekers), in range, where our side thinks
        /// it is and not behind terrain. These mirror the game's own IR seeker launch checks (IRSeeker.Initialize).
        /// </summary>
        private static bool Valid(Aircraft ac, WeaponStation ws, Unit u, Vector3 origin)
        {
            if (u == null || u.disabled || u == ac) return false;
            if (u.NetworkHQ == null || u.NetworkHQ == ac.NetworkHQ) return false;
            if (kind == Kind.IR && !u.HasIRSignature()) return false;
            float maxRange = ws.WeaponInfo.targetRequirements.maxRange;
            if (maxRange > 0f && (u.transform.position - origin).sqrMagnitude > maxRange * maxRange) return false;
            if (ac.NetworkHQ == null || !ac.NetworkHQ.TryGetKnownPosition(u, out GlobalPosition known)) return false;
            if (FastMath.OutOfRange(u.GlobalPosition(), known, 500f)) return false;
            return u.LineOfSight(origin, 1000f);
        }

        private static bool IsSelected(Aircraft ac, Unit u)
        {
            List<Unit> sel = ac.weaponManager.GetTargetList();
            return sel.Count > 0 && sel[0] == u;
        }

        internal static Kind KindOf(WeaponInfo info)
        {
            if (info == null) return Kind.Other;
            if (kinds.TryGetValue(info, out Kind k)) return k;
            k = Kind.Other;
            MissileSeeker seeker = info.weaponPrefab != null ? info.weaponPrefab.GetComponentInChildren<MissileSeeker>(true) : null;
            if (seeker is IRSeeker) k = Kind.IR;
            else if (seeker is ARHSeeker || seeker is SARHSeeker) k = Kind.Radar;
            kinds[info] = k;
            Plugin.Log.LogInfo($"Weapon '{info.name}': seeker {(seeker != null ? seeker.GetType().Name : "none")} -> {k}.");
            return k;
        }
    }
}
