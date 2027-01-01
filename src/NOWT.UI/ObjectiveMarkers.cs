using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// In-world markers in style B (board "Flight HUD · B Collimated"), replacing the game's green floating text:
    /// an outlined diamond at the point (a small filled diamond inside it for mission objectives), and to its right
    /// two lines of white words, "Capture Airstrip" over the distance.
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
            public Image dot;
            public TextMeshProUGUI text;
            public float alpha = 1f;
        }

        private const float D = 26f, TextX = 13f + 12f, Size = BarLook.Caption;

        private readonly Transform parent;
        private readonly List<Marker> pool = new List<Marker>();
        private readonly List<object> dead = new List<object>();
        private readonly List<KeyValuePair<object, Data>> refreshed = new List<KeyValuePair<object, Data>>();

        public ObjectiveMarkers(Transform parent)
        {
            this.parent = parent;
        }

        private Marker Make(int i)
        {
            var m = new Marker();
            Vector2 mid = new Vector2(0.5f, 0.5f);
            m.rt = Ui.Place(Ui.Rect("Objective" + i, parent), mid, mid, Vector2.zero, Vector2.zero);
            m.rt.SetAsFirstSibling(); // under every other HUD element
            m.group = m.rt.gameObject.AddComponent<CanvasGroup>();
            m.group.blocksRaycasts = false;
            m.group.interactable = false;

            // Diamond: an 18px square turned 45 degrees, 1.5px outline, centred on the point.
            HudB.Lines diamond = HudB.LinesAt(m.rt, "Diamond", -D / 2f, -D / 2f, D, D);
            diamond.rectTransform.anchoredPosition = new Vector2(-D / 2f, D / 2f);
            diamond.Add(true, new Vector2(D / 2f, 0), new Vector2(D, D / 2f), new Vector2(D / 2f, D), new Vector2(0, D / 2f));
            m.dot = Ui.Image(m.rt, "Mission", HudB.Ink);
            Ui.Place(m.dot.rectTransform, mid, mid, Vector2.zero, new Vector2(6, 6));
            m.dot.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);

            m.text = HudB.Words(m.rt, "Text", Size);
            m.text.lineSpacing = -10f; // line-height 1.4
            Ui.Place(m.text.rectTransform, mid, new Vector2(0, 0.5f), new Vector2(TextX, 0), new Vector2(400, 44));
            return m;
        }

        public void Update(Aircraft ac)
        {
            int frame = Time.frameCount;
            dead.Clear();
            foreach (var kv in Live)
            {
                if (kv.Key is UnityEngine.Object o && o == null) { dead.Add(kv.Key); continue; }
                if (frame - kv.Value.Frame <= 2) continue;
                // An objective overlay the game still shows keeps its marker: optimisation mods (NO_Optimisation's
                // "Objective HUD Update Rate") run the full UpdateOverlay only a few times a second and just move
                // the pointer in between. Follow the pointer; drop the marker once the game hides the overlay.
                if (kv.Key is ObjectiveOverlay ov && ObjectiveOverlayPatch.Shown(ov, out Vector3 screen))
                {
                    Data d = kv.Value;
                    d.Screen = screen;
                    refreshed.Add(new KeyValuePair<object, Data>(ov, d));
                    continue;
                }
                dead.Add(kv.Key);
            }
            foreach (object k in dead) Live.Remove(k);
            foreach (var kv in refreshed) Live[kv.Key] = kv.Value;
            refreshed.Clear();

            // H: markers off (the minimap still shows objectives); or the game draws its own (vanilla look).
            if (!Plugin.Cfg.ShowObjectiveMarkers.Value || !Plugin.Cfg.RestyleObjectiveMarkers.Value)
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

            HudRoot.CanvasRect.GetWorldCorners(corners);
            FindTaken(corners[1], HudRoot.CanvasRect.lossyScale.x);

            int i = 0;
            foreach (var kv in Live)
            {
                Data d = kv.Value;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(HudRoot.CanvasRect, d.Screen, null, out Vector2 p)) continue;
                if (i >= pool.Count) pool.Add(Make(i));
                Marker m = pool[i++];
                if (!m.rt.gameObject.activeSelf) m.rt.gameObject.SetActive(true);

                if (m.dot.enabled != d.Mission) m.dot.enabled = d.Mission;
                string first = (string.IsNullOrEmpty(d.Verb) ? "" : d.Verb + " ") + (d.Target ?? "");
                string text = first.Trim();
                if (!string.IsNullOrEmpty(d.Dist)) text += "\n" + d.Dist;
                Ui.SetText(m.text, "<noparse>" + text + "</noparse>");
                float tw = m.text.GetPreferredValues(m.text.text).x;

                // Keep the whole marker on screen (the game pins the point to the edge already).
                p.x = Mathf.Clamp(p.x, area.xMin + D / 2f + 4f, area.xMax - TextX - tw - 4f);
                p.y = Mathf.Clamp(p.y, area.yMin + 26f, area.yMax - 26f);
                m.rt.anchoredPosition = p;

                // Its text starts past the radio, kill feed, damage diagram and speed instead of running through them.
                float left = p.x - area.xMin + TextX, y = area.yMax - p.y;
                float shift = ShiftClear(left, left + tw, y - 22f, y + 22f);
                // Then clear of the HUD's other pieces, such as the weapons, and of the labels before it.
                var label = new ScreenRect(left + shift, left + shift + tw, y - 22f, y + 22f);
                LabelRoom.Move(label, taken, area.width, area.height, out float dx, out float dy);
                taken.Add(label.Moved(dx, dy));
                m.text.rectTransform.anchoredPosition = new Vector2(TextX + shift + dx, -dy);

                // Fade to 50% while the aim ring (screen centre) or the nose marker is over it.
                Rect box = new Rect(p.x - D / 2f - 12f, p.y - 34f, D / 2f + TextX + tw + 24f, 68f);
                bool over = aimShown && (box.Contains(Vector2.zero) || (noseShown && box.Contains(nose)));
                m.alpha = Mathf.MoveTowards(m.alpha, over ? 0.5f : 1f, Time.unscaledDeltaTime * 4f);
                m.group.alpha = m.alpha;
            }
            for (int k = i; k < pool.Count; k++)
                if (pool[k].rt.gameObject.activeSelf) pool[k].rt.gameObject.SetActive(false);
        }

        /// <summary>What labels can't be drawn over: the HUD's pieces and what is in its left column. Each placed label is added.</summary>
        private static readonly List<ScreenRect> taken = new List<ScreenRect>();
        private static readonly Vector3[] corners = new Vector3[4];

        private static void FindTaken(Vector2 corner, float scale)
        {
            taken.Clear();
            if (Feeds.CornerBottom > LeftColumn.Top)
                taken.Add(new ScreenRect(LeftColumn.X, LeftColumn.X + LeftColumn.W, LeftColumn.Top, Feeds.CornerBottom));
            if (!HudRoot.Visible) return;
            taken.Add(new ScreenRect(LeftColumn.FlightLeft, LeftColumn.FlightRight, LeftColumn.FlightTop,
                Mathf.Max(LeftColumn.FlightBottom, GadgetPanel.Bottom)));
            HudPieces.Showing(taken, corner, scale);
        }

        /// <summary>How far right a label has to go to clear what NOWT shows along the left side, in board pixels.</summary>
        private static float ShiftClear(float left, float right, float top, float bottom)
        {
            float corner = LeftColumn.ShiftClear(Feeds.CornerBottom, left, right, top, bottom);
            float flight = HudRoot.Visible ? Mathf.Max(LeftColumn.FlightBottom, GadgetPanel.Bottom) : 0f;
            return Mathf.Max(corner, LeftColumn.ShiftClearFlight(flight, left, right, top, bottom));
        }

        /// <summary>
        /// The game's own marker labels: each goes clear of the HUD's pieces and of the labels before it. One that would run through the text in the top left corner (radio, captions,
        /// kill feed) or the damage diagram and speed under it goes to the right of them, and one that runs off the
        /// screen's edge comes back onto it; past the others, such as the weapons, it takes the shortest way. The arrow or dot stays on its point; an arrow at
        /// the screen's edge beside the corner's text gets smaller (<see cref="EdgeArrow"/>). The game places its labels
        /// anew before this each frame, so only the arrows' size has to be put back.
        /// </summary>
        internal static void KeepGameLabelsClear()
        {
            Vector2 corner = Feeds.Corner(out float scale);
            if (scale <= 0f) return;
            foreach (object key in Live.Keys)
                if (key is ObjectiveOverlay o && o != null) FitArrow(ObjectiveOverlayPatch.Pointer(o), corner, scale);
            TextMeshProUGUI target = TargetArrow.Fit(corner, scale);
            if (Feeds.CornerBottom <= 0f && !HudRoot.Visible) return;
            FindTaken(corner, scale);
            if (target != null) KeepClear(target, corner, scale, besideColumn: false); // the shortest way: it stays near its arrow
            foreach (object key in Live.Keys)
            {
                TextMeshProUGUI label = key is ObjectiveOverlay o && o != null ? ObjectiveOverlayPatch.Label(o)
                    : key is AirbaseOverlay a && a != null ? AirbaseOverlayPatch.Label(a) : null;
                if (label != null && label.enabled) KeepClear(label, corner, scale, besideColumn: true);
            }
        }

        /// <param name="besideColumn">Out of the left column always to its right, else the shortest way.</param>
        private static void KeepClear(TextMeshProUGUI label, Vector2 corner, float scale, bool besideColumn)
        {
            Bounds b = label.textBounds;
            if (b.size.x <= 0f || b.size.x > 10000f) return; // nothing drawn yet
            Vector3 min = label.transform.TransformPoint(b.min), max = label.transform.TransformPoint(b.max);
            float left = (min.x - corner.x) / scale, right = (max.x - corner.x) / scale;
            // a long name at the edge of the screen comes back whole first, then moves clear of what is there
            float shift = MarkerText.ShiftOnScreen(left, right, WidthOf(scale), EdgeMargin);
            if (besideColumn) shift += ShiftClear(left + shift, right + shift, (corner.y - max.y) / scale, (corner.y - min.y) / scale);
            var box = new ScreenRect(left + shift, right + shift, (corner.y - max.y) / scale, (corner.y - min.y) / scale);
            float height = Screen.height / scale;
            // back onto the screen at the top and bottom too, so it can be read there
            float drop = MarkerText.ShiftOnScreen(box.Top, box.Bottom, height, LabelRoom.Gap);
            box = box.Moved(0f, drop);
            LabelRoom.Move(box, taken, WidthOf(scale), height, out float dx, out float dy);
            taken.Add(box.Moved(dx, dy));
            shift += dx;
            drop += dy;
            if (shift != 0f || drop != 0f) label.transform.position += new Vector3(shift * scale, -drop * scale, 0f);
        }

        /// <summary>The arrows' own size in the game, kept while the arrow exists.</summary>
        private static readonly ConditionalWeakTable<Image, ArrowSize> arrowSizes = new ConditionalWeakTable<Image, ArrowSize>();

        private sealed class ArrowSize
        {
            public Vector3 Full;
            public float Share = 1f;
        }

        /// <summary>Makes one of the game's arrows small enough to stay out of the corner's text, or gives it its size back.</summary>
        internal static void FitArrow(Image arrow, Vector2 corner, float scale)
        {
            if (arrow == null || !arrow.enabled) return;
            RectTransform rt = arrow.rectTransform;
            if (!arrowSizes.TryGetValue(arrow, out ArrowSize size))
                arrowSizes.Add(arrow, size = new ArrowSize { Full = rt.localScale });

            float want = 1f;
            if (Feeds.CornerBottom > LeftColumn.Top)
            {
                // its box at full size, about the tip, which is the point the game places it by
                rt.GetWorldCorners(corners);
                float x = (rt.position.x - corner.x) / scale, y = (corner.y - rt.position.y) / scale;
                float left = x, right = x, top = y, bottom = y;
                foreach (Vector3 c in corners)
                {
                    float cx = x + (c.x - rt.position.x) / scale / size.Share, cy = y - (c.y - rt.position.y) / scale / size.Share;
                    left = Mathf.Min(left, cx); right = Mathf.Max(right, cx);
                    top = Mathf.Min(top, cy); bottom = Mathf.Max(bottom, cy);
                }
                want = EdgeArrow.Fit(x, y, new ScreenRect(left, right, top, bottom),
                    new ScreenRect(LeftColumn.X, LeftColumn.X + LeftColumn.W, LeftColumn.Top, Feeds.CornerBottom));
            }
            if (want == size.Share) return;
            size.Share = want;
            rt.localScale = size.Full * want;
        }

        private const float EdgeMargin = 12f;

        /// <summary>The screen's width in board pixels.</summary>
        private static float WidthOf(float scale) => Screen.width / scale;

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
                case ObjectiveType.CaptureAirbase: verb = "Capture"; break;
                case ObjectiveType.DestroyUnits: verb = "Destroy"; break;
                case ObjectiveType.SpotUnit: verb = "Scout"; break;
                case ObjectiveType.ReachUnits:
                case ObjectiveType.ReachWaypoints: verb = "Reach"; break;
                default: verb = ""; break;
            }
            target = name ?? "";
            // "Capture Airstrip" with verb Capture → "Airstrip"; a name that is only the verb stays.
            if (verb.Length > 0 && target.Length > verb.Length + 1
                && target.StartsWith(verb, StringComparison.OrdinalIgnoreCase) && target[verb.Length] == ' ')
                target = target.Substring(verb.Length + 1);
        }
    }

    /// <summary>The game's arrow to the selected target while it is off the screen, with its word "TARGET".</summary>
    internal static class TargetArrow
    {
        private static readonly AccessTools.FieldRef<CombatHUD, Image> ArrowRef = AccessTools.FieldRefAccess<CombatHUD, Image>("targetArrow");
        private static readonly AccessTools.FieldRef<CombatHUD, Transform> TailRef = AccessTools.FieldRefAccess<CombatHUD, Transform>("targetArrowTail");
        private static readonly AccessTools.FieldRef<CombatHUD, TextMeshProUGUI> TextRef = AccessTools.FieldRefAccess<CombatHUD, TextMeshProUGUI>("targetText");

        /// <summary>
        /// Fits the arrow beside the corner's text and puts the word at its tail. The game places the word before it
        /// moves the arrow, so with several targets it stood at another one's arrow. Null while neither shows.
        /// </summary>
        internal static TextMeshProUGUI Fit(Vector2 corner, float scale)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (hud == null) return null;
            Image arrow = ArrowRef(hud);
            TextMeshProUGUI text = TextRef(hud);
            if (arrow == null || text == null || !arrow.enabled || !text.enabled) return null;
            ObjectiveMarkers.FitArrow(arrow, corner, scale);
            Transform tail = TailRef(hud);
            if (tail != null) text.transform.position = tail.position;
            return text;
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

        private static readonly AccessTools.FieldRef<ObjectiveOverlay, bool> HiddenRef = AccessTools.FieldRefAccess<ObjectiveOverlay, bool>("hidden");

        internal static TextMeshProUGUI Label(ObjectiveOverlay o) => InfoRef(o);
        internal static Image Pointer(ObjectiveOverlay o) => PointerRef(o);

        /// <summary>False once the game has hidden the overlay (HideOverlay); else where its pointer sits on screen.</summary>
        internal static bool Shown(ObjectiveOverlay o, out Vector3 screen)
        {
            screen = default;
            Image pointer = PointerRef(o);
            if (pointer == null || HiddenRef(o)) return false;
            screen = pointer.transform.position;
            return true;
        }

        private static void Postfix(ObjectiveOverlay __instance, MissionPosition.PositionResult result)
        {
            if (Plugin.Cfg.NewHud.Value) HudB.AsWhiteWords(InfoRef(__instance)); // the game's pointer stays green
            bool ours = HudRoot.Visible && Plugin.Cfg.NewHud.Value;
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
                    Verb = verb, Target = target, Mission = mission,
                    Dist = UnitConverter.DistanceReading(result.Distance),
                    Frame = Time.frameCount,
                };
                // Vanilla look: the game's marker stays (the copy above still feeds the minimap). Else NOWT's replaces it.
                if (Plugin.Cfg.RestyleObjectiveMarkers.Value || !Plugin.Cfg.ShowObjectiveMarkers.Value) HideGame(__instance, pointer);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"HUD: objective marker copy failed: {e.Message}");
            }
        }

        private static void HideGame(ObjectiveOverlay o, Image pointer)
        {
            pointer.enabled = false;
            Image dot = DotRef(o); if (dot != null) dot.enabled = false;
            Image size = SizeRef(o); if (size != null) size.enabled = false;
            TextMeshProUGUI info = InfoRef(o); if (info != null) info.enabled = false;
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

        internal static TextMeshProUGUI Label(AirbaseOverlay o) => LabelRef(o);

        private static void Postfix(AirbaseOverlay __instance, bool __runOriginal)
        {
            if (!__runOriginal) return; // held back by Hud.AfterCamera; runs again after the camera
            if (Plugin.Cfg.NewHud.Value) HudB.AsWhiteWords(LabelRef(__instance));
            bool ours = HudRoot.Visible && Plugin.Cfg.NewHud.Value;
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
                    verb = "Taxi to";
                    target = RunwayRef(__instance) ?? "";
                    dist = Rest(text, Taxi + target);
                }
                else
                {
                    verb = "";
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
                if (Plugin.Cfg.RestyleObjectiveMarkers.Value || !Plugin.Cfg.ShowObjectiveMarkers.Value)
                {
                    marker.enabled = false; // NOWT's marker replaces it (or markers are off)
                    label.enabled = false;
                }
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
