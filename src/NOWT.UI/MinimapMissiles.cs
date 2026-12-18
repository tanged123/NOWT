using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static NOWT.MissileThreatMath;

namespace NOWT.UI
{
    /// <summary>
    /// Incoming missiles on the new minimap (MinimapV2), so the warning sits where you already look for threats
    /// instead of flashing on the screen. The game's list is used as is: MissileWarning.knownMissiles, the
    /// missiles your side knows are coming at you (close enough to see, or tracked by radar). Missiles the game
    /// hasn't warned you about yet stay hidden.
    ///
    /// Each missile: a small dart pointing the way it flies, a thin line from you to it (so its bearing reads at
    /// a glance even when the dart is small), and a tag with its seeker and seconds to impact ("ARH 7"). Missiles
    /// beyond the map's range ride the rim at their bearing. Critical missiles (MissileThreatMath.Critical: an
    /// active radar missile whose own seeker is up, a semi-active one being guided onto you, or anything under
    /// 5 s) get a solid line and an inverse tag. Nothing blinks.
    /// </summary>
    internal class MinimapMissiles
    {
        private const int MaxShown = 6;
        private const float RimPad = 9f;            // darts on the rim sit this far inside it
        private const float TagSize = 11f, TagH = 15f;

        private sealed class View
        {
            public RectTransform Dart;
            public Chevron Head;
            public Image Line;
            public HudB.Tag Tag;
        }

        private sealed class Track
        {
            public float Dist, Closing;
            public bool Has;
            public int Seen;
        }

        private struct Entry
        {
            public Missile M;
            public Vector3 Pos;
            public float Tti;
            public string Seeker;
            public bool Critical;
        }

        private readonly View[] views = new View[MaxShown];
        private readonly Dictionary<Missile, Track> tracks = new Dictionary<Missile, Track>();
        private readonly List<Missile> stale = new List<Missile>();
        private readonly List<Entry> entries = new List<Entry>();

        /// <param name="lines">Layer for the lines (under the unit icons).</param>
        /// <param name="icons">Layer for the darts and tags (over the unit icons).</param>
        public MinimapMissiles(RectTransform lines, RectTransform icons)
        {
            Vector2 tl = new Vector2(0, 1), mid = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < MaxShown; i++)
            {
                var v = new View();
                v.Line = Ui.Image(lines, "MissileLine", HudB.InkFaint);
                v.Line.raycastTarget = false;
                Ui.Place(v.Line.rectTransform, tl, new Vector2(0.5f, 0f), MinimapV2.Own, new Vector2(1.5f, 0f));

                v.Dart = Ui.Place(Ui.Rect("Missile", icons), tl, mid, Vector2.zero, new Vector2(12, 12));
                Image trail = Ui.Image(v.Dart, "Trail", HudB.Ink);
                trail.raycastTarget = false;
                Ui.Place(trail.rectTransform, mid, new Vector2(0.5f, 1f), new Vector2(0, -2), new Vector2(1.5f, 9));
                v.Head = Chevron.Make(v.Dart, "Head", HudB.Ink, HudB.Dark);
                Ui.Place(v.Head.rectTransform, mid, mid, new Vector2(0, 2), new Vector2(11, 11));

                v.Tag = new HudB.Tag(icons, "MissileTag", TagSize, TextAlignmentOptions.Midline);
                v.Tag.Rect.anchorMin = v.Tag.Rect.anchorMax = tl;
                v.Tag.Rect.pivot = new Vector2(0f, 0.5f);
                v.Tag.Rect.sizeDelta = new Vector2(10, TagH);
                v.Tag.Back.raycastTarget = false;
                views[i] = v;
                Show(v, false);
            }
        }

        public void Update(Aircraft ac, Vector3 me, float mpp, float hdg)
        {
            Collect(ac);
            int n = Mathf.Min(entries.Count, MaxShown);
            for (int i = 0; i < n; i++) Draw(views[i], entries[i], me, mpp, hdg);
            for (int i = n; i < MaxShown; i++) Show(views[i], false);
        }

        public void Hide()
        {
            foreach (View v in views) Show(v, false);
            tracks.Clear();
        }

        private void Collect(Aircraft ac)
        {
            entries.Clear();
            MissileWarning mw = ac.GetMissileWarningSystem();
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            int frame = Time.frameCount;
            Vector3 mine = ac.GlobalPosition().AsVector3();
            if (mw != null && mw.knownMissiles != null)
            {
                foreach (Missile m in mw.knownMissiles)
                {
                    if (m == null || m.disabled) continue;
                    Vector3 pos = m.GlobalPosition().AsVector3();
                    float d = (pos - mine).magnitude;

                    // Closing speed from the change in distance (works for remote missiles too), smoothed.
                    if (!tracks.TryGetValue(m, out Track t)) tracks[m] = t = new Track();
                    if (t.Has) t.Closing = Mathf.Lerp(t.Closing, (t.Dist - d) / dt, 1f - Mathf.Exp(-4f * dt));
                    t.Dist = d;
                    t.Has = true;
                    t.Seen = frame;

                    string seeker = "";
                    try { seeker = m.GetSeekerType() ?? ""; } catch { /* no seeker */ }
                    float tti = TimeToImpact(d, t.Closing);
                    entries.Add(new Entry
                    {
                        M = m,
                        Pos = pos,
                        Tti = tti,
                        Seeker = seeker,
                        Critical = Critical(seeker, (MissileThreatMath.SeekerMode)(int)m.seekerMode, tti)
                    });
                }
            }

            stale.Clear();
            foreach (var kv in tracks)
                if (kv.Key == null || kv.Value.Seen != frame) stale.Add(kv.Key);
            foreach (Missile m in stale) tracks.Remove(m);

            // Most urgent first: critical ones, then by time to impact.
            entries.Sort((a, b) => a.Critical != b.Critical ? (a.Critical ? -1 : 1) : a.Tti.CompareTo(b.Tti));
        }

        private static void Draw(View v, Entry e, Vector3 me, float mpp, float hdg)
        {
            Show(v, true);
            Vector2 p = MinimapV2.ToMap(e.Pos, me, mpp, hdg);
            Vector2 fromOwn = p - MinimapV2.Own;
            bool onRim = !MinimapV2.Inside(p, -RimPad);
            if (onRim)
            {
                // Slide out along the bearing from you until it meets the rim (you sit below the map's centre).
                Vector2 dir = fromOwn.sqrMagnitude > 1e-4f ? fromOwn.normalized : Vector2.up;
                p = MinimapV2.Own + dir * RimDistance(dir);
                fromOwn = p - MinimapV2.Own;
            }

            // Dart: points along the missile's track, relative to your heading (the map is heading-up).
            Vector3 mf = e.M.transform.forward;
            float yaw = Mathf.Atan2(mf.x, mf.z) * Mathf.Rad2Deg;
            v.Dart.anchoredPosition = p;
            v.Dart.localEulerAngles = new Vector3(0, 0, -Mathf.DeltaAngle(hdg, yaw));
            v.Head.Hollow = onRim;

            // Line from you to the dart.
            RectTransform lr = v.Line.rectTransform;
            lr.sizeDelta = new Vector2(e.Critical ? 2f : 1.5f, fromOwn.magnitude);
            lr.localEulerAngles = new Vector3(0, 0, -Mathf.Atan2(fromOwn.x, fromOwn.y) * Mathf.Rad2Deg);
            Color lc = e.Critical ? HudB.Ink : HudB.InkFaint;
            if (v.Line.color != lc) v.Line.color = lc;

            // Tag beside the dart, on the side away from the rim so it stays on the map.
            float w = v.Tag.Set(Label(e.Seeker, e.Tti), e.Critical);
            bool left = p.x > MinimapV2.MapW / 2f;
            bool below = p.y > -24f;
            v.Tag.Rect.anchoredPosition = InsideCircle(p + new Vector2(left ? -10f - w : 10f, below ? -12f : 0f), w);
        }

        /// <summary>
        /// Moves a tag (left-middle at pos, w wide) towards the map's centre until all of it is inside the round
        /// map, so the mask never clips the countdown of a missile pinned to the rim (behind you, say).
        /// </summary>
        private static Vector2 InsideCircle(Vector2 pos, float w)
        {
            float r = MinimapV2.Radius - 2f;
            for (int i = 0; i < 40; i++)
            {
                float far = 0f;
                for (int c = 0; c < 4; c++)
                {
                    Vector2 corner = pos + new Vector2(c % 2 == 0 ? 0f : w, c < 2 ? -TagH / 2f : TagH / 2f);
                    far = Mathf.Max(far, (corner - MinimapV2.MapMid).magnitude);
                }
                if (far <= r) break;
                Vector2 toMid = MinimapV2.MapMid - (pos + new Vector2(w / 2f, 0f));
                if (toMid.sqrMagnitude < 1f) break;
                pos += toMid.normalized * Mathf.Min(far - r + 1f, 6f);
            }
            return pos;
        }

        /// <summary>How far from your marker, along dir, the dart reaches the rim (less the padding).</summary>
        private static float RimDistance(Vector2 dir)
        {
            // Solve |Own + dir*t - MapMid| = Radius - RimPad for t > 0.
            Vector2 o = MinimapV2.Own - MinimapV2.MapMid;
            float r = MinimapV2.Radius - RimPad;
            float b = Vector2.Dot(o, dir), c = o.sqrMagnitude - r * r;
            float disc = b * b - c;
            return disc > 0f ? -b + Mathf.Sqrt(disc) : r;
        }

        private static void Show(View v, bool on)
        {
            if (v.Dart.gameObject.activeSelf != on) v.Dart.gameObject.SetActive(on);
            if (v.Line.gameObject.activeSelf != on) v.Line.gameObject.SetActive(on);
            if (v.Tag.Rect.gameObject.activeSelf != on) v.Tag.Rect.gameObject.SetActive(on);
        }
    }
}
