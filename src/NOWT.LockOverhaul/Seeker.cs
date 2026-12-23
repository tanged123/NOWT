using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOWT.LockOverhaul
{
    /// <summary>
    /// The lock state machine for the selected missile.
    ///   Off   - not a missile this handles (or turned off): firing is the game's own.
    ///   Armed - seeker circle shown, no locks yet. Fire starts locking: every selected target inside the circle
    ///           (newest selection first), or, for heat seekers with no selected target in it, the best heat source
    ///           nearest the nose.
    ///   Each lock then runs on its own:
    ///     Searching  - the target must stay in the circle for "Lock Time"; a small circle slides onto it (buzz).
    ///     Locked     - small circle on the target (beep). The lock stays for the next shot.
    ///     Distracted - the target fired flares: for "Flare Distraction Time" its small circle chases the flares
    ///                  (combined, distorted tone). Afterwards the seeker finds the target again, halfway to a lock.
    ///   Fire with at least one lock finished launches: with "Salvo Fire", one missile at every locked target in the
    ///   same press (the game's own multi-target salvo); without it, one missile at the next locked target in turn
    ///   (MultiLock.NextShot). With "Lock Time" 0 a lock finishes the moment it starts, so one press locks and fires.
    ///   The same press also starts locking selected targets that have come into the circle since.
    ///   Fire with nothing locked but a target throwing flares wastes the missile (launched with no target).
    /// Radar missiles use the same machine, but lock only targets you have selected, ignore flares, and feel ground
    /// clutter by Doppler (a low target flying across your line of sight hides).
    /// While CNO-EVIL is active it owns radar, so radar missiles fire the game's way (ModCompat.CnoEvil).
    /// While a handled missile is selected, the game only sees "Fire" on the frame a shot is released.
    /// </summary>
    internal static class Seeker
    {
        private enum LockState { Searching, Locked, Distracted }
        internal enum Kind { Other, IR, Radar }

        /// <summary>One target being locked or locked.</summary>
        private sealed class Lock
        {
            public Unit Target;
            public LockState State = LockState.Searching;
            public float Progress;
            public float Cover = 1f;           // ground cover lock-time multiplier this frame (1 = clear)
            public Vector2 SmallPos;           // where its small circle was drawn last
            public Vector2? SlideFrom;         // where the lock slides from (null = the seeker circle's centre)
            public float? LastShotAt;          // when a missile was last sent at it (null = never)
            // Flares (Distracted).
            public readonly List<IRSource> Flares = new List<IRSource>();
            public float DistractedUntil, HopAt;
            public Vector2 HopTo;
        }

        private static bool on;                // false = Off
        private static readonly List<Lock> locks = new List<Lock>();
        private static WeaponStation station;
        private static Kind kind;              // what the selected station is
        private static float coneNow = -1f;    // the seeker circle's current angle (eases between wide and narrow)
        private static int coneFrame = -1;

        // A launch changes the target list for one frame (one target, or none for a wasted shot); LateUpdate puts
        // the selection back, so the markers never change.
        private static List<Unit> restoreTargets;  // the selection to put back
        private static List<Unit> restoreIf;       // ...if the list still holds just this (else the player changed it)

        // Fire button bookkeeping (see FilterFire).
        private static int fireFrame = -1;
        private static bool lastRaw, lastOut;

        private static readonly AccessTools.FieldRef<CombatHUD, List<HUDUnitMarker>> Markers =
            AccessTools.FieldRefAccess<CombatHUD, List<HUDUnitMarker>>("markers");

        private static readonly Color BigColor = new Color(1f, 1f, 1f, 0.5f);

        private static bool MultiTarget => Plugin.Cfg.MultiTarget.Value;

        // ---- per frame ---------------------------------------------------------------------------

        public static void Tick()
        {
            CheckToggleKey();
            var hud = SceneSingleton<CombatHUD>.i;
            Aircraft ac = hud != null ? hud.aircraft : null;
            WeaponStation ws = ac != null && ac.weaponManager != null ? ac.weaponManager.currentWeaponStation : null;
            if (restoreTargets != null) RestoreSelection(ac);
            var csm = SceneSingleton<CameraStateManager>.i;
            Camera cam = csm != null ? csm.mainCamera : null;

            Kind k = ws != null ? HandledKind(ws.WeaponInfo) : Kind.Other;
            bool handled = Plugin.Cfg.Enabled.Value && Plugin.AllowedHere() && ac != null && !ac.disabled
                && (k == Kind.IR || (k == Kind.Radar && Plugin.Cfg.RadarLocks.Value && !ModCompat.CnoEvil.Active)) && cam != null && ac.cockpit != null;
            if (!handled)
            {
                if (on) { on = false; locks.Clear(); }
                LockHud.Hide();
                LockTones.Stop();
                return;
            }
            if (!on || ws != station) { station = ws; kind = k; on = true; locks.Clear(); }

            Transform ct = ac.cockpit.transform;
            Vector3 origin = ct.position, fwd = ct.forward;
            float cone = Cone();

            for (int i = locks.Count - 1; i >= 0; i--)
                if (!Advance(locks[i], ac, ws, origin, fwd, cone)) locks.RemoveAt(i);

            // Menus and the big map: keep the state, but no circles or tones.
            if (Cursor.visible || DynamicMap.mapMaximized || GameplayUI.GameIsPaused)
            {
                LockHud.Hide();
                LockTones.Stop();
                return;
            }

            LockTones.Play(Any(LockState.Locked) ? LockTones.Tone.Locked
                : Any(LockState.Distracted) ? LockTones.Tone.Distracted
                : locks.Count > 0 ? LockTones.Tone.Searching : LockTones.Tone.None);
            Draw(cam, origin, fwd, cone);
        }

        /// <summary>One lock's progress this frame. False = the lock is lost (drop it).</summary>
        private static bool Advance(Lock l, Aircraft ac, WeaponStation ws, Vector3 origin, Vector3 fwd, float cone)
        {
            // Flares: the seeker is dazzled until they stop coming, then it finds the target again.
            if (l.State == LockState.Distracted)
            {
                l.Flares.RemoveAll(f => f == null || f.transform == null || f.intensity <= 0f);
                if (!Valid(ac, ws, l.Target, origin)) return false;
                if (Time.time < l.DistractedUntil) { l.Cover = 1f; return true; }
                l.Flares.Clear();
                l.State = LockState.Searching;
                l.Progress = 0.5f;
                l.SlideFrom = l.SmallPos;
            }

            // A radar lock also follows your selection: deselecting the target drops it.
            bool valid = Valid(ac, ws, l.Target, origin) && (kind != Kind.Radar || IsSelected(ac, l.Target));
            if (!valid) return false;
            bool inCone = Vector3.Angle(fwd, l.Target.transform.position - origin) <= cone;
            l.Cover = kind == Kind.Radar ? GroundCover.RadarMultiplier(l.Target, origin, out bool blocked)
                                         : GroundCover.Multiplier(l.Target, origin, out blocked);
            if (l.State == LockState.Searching)
            {
                float rate = Time.deltaTime / Mathf.Max(Plugin.Cfg.LockTime.Value * l.Cover, 0.05f);
                if (!inCone) l.Progress = Mathf.Clamp01(l.Progress - rate);
                else if (blocked) l.Progress = Mathf.MoveTowards(l.Progress, 0.6f, rate); // hides in the ground clutter
                else l.Progress = Mathf.Clamp01(l.Progress + rate);
                if (l.Progress >= 1f) { l.State = LockState.Locked; l.SlideFrom = null; }
                else if (!inCone && l.Progress <= 0f) return false; // drifted off and lost it
            }
            else if (!inCone) { l.State = LockState.Searching; l.Progress = 0.7f; } // slipped out: lock again
            else if (blocked) { l.State = LockState.Searching; l.Progress = 0.6f; } // dived into the clutter: lost it
            return true;
        }

        private static bool Any(LockState s)
        {
            foreach (Lock l in locks) if (l.State == s) return true;
            return false;
        }

        /// <summary>
        /// "Lock Toggle Key" turns the lock overhaul on or off in flight (the "Enabled" setting, saved), so you can
        /// switch between locking first and the game's own select-and-fire without opening the settings.
        /// </summary>
        private static void CheckToggleKey()
        {
            KeyCode key = Plugin.Cfg.ToggleKey.Value;
            if (key == KeyCode.None || Cursor.visible || !Plugin.AllowedHere() || !Input.GetKeyDown(key)) return;
            bool now = !Plugin.Cfg.Enabled.Value;
            Plugin.Cfg.Enabled.Value = now;
            string msg = now ? "Missile locks ON: lock before firing" : "Missile locks OFF: game's own firing";
            SceneSingleton<GameplayUI>.i?.GameMessage(msg);
            Plugin.Log.LogInfo(msg);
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
            for (int i = 0; i < locks.Count; i++) DrawLock(i, locks[i], cam, center);
            LockHud.HideSmallFrom(locks.Count);
        }

        private static void DrawLock(int i, Lock l, Camera cam, Vector2 center)
        {
            Vector2 tp = HudCanvas.WorldToCanvas(cam, l.Target.transform.position, out Vector2 p) ? p : center;
            if (l.State == LockState.Distracted)
            {
                // Freaking out: hops between the flares (and now and then back to the target), shaking.
                if (Time.unscaledTime >= l.HopAt)
                {
                    l.HopAt = Time.unscaledTime + Random.Range(0.06f, 0.16f);
                    int n = l.Flares.Count;
                    int pick = Random.Range(0, n + 1); // n = the target itself
                    Vector3 w = pick < n ? l.Flares[pick].transform.position : l.Target.transform.position;
                    l.HopTo = HudCanvas.WorldToCanvas(cam, w, out Vector2 fp) ? fp : tp;
                }
                Vector2 shake = Random.insideUnitCircle * 7f;
                l.SmallPos = Vector2.Lerp(l.SmallPos, l.HopTo, Mathf.Clamp01(Time.unscaledDeltaTime * 25f));
                bool flick = (int)(Time.unscaledTime * 16f) % 2 == 0;
                LockHud.Small(i, l.SmallPos + shake, flick ? Ui.Orange : Ui.Amber, Random.Range(0.85f, 1.2f));
            }
            else if (l.State == LockState.Locked)
            {
                float pulse = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f * 4f);
                l.SmallPos = tp;
                LockHud.Small(i, tp, Ui.Orange, pulse);
            }
            else
            {
                float e = 1f - (1f - l.Progress) * (1f - l.Progress); // ease out: quick start, settles on the target
                l.SmallPos = Vector2.Lerp(l.SlideFrom ?? center, tp, e);
                // Ground clutter: the circle wanders, more the harder the lock.
                float wob = Mathf.Min((l.Cover - 1f) * 4f, 12f);
                Vector2 off = wob > 0f
                    ? new Vector2(Mathf.PerlinNoise(Time.unscaledTime * 6f + i, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, Time.unscaledTime * 6f + i) - 0.5f) * 2f * wob
                    : Vector2.zero;
                LockHud.Small(i, l.SmallPos + off, Ui.Amber);
            }
        }

        /// <summary>A target fired a flare (Harmony postfix on Unit.AddIRSource, runs on every client).</summary>
        public static void OnIRSource(Unit unit, IRSource source)
        {
            if (source == null || !source.flare || unit == null || kind != Kind.IR || !on) return;
            foreach (Lock l in locks)
            {
                if (l.Target != unit) continue;
                l.Flares.Add(source);
                if (l.State != LockState.Distracted) l.HopAt = 0f; // jump straight away
                l.State = LockState.Distracted;
                l.DistractedUntil = Time.time + Plugin.Cfg.FlareDistraction.Value; // each new flare keeps it going
            }
        }

        // ---- fire button -------------------------------------------------------------------------

        /// <summary>
        /// The game's raw "Fire" (after NOWT-Tweaks' FireGuard) in, what the game should see out.
        /// Evaluated once per frame; a press (raw going down) drives the lock.
        /// </summary>
        public static bool FilterFire(bool raw)
        {
            if (!on) { lastRaw = raw; return raw; }
            if (Time.frameCount == fireFrame) return lastOut;
            fireFrame = Time.frameCount;

            bool menu = Cursor.visible || DynamicMap.mapMaximized || GameplayUI.GameIsPaused;
            bool press = raw && !lastRaw && !menu;
            lastRaw = raw;
            lastOut = press && OnPress();
            return lastOut;
        }

        /// <summary>Fire was pressed. True = let this frame's Fire through (a shot).</summary>
        private static bool OnPress()
        {
            var hud = SceneSingleton<CombatHUD>.i;
            Aircraft ac = hud != null ? hud.aircraft : null;
            if (ac == null || station == null) return false;
            Transform ct = ac.cockpit.transform;
            Vector3 origin = ct.position, fwd = ct.forward;
            float cone = Cone();

            // Fire finds new targets: the first press, or (multi-target) selected targets that came into the circle
            // since. Done before a launch changes the list. With "Lock Time" 0 they are locked at once.
            if (locks.Count == 0 || MultiTarget) StartLocks(hud, ac, origin, fwd, cone);
            if (locks.Count == 0) { LockTones.Error(); return false; }

            var finished = new bool[locks.Count];
            var lastShot = new float?[locks.Count];
            for (int i = 0; i < locks.Count; i++) { finished[i] = locks[i].State == LockState.Locked; lastShot[i] = locks[i].LastShotAt; }
            List<int> shots = MultiLock.ShotsForPress(finished, lastShot, Plugin.Cfg.Salvo.Value);
            if (shots.Count > 0)
            {
                var targets = new List<Unit>(shots.Count);
                foreach (int i in shots) { locks[i].LastShotAt = Time.time; targets.Add(locks[i].Target); }
                SendTargets(hud, ac, targets);
                return true;
            }
            if (Any(LockState.Distracted)) { WasteShot(ac); return true; }
            return false; // still locking
        }

        /// <summary>
        /// Starts locking what Fire finds: the selected targets inside the circle that aren't locked yet (all of them
        /// with "Multi-Target Locks", else only the newest), or with no locks at all and none of those, the best heat
        /// source nearest the nose (heat seekers). Returns how many locks started.
        /// </summary>
        private static int StartLocks(CombatHUD hud, Aircraft ac, Vector3 origin, Vector3 fwd, float cone)
        {
            if (!MultiTarget && locks.Count > 0) return 0;
            var found = new List<Unit>();
            List<Unit> sel = ac.weaponManager.GetTargetList();
            for (int i = 0; i < sel.Count; i++)
            {
                Unit u = sel[i];
                if (kind == Kind.Radar && !MultiTarget && i > 0) break; // radar, one lock: only the newest selection
                if (u == null || Locked(u) || found.Contains(u)) continue;
                if (Vector3.Angle(fwd, u.transform.position - origin) > cone || !Valid(ac, station, u, origin)) continue;
                found.Add(u);
                if (!MultiTarget) break;
            }
            if (found.Count == 0 && locks.Count == 0 && kind == Kind.IR)
            {
                Unit best = PickByNose(hud, ac, station, origin, fwd, cone);
                if (best != null) found.Add(best);
            }
            foreach (Unit u in found)
            {
                // "Lock Time" 0: no acquisition, locked at once, unless ground clutter hides it (then it locks the
                // normal way and Advance holds it short of a lock while it stays hidden).
                bool instant = Plugin.Cfg.LockTime.Value <= 0f && !HiddenByGround(u, origin);
                locks.Add(new Lock { Target = u, State = instant ? LockState.Locked : LockState.Searching, Progress = instant ? 1f : 0f });
                if (kind == Kind.IR) AiFlares.OnLockStart(u);
            }
            return found.Count;
        }

        private static bool HiddenByGround(Unit u, Vector3 origin)
        {
            bool blocked;
            if (kind == Kind.Radar) GroundCover.RadarMultiplier(u, origin, out blocked);
            else GroundCover.Multiplier(u, origin, out blocked);
            return blocked;
        }

        private static bool Locked(Unit u)
        {
            foreach (Lock l in locks) if (l.Target == u) return true;
            return false;
        }

        /// <summary>
        /// Fired with no lock finished while the seeker chases flares: the missile goes out with no target (unguided).
        /// The target list is emptied for the launch only (the game fires in Update); the selection is put back in
        /// LateUpdate, so the markers never change.
        /// </summary>
        private static void WasteShot(Aircraft ac)
        {
            List<Unit> list = ac.weaponManager.GetTargetList();
            if (list.Count == 0) return;
            ChangeForLaunch(ac, list, null);
        }

        /// <summary>
        /// Makes the given locked units the targets of this press (one, or every lock for a salvo). The list holds
        /// only them for the launch frame and your full selection comes back in LateUpdate, so the other locks stay
        /// selected for the next missiles. With "Select Target On Fire", a heat lock on an unselected target makes the
        /// locked units the selection instead.
        /// </summary>
        private static void SendTargets(CombatHUD hud, Aircraft ac, List<Unit> targets)
        {
            List<Unit> list = ac.weaponManager.GetTargetList();
            switch (MultiLock.HowToSend(list, targets, Plugin.Cfg.SelectOnFire.Value))
            {
                case MultiLock.Send.AsIs:
                    return;
                case MultiLock.Send.Temporary:
                    ChangeForLaunch(ac, list, targets);
                    return;
                default:
                    foreach (Unit other in list)
                    {
                        if (other == null || targets.Contains(other)) continue;
                        if (hud.TryGetMarker(other, out HUDUnitMarker m) && m != null) m.DeselectMarker();
                        SceneSingleton<DynamicMap>.i?.DeselectIcon(other);
                    }
                    var had = new List<Unit>(list);
                    list.Clear();
                    list.AddRange(targets);
                    foreach (Unit u in targets)
                        if (!had.Contains(u) && hud.TryGetMarker(u, out HUDUnitMarker mk) && mk != null) mk.SelectMarker();
                    // One target: an ordinary new lock for NOWT-Tweaks' lock rules. A salvo: keep them all (the rules
                    // would trim a non-Ctrl change to one target).
                    if (targets.Count > 1) TargetListChanged(ac);
                    else ac.weaponManager.TargetListChanged();
                    return;
            }
        }

        /// <summary>
        /// For this frame's launch the target list holds only <paramref name="only"/> (empty for a wasted shot); the
        /// selection is kept to be put back in LateUpdate. NOWT-Tweaks' lock rules are told to leave both changes alone.
        /// </summary>
        private static void ChangeForLaunch(Aircraft ac, List<Unit> list, List<Unit> only)
        {
            restoreTargets = new List<Unit>(list);
            list.Clear();
            if (only != null) list.AddRange(only);
            restoreIf = new List<Unit>(list);
            TargetListChanged(ac);
        }

        /// <summary>The player picked a new selection (Bridge.KeepPlayerSelection): don't put the old one back.</summary>
        public static void KeepPlayerSelection() => restoreTargets = restoreIf = null;

        private static void RestoreSelection(Aircraft ac)
        {
            List<Unit> back = restoreTargets, expect = restoreIf;
            restoreTargets = restoreIf = null;
            if (ac == null || ac.weaponManager == null) return;
            List<Unit> list = ac.weaponManager.GetTargetList();
            if (list.Count != expect.Count) return; // the player changed the selection meanwhile: keep theirs
            for (int i = 0; i < list.Count; i++) if (list[i] != expect[i]) return;
            list.Clear();
            foreach (Unit u in back) if (u != null && !u.disabled) list.Add(u);
            TargetListChanged(ac);
        }

        private static void TargetListChanged(Aircraft ac)
        {
            Bridge.TemporaryTargetChange = true;
            try { ac.weaponManager.TargetListChanged(); }
            finally { Bridge.TemporaryTargetChange = false; }
        }

        /// <summary>
        /// The heat source to lock when no selected target is in the circle: nearest the nose, with a bonus for
        /// seeing its tail. (Selected targets in the circle win; see StartLocks.)
        /// </summary>
        private static Unit PickByNose(CombatHUD hud, Aircraft ac, WeaponStation ws, Vector3 origin, Vector3 fwd, float cone)
        {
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

        /// <summary>
        /// Is a radar lock's target still selected: anywhere in the selection with "Multi-Target Locks", else it must
        /// be the newest selection. A launch's one-frame change to the list doesn't count.
        /// </summary>
        private static bool IsSelected(Aircraft ac, Unit u)
        {
            List<Unit> sel = restoreTargets ?? ac.weaponManager.GetTargetList();
            return MultiTarget ? sel.Contains(u) : sel.Count > 0 && sel[0] == u;
        }

        /// <summary>What the weapon's seeker is (any IR or radar seeker, subclasses too). Used for enemy lock warnings.</summary>
        internal static Kind KindOf(WeaponInfo info) => Info(info).Kind;

        /// <summary>
        /// The kind the lock overhaul takes over, or Other to leave the weapon to the game's own targeting. Only
        /// air-to-air missiles whose seeker is exactly the game's IRSeeker, ARHSeeker or SARHSeeker: a seeker class
        /// from a mod, a datalink or other special seeker built on those classes, surface-attack missiles (unless
        /// "Surface Missile Locks" is on) and the weapons named in "Game Firing For" all fire the game's way.
        /// </summary>
        internal static Kind HandledKind(WeaponInfo info)
        {
            WeaponFacts f = Info(info);
            if (f.Kind == Kind.Other || !f.StockSeeker) return Kind.Other;
            if (!f.AntiAir && !Plugin.Cfg.SurfaceLocks.Value) return Kind.Other;
            if (Plugin.Cfg.IsExcluded(info.name)) return Kind.Other;
            return f.Kind;
        }

        private struct WeaponFacts
        {
            public Kind Kind;
            public bool StockSeeker; // the seeker is exactly one of the game's own IR / radar seeker classes
            public bool AntiAir;     // the game rates it better against air than surface targets
        }

        private static readonly Dictionary<WeaponInfo, WeaponFacts> facts = new Dictionary<WeaponInfo, WeaponFacts>();

        private static WeaponFacts Info(WeaponInfo info)
        {
            if (info == null) return default;
            if (facts.TryGetValue(info, out WeaponFacts f)) return f;
            MissileSeeker seeker = info.weaponPrefab != null ? info.weaponPrefab.GetComponentInChildren<MissileSeeker>(true) : null;
            System.Type t = seeker != null ? seeker.GetType() : null;
            f.Kind = seeker is IRSeeker ? Kind.IR : seeker is ARHSeeker || seeker is SARHSeeker ? Kind.Radar : Kind.Other;
            f.StockSeeker = t == typeof(IRSeeker) || t == typeof(ARHSeeker) || t == typeof(SARHSeeker);
            f.AntiAir = info.effectiveness.antiAir > info.effectiveness.antiSurface;
            facts[info] = f;
            string label = "";
            try { label = seeker != null ? seeker.GetSeekerType() : ""; } catch (System.Exception) { /* modded seeker */ }
            Plugin.Log.LogInfo($"Weapon '{info.name}': seeker {(t != null ? t.Name : "none")} '{label}', "
                + $"{(f.AntiAir ? "air" : "surface")} -> {f.Kind}{(f.Kind != Kind.Other && !f.StockSeeker ? " (not a stock seeker: game's own firing)" : "")}.");
            return f;
        }
    }
}
