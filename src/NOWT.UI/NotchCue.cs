using System.Collections.Generic;
using TMPro;
using UnityEngine;
using static NOWT.GunLeadMath;
using static NOWT.UI.VecConvert;

namespace NOWT.UI
{
    /// <summary>
    /// The notch cue in the chase view: where to point your flight path to beam a radar missile. Since 0.35 the
    /// game draws this cue (a tall hollow box) only on the cockpit's 3D HUD glass. This puts it back outside
    /// the cockpit, in the same place, with the same maths (NotchMath).
    ///
    /// One box for each active or semi-active radar missile your side knows is aimed at you
    /// (MissileWarning.knownMissiles), up to three. The box sits 90 degrees from the line to the radar that guides
    /// the missile: the missile itself for ARH, the launching radar for SARH when known (Missile.GetEvasionPoint,
    /// as the game). Put the flight path marker in the box. The most dangerous missile (the one whose radar is
    /// on you, then the nearest) is bright with an inverse label; the rest are dim. The label says NO LOCK while the
    /// missile's radar has lost you (Missile.seekerMode) and LOST YOU for a moment after it gives up (LostMissiles).
    ///
    /// Until you're lined up (flight path within about 2 degrees of the beam, NotchMath.BeamEnter/BeamExit) the
    /// box pulses like the game's: yellow and red while the missile's radar is locked on you, green and yellow
    /// while it's still searching. Lined up it holds steady yellow ("now jam") and turns steady green once
    /// the missile really has no lock, so it stays yellow while a weak jammer isn't enough.
    /// Colours come from the game's theme.
    ///
    /// Beaming cuts the radar's Doppler return a lot, which makes chaff and your jammer far more effective. It
    /// doesn't break a lock by itself, so the cue never claims you're safe.
    /// </summary>
    internal class NotchCue
    {
        private const int MaxShown = 3;
        private const float HeightDeg = 14f, WidthDeg = 2.3f; // the game's box at its 50 degree reference view
        private const float MinW = 16f, MinH = 90f, MaxH = 320f;
        private const float AimDistance = 2000f;              // the box is drawn at a point this far along the beam
        private const float PulseHz = 3f;                     // colour pulses a second, as the game's cue

        private sealed class View
        {
            public RectTransform Root;
            public HudB.Lines Box;
            public HudB.Tag Tag;
            public float W, H;
            public Vector3 Dir;
            public bool HasDir, Beaming;
            public Missile Owner;
        }

        private struct Entry
        {
            public Missile M;
            public Vector3 Guide;
            public float Dist;
            public string Seeker;
            public bool Locked, NoLock, Lost;
        }

        private readonly LostMissiles lost;
        private readonly View[] views = new View[MaxShown];
        private readonly List<Entry> entries = new List<Entry>();

        public NotchCue(Transform parent, LostMissiles lost)
        {
            this.lost = lost;
            Vector2 mid = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < MaxShown; i++)
            {
                var v = new View();
                v.Root = Ui.Place(Ui.Rect("NotchCue" + i, parent), mid, mid, Vector2.zero, new Vector2(MinW, MinH));
                v.Box = HudB.LinesAt(v.Root, "Box", 0, 0, MinW, MinH, 2f);
                v.Tag = new HudB.Tag(v.Root, "Label", 12, TextAlignmentOptions.Midline);
                v.Tag.Back.raycastTarget = false;
                v.Tag.Rect.anchorMin = v.Tag.Rect.anchorMax = new Vector2(0.5f, 0f);
                v.Tag.Rect.pivot = new Vector2(0.5f, 1f);
                v.Tag.Rect.sizeDelta = new Vector2(10f, 16f);
                views[i] = v;
                v.Root.gameObject.SetActive(false);
            }
        }

        public void Hide()
        {
            foreach (View v in views)
            {
                v.Owner = null;
                v.HasDir = false;
                if (v.Root.gameObject.activeSelf) v.Root.gameObject.SetActive(false);
            }
        }

        public void Update(Aircraft ac)
        {
            Camera cam = SceneSingleton<CameraStateManager>.i?.mainCamera;
            if (!Plugin.Cfg.HudNotchCue.Value || !ChaseMarkersPatch.FlatOverride || cam == null) { Hide(); return; }

            Collect(ac);
            Rigidbody rb = ac.cockpit != null ? ac.cockpit.rb : null;
            Vector3 vel = rb != null ? rb.velocity : ac.transform.forward * ac.speed;
            Vector3 own = ac.GlobalPosition().AsVector3();
            Vector3 fwd = ac.transform.forward;
            float pxPerDeg = HudCanvas.Rect != null ? HudCanvas.Rect.rect.height / Mathf.Max(cam.fieldOfView, 1f) : 20f;
            float w = Mathf.Max(MinW, Mathf.Round(WidthDeg * pxPerDeg));
            float h = Mathf.Clamp(Mathf.Round(HeightDeg * pxPerDeg), MinH, MaxH);

            int n = Mathf.Min(entries.Count, MaxShown);
            for (int i = 0; i < n; i++)
            {
                View v = views[i];
                Entry e = entries[i];
                if (v.Owner != e.M) { v.Owner = e.M; v.HasDir = false; v.Beaming = false; }
                if (NotchMath.BeamDirection(V(vel), V(e.Guide - own), V(fwd), out Vec d)) { v.Dir = U(d); v.HasDir = true; }
                v.Beaming = NotchMath.StillBeaming(v.Beaming, V(vel), V(e.Guide - own));
                // Along the line (no direction): keep the last one, as the game does.
                if (!v.HasDir || !HudCanvas.WorldToCanvas(cam, ac.transform.position + v.Dir * AimDistance, out Vector2 p))
                {
                    if (v.Root.gameObject.activeSelf) v.Root.gameObject.SetActive(false);
                    continue;
                }
                Draw(v, e, p, w, h, i == 0 && !e.Lost);
            }
            for (int i = n; i < MaxShown; i++)
            {
                views[i].Owner = null;
                if (views[i].Root.gameObject.activeSelf) views[i].Root.gameObject.SetActive(false);
            }
        }

        private void Collect(Aircraft ac)
        {
            entries.Clear();
            MissileWarning mw = ac.GetMissileWarningSystem();
            if (mw == null || mw.knownMissiles == null) return;
            Vector3 own = ac.GlobalPosition().AsVector3();
            foreach (Missile m in mw.knownMissiles) Add(m, own, false);
            foreach (Missile m in lost.All) Add(m, own, true);
            // The one whose radar is on you first, then the nearest (as the game's threat list); those that gave up last.
            entries.Sort((a, b) => a.Lost != b.Lost ? (a.Lost ? 1 : -1) : a.Locked != b.Locked ? (a.Locked ? -1 : 1) : a.Dist.CompareTo(b.Dist));
        }

        private void Add(Missile m, Vector3 own, bool gaveUp)
        {
            if (m == null || m.disabled) return;
            string seeker = "";
            try { seeker = m.GetSeekerType() ?? ""; } catch { /* no seeker */ }
            seeker = seeker.Trim();
            if (seeker != "ARH" && seeker != "SARH") return;
            var mode = (MissileThreatMath.SeekerMode)(int)m.seekerMode;
            entries.Add(new Entry
            {
                M = m,
                Guide = m.GetEvasionPoint().AsVector3(),
                Dist = (m.GlobalPosition().AsVector3() - own).magnitude,
                Seeker = seeker,
                Locked = !gaveUp && MissileThreatMath.Critical(seeker, mode, float.PositiveInfinity),
                NoLock = MissileThreatMath.NoLock(seeker, mode),
                Lost = gaveUp
            });
        }

        private static void Draw(View v, Entry e, Vector2 p, float w, float h, bool primary)
        {
            if (!v.Root.gameObject.activeSelf) v.Root.gameObject.SetActive(true);
            v.Root.anchoredPosition = p;
            if (w != v.W || h != v.H)
            {
                v.W = w; v.H = h;
                v.Root.sizeDelta = new Vector2(w, h);
                HudB.At(v.Box.rectTransform, 0, 0, w, h);
                v.Box.Clear();
                v.Box.Add(true, new Vector2(0, 0), new Vector2(w, 0), new Vector2(w, h), new Vector2(0, h));
            }
            // Lined up: steady green once it has no lock, else steady yellow. Not lined up: pulse like the game
            // (green/yellow while the missile searches, yellow/red while its radar is locked on you).
            Color c;
            if (e.Lost) c = HudB.Ink;
            else if (v.Beaming) c = e.NoLock ? HudB.Ink : Ui.HudWarning;
            else
            {
                float k = 0.5f - 0.5f * Mathf.Cos(Time.time * PulseHz * 2f * Mathf.PI);
                c = e.NoLock ? Color.Lerp(HudB.Ink, Ui.HudWarning, k) : Color.Lerp(Ui.HudWarning, Ui.HudAlert, k);
            }
            if (!primary) c.a = HudB.InkDim.a;
            if (v.Box.enabled == e.Lost) v.Box.enabled = !e.Lost; // it gave up: only the label, nothing left to notch
            if (v.Box.color != c) v.Box.color = c;

            string km = (PlayerSettings.unitSystem == PlayerSettings.UnitSystem.Metric ? e.Dist * 0.001f : e.Dist * 0.000539957f).ToString("F1");
            string state = e.Lost ? " " + MissileThreatMath.LostText : e.NoLock ? " " + MissileThreatMath.NoLockText : "";
            float tw = v.Tag.Set(MissileThreatMath.ShortSeeker(e.Seeker) + " " + km + state, primary, faded: !primary);
            v.Tag.Rect.anchoredPosition = new Vector2(0f, -4f);
            v.Tag.Rect.sizeDelta = new Vector2(tw, 16f);
            if (primary) { if (v.Tag.Back.color != c) v.Tag.Back.color = c; }
            else if (v.Tag.Text.color != c) v.Tag.Text.color = c;
        }
    }
}
