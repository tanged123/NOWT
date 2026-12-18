using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Laser-guided missile sight (AGR and other laser-guided weapons, HUDLaserGuidedState).
    /// The game draws a big ring (the launch arc: where the missile can be fired, sized by zoom and
    /// target distance) with a range meter filling inside it, a big X while it can't fire, and a small
    /// cross at its centre. Here: a square of the ring's size with only its corners showing (as if a plus
    /// had been cut out of its sides), in the HUD ink: dim, full bright once the game says everything is met (in range, in
    /// arc, target lased, not too close). The rings, the X and the cross are faded out. Range and the
    /// game's hint go to the missile range bar (LaserTap), so its hint and MAX text are faded out too.
    /// </summary>
    internal class LaserSight
    {
        private static readonly AccessTools.FieldRef<CombatHUD, HUDWeaponState> WeaponStateRef =
            AccessTools.FieldRefAccess<CombatHUD, HUDWeaponState>("weaponState");
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, Image> OuterRef =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, Image>("outerCircle");
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, Image> InnerRef =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, Image>("innerCircle");
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, Image> NoShootRef =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, Image>("noShoot");
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, TMPro.TextMeshProUGUI> HintRef =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, TMPro.TextMeshProUGUI>("hint");
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, TMPro.TextMeshProUGUI> MaxTextRef =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, TMPro.TextMeshProUGUI>("maxRangeText");
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, bool> MetRef =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, bool>("allRequirementsMet");

        private const float Line = 2.5f;
        private const float ArmFrac = 0.3f;   // each corner arm: 30% of the side (the cut-out is the middle 40%)
        private const float MinSide = 40f;
        private static readonly Color Shadow = new Color(0.04f, 0.05f, 0.06f, 0.45f);

        private readonly RectTransform root;
        private readonly RectTransform[] shadows = new RectTransform[8];
        private readonly Image[] lines = new Image[8];
        private readonly HashSet<CanvasGroup> faded = new HashSet<CanvasGroup>();
        private readonly List<CanvasGroup> stale = new List<CanvasGroup>();
        private readonly Vector3[] corners = new Vector3[4];

        public LaserSight(Transform parent)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f);
            root = Ui.Place(Ui.Rect("LaserSight", parent), mid, mid, Vector2.zero, Vector2.zero);
            root.SetAsFirstSibling(); // under the cards
            // All dark edges first, then all lines, so a corner's edge never draws over the other arm's line.
            for (int i = 0; i < 8; i++)
                shadows[i] = Ui.Place(Ui.Image(root, "Edge" + i, Shadow).rectTransform, mid, mid, Vector2.zero, Vector2.zero);
            for (int i = 0; i < 8; i++)
                Ui.Place((lines[i] = Ui.Image(root, "Arm" + i, HudB.InkDim)).rectTransform, mid, mid, Vector2.zero, Vector2.zero);
            root.gameObject.SetActive(false);
        }

        public void Update()
        {
            stale.Clear();
            stale.AddRange(faded);
            bool show = false;
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (Plugin.Cfg.HudLaserSight.Value && hud != null && WeaponStateRef(hud) is HUDLaserGuidedState ls)
            {
                Image outer = OuterRef(ls);
                Fade(outer);           // the ring; the range meter (inner ring) is its child
                Fade(InnerRef(ls));
                Fade(NoShootRef(ls));  // big X
                Fade(ls.transform.Find("crosshair")); // small centre cross (the W / nose marker shows the nose)
                if (Plugin.Cfg.HudRangeBar.Value) // the range bar shows range and the state (LaserTap)
                {
                    Fade(HintRef(ls));
                    Fade(MaxTextRef(ls));
                }
                show = outer != null && outer.enabled && !Cursor.visible && Place(outer, MetRef(ls));
            }
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            foreach (CanvasGroup g in stale) // weapon switched: give back what's left
            {
                if (g != null) g.alpha = 1f;
                faded.Remove(g);
            }
        }

        public void Hide()
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
            foreach (CanvasGroup g in faded)
                if (g != null) g.alpha = 1f;
            faded.Clear();
        }

        /// <summary>Put the square over the game's ring: same centre, side = the ring's diameter on screen.</summary>
        private bool Place(Image ring, bool canFire)
        {
            Canvas c = ring.canvas;
            Camera cam = c != null && c.renderMode != RenderMode.ScreenSpaceOverlay ? c.worldCamera : null;
            ring.rectTransform.GetWorldCorners(corners);
            RectTransform canvas = HudRoot.CanvasRect;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, RectTransformUtility.WorldToScreenPoint(cam, corners[0]), null, out Vector2 a)) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, RectTransformUtility.WorldToScreenPoint(cam, corners[2]), null, out Vector2 b)) return false;
            Vector2 centre = (a + b) / 2f;
            float side = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y), MinSide);
            root.anchoredPosition = centre;

            float h = side / 2f, arm = side * ArmFrac, w = Line + 2f; // +2: the 1px dark edge each side
            int i = 0;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            {
                // horizontal arm from the corner inward, then vertical
                Set(i++, new Vector2(sx * (h - arm / 2f), sy * h), new Vector2(arm + w, w));
                Set(i++, new Vector2(sx * h, sy * (h - arm / 2f)), new Vector2(w, arm + w));
            }
            Color col = canFire ? HudB.Ink : HudB.InkDim;
            foreach (Image l in lines)
                if (l.color != col) l.color = col;
            return true;
        }

        private void Set(int i, Vector2 pos, Vector2 size)
        {
            shadows[i].anchoredPosition = pos;
            shadows[i].sizeDelta = size;
            RectTransform l = lines[i].rectTransform;
            l.anchoredPosition = pos;
            l.sizeDelta = size - new Vector2(2f, 2f);
        }

        private void Fade(Component c)
        {
            if (c == null) return;
            CanvasGroup g = c.GetComponent<CanvasGroup>() ?? c.gameObject.AddComponent<CanvasGroup>();
            if (g.alpha != 0f) g.alpha = 0f;
            faded.Add(g);
            stale.Remove(g);
        }
    }
}
