using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C missile radar (design artboards CMissileRadar / CMissileRadarStates), bottom-right
    /// beside the minimap, always shown with the HUD. Missiles come from the game's own warning list,
    /// MissileWarning.knownMissiles (locked on you and within 5 km with line of sight, or tracked by
    /// radar). Radar pings come from Aircraft.onRadarWarning (the game's RWR event, raised each time
    /// a radar sweeps you): a strobe on the rim toward the emitter, fading over 4 s like the game's
    /// own warning icon. Amber = their radar detected you, dim = swept but not detected, orange = a
    /// ground radar tracking you for a missile (isTarget). Tag A = aircraft radar, G = ground.
    ///
    /// Top-down, nose up: 12 o'clock is where your nose points (heading only, so it stays readable
    /// when you roll). Rings at a third, two thirds and all of the range (6 km by default); missiles
    /// further out sit on the rim as hollow chevrons. Each missile is a chevron pointing the way it
    /// flies, with its seeker type and distance; the nearest is orange with a dashed line to you.
    /// Header: count, nearest distance, time to impact (distance / closing speed). Critical (solid
    /// orange header, orange rim): impact in under 5 s, or a radar missile's own seeker has locked
    /// (seekerMode activeLock, shown as ACT).
    ///
    /// Radar warning (ideas from KaceyTronic RWR's threat-tier scope, drawn in NOWT's style; RwrMath): each radar
    /// sweeping you gets its strobe on the rim plus a label (an aircraft's type code, SAM / RDR / EW for ground
    /// radars, SHP) on a ring by threat, not range: outer = sweeping you, middle = has you targeted or locked,
    /// inner = guiding a missile at you. The radar guiding the most urgent radar missile also gets beam lines
    /// through you, 90 degrees to it (fly along one to notch it). Under the scope, four lights: SEEN (a radar
    /// detected you), TGT (one targets or locks you), MSL (a missile is coming), and HI / LO for the most urgent
    /// threat's height against yours. With NOWT's HUD up, KaceyTronic RWR's own display hides (KaceyRwrHider).
    ///
    /// Heat seekers (IR) look different from radar missiles at a glance: their chevron, seeker chip and distance
    /// are amber, the rim gets a pulsing amber arc toward each one (they set off no radar warning), the header
    /// names the nearest's seeker ("IR 2.1 KM", amber), and the MSL light turns amber while the nearest is IR.
    ///
    /// A radar missile whose radar has no lock on you (jammed, notched, hidden) reads NO LOCK, on its chip and in the
    /// header. One that gives up on you stays for 3 s marked LOST YOU (LostMissiles) and no longer counts as coming.
    ///
    /// The scope gives its place to CNO-EVIL's TSD (CnoTsdPanel) while that shows.
    /// </summary>
    internal class MissileRadar
    {
        private const float W = 220, H = 286, Disc = 200, RMax = 96, MaxShown = 6;
        private const float Right = 73f, Top = 16f, Gap = 16f;
        private const float MapInset = 32f; // both minimaps sit 32 from the bottom-right corner
        private static readonly Vector2 Center = new Vector2(W / 2f, -(54 + Disc / 2f)); // from the card's top-left

        private readonly RectTransform root;
        private readonly RectTransform scope; // our radar; hidden while CNO-EVIL's TSD shows
        private readonly CnoTsdPanel cnoTsd;
        private readonly HudB.Tag[] lights = new HudB.Tag[4]; // SEEN, TGT, MSL, HI/LO
        private readonly Image[] beam = new Image[2 * BeamDashes];
        private readonly Image[] heatArcs = new Image[4]; // rim arcs toward heat-seeking missiles (no radar to warn of them)
        private const float HeatArcDeg = 36f;
        private const int BeamDashes = 9;
        private readonly SlantCard header;
        private readonly TextMeshProUGUI line;
        private readonly Image rim;
        private readonly TextMeshProUGUI[] ringLabels = new TextMeshProUGUI[3];
        private readonly Blip[] blips = new Blip[(int)MaxShown];
        private readonly Image[] dashes = new Image[16];

        private readonly Dictionary<Missile, Track> tracks = new Dictionary<Missile, Track>();
        private readonly List<Missile> stale = new List<Missile>();
        private readonly List<Entry> entries = new List<Entry>(); // coming at you by distance, then those that gave up
        private int coming; // how many of the entries are still after you
        private readonly LostMissiles lost;
        private float noseYaw;
        private Vector2 nearPos; // the nearest missile's mark on the scope

        // Radar pings (RWR), one per emitter, refreshed by each sweep.
        private const float PingLife = 4f;
        private readonly Dictionary<Unit, Ping> pings = new Dictionary<Unit, Ping>();
        private readonly List<Unit> pingStale = new List<Unit>();
        private readonly Strobe[] strobes = new Strobe[10];
        private Aircraft subscribed;
        private IList<Unit> radarLocks = System.Array.Empty<Unit>(); // enemy radar locks on us (lock overhaul), this frame

        private class Ping { public float Time; public bool Detected, IsTarget; public string Label; }

        /// <summary>One emitter drawn this frame.</summary>
        private struct Threat
        {
            public Unit Unit;
            public string Label;
            public RwrMath.Tier Tier;
            public bool Detected;
            public float Alpha;
        }

        private readonly List<Threat> threats = new List<Threat>();

        // This frame's threat summary, for the lights and the beam lines.
        private readonly List<Vector3> guides = new List<Vector3>(); // where the radar steering each radar missile at you is
        private bool hasBeam, anySeen, anyTarget;
        private float beamBearing, priorityHeight = float.NaN;

        private class Strobe
        {
            public RectTransform Pivot;
            public Image Bar;
            public TextMeshProUGUI Tag;
        }

        private class Track { public float Dist, Closing; public bool Has; }

        private struct Entry
        {
            public Missile M;
            public float Dist, Bearing, Heading, Closing;
            public string Seeker;
            public bool Active;
            public bool NoLock, Lost; // its radar can't find you now; it gave up on you
            public bool Heat; // IR: drawn amber, with an arc on the rim toward it
        }

        private class Blip
        {
            public Chevron Mark;
            public Image Chip;
            public TextMeshProUGUI Seeker, Dist;
            public RectTransform Label;
        }

        public MissileRadar(Transform parent, LostMissiles lost)
        {
            this.lost = lost;
            // Design: top-right corner, 73px from the right and 16px from the top. Pinned to that corner so it
            // stays at the top on taller screens (16:10, 4:3) too.
            root = Ui.Place(Ui.Rect("MissileRadar", parent), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-Right, -Top), new Vector2(W, H));
            HudPieces.Add(root);

            // Header: no frame, one centred line of text with a shadow (design 2026-12-04):
            // "MSL 3  2.1 KM  IMPACT 3 S". The card stays as an invisible holder.
            header = Ui.Slant(root, "Header", Color.clear, Color.clear, 0f);
            header.Slant = 0f;
            Ui.Place(header.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, 0), new Vector2(200, 44));
            line = HudB.Label(header.rectTransform, "Line", 20, TextAlignmentOptions.Center);
            line.overflowMode = TextOverflowModes.Overflow;
            line.enableWordWrapping = false;
            Ui.Fill(line.rectTransform);

            // Scope.
            Image disc = Ui.Image(root, "Disc", new Color(4 / 255f, 14 / 255f, 8 / 255f, 0.6f));
            disc.sprite = Ui.BigDisc;
            Ui.Place(disc.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(Disc, Disc));
            rim = Ring(root, "Rim", RMax * 2f, 1.5f, HudB.InkDim);
            Ring(root, "Ring2", RMax * 2f * 2f / 3f, 1f, HudB.InkFaint);
            Ring(root, "Ring1", RMax * 2f / 3f, 1f, HudB.InkFaint);

            // Nose wedge (±30°) and the four tick marks.
            Color wedge = new Color(HudB.Ink.r, HudB.Ink.g, HudB.Ink.b, 0.14f), tick = HudB.InkDim;
            foreach (float a in new[] { -30f, 30f }) Spoke(root, a, 0f, RMax, 1f, wedge);
            for (int i = 0; i < 4; i++) Spoke(root, i * 90f, RMax - 8f, RMax, 2f, tick);

            for (int i = 0; i < 3; i++)
            {
                var l = HudB.Label(root, "RingLabel", 10, TextAlignmentOptions.TopLeft, 0.7f);
                Ui.Place(l.rectTransform, new Vector2(0, 1), new Vector2(0, 1), Center + new Vector2(4, RMax * (i + 1) / 3f - 2f), new Vector2(30, 12));
                ringLabels[i] = l;
            }

            for (int i = 0; i < dashes.Length; i++)
            {
                dashes[i] = Ui.Image(root, "Dash", HudB.Ink);
                Ui.Place(dashes[i].rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(1.5f, 4f));
            }

            // Beam lines: dashes either side of you, 90 degrees to the radar guiding the most urgent radar missile.
            for (int i = 0; i < beam.Length; i++)
            {
                beam[i] = Ui.Image(root, "Beam", HudB.InkDim);
                Ui.Place(beam[i].rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(1.5f, 5f));
                beam[i].gameObject.SetActive(false);
            }

            // Heat-seeker arcs: a bright stretch of a ring just outside the rim, centred on each IR missile's bearing.
            for (int i = 0; i < heatArcs.Length; i++)
            {
                Image arc = Ui.Image(root, "HeatArc", Ui.Amber);
                arc.sprite = ThinRing(RMax * 2f + 10f, 3f);
                arc.type = Image.Type.Filled;
                arc.fillMethod = Image.FillMethod.Radial360;
                arc.fillOrigin = (int)Image.Origin360.Top;
                arc.fillClockwise = true;
                arc.fillAmount = HeatArcDeg / 360f;
                Ui.Place(arc.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(RMax * 2f + 10f, RMax * 2f + 10f));
                arc.gameObject.SetActive(false);
                heatArcs[i] = arc;
            }

            // Your aircraft.
            var own = Chevron.Make(root, "Own", HudB.Ink, HudB.Dark);
            Ui.Place(own.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(16, 16));

            for (int i = 0; i < strobes.Length; i++) strobes[i] = MakeStrobe(root);
            for (int i = 0; i < blips.Length; i++) blips[i] = MakeBlip(root);

            // Everything above goes in one holder, so CNO-EVIL's TSD can take its place (same size, so nothing moves).
            scope = Ui.Rect("Scope", root);
            Ui.Fill(scope);
            while (root.childCount > 1) root.GetChild(0).SetParent(scope, false);
            header.rectTransform.SetParent(root, false); // the header line sits on the card, not in the scope holder
            cnoTsd = new CnoTsdPanel(root);

            // Lights under the scope, on the card (they stay while CNO-EVIL's TSD has the scope's place).
            string[] names = { "SEEN", "TGT", "MSL", "HI" };
            const float lightW = 48f, lightGap = 6f;
            float x0 = (W - (4 * lightW + 3 * lightGap)) / 2f;
            for (int i = 0; i < lights.Length; i++)
            {
                lights[i] = new HudB.Tag(root, "Light" + names[i], 12);
                lights[i].Back.raycastTarget = false;
                Ui.Place(lights[i].Rect, new Vector2(0, 1), new Vector2(0, 1), new Vector2(x0 + i * (lightW + lightGap), -264f), new Vector2(lightW, 18f));
                lights[i].Set(names[i], false, faded: true);
            }
            root.gameObject.SetActive(false);
        }

        /// <summary>A bar on the inside of the rim plus a type tag, on a pivot at the scope centre turned to the bearing.</summary>
        private static Strobe MakeStrobe(RectTransform parent)
        {
            var s = new Strobe { Pivot = Ui.Place(Ui.Rect("Ping", parent), new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, Vector2.zero) };
            s.Bar = Ui.Image(s.Pivot, "Bar", HudB.Ink);
            Ui.Place(s.Bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0, RMax - 1f), new Vector2(5, 22));
            s.Tag = HudB.Label(s.Pivot, "Tag", 10, TextAlignmentOptions.Center); // the emitter's label, on its threat ring
            s.Tag.overflowMode = TextOverflowModes.Overflow;
            s.Tag.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Place(s.Tag.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, RMax * RwrMath.TierRadius(RwrMath.Tier.Aware)), new Vector2(44, 14));
            s.Pivot.gameObject.SetActive(false);
            return s;
        }

        private void Subscribe(Aircraft ac)
        {
            if (subscribed == ac) return;
            if (subscribed != null) subscribed.onRadarWarning -= OnRadarWarning;
            pings.Clear();
            subscribed = ac;
            if (ac != null) ac.onRadarWarning += OnRadarWarning;
        }

        private void OnRadarWarning(Aircraft.OnRadarWarning e)
        {
            // An active radar missile's own seeker pings too; missiles are drawn as missiles, not emitters.
            if (e.emitter == null || e.emitter is Missile) return;
            if (!pings.TryGetValue(e.emitter, out Ping p)) pings[e.emitter] = p = new Ping { Label = Label(e.emitter) };
            p.Time = Time.time;
            p.Detected = e.detected;
            p.IsTarget = e.isTarget;
        }

        private static Blip MakeBlip(RectTransform parent)
        {
            var b = new Blip { Mark = Chevron.Make(parent, "Missile", HudB.InkDim, HudB.Dark) };
            Ui.Place(b.Mark.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(18, 18));
            b.Label = Ui.Place(Ui.Rect("Label", parent), new Vector2(0, 1), new Vector2(0, 0.5f), Center, new Vector2(70, 16));
            b.Chip = Ui.Image(b.Label, "Chip", HudB.Tint);
            b.Seeker = HudB.Label(b.Chip.rectTransform, "Seeker", 10, TextAlignmentOptions.Center);
            Ui.Fill(b.Seeker.rectTransform);
            b.Dist = HudB.Label(b.Label, "Dist", 14);
            return b;
        }

        /// <summary>How far the header line reaches from the right edge of the screen, for the part beside it. 0 when hidden.</summary>
        public float HeaderLeft => header.gameObject.activeInHierarchy
            ? -root.anchoredPosition.x + W - 110f + line.preferredWidth / 2f : 0f; // centred 110 from the card's left

        public void Update(Aircraft ac)
        {
            Subscribe(ac);
            Collect(ac);
            bool show = Plugin.Cfg.HudMissileRadar.Value;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;
            KeepClearOfMinimap();
            bool tsd = cnoTsd.Update(ac);
            if (scope.gameObject.activeSelf == tsd) scope.gameObject.SetActive(!tsd);
            if (header.gameObject.activeSelf == tsd) header.gameObject.SetActive(!tsd); // CNO-EVIL's TSD has its own
            radarLocks = Bridge.RadarLocksOnMe(ac);
            if (!tsd)
            {
                DrawPings(ac);
                Draw();
                DrawBeam();
                DrawHeatArcs();
            }
            else Summarise(ac); // the lights still need the threat summary (DrawPings makes it otherwise)
            DrawLights();
        }

        // At a large HUD scale the canvas gets short enough that the radar would cover the minimap below it;
        // move it beside the minimap then, and back to its corner when there is room again.
        private void KeepClearOfMinimap()
        {
            var parent = root.parent as RectTransform;
            if (parent == null) return;
            bool v2 = Plugin.Cfg.HudMinimapV2.Value;
            float mapW = v2 ? MinimapV2.W : MinimapFrame.W, mapH = v2 ? MinimapV2.H : MinimapFrame.H;
            float right = HudLayoutMath.TopRightInsetClearOf(
                parent.rect.height, Top, H, Right, MapInset + HudRoot.MapInset, mapH, MapInset, mapW, Gap);
            if (!Mathf.Approximately(root.anchoredPosition.x, -right))
                root.anchoredPosition = new Vector2(-right, -Top);
        }

        private void Collect(Aircraft ac)
        {
            entries.Clear();
            MissileWarning mw = ac.GetMissileWarningSystem();
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);

            // Heading frame: nose direction flattened (falls back to the aircraft's up when pointing straight up/down).
            Vector3 fwd = ac.transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) { fwd = -ac.transform.up; fwd.y = 0f; }
            fwd.Normalize();
            noseYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;

            if (mw != null)
            {
                foreach (Missile m in mw.knownMissiles) Add(ac, m, dt, false);
                foreach (Missile m in lost.All) Add(ac, m, dt, true);
            }

            stale.Clear();
            foreach (var kv in tracks)
                if (kv.Key == null || !Contains(kv.Key)) stale.Add(kv.Key);
            foreach (Missile m in stale) tracks.Remove(m);

            entries.Sort((a, b) => a.Lost != b.Lost ? (a.Lost ? 1 : -1) : a.Dist.CompareTo(b.Dist));
            coming = 0;
            foreach (Entry e in entries) if (!e.Lost) coming++;

            // Radar missiles: where the radar steering each one is (the missile itself for ARH, the launcher for
            // SARH when known; Missile.GetEvasionPoint, as the game's own notch cue). The most urgent one (its
            // radar on you, then the nearest) sets the beam lines.
            guides.Clear();
            hasBeam = false;
            bool bestLocked = false;
            float bestDist = float.PositiveInfinity;
            foreach (Entry e in entries)
            {
                if (e.Lost || e.Seeker != "ARH" && e.Seeker != "SARH") continue;
                Vector3 g;
                try { g = e.M.GetEvasionPoint().AsVector3(); } catch { continue; }
                guides.Add(g);
                // Its radar on you now (as NotchCue): ARH seeker searching or locked, SARH being painted.
                bool locked = MissileThreatMath.Critical(e.Seeker, (MissileThreatMath.SeekerMode)(int)e.M.seekerMode, float.PositiveInfinity);
                if (hasBeam && (bestLocked && !locked || bestLocked == locked && e.Dist >= bestDist)) continue;
                Vector3 rel = g - ac.GlobalPosition().AsVector3();
                beamBearing = Mathf.DeltaAngle(noseYaw, Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg);
                hasBeam = true;
                bestLocked = locked;
                bestDist = e.Dist;
            }
        }

        private void Add(Aircraft ac, Missile m, float dt, bool gaveUp)
        {
            if (m == null || m.disabled) return;
            Vector3 rel = m.GlobalPosition() - ac.GlobalPosition();
            float d = rel.magnitude;

            // Closing speed from the change in distance (works for remote missiles too), smoothed.
            if (!tracks.TryGetValue(m, out Track t)) tracks[m] = t = new Track();
            if (t.Has) t.Closing = Mathf.Lerp(t.Closing, (t.Dist - d) / dt, 1f - Mathf.Exp(-4f * dt));
            t.Dist = d;
            t.Has = true;

            Vector3 mf = m.transform.forward;
            string seeker = "";
            try { seeker = m.GetSeekerType() ?? ""; } catch { /* no seeker */ }
            entries.Add(new Entry
            {
                M = m,
                Dist = d,
                Bearing = Mathf.DeltaAngle(noseYaw, Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg),
                Heading = Mathf.DeltaAngle(noseYaw, Mathf.Atan2(mf.x, mf.z) * Mathf.Rad2Deg),
                Closing = t.Closing,
                Seeker = Short(seeker),
                Heat = MissileThreatMath.GuidanceOf(seeker) == MissileThreatMath.Guidance.Heat,
                Active = m.seekerMode == Missile.SeekerMode.activeLock && seeker == "ARH",
                NoLock = MissileThreatMath.NoLock(seeker, (MissileThreatMath.SeekerMode)(int)m.seekerMode),
                Lost = gaveUp
            });
        }

        /// <summary>The emitter's label (RwrMath.Designator), worked out once when it first sweeps you.</summary>
        internal static string Label(Unit u)
        {
            RwrMath.Kind kind = u is Ship ? RwrMath.Kind.Ship : u is Aircraft ? RwrMath.Kind.Air : RwrMath.Kind.Ground;
            var def = u.definition;
            return RwrMath.Designator(kind, def != null ? def.code : null, def != null ? def.jsonKey : null);
        }

        /// <summary>True when this emitter is the radar steering one of the radar missiles coming at you.</summary>
        private bool IsGuiding(Vector3 pos)
        {
            const float Near = 150f; // GetEvasionPoint is the launcher's position when it was last known
            foreach (Vector3 g in guides)
                if ((g - pos).sqrMagnitude < Near * Near) return true;
            return false;
        }

        private bool Contains(Missile m)
        {
            foreach (Entry e in entries) if (e.M == m) return true;
            return false;
        }

        private static string Short(string seeker)
        {
            seeker = seeker.Trim();
            switch (seeker)
            {
                case "": return "MSL";
                case "INS / Opt.": return "OPT";
                case "Optical": return "OPT";
                case "Laser": return "LSR";
                default: return seeker.ToUpperInvariant();
            }
        }

        private void Draw()
        {
            float rangeM = Mathf.Max(Plugin.Cfg.MissileRadarRange.Value, 1f) * 1000f;
            for (int i = 0; i < 3; i++) Ui.SetText(ringLabels[i], Km(rangeM * (i + 1) / 3f, ringLabel: true));

            if (coming == 0)
            {
                DrawIdle();
                if (entries.Count == 0) return;
                Ui.SetText(line, Line(LabelHex, "0", TextHex, MissileThreatMath.LostText, TextHex, "", LabelHex));
                DrawBlips(rangeM);
                return;
            }

            Entry near = entries[0];
            float tti = near.Closing > 1f ? near.Dist / near.Closing : float.PositiveInfinity;
            bool critical = tti < 5f || near.Active;

            // Critical: the whole line goes full bright and the rim lights up.
            string text = critical ? OrangeHex : TextHex, label = critical ? OrangeHex : LabelHex;
            rim.color = critical ? HudB.Ink : HudB.InkDim;
            string tt = float.IsInfinity(tti) ? "--" : Mathf.Max(0, Mathf.RoundToInt(tti)).ToString();
            // The nearest's seeker leads the distance, amber for a heat seeker: "IR 2.1 KM" vs "SARH 2.1 KM".
            string kind = near.Heat ? $"<color={HeatHex}>{near.Seeker}</color>" : near.Seeker;
            Ui.SetText(line, Line(label, coming.ToString(), text, $"{kind} {Km(near.Dist)} KM", text,
                near.NoLock ? MissileThreatMath.NoLockText : $"IMPACT {tt} S", label));

            DrawBlips(rangeM);

            // Dashed line from you to the nearest missile.
            Vector2 dir = nearPos - Center;
            float len = dir.magnitude, step = 8f;
            float ang = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            for (int i = 0; i < dashes.Length; i++)
            {
                float s = 10f + i * step; // start clear of your own marker
                bool on = s + 4f < len - 8f;
                if (dashes[i].gameObject.activeSelf != on) dashes[i].gameObject.SetActive(on);
                if (!on) continue;
                dashes[i].rectTransform.anchoredPosition = Center + dir / len * (s + 2f);
                dashes[i].rectTransform.localEulerAngles = new Vector3(0, 0, -ang);
            }
        }

        /// <summary>The missiles' marks and labels. Leaves the nearest coming one's place in nearPos.</summary>
        private void DrawBlips(float rangeM)
        {
            for (int i = 0; i < blips.Length; i++)
            {
                Blip b = blips[i];
                bool on = i < entries.Count;
                if (b.Mark.gameObject.activeSelf != on) { b.Mark.gameObject.SetActive(on); b.Label.gameObject.SetActive(on); }
                if (!on) continue;

                Entry e = entries[i];
                bool pinned = e.Dist > rangeM, isNear = i == 0 && !e.Lost;
                float r = pinned ? RMax : e.Dist / rangeM * RMax;
                float a = e.Bearing * Mathf.Deg2Rad;
                Vector2 p = Center + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
                if (isNear) nearPos = p;

                b.Mark.rectTransform.anchoredPosition = p;
                b.Mark.rectTransform.localEulerAngles = new Vector3(0, 0, -e.Heading);
                Color ink = e.Heat ? Ui.Amber : HudB.Ink; // heat seekers amber, radar missiles HUD ink
                b.Mark.Fill = isNear && !pinned ? ink : HudB.WithAlpha(ink, 0.45f);
                b.Mark.Hollow = pinned;

                bool rightSide = p.x < Center.x; // label away from the centre line
                b.Label.pivot = new Vector2(rightSide ? 0f : 1f, 0.5f);
                b.Label.anchoredPosition = p + new Vector2(rightSide ? 12f : -12f, 0f);
                Ui.SetText(b.Dist, Km(e.Dist)); // before measuring it

                Ui.SetText(b.Seeker, e.Lost ? MissileThreatMath.LostText : e.NoLock ? MissileThreatMath.NoLockText : e.Active ? "ACT" : e.Seeker);
                b.Chip.color = e.Active ? HudB.Ink : e.Heat ? HeatTint : HudB.Tint;
                b.Seeker.color = e.Active ? HudB.Dark : ink;
                float chipW = 6f + b.Seeker.preferredWidth;
                Ui.Place(b.Chip.rectTransform, new Vector2(rightSide ? 0 : 1, 0.5f), new Vector2(rightSide ? 0 : 1, 0.5f),
                    new Vector2(rightSide ? 0f : -(4f + b.Dist.preferredWidth), 0f), new Vector2(chipW, 13f));
                b.Dist.color = isNear ? ink : HudB.WithAlpha(ink, 0.45f);
                b.Dist.alignment = rightSide ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
                Ui.Place(b.Dist.rectTransform, new Vector2(rightSide ? 0 : 1, 0.5f), new Vector2(rightSide ? 0 : 1, 0.5f),
                    new Vector2(rightSide ? chipW + 4f : 0f, 0f), new Vector2(40f, 16f));
            }
        }

        // Worked out on first use (in flight, once the game's theme is loaded), not when the class loads.
        private static string textHex, labelHex;
        private static string TextHex => textHex ?? (textHex = Ui.Hex(HudB.Ink));
        private static string OrangeHex => TextHex;
        private static string LabelHex => labelHex ?? (labelHex = Ui.Hex(HudB.InkDim));
        private static readonly string HeatHex = Ui.Hex(Ui.Amber);
        private static readonly Color HeatTint = new Color(Ui.Amber.r * 0.25f, Ui.Amber.g * 0.18f, Ui.Amber.b * 0.08f, 0.55f);

        /// <summary>One header line: small "MSL", big count, big distance/state, small trailing word.</summary>
        private static string Line(string keyCol, string count, string countCol, string main, string mainCol, string tail, string tailCol)
        {
            string s = $"<size=11><color={keyCol}>MSL</color></size> <color={countCol}>{count}</color>   <color={mainCol}>{main}</color>";
            if (!string.IsNullOrEmpty(tail)) s += $"   <size=11><color={tailCol}>{tail}</color></size>";
            return s;
        }

        /// <summary>No missiles: header line shows radar pings (RADAR / PING or LOCK) or CLEAR; missile marks hidden.</summary>
        private void DrawIdle()
        {
            foreach (Blip b in blips)
                if (b.Mark.gameObject.activeSelf) { b.Mark.gameObject.SetActive(false); b.Label.gameObject.SetActive(false); }
            foreach (Image d in dashes)
                if (d.gameObject.activeSelf) d.gameObject.SetActive(false);

            bool lockOn = false, any = false;
            foreach (Ping p in pings.Values)
            {
                if (Time.time - p.Time > PingLife) continue;
                any = true;
                lockOn |= p.IsTarget;
            }
            if (radarLocks.Count > 0) any = lockOn = true;
            rim.color = lockOn ? HudB.Ink : HudB.InkDim;
            string state = Ui.Hex(lockOn || any ? HudB.Ink : HudB.InkFaint);
            Ui.SetText(line, Line(LabelHex, "0", Ui.Hex(HudB.InkFaint), any ? "RADAR" : "CLEAR", state, lockOn ? "LOCK" : any ? "PING" : "", LabelHex));
        }

        /// <summary>
        /// One strobe per emitter that pinged in the last 4 s (plus each radar lock on you), toward where it is now:
        /// a bar on the rim and its label on its threat ring, fading out with the ping.
        /// </summary>
        private void DrawPings(Aircraft ac)
        {
            Summarise(ac);
            int used = 0;
            foreach (Threat t in threats)
            {
                if (used >= strobes.Length) break;
                Vector3 rel = t.Unit.GlobalPosition() - ac.GlobalPosition();
                float bearing = Mathf.DeltaAngle(noseYaw, Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg);
                Strobe s = strobes[used++];
                if (!s.Pivot.gameObject.activeSelf) s.Pivot.gameObject.SetActive(true);
                s.Pivot.localEulerAngles = new Vector3(0, 0, -bearing);
                s.Tag.rectTransform.localEulerAngles = new Vector3(0, 0, bearing); // keep the label upright
                s.Tag.rectTransform.anchoredPosition = new Vector2(0f, RMax * RwrMath.TierRadius(t.Tier));

                Color c = t.Tier == RwrMath.Tier.Aware && !t.Detected ? HudB.InkDim : HudB.Ink; // dim: swept, not detected
                c.a *= t.Alpha;
                s.Bar.color = c;
                s.Tag.color = c;
                Ui.SetText(s.Tag, t.Label);
            }
            for (int i = used; i < strobes.Length; i++)
                if (strobes[i].Pivot.gameObject.activeSelf) strobes[i].Pivot.gameObject.SetActive(false);
        }

        /// <summary>
        /// Lists this frame's emitters (live pings, then radar locks on you) with their label, tier and fade, drops
        /// stale pings, and sets what the lights read: SEEN, TGT and the most urgent threat's height.
        /// </summary>
        private void Summarise(Aircraft ac)
        {
            threats.Clear();
            anySeen = anyTarget = false;
            priorityHeight = float.NaN;
            int bestTier = -1;
            float bestDist = float.PositiveInfinity;
            Vector3 own = ac.transform.position;

            pingStale.Clear();
            foreach (var kv in pings)
            {
                Unit u = kv.Key;
                Ping p = kv.Value;
                float age = Time.time - p.Time;
                if (u == null || u.disabled || age > PingLife) { pingStale.Add(u); continue; }
                if (radarLocks.Contains(u)) continue; // listed with the locks below
                var tier = RwrMath.TierOf(p.IsTarget, false, IsGuiding(u.GlobalPosition().AsVector3()));
                anySeen |= p.Detected || p.IsTarget;
                anyTarget |= p.IsTarget;
                threats.Add(new Threat { Unit = u, Label = p.Label, Tier = tier, Detected = p.Detected || p.IsTarget, Alpha = 1f - age / PingLife });
            }
            foreach (Unit u in pingStale) pings.Remove(u);

            // Radar locks on us (lock overhaul): at least targeted, pulsing.
            float pulse = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.PI * 3f));
            foreach (Unit u in radarLocks)
            {
                if (u == null) continue;
                var tier = RwrMath.TierOf(false, true, IsGuiding(u.GlobalPosition().AsVector3()));
                anySeen = anyTarget = true;
                string label = pings.TryGetValue(u, out Ping p) ? p.Label : Label(u);
                threats.Add(new Threat { Unit = u, Label = label, Tier = tier, Detected = true, Alpha = pulse });
            }

            // HI / LO: a missile coming at you first, else the most dangerous emitter (nearest of its tier).
            if (coming > 0 && entries[0].M != null)
            {
                priorityHeight = entries[0].M.transform.position.y - own.y;
                return;
            }
            foreach (Threat t in threats)
            {
                Vector3 pos = t.Unit.transform.position;
                float d = (pos - own).sqrMagnitude;
                if ((int)t.Tier < bestTier || (int)t.Tier == bestTier && d >= bestDist) continue;
                bestTier = (int)t.Tier;
                bestDist = d;
                priorityHeight = pos.y - own.y;
            }
        }

        /// <summary>Dashed lines from you, 90 degrees either side of the radar guiding the most urgent radar missile.</summary>
        private void DrawBeam()
        {
            var (left, right) = RwrMath.BeamBearings(beamBearing);
            for (int side = 0; side < 2; side++)
            {
                float a = (side == 0 ? left : right) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                for (int i = 0; i < BeamDashes; i++)
                {
                    Image d = beam[side * BeamDashes + i];
                    if (d.gameObject.activeSelf != hasBeam) d.gameObject.SetActive(hasBeam);
                    if (!hasBeam) continue;
                    d.rectTransform.anchoredPosition = Center + dir * (14f + i * 9f);
                    d.rectTransform.localEulerAngles = new Vector3(0, 0, -(side == 0 ? left : right));
                }
            }
        }

        /// <summary>An amber arc on the rim toward each heat-seeking missile, pulsing (they set off no radar warning).</summary>
        private void DrawHeatArcs()
        {
            float pulse = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.PI * 2.5f));
            int used = 0;
            foreach (Entry e in entries)
            {
                if (!e.Heat || e.Lost || used >= heatArcs.Length) continue;
                Image arc = heatArcs[used++];
                if (!arc.gameObject.activeSelf) arc.gameObject.SetActive(true);
                // The fill runs clockwise from the top; turn it so its middle sits on the bearing.
                arc.rectTransform.localEulerAngles = new Vector3(0, 0, -(e.Bearing - HeatArcDeg / 2f));
                arc.color = HudB.WithAlpha(Ui.Amber, pulse);
            }
            for (int i = used; i < heatArcs.Length; i++)
                if (heatArcs[i].gameObject.activeSelf) heatArcs[i].gameObject.SetActive(false);
        }

        private void DrawLights()
        {
            lights[0].Set("SEEN", anySeen, faded: !anySeen);
            lights[1].Set("TGT", anyTarget, faded: !anyTarget);
            bool msl = coming > 0;
            lights[2].Set("MSL", msl, faded: !msl);
            if (msl) lights[2].Back.color = entries[0].Heat ? Ui.Amber : HudB.Ink; // amber: the nearest is a heat seeker
            string hl = float.IsNaN(priorityHeight) ? "" : RwrMath.HiLo(priorityHeight);
            lights[3].Set(hl == "" ? "HI/LO" : hl, hl != "", faded: hl == "");
            for (int i = 0; i < lights.Length; i++) lights[i].Rect.sizeDelta = new Vector2(48f, 18f);
        }

        private static string Km(float meters, bool ringLabel = false)
        {
            float km = meters / 1000f;
            if (ringLabel) return Mathf.Approximately(km, Mathf.Round(km)) ? Mathf.RoundToInt(km).ToString() : km.ToString("0.#");
            return km.ToString("0.0");
        }

        private static Image Ring(RectTransform parent, string name, float diameter, float stroke, Color color)
        {
            Image img = Ui.Image(parent, name, color);
            img.sprite = ThinRing(diameter, stroke);
            Ui.Place(img.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(diameter, diameter));
            return img;
        }

        private static void Spoke(RectTransform parent, float angle, float from, float to, float width, Color color)
        {
            Image img = Ui.Image(parent, "Spoke", color);
            RectTransform rt = img.rectTransform;
            Ui.Place(rt, new Vector2(0, 1), new Vector2(0.5f, 0f), Center, new Vector2(width, to - from));
            rt.localEulerAngles = new Vector3(0, 0, -angle);
            float a = angle * Mathf.Deg2Rad;
            rt.anchoredPosition = Center + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * from;
        }

        private static readonly Dictionary<string, Sprite> rings = new Dictionary<string, Sprite>();

        /// <summary>Anti-aliased circle outline drawn at 2x its display size, so the stroke stays crisp.</summary>
        internal static Sprite ThinRing(float diameter, float stroke)
        {
            string k = diameter + "/" + stroke;
            if (rings.TryGetValue(k, out Sprite sp) && sp != null) return sp;
            int n = Mathf.CeilToInt(diameter * 2f);
            var tex = new Texture2D(n, n, TextureFormat.ARGB32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            float c = (n - 1) / 2f, half = stroke; // stroke * 2 texels wide, so half-width = stroke
            float rad = n / 2f - half - 1f;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(half - Mathf.Abs(r - rad) + 0.5f));
            }
            tex.SetPixels(px);
            tex.Apply();
            sp = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
            sp.hideFlags = HideFlags.HideAndDontSave;
            rings[k] = sp;
            return sp;
        }
    }

    /// <summary>
    /// Arrowhead pointing up (the design's chevron: tip, two back corners, a notch), with a dark
    /// outline. Hollow: outline colour = Fill, inside = the scope colour (a missile past the range).
    /// </summary>
    internal class Chevron : MaskableGraphic
    {
        private Color fill = Color.white, outline = Color.black;
        private bool hollow;

        public Color Fill { get => fill; set { if (fill != value) { fill = value; SetVerticesDirty(); } } }
        public bool Hollow { get => hollow; set { if (hollow != value) { hollow = value; SetVerticesDirty(); } } }

        public static Chevron Make(Transform parent, string name, Color fill, Color outline)
        {
            var c = Ui.Rect(name, parent).gameObject.AddComponent<Chevron>();
            c.raycastTarget = false;
            c.fill = fill;
            c.outline = outline;
            c.color = Color.white;
            return c;
        }

        // Unit shape in -0.5..0.5, tip at the top: tip, right back, notch, left back.
        private static readonly Vector2[] Shape =
        {
            new Vector2(0f, 0.5f), new Vector2(0.39f, -0.39f), new Vector2(0f, -0.17f), new Vector2(-0.39f, -0.39f)
        };

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            float size = Mathf.Min(r.width, r.height);
            Vector2 c = r.center + new Vector2(0f, -0.02f * size); // centre on the shape's middle
            Color outer = hollow ? fill : outline;
            Color inner = hollow ? HudB.Dark : fill; // solid, so the outline colour doesn't show through
            Poly(vh, c, size, outer);
            Poly(vh, c, size * (hollow ? 0.5f : 0.72f), inner);
        }

        private static void Poly(VertexHelper vh, Vector2 c, float size, Color col)
        {
            int i = vh.currentVertCount;
            foreach (Vector2 v in Shape) vh.AddVert(c + v * size, col, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
