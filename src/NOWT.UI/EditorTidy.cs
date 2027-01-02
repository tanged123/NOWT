using NuclearOption.MissionEditorScripts;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The second half of the restyled mission editor (<see cref="EditorLook"/> is the first): makes the game's windows fit
    /// NOWT's font and lines them up. The game's boxes were sized for a font whose line is 1.17 times its size, Saira's is
    /// 1.57 times, so text sank below its field, and lists with a "…" showed nothing. Like the look it runs once over the
    /// windows and their prefabs, and goes by what a part is, not by its name.
    /// </summary>
    internal static class EditorTidy
    {
        private const int Side = 10;         // from a section's edge to what stands in it
        private const float BarW = 6f, LineH = 4f, KnobW = 10f, KnobH = 16f;

        public static void Apply(GameObject top)
        {
            foreach (TMP_InputField f in top.GetComponentsInChildren<TMP_InputField>(true)) Field(f);
            foreach (TextMeshProUGUI t in top.GetComponentsInChildren<TextMeshProUGUI>(true)) Line(t);
            foreach (LayoutGroup g in top.GetComponentsInChildren<LayoutGroup>(true)) LineUp(g);
            foreach (ScrollRect s in top.GetComponentsInChildren<ScrollRect>(true)) Bar(s);
            foreach (Slider s in top.GetComponentsInChildren<Slider>(true)) Thin(s);
            foreach (TMP_Dropdown d in top.GetComponentsInChildren<TMP_Dropdown>(true))
                if (d.transform.Find("Arrow") is RectTransform arrow)
                {
                    arrow.sizeDelta = new Vector2(12f, 12f);
                    if (arrow.TryGetComponent(out Image sign)) sign.color = S.Dim;
                }
        }

        // ---------- text in its box ----------

        /// <summary>
        /// The text of a field stands in its middle. What cuts the text off was half as high as the field; now it is higher
        /// than a line, because the field also moves its text until the line is inside.
        /// </summary>
        private static void Field(TMP_InputField f)
        {
            if (f.textViewport == null) return;
            bool lines = f.lineType != TMP_InputField.LineType.SingleLine;
            float over = lines ? -6f : EditorPaint.LineRoom(f.textComponent != null ? f.textComponent.fontSize : 16f, 20f) + 2f; // 20 is the lowest field
            RectTransform view = f.textViewport;
            view.offsetMin = new Vector2(8f, -over);
            view.offsetMax = new Vector2(-8f, over);
            if (lines) return;
            if (f.textComponent != null) f.textComponent.verticalAlignment = VerticalAlignmentOptions.Middle;
            if (f.placeholder is TextMeshProUGUI hint) hint.verticalAlignment = VerticalAlignmentOptions.Middle;
        }

        private static void Line(TextMeshProUGUI t)
        {
            if (t.GetComponentInParent<TMP_InputField>(true) != null) return;
            Vector4 m = t.margin;
            if (t.enableAutoSizing) // only its width may make it smaller, else labels beside each other differ in size
            {
                float room = EditorPaint.LineRoom(t.fontSizeMax, 20f);
                t.margin = new Vector4(m.x, Mathf.Min(m.y, -room), m.z, Mathf.Min(m.w, -room));
                return;
            }
            bool cut = t.overflowMode == TextOverflowModes.Ellipsis || (t.overflowMode != TextOverflowModes.Overflow && !t.enableWordWrapping);
            if (!cut && t.GetComponentInParent<TMP_Dropdown>(true) == null) return;
            S.CutLine(t);
            t.verticalAlignment = VerticalAlignmentOptions.Middle;
            t.margin = new Vector4(m.x, t.margin.y, m.z, t.margin.w);
        }

        // ---------- one left edge ----------

        /// <summary>
        /// A window is a column of sections, each once a box with its own inner edge: 5, 6, 10 or 20. Without the boxes
        /// that only looks crooked, so every section gets the same one, and what is in it starts there.
        /// </summary>
        private static void LineUp(LayoutGroup g)
        {
            if (g.GetComponentInParent<ReferencePopup>(true) != null || g.GetComponentInParent<Selectable>(true) != null) return;
            if (g.GetComponent<Vector3DataField>() != null) { Pad(g, 0); return; }
            if (g.GetComponent<FloatDataField>() != null)
            {
                // a field that can be switched on and off is 8 wider than the box it stands in
                g.padding.right = g.transform.parent != null && g.transform.parent.GetComponent<LayoutGroup>() == null ? 8 : 0;
                return;
            }
            if (g is HorizontalLayoutGroup row) NameFirst(row);
            if (!(g is VerticalLayoutGroup column)) return;
            bool inWindow = g.transform.parent != null && g.transform.parent.GetComponent<VerticalLayoutGroup>() != null;
            bool holdsSections = false;
            foreach (Transform child in g.transform) holdsSections |= child.GetComponent<VerticalLayoutGroup>() != null;
            if (inWindow && !holdsSections && g.GetComponent<ReferenceList>() == null && g.padding.left <= 12) Pad(g, Side);
            foreach (Transform child in g.transform)
            {
                if (child.TryGetComponent(out TextMeshProUGUI text)) Edge(text, column);
                else
                {
                    if (!column.childControlWidth && child.GetComponentInChildren<Selectable>(true) != null) Wide((RectTransform)child, column);
                    if (child.GetComponent<LayoutGroup>() == null) Box(child);
                }
            }
        }

        private static void Pad(LayoutGroup g, int side) => g.padding = new RectOffset(side, side, g.padding.top, g.padding.bottom);

        /// <summary>A text right in a column begins where the sections' texts do, whatever the column's own edge is.</summary>
        private static void Edge(TextMeshProUGUI text, VerticalLayoutGroup column)
        {
            bool heading = text.fontSize >= 18f;
            bool name = heading || text.horizontalAlignment == HorizontalAlignmentOptions.Center;
            if (!heading && name && text.fontSize < 15f) return; // a notice stays in the middle
            Vector4 m = text.margin;
            text.margin = new Vector4(Mathf.Max(0, Side - column.padding.left), m.y, 0f, m.w);
            if (!name) return;
            text.horizontalAlignment = HorizontalAlignmentOptions.Left;
            if (!column.childControlWidth) Wide(text.rectTransform, column, column.padding.left);
        }

        /// <summary>In a column that doesn't set widths a narrower part is centred, so its left edge would be another one.</summary>
        private static void Wide(RectTransform part, VerticalLayoutGroup column, int side = Side)
        {
            float w = ((RectTransform)column.transform).sizeDelta.x - 2f * Mathf.Max(side, column.padding.left);
            if (w > part.sizeDelta.x) part.sizeDelta = new Vector2(w, part.sizeDelta.y);
        }

        /// <summary>A box without a layout: what the game centred in it now has the field's two edges, 5 at both sides.</summary>
        private static void Box(Transform box)
        {
            if (box.GetComponent<Selectable>() != null || box.GetComponentInChildren<Selectable>(true) == null) return;
            bool plain = box.GetComponent<Image>() == null; // no plate: it is as narrow as its buttons
            foreach (Transform child in box)
            {
                if (!(child is RectTransform rt)) continue;
                bool middle = rt.anchorMin.x == 0.5f && rt.anchorMax.x == 0.5f;
                TextMeshProUGUI text = child.GetComponent<TextMeshProUGUI>();
                bool stretch = middle && ((text != null && text.fontSize >= 18f) || child.GetComponent<Button>() != null);
                bool slider = !middle && rt.anchorMin.x == 0f && rt.anchorMax.x == 1f && child.GetComponent<Slider>() != null;
                if (!stretch && !slider) continue;
                rt.anchorMin = new Vector2(0f, rt.anchorMin.y);
                rt.anchorMax = new Vector2(1f, rt.anchorMax.y);
                rt.sizeDelta = new Vector2(plain ? 0f : -10f, rt.sizeDelta.y);
                rt.anchoredPosition = new Vector2(0f, rt.anchoredPosition.y);
                if (text != null) text.horizontalAlignment = HorizontalAlignmentOptions.Left;
            }
        }

        /// <summary>A name and its tick box, field or value: the name at the left like all others.</summary>
        private static void NameFirst(HorizontalLayoutGroup row)
        {
            if (row.transform.childCount < 2 || !row.transform.GetChild(0).TryGetComponent(out TextMeshProUGUI name)) return;
            name.horizontalAlignment = HorizontalAlignmentOptions.Left;
            if (row.childControlWidth) return;
            row.childAlignment = TextAnchor.MiddleLeft;
            if (row.transform.parent != null && row.transform.parent.TryGetComponent(out VerticalLayoutGroup column) && column.padding.left == 10 && !column.childControlWidth)
                row.padding.left = 5; // its box is 10 wider than the column
        }

        // ---------- bars ----------

        /// <summary>A thin bar inside the panel, without a track. The windows' own stood beside the panel and was 20 wide.</summary>
        private static void Bar(ScrollRect s)
        {
            Scrollbar bar = s.verticalScrollbar;
            if (bar == null || bar.handleRect == null) return;
            var rt = (RectTransform)bar.transform;
            bool outside = rt.anchoredPosition.x > 0f;
            rt.sizeDelta = new Vector2(BarW, rt.sizeDelta.y);
            rt.anchoredPosition = new Vector2(-2f, rt.anchoredPosition.y);
            s.verticalScrollbarSpacing = outside ? -BarW : 2f; // over the panel's own edge, or beside the rows
            if (bar.TryGetComponent(out Image track)) track.color = Color.clear;
            if (bar.handleRect.parent is RectTransform area)
            {
                area.offsetMin = area.offsetMax = Vector2.zero;
                bar.handleRect.sizeDelta = Vector2.zero;
            }
            if (bar.handleRect.TryGetComponent(out Image handle)) handle.color = S.ButtonOn;
        }

        /// <summary>A line and a knob. Left as bars are the ones with their value written in them.</summary>
        private static void Thin(Slider s)
        {
            if (s.direction != Slider.Direction.LeftToRight || s.handleRect == null || s.GetComponentInChildren<TMP_Text>(true) != null) return;
            if (s.transform.Find("Background") is RectTransform track) Flat(track);
            if (s.fillRect != null && s.fillRect.parent is RectTransform area) Flat(area);
            s.handleRect.sizeDelta = new Vector2(KnobW, Mathf.Min(0f, KnobH - ((RectTransform)s.transform).sizeDelta.y));
        }

        private static void Flat(RectTransform rt)
        {
            rt.anchorMin = new Vector2(rt.anchorMin.x, 0.5f);
            rt.anchorMax = new Vector2(rt.anchorMax.x, 0.5f);
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, LineH);
        }
    }
}
