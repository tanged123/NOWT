using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Shows where the things happen that Radio Director's voices report: a ring for half a minute on the full-screen map,
    /// with a word on what it is, and on the minimap. The words themselves are a radio caption already
    /// (see <see cref="StoryVoice"/>), and the game's messages name the base, so nothing else is added. In the RTS mode
    /// Theater Command shows the same reports its own way.
    /// </summary>
    internal static class MapReports
    {
        /// <summary>One report. Its place is where the unit is now, as far as the player's side knows, or where it happened.</summary>
        private sealed class Report
        {
            public string Label;
            public Unit Unit;
            public bool Follows, Seen; // it moves with the unit; the player's side has known where that is
            public Vector3 Place;
            public float Start;
        }

        private sealed class Mark
        {
            public RectTransform Rt;
            public Image Ring;
            public TextMeshProUGUI Label;
        }

        private const float Life = 30f, Fade = 2f, Pulse = 6f, Size = 26f;
        private const int Most = 4;

        private static readonly Dictionary<string, string> labels = new Dictionary<string, string>
        {
            { "base.taken", "BASE TAKEN" }, { "base.lost", "BASE LOST" }, { "super.theirs", "ENEMY HEAVY MISSILE" }, { "super.ours", "OUR HEAVY MISSILE" },
            { "super.down", "HEAVY MISSILE DOWN" }, { "ship.lost", "SHIP LOST" }, { "aces.arrive", "ENEMY ACES" }, { "aces.defeated", "ACES DEFEATED" }
        };

        private static readonly List<Report> reports = new List<Report>(); // oldest first
        private static readonly List<Mark> marks = new List<Mark>();
        private static bool failed;

        /// <summary>Once, at startup: listens to Radio Director, from 1.1.1 on.</summary>
        internal static void Connect(Type radio)
        {
            EventInfo reported = radio.GetEvent("Reported", BindingFlags.Public | BindingFlags.Static);
            if (reported?.EventHandlerType == typeof(Action<string, string, Unit, Vector3>))
                reported.AddEventHandler(null, (Action<string, string, Unit, Vector3>)Add);
        }

        /// <summary>what: Radio Director's name for it. place: in the scene, or zero for none.</summary>
        private static void Add(string what, string about, Unit unit, Vector3 place)
        {
            if (!labels.TryGetValue(what, out string label) || (unit == null && place == Vector3.zero)) return;
            reports.Add(new Report
            {
                Label = label, Unit = unit, Follows = unit != null && !unit.disabled, Start = Time.timeSinceLevelLoad,
                Place = place.ToGlobalPosition().AsVector3()
            });
            if (reports.Count > Most) reports.RemoveAt(0);
        }

        /// <summary>Where the reports of the last half minute are, in metres on the map, and how strongly each shows.</summary>
        internal static IEnumerable<(Vector3 place, float alpha, string label)> Current()
        {
            float now = Time.timeSinceLevelLoad;
            reports.RemoveAll(r => now - r.Start > Life || now < r.Start); // the second: another mission
            foreach (Report r in reports)
            {
                if (!Known(r)) continue;
                float age = now - r.Start, alpha = Mathf.Clamp01((Life - age) / Fade);
                if (age < Pulse) alpha *= 0.65f + 0.35f * Mathf.Cos(age * Mathf.PI * 2f);
                yield return (r.Place, alpha, r.Label);
            }
        }

        /// <summary>Moves a report along with its unit. False while the player's side doesn't know where an enemy is.</summary>
        private static bool Known(Report r)
        {
            if (!r.Follows) return true;
            if (r.Unit == null || r.Unit.disabled) return r.Seen;
            if (!GameManager.GetLocalHQ(out FactionHQ ours) || r.Unit.NetworkHQ == ours) r.Place = r.Unit.GlobalPosition().AsVector3();
            else
            {
                TrackingInfo tracked = ours.GetTrackingData(r.Unit.persistentID);
                if (tracked == null) return false;
                r.Place = tracked.GetPosition().AsVector3();
            }
            return r.Seen = true;
        }

        /// <summary>Every frame, for the full-screen map.</summary>
        internal static void LateUpdate()
        {
            if (failed || (reports.Count == 0 && marks.Count == 0)) return;
            try { Draw(); }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogWarning($"Map: the radio's reports are not marked: {e}");
            }
        }

        private static void Draw()
        {
            marks.RemoveAll(m => m.Rt == null); // the last mission's map is gone
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            int used = 0;
            if (map != null && map.iconLayer != null && DynamicMap.mapMaximized && !ModCompat.GroundControl.CommanderActive)
                foreach ((Vector3 place, float alpha, string label) in Current())
                {
                    if (used == marks.Count) marks.Add(Make(map.iconLayer.transform));
                    Mark m = marks[used++];
                    if (!m.Rt.gameObject.activeSelf) m.Rt.gameObject.SetActive(true);
                    m.Rt.localPosition = new Vector3(place.x, place.z, 0f) * map.mapDisplayFactor;
                    m.Rt.localScale = Vector3.one / map.mapImage.transform.localScale.x; // the same size at every zoom
                    m.Rt.eulerAngles = Vector3.zero;
                    m.Ring.color = HudB.WithAlpha(HudB.Ink, alpha);
                    m.Label.alpha = alpha;
                    Ui.SetText(m.Label, label);
                }
            for (int i = used; i < marks.Count; i++)
                if (marks[i].Rt.gameObject.activeSelf) marks[i].Rt.gameObject.SetActive(false);
        }

        private static Mark Make(Transform layer)
        {
            var middle = new Vector2(0.5f, 0.5f);
            var m = new Mark { Rt = Ui.Place(Ui.Rect("NOWT.Report", layer), middle, middle, Vector2.zero, new Vector2(Size, Size)) };
            m.Ring = Ui.Image(m.Rt, "Ring", HudB.Ink);
            m.Ring.sprite = MissileRadar.ThinRing(Size, 2f);
            Ui.Fill(m.Ring.rectTransform);
            m.Label = HudB.Label(m.Rt, "Label", 11, TextAlignmentOptions.Top);
            Ui.Place(m.Label.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(200f, 16f));
            return m;
        }
    }
}
