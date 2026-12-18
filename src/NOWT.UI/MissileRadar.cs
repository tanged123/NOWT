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
    /// The scope gives its place to CNO-EVIL's TSD (CnoTsdPanel) or, failing that, KaceyTronic RWR's scope
    /// (KaceyRwrSlot); with the RWR the header line stays.
    /// </summary>
    internal class MissileRadar
    {
        private const float W = 220, H = 260, Disc = 200, RMax = 96, MaxShown = 6;
        private const float Right = 73f, Top = 16f, Gap = 16f;
        private const float MapInset = 32f; // both minimaps sit 32 from the bottom-right corner
        private static readonly Vector2 Center = new Vector2(W / 2f, -(54 + Disc / 2f)); // from the card's top-left

        private readonly RectTransform root;
        private readonly RectTransform scope; // our radar; hidden while CNO-EVIL's TSD shows
        private readonly CnoTsdPanel cnoTsd;
        private readonly KaceyRwrSlot kaceyRwr;
        private readonly SlantCard header;
        private readonly TextMeshProUGUI line;
        private readonly Image rim;
        private readonly TextMeshProUGUI[] ringLabels = new TextMeshProUGUI[3];
        private readonly Blip[] blips = new Blip[(int)MaxShown];
        private readonly Image[] dashes = new Image[16];

        private readonly Dictionary<Missile, Track> tracks = new Dictionary<Missile, Track>();
        private readonly List<Missile> stale = new List<Missile>();
        private readonly List<Entry> entries = new List<Entry>();
        private float noseYaw;

        // Radar pings (RWR), one per emitter, refreshed by each sweep.
        private const float PingLife = 4f;
        private readonly Dictionary<Unit, Ping> pings = new Dictionary<Unit, Ping>();
        private readonly List<Unit> pingStale = new List<Unit>();
        private readonly Strobe[] strobes = new Strobe[10];
        private Aircraft subscribed;
        private IList<Unit> radarLocks = System.Array.Empty<Unit>(); // enemy radar locks on us (lock overhaul), this frame

        private class Ping { public float Time; public bool Detected, IsTarget, Air; }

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
        }

        private class Blip
        {
            public Chevron Mark;
            public Image Chip;
            public TextMeshProUGUI Seeker, Dist;
            public RectTransform Label;
        }

        public MissileRadar(Transform parent)
        {
            // Design: top-right corner, 73px from the right and 16px from the top. Pinned to that corner so it
            // stays at the top on taller screens (16:10, 4:3) too.
            root = Ui.Place(Ui.Rect("MissileRadar", parent), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-Right, -Top), new Vector2(W, H));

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

            // Your aircraft.
            var own = Chevron.Make(root, "Own", HudB.Ink, HudB.Dark);
            Ui.Place(own.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(16, 16));

            for (int i = 0; i < strobes.Length; i++) strobes[i] = MakeStrobe(root);
            for (int i = 0; i < blips.Length; i++) blips[i] = MakeBlip(root);

            // Everything above goes in one holder, so CNO-EVIL's TSD can take its place (same size, so nothing moves).
            scope = Ui.Rect("Scope", root);
            Ui.Fill(scope);
            while (root.childCount > 1) root.GetChild(0).SetParent(scope, false);
            header.rectTransform.SetParent(root, false); // the header line stays when KaceyTronic RWR takes the scope's place
            cnoTsd = new CnoTsdPanel(root);
            kaceyRwr = new KaceyRwrSlot(root, W);
            root.gameObject.SetActive(false);
        }

        /// <summary>A bar on the inside of the rim plus a type tag, on a pivot at the scope centre turned to the bearing.</summary>
        private static Strobe MakeStrobe(RectTransform parent)
        {
            var s = new Strobe { Pivot = Ui.Place(Ui.Rect("Ping", parent), new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, Vector2.zero) };
            s.Bar = Ui.Image(s.Pivot, "Bar", HudB.Ink);
            Ui.Place(s.Bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0, RMax - 1f), new Vector2(5, 22));
            s.Tag = HudB.Label(s.Pivot, "Tag", 11, TextAlignmentOptions.Center);
            Ui.Place(s.Tag.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, RMax - 32f), new Vector2(14, 14));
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
            if (e.emitter == null) return;
            if (!pings.TryGetValue(e.emitter, out Ping p)) pings[e.emitter] = p = new Ping();
            p.Time = Time.time;
            p.Detected = e.detected;
            p.IsTarget = e.isTarget;
            p.Air = e.emitter is Aircraft;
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

        public void Update(Aircraft ac)
        {
            Subscribe(ac);
            Collect(ac);
            bool show = Plugin.Cfg.HudMissileRadar.Value;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;
            KeepClearOfMinimap();
            bool tsd = cnoTsd.Update(ac);
            // KaceyTronic RWR takes the scope's place when CNO-EVIL's TSD doesn't; the header line keeps running.
            bool rwr = !tsd && kaceyRwr.Update();
            bool ours = !tsd && !rwr;
            if (scope.gameObject.activeSelf != ours) scope.gameObject.SetActive(ours);
            if (header.gameObject.activeSelf == tsd) header.gameObject.SetActive(!tsd); // CNO-EVIL's TSD has its own
            if (tsd) return;
            radarLocks = Bridge.RadarLocksOnMe(ac);
            DrawPings(ac);
            Draw();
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
                parent.rect.height, Top, H, Right, MapInset + HudRoot.BottomInset, mapH, MapInset, mapW, Gap);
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
                foreach (Missile m in mw.knownMissiles)
                {
                    if (m == null || m.disabled) continue;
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
                        Active = m.seekerMode == Missile.SeekerMode.activeLock && seeker == "ARH"
                    });
                }
            }

            stale.Clear();
            foreach (var kv in tracks)
                if (kv.Key == null || !Contains(kv.Key)) stale.Add(kv.Key);
            foreach (Missile m in stale) tracks.Remove(m);

            entries.Sort((a, b) => a.Dist.CompareTo(b.Dist));
        }

        private bool Contains(Missile m)
        {
            foreach (Entry e in entries) if (e.M == m) return true;
            return false;
        }

        private static string Short(string seeker)
        {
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

            if (entries.Count == 0)
            {
                DrawIdle();
                return;
            }

            Entry near = entries[0];
            float tti = near.Closing > 1f ? near.Dist / near.Closing : float.PositiveInfinity;
            bool critical = tti < 5f || near.Active;

            // Critical: the whole line goes full bright and the rim lights up.
            string text = critical ? OrangeHex : TextHex, label = critical ? OrangeHex : LabelHex;
            rim.color = critical ? HudB.Ink : HudB.InkDim;
            string tt = float.IsInfinity(tti) ? "--" : Mathf.Max(0, Mathf.RoundToInt(tti)).ToString();
            Ui.SetText(line, Line(label, entries.Count.ToString(), text, $"{Km(near.Dist)} KM", text, $"IMPACT {tt} S", label));

            Vector2 nearPos = Vector2.zero;
            for (int i = 0; i < blips.Length; i++)
            {
                Blip b = blips[i];
                bool on = i < entries.Count;
                if (b.Mark.gameObject.activeSelf != on) { b.Mark.gameObject.SetActive(on); b.Label.gameObject.SetActive(on); }
                if (!on) continue;

                Entry e = entries[i];
                bool pinned = e.Dist > rangeM, isNear = i == 0;
                float r = pinned ? RMax : e.Dist / rangeM * RMax;
                float a = e.Bearing * Mathf.Deg2Rad;
                Vector2 p = Center + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
                if (isNear) nearPos = p;

                b.Mark.rectTransform.anchoredPosition = p;
                b.Mark.rectTransform.localEulerAngles = new Vector3(0, 0, -e.Heading);
                b.Mark.Fill = isNear && !pinned ? HudB.Ink : HudB.InkDim;
                b.Mark.Hollow = pinned;

                bool rightSide = p.x < Center.x; // label away from the centre line
                b.Label.pivot = new Vector2(rightSide ? 0f : 1f, 0.5f);
                b.Label.anchoredPosition = p + new Vector2(rightSide ? 12f : -12f, 0f);
                Ui.SetText(b.Dist, Km(e.Dist)); // before measuring it

                Ui.SetText(b.Seeker, e.Active ? "ACT" : e.Seeker);
                b.Chip.color = e.Active ? HudB.Ink : HudB.Tint;
                b.Seeker.color = e.Active ? HudB.Dark : HudB.Ink;
                float chipW = 6f + b.Seeker.preferredWidth;
                Ui.Place(b.Chip.rectTransform, new Vector2(rightSide ? 0 : 1, 0.5f), new Vector2(rightSide ? 0 : 1, 0.5f),
                    new Vector2(rightSide ? 0f : -(4f + b.Dist.preferredWidth), 0f), new Vector2(chipW, 13f));
                b.Dist.color = isNear ? HudB.Ink : HudB.InkDim;
                b.Dist.alignment = rightSide ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
                Ui.Place(b.Dist.rectTransform, new Vector2(rightSide ? 0 : 1, 0.5f), new Vector2(rightSide ? 0 : 1, 0.5f),
                    new Vector2(rightSide ? chipW + 4f : 0f, 0f), new Vector2(40f, 16f));
            }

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

        // Worked out on first use (in flight, once the game's theme is loaded), not when the class loads.
        private static string textHex, labelHex;
        private static string TextHex => textHex ?? (textHex = Ui.Hex(HudB.Ink));
        private static string OrangeHex => TextHex;
        private static string LabelHex => labelHex ?? (labelHex = Ui.Hex(HudB.InkDim));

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

        /// <summary>One strobe per emitter that pinged in the last 4 s, toward where it is now, fading out.</summary>
        private void DrawPings(Aircraft ac)
        {
            pingStale.Clear();
            int used = 0;
            foreach (var kv in pings)
            {
                Unit u = kv.Key;
                Ping p = kv.Value;
                float age = Time.time - p.Time;
                if (u == null || u.disabled || age > PingLife) { pingStale.Add(u); continue; }
                if (used >= strobes.Length || radarLocks.Contains(u)) continue; // a locked emitter gets the lock strobe below

                Vector3 rel = u.GlobalPosition() - ac.GlobalPosition();
                float bearing = Mathf.DeltaAngle(noseYaw, Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg);
                Strobe s = strobes[used++];
                if (!s.Pivot.gameObject.activeSelf) s.Pivot.gameObject.SetActive(true);
                s.Pivot.localEulerAngles = new Vector3(0, 0, -bearing);
                s.Tag.rectTransform.localEulerAngles = new Vector3(0, 0, bearing); // keep the letter upright

                Color c = p.IsTarget || p.Detected ? HudB.Ink : HudB.InkDim;
                c.a *= 1f - age / PingLife;
                s.Bar.color = c;
                s.Tag.color = c;
                Ui.SetText(s.Tag, p.Air ? "A" : "G");
            }
            foreach (Unit u in pingStale) pings.Remove(u);

            // Radar locks on us: pulsing orange strobes toward each plane holding one, tagged L.
            float pulse = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.PI * 3f));
            foreach (Unit u in radarLocks)
            {
                if (u == null || used >= strobes.Length) continue;
                Vector3 rel = u.GlobalPosition() - ac.GlobalPosition();
                float bearing = Mathf.DeltaAngle(noseYaw, Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg);
                Strobe s = strobes[used++];
                if (!s.Pivot.gameObject.activeSelf) s.Pivot.gameObject.SetActive(true);
                s.Pivot.localEulerAngles = new Vector3(0, 0, -bearing);
                s.Tag.rectTransform.localEulerAngles = new Vector3(0, 0, bearing);
                Color c = HudB.Ink;
                c.a = pulse;
                s.Bar.color = c;
                s.Tag.color = c;
                Ui.SetText(s.Tag, "L");
            }
            for (int i = used; i < strobes.Length; i++)
                if (strobes[i].Pivot.gameObject.activeSelf) strobes[i].Pivot.gameObject.SetActive(false);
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
