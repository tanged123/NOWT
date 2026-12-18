using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C minimap, bottom-right (32px in): a square 300px box (6px dark border, no fill over the
    /// map) with a slanted amber-edged heading tab above it and a small MAP chip. The map inside is the
    /// game's own minimap: each frame its HUD anchor is moved and scaled so the map fills the box.
    /// The anchor's original position and scale are put back whenever the new HUD hides.
    /// Total height 350: the map stays square (the design's 300x280 box would squash it).
    /// </summary>
    internal class MinimapFrame
    {
        public const float W = 300, BoxH = 300, H = 350, Border = 6;

        private readonly RectTransform panel, mapArea;
        private readonly TextMeshProUGUI heading;
        private readonly Vector3[] corners = new Vector3[4];

        private RectTransform anchor;
        private Vector3 origPos, origScale;
        private bool moved;

        public MinimapFrame(Transform parent)
        {
            panel = Ui.Place(Ui.Rect("Minimap", parent), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-32, 32), new Vector2(W, H));

            // Map box: border bars only, so the game's map (drawn underneath) shows through.
            RectTransform box = Ui.Place(Ui.Rect("Box", panel), Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(W, BoxH));
            Bar(box, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -Border), Vector2.zero, HudB.Tint);              // top
            Bar(box, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, Border), HudB.Tint);               // bottom
            Bar(box, new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, Border), new Vector2(Border, -Border), HudB.Tint);  // left
            Bar(box, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-Border, Border), new Vector2(0, -Border), HudB.Tint); // right
            // Thin green line round the inner edge.
            Bar(box, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Border, -Border - 1.5f), new Vector2(-Border, -Border), HudB.Ink);
            Bar(box, new Vector2(0, 0), new Vector2(1, 0), new Vector2(Border, Border), new Vector2(-Border, Border + 1.5f), HudB.Ink);
            Bar(box, new Vector2(0, 0), new Vector2(0, 1), new Vector2(Border, Border), new Vector2(Border + 1.5f, -Border), HudB.Ink);
            Bar(box, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-Border - 1.5f, Border), new Vector2(-Border, -Border), HudB.Ink);
            mapArea = Ui.Fill(Ui.Rect("MapArea", box), Border, Border, Border, Border);

            // Heading, top-right: "HDG 274" in plain green text.
            RectTransform tab = Ui.Place(Ui.Rect("HdgTab", panel), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-8, 0), new Vector2(170, 42));
            var hk = HudB.Label(tab, "Key", 12, TextAlignmentOptions.MidlineLeft, 0.7f);
            Ui.Fill(hk.rectTransform, 14, 3, 12, 0);
            hk.characterSpacing = 8;
            hk.text = "HDG";
            heading = HudB.Label(tab, "Value", 28, TextAlignmentOptions.MidlineRight);
            Ui.Fill(heading.rectTransform, 14, 3, 12, 0);

            // MAP label, top-left.
            var mk = HudB.Label(panel, "MapChip", 12, TextAlignmentOptions.MidlineLeft, 0.85f);
            Ui.Place(mk.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(6, -26), new Vector2(52, 18));
            mk.characterSpacing = 8;
            mk.text = "MAP";
        }

        private static void Bar(RectTransform parent, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, Color c)
        {
            RectTransform r = Ui.Image(parent, "Bar", c).rectTransform;
            r.anchorMin = aMin; r.anchorMax = aMax; r.offsetMin = oMin; r.offsetMax = oMax;
        }

        /// <summary>Show or hide the frame (hidden while minimap v2 is used).</summary>
        public void SetVisible(bool on)
        {
            if (panel.gameObject.activeSelf != on) panel.gameObject.SetActive(on);
        }

        public void Update(Aircraft ac)
        {
            Vector3 f = ac.transform.forward;
            int hdg = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 360f)) % 360;
            Ui.SetText(heading, hdg.ToString("000"));

            if (Plugin.Cfg.HudMoveMinimap.Value) Fit();
            else Restore();
        }

        private void Fit()
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (map == null || DynamicMap.mapMaximized || map.hudMapAnchor == null) return;
            var mapRect = map.transform as RectTransform;
            if (mapRect == null || mapRect.parent != map.hudMapAnchor) return;

            if (anchor != map.hudMapAnchor)
            {
                Restore();
                anchor = map.hudMapAnchor;
            }
            if (!moved)
            {
                origPos = anchor.localPosition;
                origScale = anchor.localScale;
                moved = true;
            }

            Canvas gameCanvas = anchor.GetComponentInParent<Canvas>();
            if (gameCanvas == null) return;
            gameCanvas = gameCanvas.rootCanvas;
            Camera gameCam = gameCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : gameCanvas.worldCamera;

            // Where our frame wants the map (our canvas is an overlay: world corners are screen pixels).
            mapArea.GetWorldCorners(corners);
            Vector2 wantCenter = (corners[0] + corners[2]) * 0.5f;
            float wantSide = Vector2.Distance(corners[0], corners[1]);

            // Where the game's map is now.
            Screen(mapRect, gameCam, out Vector2 haveCenter, out float haveSide);
            if (haveSide < 1f || wantSide < 1f) return;

            float k = wantSide / haveSide;
            if (Mathf.Abs(k - 1f) > 0.002f) anchor.localScale *= k;

            Screen(mapRect, gameCam, out haveCenter, out _);
            var parent = anchor.parent as RectTransform;
            if (parent == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, wantCenter, gameCam, out Vector2 a)
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, haveCenter, gameCam, out Vector2 b))
            {
                Vector2 d = a - b;
                if (d.sqrMagnitude > 0.01f) anchor.localPosition += new Vector3(d.x, d.y, 0f);
            }
        }

        private void Screen(RectTransform rt, Camera cam, out Vector2 center, out float side)
        {
            rt.GetWorldCorners(corners);
            Vector2 c0 = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 c1 = RectTransformUtility.WorldToScreenPoint(cam, corners[1]);
            Vector2 c2 = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            center = (c0 + c2) * 0.5f;
            side = Vector2.Distance(c0, c1);
        }

        public void Restore()
        {
            if (!moved) return;
            moved = false;
            if (anchor != null)
            {
                anchor.localPosition = origPos;
                anchor.localScale = origScale;
            }
        }
    }
}
