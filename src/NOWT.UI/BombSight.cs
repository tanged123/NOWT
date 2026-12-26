using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Bomb sight (design canvas "C · Bomb sight"), from the game's HUDBombingState:
    /// • Unlocked (CCIP): the game's round pipper, its line to the velocity vector and its green ToF text
    ///   are hidden. In their place a white ring with a cross through it lies flat on the ground where the
    ///   bomb goes off: a circle around the game's own impact point (it simulates the fall and ray-casts
    ///   it against the terrain), tilted to the ground's slope there, the cross along your heading. Its
    ///   shape is projected from the world (an ellipse seen low, round seen from above), but it is always the
    ///   same size on screen (ScreenRadius), whatever the distance. ToF beside it.
    /// • Locked (CCRP): the game's indicator stays as it is (the line on the target, the two brackets
    ///   closing in as release nears, REL / ToF text, the release ring), only white.
    /// </summary>
    internal class BombSight
    {
        private static readonly AccessTools.FieldRef<CombatHUD, HUDWeaponState> WeaponStateRef =
            AccessTools.FieldRefAccess<CombatHUD, HUDWeaponState>("weaponState");
        private static readonly AccessTools.FieldRef<HUDBombingState, Image> PipperRef = AccessTools.FieldRefAccess<HUDBombingState, Image>("ccipPipper");
        private static readonly AccessTools.FieldRef<HUDBombingState, Image> LineRef = AccessTools.FieldRefAccess<HUDBombingState, Image>("ccipLine");
        private static readonly AccessTools.FieldRef<HUDBombingState, TextMeshProUGUI> CcipTofRef = AccessTools.FieldRefAccess<HUDBombingState, TextMeshProUGUI>("ccipFallTime");
        private static readonly AccessTools.FieldRef<HUDBombingState, Vector3> ImpactRef = AccessTools.FieldRefAccess<HUDBombingState, Vector3>("ccipImpactPointSmoothed");
        private static readonly AccessTools.FieldRef<HUDBombingState, Image> BarRef = AccessTools.FieldRefAccess<HUDBombingState, Image>("alignmentBar");
        private static readonly AccessTools.FieldRef<HUDBombingState, Image> UpperRef = AccessTools.FieldRefAccess<HUDBombingState, Image>("upperMarker");
        private static readonly AccessTools.FieldRef<HUDBombingState, Image> LowerRef = AccessTools.FieldRefAccess<HUDBombingState, Image>("lowerMarker");
        private static readonly AccessTools.FieldRef<HUDBombingState, Image> CcrpCircleRef = AccessTools.FieldRefAccess<HUDBombingState, Image>("ccrpCircle");
        private static readonly AccessTools.FieldRef<HUDBombingState, TextMeshProUGUI> CountdownRef = AccessTools.FieldRefAccess<HUDBombingState, TextMeshProUGUI>("dropCountdown");
        private static readonly AccessTools.FieldRef<HUDBombingState, TextMeshProUGUI> CcrpTofRef = AccessTools.FieldRefAccess<HUDBombingState, TextMeshProUGUI>("ccrpFallTime");

        private const float ScreenRadius = 34f;  // reference px: half the ring's widest extent, at any distance
        private const float ProbeRadius = 1f;    // metres: a small ground circle gives the shape (how flat it looks)
        private const int RingSegments = 72;

        private readonly RectTransform root;
        private readonly ProjectedLines lines;
        private readonly TextMeshProUGUI tof;
        private readonly Dictionary<Graphic, Color> recoloured = new Dictionary<Graphic, Color>();
        private readonly List<Vector2> ring = new List<Vector2>(RingSegments + 1);
        private readonly Vector2[] cross = new Vector2[4];

        public BombSight(Transform parent)
        {
            root = Ui.Fill(Ui.Rect("BombSight", parent));
            root.SetAsFirstSibling(); // under the cards
            lines = Ui.Rect("Marker", root).gameObject.AddComponent<ProjectedLines>();
            lines.raycastTarget = false;
            Ui.Fill(lines.rectTransform);
            tof = SortieKit.Label(root, "ToF", SortieKit.Face.Hud, 13, Ui.CText, 0, 0, 120, 20);
            tof.overflowMode = TextOverflowModes.Overflow;
            Ui.Outline(tof, 0.15f);
            Ui.Smooth(tof);
            Ui.DropShadow(tof);
            Ui.Place(tof.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(120, 20));
            root.gameObject.SetActive(false);
        }

        public void Update(Aircraft ac)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            var bomb = Plugin.Cfg.HudBombSight.Value && hud != null ? WeaponStateRef(hud) as HUDBombingState : null;
            if (bomb == null) { Hide(); return; }

            // Locked (CCRP): the game's indicator, white.
            White(BarRef(bomb)); White(UpperRef(bomb)); White(LowerRef(bomb)); White(CcrpCircleRef(bomb));
            White(CountdownRef(bomb)); White(CcrpTofRef(bomb));

            // Unlocked (CCIP): the game decides when there is an impact point (pipper enabled).
            Image pipper = PipperRef(bomb);
            TextMeshProUGUI gameTof = CcipTofRef(bomb);
            bool ccip = pipper != null && pipper.enabled && !Cursor.visible;
            Clear(pipper); Clear(LineRef(bomb)); Clear(gameTof); // hidden by colour: the release ring is the pipper's child
            bool show = ccip && Draw(ac, ImpactRef(bomb) + Datum.origin.position);
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (show) Ui.SetText(tof, gameTof != null && gameTof.enabled ? gameTof.text : "");
        }

        public void Hide()
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
            foreach (var kv in recoloured)
                if (kv.Key != null) kv.Key.color = kv.Value;
            recoloured.Clear();
        }

        /// <summary>Project the ground circle and cross; false if any of it is behind the camera.</summary>
        private bool Draw(Aircraft ac, Vector3 centre)
        {
            Camera cam = SceneSingleton<CameraStateManager>.i?.mainCamera;
            if (cam == null) return false;

            // Lie on the ground: its slope from a short ray down through the impact point.
            Vector3 n = Vector3.up;
            if (Physics.Raycast(centre + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 60f, ~(int)PhysicsLayers.ExclusionZonesMask))
                n = hit.normal;
            Vector3 f = Vector3.ProjectOnPlane(ac.transform.forward, n);
            if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(cam.transform.forward, n);
            f.Normalize();
            Vector3 s = Vector3.Cross(n, f);

            // Shape from a small circle on the ground (flat when seen low, round from above), then scaled about
            // its centre so its widest extent is always ScreenRadius: same size on screen at any distance.
            if (!HudRoot.WorldToCanvas(cam, centre, out Vector2 c0)) return false;
            ring.Clear();
            float extent = 0f;
            for (int i = 0; i <= RingSegments; i++)
            {
                float a = i * Mathf.PI * 2f / RingSegments;
                if (!HudRoot.WorldToCanvas(cam, centre + (f * Mathf.Cos(a) + s * Mathf.Sin(a)) * ProbeRadius, out Vector2 p)) return false;
                ring.Add(p - c0);
                extent = Mathf.Max(extent, (p - c0).magnitude);
            }
            if (extent < 1e-4f) return false;
            float k = ScreenRadius / extent, right = float.MinValue;
            for (int i = 0; i < ring.Count; i++)
            {
                ring[i] = c0 + ring[i] * k;
                right = Mathf.Max(right, ring[i].x);
            }
            // Cross: the ring's front/back and left/right points (straight lines stay straight in perspective).
            cross[0] = ring[0];
            cross[1] = ring[RingSegments / 2];
            cross[2] = ring[RingSegments / 4];
            cross[3] = ring[3 * RingSegments / 4];
            lines.Set(ring, cross);
            tof.rectTransform.anchoredPosition = new Vector2(right + 12f, c0.y);
            return true;
        }

        private void White(Graphic g)
        {
            if (g == null) return;
            if (!recoloured.ContainsKey(g)) recoloured[g] = g.color;
            Color c = g.color;
            Color w = new Color(1f, 1f, 1f, Mathf.Max(c.a, 0.9f));
            if (c != w) g.color = w;
        }

        private void Clear(Graphic g)
        {
            if (g == null) return;
            if (!recoloured.ContainsKey(g)) recoloured[g] = g.color;
            if (g.color.a != 0f) g.color = Color.clear;
        }
    }

    /// <summary>
    /// White lines with a faint dark edge, drawn as quads in canvas space (constant width whatever the
    /// perspective): one closed polyline (the ring) and straight segments given as pairs (the cross). All
    /// dark edges first, then all white cores, so a crossing never draws an edge over a line. The width
    /// profile comes from a small baked texture with one-pixel soft edges.
    /// </summary>
    internal class ProjectedLines : MaskableGraphic
    {
        private const float Line = 1.25f, Edge = 0.75f, Pad = 1.5f;
        private static Texture2D profile;
        private readonly List<Vector2> poly = new List<Vector2>();
        private readonly List<Vector2> pairs = new List<Vector2>();

        public override Texture mainTexture => Profile;

        public void Set(List<Vector2> polyline, Vector2[] segPairs)
        {
            poly.Clear(); poly.AddRange(polyline);
            pairs.Clear(); pairs.AddRange(segPairs);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            for (int pass = 0; pass < 2; pass++) // 0: dark edges (texture row v 0.25), 1: white cores (v 0.75)
            {
                float v = pass == 0 ? 0.25f : 0.75f;
                for (int i = 0; i + 1 < poly.Count; i++) Quad(vh, poly[i], poly[i + 1], v, true);
                for (int i = 0; i + 1 < pairs.Count; i += 2) Quad(vh, pairs[i], pairs[i + 1], v, false);
            }
        }

        private void Quad(VertexHelper vh, Vector2 a, Vector2 b, float v, bool joined)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            d /= len;
            float half = Line / 2f + Edge + Pad;
            Vector2 nrm = new Vector2(-d.y, d.x) * half;
            // Extend each end by half a width: joins of the ring close up, the cross gets square-ish caps.
            Vector2 ext = d * (joined ? Line / 2f : Line / 2f);
            a -= ext; b += ext;
            int i0 = vh.currentVertCount;
            Color32 c = color;
            vh.AddVert(a - nrm, c, new Vector2(0f, v));
            vh.AddVert(a + nrm, c, new Vector2(1f, v));
            vh.AddVert(b + nrm, c, new Vector2(1f, v));
            vh.AddVert(b - nrm, c, new Vector2(0f, v));
            vh.AddTriangle(i0, i0 + 1, i0 + 2);
            vh.AddTriangle(i0, i0 + 2, i0 + 3);
        }

        /// <summary>Across-the-line profile: row 0 the dark edge (0.45), row 1 the white core; soft 1px edges.</summary>
        private static Texture2D Profile
        {
            get
            {
                if (profile != null) return profile;
                const int W = 64;
                profile = new Texture2D(W, 2, TextureFormat.ARGB32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                float half = Line / 2f + Edge + Pad, aa = 1f;
                for (int x = 0; x < W; x++)
                {
                    float dist = Mathf.Abs((x + 0.5f) / W - 0.5f) * 2f * half; // distance from the line's centre
                    float core = Mathf.Clamp01(0.5f - (dist - Line / 2f) / aa);
                    float edge = 0.45f * Mathf.Clamp01(0.5f - (dist - Line / 2f - Edge) / aa);
                    profile.SetPixel(x, 0, new Color(0.04f, 0.05f, 0.06f, edge));
                    profile.SetPixel(x, 1, new Color(1f, 1f, 1f, core));
                }
                profile.Apply();
                return profile;
            }
        }
    }
}
