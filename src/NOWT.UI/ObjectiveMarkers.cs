using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C in-world markers (design artboard CObjective), replacing the game's green floating text:
    /// a diamond at the point, a slanted label card under it ("TAXI Runway 23", "CAPTURE Airstrip") and
    /// the distance under that. White = navigation (taxi, nearest airbase, plain waypoints),
    /// amber = mission objectives.
    ///
    /// The game still works out every marker (which objectives, where, pinned to the screen edge); the
    /// patches below copy its result each frame and switch its own images/text off while this HUD shows.
    /// Gameplay rule from the design: markers are opaque, but fade to 50% while the aim ring or the nose
    /// marker is over one, so they never hide what you are aiming at.
    /// </summary>
    internal class ObjectiveMarkers
    {
        internal struct Data
        {
            public Vector3 Screen; // screen pixels
            public Vector3 Global; // world position (GlobalPosition), for the minimap
            public bool HasGlobal;
            public string Verb, Target, Dist;
            public bool Mission;
            public int Frame;
        }

        /// <summary>Filled by the patches: game overlay instance → what it showed this frame.</summary>
        internal static readonly Dictionary<object, Data> Live = new Dictionary<object, Data>();

        private class Marker
        {
            public RectTransform rt;
            public CanvasGroup group;
            public Image outer, inner;
            public RectTransform glyph;
            public Image[] glyphParts;
            public SlantCard card;
            public TextMeshProUGUI label, dist;
            public float alpha = 1f;
        }

        private readonly Transform parent;
        private readonly List<Marker> pool = new List<Marker>();
        private readonly List<object> dead = new List<object>();
        private readonly float[][] keepOut = new float[1][]; // HUD panels markers stay off (left, right, bottom, top)

        public ObjectiveMarkers(Transform parent)
        {
            this.parent = parent;
        }

        private Marker Make(int i)
        {
            var m = new Marker();
            m.rt = Ui.Place(Ui.Rect("Objective" + i, parent), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            m.rt.SetAsFirstSibling(); // under every other HUD element
            m.group = m.rt.gameObject.AddComponent<CanvasGroup>();
            m.group.blocksRaycasts = false;
            m.group.interactable = false;

            // Diamond: 30px across (a 21px square turned 45 degrees), 2.5px coloured outline, dark inside.
            m.outer = Ui.Image(m.rt, "Diamond", Ui.CText);
            Ui.Place(m.outer.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(21, 21));
            m.outer.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            m.inner = Ui.Image(m.outer.rectTransform, "Inside", new Color(12 / 255f, 16 / 255f, 20 / 255f, 0.55f));
            Ui.Fill(m.inner.rectTransform, 2.5f, 2.5f, 2.5f, 2.5f);

            // Glyph: two bars making an upward chevron (navigation) or a small filled diamond (mission).
            m.glyph = Ui.Place(Ui.Rect("Glyph", m.rt), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            m.glyphParts = new Image[3];
            for (int k = 0; k < 2; k++)
            {
                m.glyphParts[k] = Ui.Image(m.glyph, "Bar" + k, Ui.CText);
                Ui.Place(m.glyphParts[k].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(k == 0 ? -2.6f : 2.6f, 0), new Vector2(9, 2.2f));
                m.glyphParts[k].rectTransform.localRotation = Quaternion.Euler(0, 0, k == 0 ? 45 : -45);
            }
            m.glyphParts[2] = Ui.Image(m.glyph, "Dot", Ui.Amber);
            Ui.Place(m.glyphParts[2].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(7, 7));
            m.glyphParts[2].rectTransform.localRotation = Quaternion.Euler(0, 0, 45);

            // Label card: 26px tall, slanted, coloured 2.5px top edge; its top 24px below the point.
            m.card = Ui.Slant(m.rt, "Card", new Color(12 / 255f, 16 / 255f, 20 / 255f, 0.78f), Ui.CText, 0f);
            m.card.Slant = 0f; // square label (user asked for no tilt)
            m.card.rectTransform.anchorMin = m.card.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            m.card.rectTransform.pivot = new Vector2(0.5f, 1f);
            m.card.rectTransform.anchoredPosition = new Vector2(0, -24);
            m.label = Ui.Label(m.card.rectTransform, "Text", 15, Ui.CText, TextAlignmentOptions.Center, bold: true);
            m.label.overflowMode = TextOverflowModes.Overflow;
            Ui.Fill(m.label.rectTransform, 0, 1, 0, 0);

            // Thin soft outline + drop shadow (as the kill feed): Label's outline:true (0.3) blobs small bold text.
            m.dist = Ui.Label(m.rt, "Distance", 13, Ui.CText, TextAlignmentOptions.Top, bold: true);
            Ui.Outline(m.dist, 0.15f);
            Ui.Smooth(m.dist);
            Ui.DropShadow(m.dist);
            Ui.Place(m.dist.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0, -56), new Vector2(160, 16));
            return m;
        }

        public void Update(Aircraft ac)
        {
            int frame = Time.frameCount;
            dead.Clear();
            foreach (var kv in Live)
                if (frame - kv.Value.Frame > 2 || kv.Key is UnityEngine.Object o && o == null) dead.Add(kv.Key);
            foreach (object k in dead) Live.Remove(k);

            if (!Plugin.Cfg.ShowObjectiveMarkers.Value) // H: markers off (the minimap still shows objectives)
            {
                HideAll();
                return;
            }

            Rect area = HudRoot.CanvasRect.rect;
            Camera cam = SceneSingleton<CameraStateManager>.i?.mainCamera;
            bool aimShown = Bridge.AimRingShown(); // NOWT-MouseFlight's aim ring
            Vector2 nose = default;
            bool noseShown = cam != null && ac != null && ac.cockpit != null && aimShown
                && HudRoot.WorldToCanvas(cam, ac.cockpit.transform.position + ac.cockpit.transform.forward * 2000f, out nose);

            Rect w = HudRoot.WeaponsArea;
            keepOut[0] = w.width > 0f && w.height > 0f ? new[] { w.xMin, w.xMax, w.yMin, w.yMax } : null;

            int i = 0;
            foreach (var kv in Live)
            {
                Data d = kv.Value;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(HudRoot.CanvasRect, d.Screen, null, out Vector2 p)) continue;
                if (i >= pool.Count) pool.Add(Make(i));
                Marker m = pool[i++];
                if (!m.rt.gameObject.activeSelf) m.rt.gameObject.SetActive(true);

                Color col = d.Mission ? Ui.Amber : Ui.CText;
                m.outer.color = col;
                m.glyphParts[0].enabled = m.glyphParts[1].enabled = !d.Mission;
                m.glyphParts[2].enabled = d.Mission;
                m.glyphParts[0].color = m.glyphParts[1].color = col;
                m.card.Edge = col;

                string verb = string.IsNullOrEmpty(d.Verb) ? "" : $"<color={Ui.Hex(col)}>{d.Verb}</color>  ";
                Ui.SetText(m.label, verb + d.Target);
                float lw = m.label.GetPreferredValues(m.label.text).x + 28f;
                m.card.rectTransform.sizeDelta = new Vector2(lw, 26);
                Ui.SetText(m.dist, d.Dist ?? "");

                // Keep the whole marker on screen (the game pins the point to the edge already).
                float half = Mathf.Max(lw, 160f) / 2f;
                p.x = Mathf.Clamp(p.x, area.xMin + half + 4f, area.xMax - half - 4f);
                p.y = Mathf.Clamp(p.y, area.yMin + 76f, area.yMax - 20f);
                // Never on top of the weapons panel: a marker pinned to the bottom edge sits just above it.
                if (keepOut[0] != null)
                {
                    float bottom = p.y - 76f;
                    float cleared = HudLayoutMath.ClearAbove(p.x - half - 12f, p.x + half + 12f, bottom, p.y + 30f, keepOut, 8f);
                    p.y = Mathf.Min(p.y + (cleared - bottom), area.yMax - 20f);
                }
                m.rt.anchoredPosition = p;

                // Fade to 50% while the aim ring (screen centre) or the nose marker is over it.
                Rect box = new Rect(p.x - half - 12f, p.y - 76f, 2f * half + 24f, 76f + 30f);
                bool over = aimShown && (box.Contains(Vector2.zero) || (noseShown && box.Contains(nose)));
                m.alpha = Mathf.MoveTowards(m.alpha, over ? 0.5f : 1f, Time.unscaledDeltaTime * 4f);
                m.group.alpha = m.alpha;
            }
            for (int k = i; k < pool.Count; k++)
                if (pool[k].rt.gameObject.activeSelf) pool[k].rt.gameObject.SetActive(false);
        }

        public void HideAll()
        {
            foreach (Marker m in pool)
                if (m.rt.gameObject.activeSelf) m.rt.gameObject.SetActive(false);
        }

        // --- text helpers ---

        internal static void Split(string name, ObjectiveType? type, out string verb, out string target, out bool mission)
        {
            mission = type.HasValue;
            switch (type)
            {
                case ObjectiveType.CaptureAirbase: verb = "CAPTURE"; break;
                case ObjectiveType.DestroyUnits: verb = "DESTROY"; break;
                case ObjectiveType.SpotUnit: verb = "SCOUT"; break;
                case ObjectiveType.ReachUnits:
                case ObjectiveType.ReachWaypoints: verb = "REACH"; break;
                default: verb = ""; break;
            }
            target = name ?? "";
            // "Capture Airstrip" with verb CAPTURE → "Airstrip"; a name that is only the verb stays.
            if (verb.Length > 0 && target.Length > verb.Length + 1
                && target.StartsWith(verb, StringComparison.OrdinalIgnoreCase) && target[verb.Length] == ' ')
                target = target.Substring(verb.Length + 1);
        }
    }

    /// <summary>Mission objective / waypoint markers ("Capture Airstrip 21km").</summary>
    [HarmonyPatch(typeof(ObjectiveOverlay), nameof(ObjectiveOverlay.UpdateOverlay))]
    internal static class ObjectiveOverlayPatch
    {
        private static readonly AccessTools.FieldRef<ObjectiveOverlay, Image> PointerRef = AccessTools.FieldRefAccess<ObjectiveOverlay, Image>("objectivePointer");
        private static readonly AccessTools.FieldRef<ObjectiveOverlay, Image> DotRef = AccessTools.FieldRefAccess<ObjectiveOverlay, Image>("objectiveDot");
        private static readonly AccessTools.FieldRef<ObjectiveOverlay, Image> SizeRef = AccessTools.FieldRefAccess<ObjectiveOverlay, Image>("sizeIndicator");
        private static readonly AccessTools.FieldRef<ObjectiveOverlay, TextMeshProUGUI> InfoRef = AccessTools.FieldRefAccess<ObjectiveOverlay, TextMeshProUGUI>("objectiveInfo");

        private static void Postfix(ObjectiveOverlay __instance, MissionPosition.PositionResult result)
        {
            bool ours = Ours;
            if (!ours && Plugin.Cfg.ShowObjectiveMarkers.Value) return; // game draws its own
            try
            {
                Image pointer = PointerRef(__instance);
                if (pointer == null) return;
                if (!ours) { HideGame(__instance, pointer); return; } // markers off with the game's HUD
                var obj = result.Objective;
                string name = obj != null ? obj.SavedObjective.DisplayName : "Waypoint";
                ObjectiveType? type = obj != null ? obj.SavedObjective.ObjectiveTypeEnum : (ObjectiveType?)null;
                ObjectiveMarkers.Split(name, type, out string verb, out string target, out bool mission);
                ObjectiveMarkers.Live[__instance] = new ObjectiveMarkers.Data
                {
                    Screen = pointer.transform.position,
                    Global = result.Position.AsVector3(),
                    HasGlobal = true,
                    Verb = verb, Target = target, Mission = mission,
                    Dist = UnitConverter.DistanceReading(result.Distance),
                    Frame = Time.frameCount,
                };
                HideGame(__instance, pointer);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"HUD: objective marker copy failed: {e.Message}");
            }
        }

        /// <summary>True while NOWT draws objective markers in place of the game's.</summary>
        internal static bool Ours => HudRoot.Visible && Plugin.Cfg.NewHud.Value && HudShare.Runs(Plugin.Cfg.KeepObjectives);

        internal static Image Pointer(ObjectiveOverlay o) => PointerRef(o);

        internal static void HideGame(ObjectiveOverlay o, Image pointer)
        {
            pointer.enabled = false;
            Image dot = DotRef(o); if (dot != null) dot.enabled = false;
            Image size = SizeRef(o); if (size != null) size.enabled = false;
            TextMeshProUGUI info = InfoRef(o); if (info != null) info.enabled = false;
        }
    }

    /// <summary>
    /// Keeps the objective markers steady when another mod throttles the game's objective update.
    /// Apul's NO Optimisation, for one, runs the real UpdateOverlays only a few times a second (its "Objective
    /// HUD Update Rate", 2/s by default). On the frames between, it moves the game's pointers itself and switches
    /// their images and text back on, without calling UpdateOverlay. So NOWT's copy went stale and its
    /// markers dropped out, and the game's markers came back, several times a second.
    /// This postfix runs after the manager's Update whether or not a prefix skipped it (but waits for the
    /// after-camera replay when Fix Marker Wobble deferred the call, so it reads this frame's pointers). It refreshes each
    /// marker NOWT already knows from the pointer's current place and the cached result, and switches the game's
    /// parts off again.
    /// </summary>
    [HarmonyPatch(typeof(ObjectiveOverlayManager), "Update")]
    internal static class ObjectiveOverlayManagerPatch
    {
        private static readonly AccessTools.FieldRef<ObjectiveOverlayManager, List<ObjectiveOverlay>> OverlaysRef =
            AccessTools.FieldRefAccess<ObjectiveOverlayManager, List<ObjectiveOverlay>>("overlays");
        private static readonly AccessTools.FieldRef<ObjectiveOverlayManager, List<MissionPosition.PositionResult>> ResultsRef =
            AccessTools.FieldRefAccess<ObjectiveOverlayManager, List<MissionPosition.PositionResult>>("resultCache");
        private static bool failed;

        private static void Postfix(ObjectiveOverlayManager __instance)
        {
            if (failed || AfterCamera.Deferred(__instance)) return; // queued by Fix Marker Wobble: act on the replay
            bool ours = ObjectiveOverlayPatch.Ours;
            if (!ours && Plugin.Cfg.ShowObjectiveMarkers.Value) return; // game draws its own
            try
            {
                List<ObjectiveOverlay> overlays = OverlaysRef(__instance);
                List<MissionPosition.PositionResult> results = ResultsRef(__instance);
                if (overlays == null || results == null) return;
                int n = Mathf.Min(overlays.Count, results.Count), frame = Time.frameCount;
                for (int i = 0; i < n; i++)
                {
                    ObjectiveOverlay o = overlays[i];
                    if (o == null) continue;
                    Image pointer = ObjectiveOverlayPatch.Pointer(o);
                    if (pointer == null) continue;
                    if (ours && ObjectiveMarkers.Live.TryGetValue(o, out ObjectiveMarkers.Data d) && d.Frame != frame)
                    {
                        MissionPosition.PositionResult r = results[i];
                        d.Screen = pointer.transform.position;
                        d.Global = r.Position.AsVector3();
                        d.Dist = UnitConverter.DistanceReading(r.Distance);
                        d.Frame = frame;
                        ObjectiveMarkers.Live[o] = d;
                    }
                    ObjectiveOverlayPatch.HideGame(o, pointer);
                }
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogWarning($"HUD: objective marker refresh failed, turned off: {e.Message}");
            }
        }
    }

    /// <summary>Airbase marker: "Taxi to Runway 23 84m" before take-off, nearest airbase after.</summary>
    [HarmonyPatch(typeof(AirbaseOverlay), "LateUpdate")]
    internal static class AirbaseOverlayPatch
    {
        private static readonly AccessTools.FieldRef<AirbaseOverlay, Image> MarkerRef = AccessTools.FieldRefAccess<AirbaseOverlay, Image>("airbaseMarker");
        private static readonly AccessTools.FieldRef<AirbaseOverlay, TextMeshProUGUI> LabelRef = AccessTools.FieldRefAccess<AirbaseOverlay, TextMeshProUGUI>("airbaseLabel");
        private static readonly AccessTools.FieldRef<AirbaseOverlay, string> RunwayRef = AccessTools.FieldRefAccess<AirbaseOverlay, string>("runwayName");
        private static readonly AccessTools.FieldRef<AirbaseOverlay, Airbase> AirbaseRef = AccessTools.FieldRefAccess<AirbaseOverlay, Airbase>("nearestAirbase");
        private const string Taxi = "Taxi to ";

        private static void Postfix(AirbaseOverlay __instance, bool __runOriginal)
        {
            if (!__runOriginal) return; // held back by Hud.AfterCamera; runs again after the camera
            bool ours = HudRoot.Visible && Plugin.Cfg.NewHud.Value && HudShare.Runs(Plugin.Cfg.KeepObjectives);
            if (!ours && Plugin.Cfg.ShowObjectiveMarkers.Value) return; // game draws its own
            try
            {
                Image marker = MarkerRef(__instance);
                TextMeshProUGUI label = LabelRef(__instance);
                if (marker == null || label == null || !marker.enabled) return;
                if (!ours) { marker.enabled = false; label.enabled = false; return; } // markers off with the game's HUD

                string text = label.text ?? "";
                string verb, target, dist;
                if (text.StartsWith(Taxi, StringComparison.Ordinal))
                {
                    verb = "TAXI";
                    target = RunwayRef(__instance) ?? "";
                    dist = Rest(text, Taxi + target);
                }
                else
                {
                    verb = "BASE";
                    Airbase ab = AirbaseRef(__instance);
                    target = ab != null && ab.SavedAirbase != null ? ab.SavedAirbase.DisplayName ?? "" : "";
                    dist = Rest(text, target);
                }
                ObjectiveMarkers.Live[__instance] = new ObjectiveMarkers.Data
                {
                    Screen = marker.transform.position,
                    Verb = verb, Target = target, Dist = dist, Mission = false,
                    Frame = Time.frameCount,
                };
                marker.enabled = false;
                label.enabled = false;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"HUD: airbase marker copy failed: {e.Message}");
            }
        }

        /// <summary>The distance after the known name; the last word if the name doesn't match.</summary>
        private static string Rest(string text, string prefix)
        {
            if (prefix.Length > 0 && text.StartsWith(prefix, StringComparison.Ordinal)) return text.Substring(prefix.Length).Trim();
            int sp = text.LastIndexOf(' ');
            return sp >= 0 ? text.Substring(sp + 1) : "";
        }
    }
}
