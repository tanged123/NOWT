using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Threats card (docs/hud-layout.md, zone R1): one navy panel, 300 wide, in the top-right corner, always shown with
    /// the HUD. Missiles come from MissileThreats (the game's own warning list, MissileWarning.knownMissiles: locked on
    /// you and within 5 km with line of sight, or tracked by radar).
    ///  - Header, the threat type first: the most urgent missile's seeker in a solid orange tag (IR, SARH, ARH, OPT),
    ///    its name and the seconds to impact on the right; under it the distance and clock position ("4.2 km, 7
    ///    o'clock high"). Seconds and rim turn orange when it is critical: impact in under 5 s, or a radar missile's
    ///    own seeker has locked ("seeker active"). With no missiles: THREATS and Clear, Radar ping or Radar lock.
    ///  - Scope, top-down, nose up (heading only, so it stays readable when you roll): rings at a third, two thirds
    ///    and all of the range (6 km by default); missiles further out sit on the rim as hollow chevrons. Each missile
    ///    is a chevron pointing the way it flies with its seeker tag; the most urgent is orange with its distance and a
    ///    dashed line to you. Radar pings from Aircraft.onRadarWarning (the game's RWR event) strobe on the rim toward
    ///    the emitter and fade over 4 s: amber = detected you, dim = swept, orange = a ground radar guiding a missile.
    ///    Tag A = aircraft radar, G = ground, L = a radar lock (lock overhaul).
    ///  - One row per other missile under the scope (seeker, name, distance, seconds), up to three, then "+N more".
    /// CNO-EVIL's TSD takes the scope's place when it is on.
    /// </summary>
    internal class MissileRadar
    {
        private const float W = 300, HeaderH = 64, Disc = 200, RMax = 96, MaxShown = 6;
        private const float ScopeH = Disc + 8, TsdH = 254, RowH = 22, RowsGap = 4, PadB = 10, PadX = 14;
        private const int MaxRows = 3; // other missiles listed under the scope; a fourth row reads "+N more"
        /// <summary>Tallest the card gets: header, scope (or the taller TSD) and every row.</summary>
        private const float MaxH = HeaderH + TsdH + RowsGap + (MaxRows + 1) * RowH + PadB;
        private const float Right = 32f, Top = 32f, Gap = 16f;
        private const float MapInset = 32f; // both minimaps sit 32 from the bottom-right corner of the bottom dock
        private static readonly Vector2 Center = new Vector2(W / 2f, -(HeaderH + ScopeH / 2f)); // from the card's top-left

        private readonly RectTransform root;
        private readonly RectTransform scope; // our radar; hidden while CNO-EVIL's TSD shows
        private readonly CnoTsdPanel cnoTsd;
        private readonly Image card, tag;
        private readonly TextMeshProUGUI title, tagText, threatName, seconds, callout;
        private readonly Row[] rows = new Row[MaxRows + 1];
        private readonly Image rim;
        private readonly TextMeshProUGUI[] ringLabels = new TextMeshProUGUI[3];
        private readonly Blip[] blips = new Blip[(int)MaxShown];
        private readonly Image[] dashes = new Image[16];

        private readonly MissileThreats threats;
        private IReadOnlyList<MissileThreats.Entry> entries = System.Array.Empty<MissileThreats.Entry>();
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

        private class Row
        {
            public RectTransform Rt;
            public Image Chip;
            public TextMeshProUGUI Seeker, Name, Dist, Secs;
        }

        private class Blip
        {
            public Chevron Mark;
            public Image Chip;
            public TextMeshProUGUI Seeker, Dist;
            public RectTransform Label;
        }

        public MissileRadar(Transform parent, MissileThreats threats)
        {
            this.threats = threats;
            // Pinned to the top-right corner so it stays at the top on taller screens (16:10, 4:3) too.
            root = Ui.Place(Ui.Rect("MissileRadar", parent), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-Right, -Top), new Vector2(W, MaxH));
            card = Ui.Image(root, "Card", Ui.HudPanel);
            Ui.Place(card.rectTransform, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(W, HeaderH + ScopeH + PadB));
            Vector2 tl = new Vector2(0, 1);

            // Header. Idle: a tracked label and a state word on one line. Threat: tag, name, seconds; callout below.
            title = Ui.Label(root, "Title", 12, Ui.HudLabel, TextAlignmentOptions.MidlineLeft, bold: true);
            title.characterSpacing = 9f;
            title.text = "THREATS";
            Ui.Place(title.rectTransform, tl, new Vector2(0, 0.5f), new Vector2(PadX, -24), new Vector2(120, 20));
            tag = Ui.Image(root, "Tag", Ui.Orange);
            Ui.Place(tag.rectTransform, tl, new Vector2(0, 0.5f), new Vector2(PadX, -24), new Vector2(40, 22));
            tagText = Ui.Label(tag.rectTransform, "Seeker", 14, Ui.HudInk, TextAlignmentOptions.Center, bold: true);
            tagText.color = new Color(Ui.HudInk.r, Ui.HudInk.g, Ui.HudInk.b, 1f);
            Ui.Fill(tagText.rectTransform);
            threatName = Ui.Label(root, "Name", 20, Ui.HudPaper, TextAlignmentOptions.MidlineLeft, bold: true);
            threatName.enableWordWrapping = false;
            threatName.overflowMode = TextOverflowModes.Ellipsis;
            seconds = Ui.Label(root, "Seconds", 26, Ui.HudPaper, TextAlignmentOptions.MidlineRight, bold: true);
            seconds.richText = true;
            seconds.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(seconds.rectTransform, new Vector2(1, 1), new Vector2(1, 0.5f), new Vector2(-PadX, -24), new Vector2(90, 30));
            callout = Ui.Label(root, "Callout", 13, Ui.HudLabel, TextAlignmentOptions.MidlineLeft, bold: true);
            callout.richText = true;
            callout.enableWordWrapping = false;
            Ui.Place(callout.rectTransform, tl, new Vector2(0, 0.5f), new Vector2(PadX, -49), new Vector2(W - 2 * PadX, 18));

            for (int i = 0; i < rows.Length; i++) rows[i] = MakeRow(root, i);

            // Scope.
            int first = root.childCount; // the scope's parts start here; they move into one holder below
            Image disc = Ui.Image(root, "Disc", new Color(Ui.HudInk.r, Ui.HudInk.g, Ui.HudInk.b, 0.6f));
            disc.sprite = Ui.BigDisc;
            Ui.Place(disc.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(Disc, Disc));
            rim = Ring(root, "Rim", RMax * 2f, 2f, new Color(1f, 1f, 1f, 0.35f));
            Color ring = new Color(1f, 1f, 1f, 0.14f);
            Ring(root, "Ring2", RMax * 2f * 2f / 3f, 1f, ring);
            Ring(root, "Ring1", RMax * 2f / 3f, 1f, ring);

            // Nose wedge (±30°) and the four tick marks.
            Color wedge = new Color(1f, 1f, 1f, 0.10f), tick = new Color(1f, 1f, 1f, 0.45f);
            foreach (float a in new[] { -30f, 30f }) Spoke(root, a, 0f, RMax, 1f, wedge);
            for (int i = 0; i < 4; i++) Spoke(root, i * 90f, RMax - 8f, RMax, 2f, tick);

            for (int i = 0; i < 3; i++)
            {
                var l = Ui.Label(root, "RingLabel", 9, new Color(1f, 1f, 1f, 0.6f), TextAlignmentOptions.TopLeft, bold: true);
                Ui.Place(l.rectTransform, new Vector2(0, 1), new Vector2(0, 1), Center + new Vector2(4, RMax * (i + 1) / 3f - 2f), new Vector2(30, 12));
                ringLabels[i] = l;
            }

            for (int i = 0; i < dashes.Length; i++)
            {
                dashes[i] = Ui.Image(root, "Dash", Ui.Orange);
                Ui.Place(dashes[i].rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(1.5f, 4f));
            }

            // Your aircraft.
            var own = Chevron.Make(root, "Own", Color.white, new Color(0.05f, 0.06f, 0.08f, 1f));
            Ui.Place(own.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(16, 16));

            for (int i = 0; i < strobes.Length; i++) strobes[i] = MakeStrobe(root);
            for (int i = 0; i < blips.Length; i++) blips[i] = MakeBlip(root);

            // The scope's parts go in one holder, so CNO-EVIL's TSD can take its place under the header.
            scope = Ui.Rect("Scope", root);
            Ui.Fill(scope);
            while (root.childCount > first + 1) root.GetChild(first).SetParent(scope, false);
            RectTransform tsdSlot = Ui.Place(Ui.Rect("TsdSlot", root), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -HeaderH), new Vector2(W, TsdH));
            cnoTsd = new CnoTsdPanel(tsdSlot);
            root.gameObject.SetActive(false);
        }

        /// <summary>A bar on the inside of the rim plus a type tag, on a pivot at the scope centre turned to the bearing.</summary>
        private static Strobe MakeStrobe(RectTransform parent)
        {
            var s = new Strobe { Pivot = Ui.Place(Ui.Rect("Ping", parent), new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, Vector2.zero) };
            s.Bar = Ui.Image(s.Pivot, "Bar", Ui.HudCaution);
            Ui.Place(s.Bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0, RMax - 1f), new Vector2(5, 22));
            s.Tag = Ui.Label(s.Pivot, "Tag", 10, Ui.HudCaution, TextAlignmentOptions.Center, bold: true, outline: true);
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

        private static Row MakeRow(RectTransform parent, int i)
        {
            var r = new Row { Rt = Ui.Place(Ui.Rect("Row" + i, parent), new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(W, RowH)) };
            r.Chip = Ui.Image(r.Rt, "Chip", new Color(1f, 1f, 1f, 0.14f));
            Ui.Place(r.Chip.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(PadX, 0), new Vector2(38, 16));
            r.Seeker = Ui.Label(r.Chip.rectTransform, "Seeker", 11, Ui.HudPaper, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(r.Seeker.rectTransform);
            r.Name = Ui.Label(r.Rt, "Name", 15, Ui.HudLabel, TextAlignmentOptions.MidlineLeft, bold: true);
            r.Name.enableWordWrapping = false;
            r.Name.overflowMode = TextOverflowModes.Ellipsis;
            Ui.Place(r.Name.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(PadX + 46, 0), new Vector2(124, RowH));
            r.Dist = Ui.Label(r.Rt, "Dist", 15, Ui.HudLabel, TextAlignmentOptions.MidlineRight, bold: true);
            Ui.Place(r.Dist.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-(PadX + 44), 0), new Vector2(64, RowH));
            r.Secs = Ui.Label(r.Rt, "Secs", 15, Ui.HudPaper, TextAlignmentOptions.MidlineRight, bold: true);
            Ui.Place(r.Secs.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-PadX, 0), new Vector2(40, RowH));
            r.Rt.gameObject.SetActive(false);
            return r;
        }

        private static Blip MakeBlip(RectTransform parent)
        {
            var b = new Blip { Mark = Chevron.Make(parent, "Missile", Ui.HudCaution, new Color(0.05f, 0.06f, 0.08f, 1f)) };
            Ui.Place(b.Mark.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Center, new Vector2(18, 18));
            b.Label = Ui.Place(Ui.Rect("Label", parent), new Vector2(0, 1), new Vector2(0, 0.5f), Center, new Vector2(70, 16));
            b.Chip = Ui.Image(b.Label, "Chip", new Color(1f, 1f, 1f, 0.16f));
            b.Seeker = Ui.Label(b.Chip.rectTransform, "Seeker", 9, Ui.HudPaper, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(b.Seeker.rectTransform);
            b.Dist = Ui.Label(b.Label, "Dist", 14, Ui.HudPaper, TextAlignmentOptions.MidlineLeft, bold: true, outline: true);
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
            if (scope.gameObject.activeSelf == tsd) scope.gameObject.SetActive(!tsd);
            radarLocks = Bridge.RadarLocksOnMe(ac);
            if (!tsd) DrawPings(ac);
            Draw(tsd);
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
                parent.rect.height, Top, MaxH, Right, MapInset + HudRoot.BottomInset, mapH, MapInset, mapW, Gap);
            if (!Mathf.Approximately(root.anchoredPosition.x, -right))
                root.anchoredPosition = new Vector2(-right, -Top);
        }

        private void Collect(Aircraft ac)
        {
            threats.Update(ac);
            entries = threats.Entries;
            noseYaw = threats.NoseYaw;
        }

        private void Draw(bool tsd)
        {
            float rangeM = Mathf.Max(Plugin.Cfg.MissileRadarRange.Value, 1f) * 1000f;
            for (int i = 0; i < 3; i++) Ui.SetText(ringLabels[i], Km(rangeM * (i + 1) / 3f, ringLabel: true));

            int urgent = threats.MostUrgent();
            bool any = urgent >= 0;
            DrawHeader(any, any ? entries[urgent] : default);
            int shownRows = DrawRows(urgent, tsd);
            float h = HeaderH + (tsd ? TsdH : ScopeH) + (shownRows > 0 ? RowsGap + shownRows * RowH : 0f) + PadB;
            card.rectTransform.sizeDelta = new Vector2(W, h);
            if (tsd) return;

            if (!any)
            {
                foreach (Blip b in blips)
                    if (b.Mark.gameObject.activeSelf) { b.Mark.gameObject.SetActive(false); b.Label.gameObject.SetActive(false); }
                foreach (Image d in dashes)
                    if (d.gameObject.activeSelf) d.gameObject.SetActive(false);
                rim.color = RimIdle;
                return;
            }
            rim.color = Critical(entries[urgent]) ? Ui.Orange : RimIdle;

            // The nearest missiles get blips; the most urgent always does, in the last slot if it is further out.
            int shownBlips = Mathf.Min(entries.Count, blips.Length);
            Vector2 urgentPos = Vector2.zero;
            for (int i = 0; i < blips.Length; i++)
            {
                Blip b = blips[i];
                bool on = i < shownBlips;
                if (b.Mark.gameObject.activeSelf != on) { b.Mark.gameObject.SetActive(on); b.Label.gameObject.SetActive(on); }
                if (!on) continue;

                int idx = i == shownBlips - 1 && urgent >= shownBlips ? urgent : i;
                MissileThreats.Entry e = entries[idx];
                bool pinned = e.Dist > rangeM, isUrgent = idx == urgent;
                float r = pinned ? RMax : e.Dist / rangeM * RMax;
                float a = e.Bearing * Mathf.Deg2Rad;
                Vector2 p = Center + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
                if (isUrgent) urgentPos = p;

                b.Mark.rectTransform.anchoredPosition = p;
                b.Mark.rectTransform.localEulerAngles = new Vector3(0, 0, -e.Heading);
                b.Mark.Fill = isUrgent ? Ui.Orange : Ui.HudCaution;
                b.Mark.Hollow = pinned;

                bool rightSide = p.x < Center.x; // label away from the centre line
                b.Label.pivot = new Vector2(rightSide ? 0f : 1f, 0.5f);
                b.Label.anchoredPosition = p + new Vector2(rightSide ? 12f : -12f, 0f);
                Ui.SetText(b.Dist, isUrgent ? Km(e.Dist) : ""); // the rows below carry the others' distances

                Ui.SetText(b.Seeker, e.Active ? "ACT" : e.Seeker);
                b.Chip.color = e.Active || isUrgent ? Ui.Orange : new Color(1f, 1f, 1f, 0.16f);
                b.Seeker.color = e.Active || isUrgent ? InkSolid : Ui.HudPaper;
                float chipW = 6f + b.Seeker.preferredWidth;
                float distW = isUrgent ? b.Dist.preferredWidth : 0f;
                Ui.Place(b.Chip.rectTransform, new Vector2(rightSide ? 0 : 1, 0.5f), new Vector2(rightSide ? 0 : 1, 0.5f),
                    new Vector2(rightSide ? 0f : -(isUrgent ? 4f + distW : 0f), 0f), new Vector2(chipW, 13f));
                b.Dist.color = Ui.Orange;
                b.Dist.alignment = rightSide ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
                Ui.Place(b.Dist.rectTransform, new Vector2(rightSide ? 0 : 1, 0.5f), new Vector2(rightSide ? 0 : 1, 0.5f),
                    new Vector2(rightSide ? chipW + 4f : 0f, 0f), new Vector2(40f, 16f));
            }

            // Dashed line from you to the most urgent missile.
            Vector2 dir = urgentPos - Center;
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

        private static readonly Color RimIdle = new Color(1f, 1f, 1f, 0.35f);
        private static readonly Color InkSolid = new Color(Ui.HudInk.r, Ui.HudInk.g, Ui.HudInk.b, 1f);
        private static readonly string LabelHex = Ui.Hex(Ui.HudLabel), OrangeHex = Ui.Hex(Ui.Orange);

        /// <summary>Impact in under 5 s, or a radar missile's own seeker has locked.</summary>
        private static bool Critical(MissileThreats.Entry e) => e.Tti < 5f || e.Active;

        /// <summary>Threat: seeker tag, name, seconds and the callout. None: THREATS and the radar state.</summary>
        private void DrawHeader(bool threat, MissileThreats.Entry e)
        {
            if (tag.gameObject.activeSelf != threat) tag.gameObject.SetActive(threat);
            if (threatName.gameObject.activeSelf != threat) threatName.gameObject.SetActive(threat);
            if (title.gameObject.activeSelf == threat) title.gameObject.SetActive(!threat);
            if (!threat)
            {
                bool lockOn = radarLocks.Count > 0, ping = lockOn;
                foreach (Ping p in pings.Values)
                {
                    if (Time.time - p.Time > PingLife) continue;
                    ping = true;
                    lockOn |= p.IsTarget;
                }
                Ui.SetText(seconds, $"<size=17>{(lockOn ? "Radar lock" : ping ? "Radar ping" : "Clear")}</size>");
                seconds.color = lockOn ? Ui.Orange : ping ? Ui.HudCaution : Ui.HudLabel;
                float rangeKm = Mathf.Max(Plugin.Cfg.MissileRadarRange.Value, 1f);
                Ui.SetText(callout, $"Range {Km(rangeKm * 1000f, ringLabel: true)} km");
                return;
            }

            Ui.SetText(tagText, string.IsNullOrEmpty(e.Seeker) ? "MSL" : e.Seeker);
            float tagW = Mathf.Max(36f, tagText.preferredWidth + 12f);
            tag.rectTransform.sizeDelta = new Vector2(tagW, 22f);
            Ui.Place(threatName.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(PadX + tagW + 8f, -24), new Vector2(W - 2 * PadX - tagW - 8f - 70f, 26));
            Ui.SetText(threatName, string.IsNullOrEmpty(e.Name) ? "Missile" : e.Name);
            bool critical = Critical(e);
            Ui.SetText(seconds, $"{ThreatMath.Seconds(e.Tti)}<size=15><color={LabelHex}> s</color></size>");
            seconds.color = critical ? Ui.Orange : Ui.HudPaper;
            string where = ThreatMath.Callout(e.Dist, e.Bearing, e.Elevation);
            Ui.SetText(callout, e.Active ? $"{where}  <color={OrangeHex}>seeker active</color>" : where);
        }

        /// <summary>One row per other missile under the scope (or the TSD); returns how many rows show.</summary>
        private int DrawRows(int urgent, bool tsd)
        {
            List<int> others = ThreatMath.Others(entries.Count, urgent, MaxRows);
            int more = urgent < 0 ? 0 : entries.Count - 1 - others.Count;
            int shown = others.Count + (more > 0 ? 1 : 0);
            float y0 = -(HeaderH + (tsd ? TsdH : ScopeH) + RowsGap);
            for (int i = 0; i < rows.Length; i++)
            {
                Row r = rows[i];
                bool on = i < shown;
                if (r.Rt.gameObject.activeSelf != on) r.Rt.gameObject.SetActive(on);
                if (!on) continue;
                r.Rt.anchoredPosition = new Vector2(0, y0 - i * RowH);
                bool isMore = i >= others.Count;
                if (r.Chip.gameObject.activeSelf == isMore) r.Chip.gameObject.SetActive(!isMore);
                if (isMore)
                {
                    Ui.SetText(r.Name, $"+{more} more");
                    Ui.SetText(r.Dist, "");
                    Ui.SetText(r.Secs, "");
                    continue;
                }
                MissileThreats.Entry e = entries[others[i]];
                Ui.SetText(r.Seeker, e.Active ? "ACT" : string.IsNullOrEmpty(e.Seeker) ? "MSL" : e.Seeker);
                r.Chip.color = e.Active ? Ui.Orange : new Color(1f, 1f, 1f, 0.14f);
                r.Seeker.color = e.Active ? InkSolid : Ui.HudPaper;
                Ui.SetText(r.Name, string.IsNullOrEmpty(e.Name) ? "Missile" : e.Name);
                Ui.SetText(r.Dist, $"{Km(e.Dist)} km");
                Ui.SetText(r.Secs, $"{ThreatMath.Seconds(e.Tti)} s");
                r.Secs.color = Critical(e) ? Ui.Orange : Ui.HudPaper;
            }
            return shown;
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

                Color c = p.IsTarget ? Ui.Orange : p.Detected ? Ui.HudCaution : new Color(1f, 1f, 1f, 0.55f);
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
                Color c = Ui.Orange;
                c.a = pulse;
                s.Bar.color = c;
                s.Tag.color = c;
                Ui.SetText(s.Tag, "L");
            }
            for (int i = used; i < strobes.Length; i++)
                if (strobes[i].Pivot.gameObject.activeSelf) strobes[i].Pivot.gameObject.SetActive(false);
        }

        internal static string Km(float meters, bool ringLabel = false)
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
            Color inner = hollow ? new Color(0.07f, 0.09f, 0.11f, 1f) : fill; // solid, so the outline colour doesn't show through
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
