using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// What Overwatch writes over the world, in the game's own marker style:
    /// • the callsign of the friendly aircraft you look at ("Mustang 3-1") joins the game's own label for it, above its type,
    ///   where the game puts player names. Overwatch drew it separately, in another font, over the marker;
    /// • its task, assist, resupply and air support points become copies of the game's airbase marker, in the game's friendly
    ///   and hostile colours and distance units.
    /// Off with "Restyle Overwatch"; the points hide with the objective markers key.
    /// </summary>
    internal sealed class OverwatchMarkers
    {
        private static bool Restyling => Plugin.Cfg.HudRestyleOverwatch.Value && ModCompat.Overwatch.Installed;

        private static bool Missing(string what)
        {
            Plugin.Log.LogWarning($"Overwatch's {what} can't be read (renamed in an update?): they keep Overwatch's look.");
            return false;
        }

        // ---- Callsigns ----

        /// <summary>Overwatch's callsign for a friendly unit, or null (follows its own setting).</summary>
        private static Func<Unit, string> callsign;

        private static bool FindCallsign()
        {
            if (callsign != null) return true;
            Type friendly = LoadedTypes.Find("Overwatch.Game.SelectedFriendly");
            MethodInfo m = friendly != null ? AccessTools.Method(friendly, "Callsign", new[] { typeof(Unit) }) : null;
            if (m != null && m.ReturnType == typeof(string)) callsign = (Func<Unit, string>)Delegate.CreateDelegate(typeof(Func<Unit, string>), m);
            return callsign != null;
        }

        /// <summary>Overwatch's own floating callsign.</summary>
        [HarmonyPatch]
        internal static class FloatingCallsign
        {
            private static MethodBase target;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type look = LoadedTypes.Find("Overwatch.Game.FriendlyAircraftLookPatch");
                if (look == null) return false; // not installed
                target = AccessTools.Method(look, "Draw");
                if (target != null && FindCallsign()) return true;
                target = null;
                return Missing("aircraft callsigns");
            }

            private static MethodBase TargetMethod() => target;
            private static bool Prefix() => !Restyling;
        }

        private static void AddCallsign(TMP_Text label, Aircraft ally)
        {
            if (label == null || ally == null || ally.definition == null || callsign == null || !Restyling) return;
            if (ally.Player != null) return; // the game shows the player's name there
            string name = AceUnits.NameOf(ally) ?? callsign(ally);
            if (string.IsNullOrWhiteSpace(name)) return;
            string text = name.Replace('<', '[').Replace('>', ']') + "\n" + ally.definition.code + "\n\n\n "; // the game's own layout
            if (label.text != text) label.text = text;
        }

        [HarmonyPatch(typeof(AllyInfo), "UpdateAllyInfoOnHover")]
        internal static class FlatLabel
        {
            private static void Postfix(TextMeshProUGUI ___hoveredAllyInfo, Aircraft ___hoveredAlly)
            {
                if (___hoveredAllyInfo != null && Plugin.Cfg.NewHud.Value) HudB.AsWords(___hoveredAllyInfo);
                AddCallsign(___hoveredAllyInfo, ___hoveredAlly);
            }
        }

        [HarmonyPatch(typeof(PhysicalAllyInfo), "UpdateAllyInfoOnHover")]
        internal static class GlassLabel
        {
            private static void Postfix(TextMeshPro ___hoveredAllyInfo, Aircraft ___hoveredAlly) => AddCallsign(___hoveredAllyInfo, ___hoveredAlly);
        }

        // ---- Points ----

        private struct Point
        {
            public GlobalPosition At;
            public bool Hostile;
            public int Frame;
        }

        private static readonly Dictionary<string, Point> points = new Dictionary<string, Point>();
        private static OverwatchMarkers live;

        /// <summary>Overwatch asks for its points every frame while they apply; note them instead of drawing them.</summary>
        [HarmonyPatch]
        internal static class Points
        {
            private static MethodBase target;
            private static FieldInfo x, y, z;
            private static bool broken;

            private static bool Prepare()
            {
                if (target != null) return true;
                Type hud = LoadedTypes.Find("Overwatch.Game.GroundSupportHud");
                if (hud == null) return false; // not installed
                Type position = LoadedTypes.Find("Overwatch.Game.GPos");
                x = position != null ? AccessTools.Field(position, "x") : null;
                y = position != null ? AccessTools.Field(position, "y") : null;
                z = position != null ? AccessTools.Field(position, "z") : null;
                MethodInfo draw = position != null ? AccessTools.Method(hud, "DrawMarker", new[] { typeof(Camera), position, typeof(string), typeof(Color) }) : null;
                if (draw == null || x == null || y == null || z == null) return Missing("task markers");
                target = draw;
                return true;
            }

            private static MethodBase TargetMethod() => target;

            private static bool Prefix(object __1, string __2, Color __3)
            {
                if (broken || !Restyling || !HudRoot.Visible || live == null || !live.FindStyle()) return true;
                try
                {
                    points[__2 ?? ""] = new Point
                    {
                        At = new GlobalPosition((float)x.GetValue(__1), (float)y.GetValue(__1), (float)z.GetValue(__1)),
                        Hostile = __3.r > __3.b, // Overwatch paints targets red and friends blue
                        Frame = Time.frameCount,
                    };
                    return false;
                }
                catch (Exception e)
                {
                    broken = true;
                    Plugin.Log.LogWarning($"Overwatch's task markers go back to its own look for this session: {e.Message}");
                    return true;
                }
            }
        }

        private sealed class Marker
        {
            public RectTransform Rect;
            public Image Icon;
            public TextMeshProUGUI Label;
        }

        private static readonly AccessTools.FieldRef<AirbaseOverlay, Image> GameIcon = AccessTools.FieldRefAccess<AirbaseOverlay, Image>("airbaseMarker");
        private static readonly AccessTools.FieldRef<AirbaseOverlay, TextMeshProUGUI> GameLabel = AccessTools.FieldRefAccess<AirbaseOverlay, TextMeshProUGUI>("airbaseLabel");

        private const float LabelDrop = 20f; // screen pixels under the point, as the game has it

        private readonly Transform parent;
        private readonly List<Marker> pool = new List<Marker>();
        private readonly List<string> gone = new List<string>();
        private AirbaseOverlay style;
        private float nextFind;

        public OverwatchMarkers(Transform parent)
        {
            this.parent = parent;
            live = this;
        }

        /// <summary>The game's airbase marker, to copy. Looked for once a second at most, and again after a scene change.</summary>
        private bool FindStyle()
        {
            if (style != null) return true;
            if (Time.unscaledTime < nextFind) return false;
            nextFind = Time.unscaledTime + 1f;
            var found = UnityEngine.Object.FindAnyObjectByType<AirbaseOverlay>(FindObjectsInactive.Include);
            if (found != null && GameIcon(found) != null && GameLabel(found) != null) style = found;
            return style != null;
        }

        private static float CanvasScale => Mathf.Max(0.01f, HudCanvas.Rect.lossyScale.x);
        private float madeFor; // the canvas scale the marks were sized for

        private Marker Make()
        {
            Vector2 mid = new Vector2(0.5f, 0.5f);
            Image icon = GameIcon(style);
            TextMeshProUGUI label = GameLabel(style);
            float canvas = CanvasScale;
            var m = new Marker { Rect = Ui.Place(Ui.Rect("OverwatchPoint", parent), mid, mid, Vector2.zero, Vector2.zero) };
            m.Rect.SetAsFirstSibling(); // under every other HUD element

            m.Icon = Ui.Image(m.Rect, "Icon", Color.white);
            m.Icon.sprite = icon.sprite;
            m.Icon.material = icon.material;
            Ui.Place(m.Icon.rectTransform, mid, mid, Vector2.zero, icon.rectTransform.rect.size * icon.rectTransform.lossyScale.x / canvas);
            m.Icon.rectTransform.localRotation = icon.rectTransform.localRotation;

            m.Label = Ui.Rect("Label", m.Rect).gameObject.AddComponent<TextMeshProUGUI>();
            HudB.AsWords(m.Label);
            m.Label.alignment = label.alignment;
            m.Label.enableWordWrapping = false;
            m.Label.richText = false; // names from the mission
            m.Label.raycastTarget = false;
            Ui.Place(m.Label.rectTransform, mid, mid, new Vector2(0f, -LabelDrop / canvas), label.rectTransform.rect.size * label.rectTransform.lossyScale.x / canvas);
            return m;
        }

        public void Update()
        {
            int frame = Time.frameCount;
            gone.Clear();
            foreach (var kv in points) if (frame - kv.Value.Frame > 2) gone.Add(kv.Key);
            foreach (string key in gone) points.Remove(key);

            int used = 0;
            Camera cam = SceneSingleton<CameraStateManager>.i?.mainCamera;
            if (points.Count > 0 && cam != null && Plugin.Cfg.ShowObjectiveMarkers.Value && FindStyle())
            {
                if (madeFor != CanvasScale) // the resolution or HUD scale changed: make them again at the right size
                {
                    madeFor = CanvasScale;
                    foreach (Marker old in pool) UnityEngine.Object.Destroy(old.Rect.gameObject);
                    pool.Clear();
                }
                foreach (var kv in points)
                {
                    Vector3 world = kv.Value.At.ToLocalPosition();
                    if (!HudRoot.WorldToCanvas(cam, world, out Vector2 at)) continue;
                    if (used == pool.Count) pool.Add(Make());
                    Marker m = pool[used++];
                    if (!m.Rect.gameObject.activeSelf) m.Rect.gameObject.SetActive(true);
                    m.Rect.anchoredPosition = at;
                    var theme = ThemeManager.Active.ColorTheme;
                    Color color = kv.Value.Hostile ? theme.HudUnitHostile : theme.HudUnitFriendly;
                    color.a = 1f;
                    m.Icon.color = color;
                    m.Label.color = color;
                    TextMeshProUGUI game = GameLabel(style);
                    m.Label.fontSize = PlayerSettings.overlayTextSize * game.rectTransform.lossyScale.x / CanvasScale;
                    Ui.SetText(m.Label, kv.Key + " " + UnitConverter.DistanceReading(Vector3.Distance(cam.transform.position, world)));
                }
            }
            for (int i = used; i < pool.Count; i++)
                if (pool[i].Rect.gameObject.activeSelf) pool[i].Rect.gameObject.SetActive(false);
        }
    }
}
