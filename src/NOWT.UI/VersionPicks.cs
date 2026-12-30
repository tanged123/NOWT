using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The versions of an aircraft as buttons beside each other, the one on show lit. The list has one row for all of
    /// them (ListPlan) and never moves; which one it is, is picked here.
    /// </summary>
    internal sealed class VersionPicks
    {
        private const float PickH = 104f, Side = 20f;
        private readonly RectTransform parent;
        private readonly Action<ListEntry> pick;
        private readonly List<Pick> picks = new List<Pick>();

        private sealed class Pick
        {
            public RectTransform rt;
            public Plate plate;
            public Hit hit;
            public TextMeshProUGUI name, note;
            public ListEntry entry;
        }

        public VersionPicks(RectTransform parent, Action<ListEntry> pick)
        {
            this.parent = parent;
            this.pick = pick;
        }

        /// <summary>Puts the family there, two or three on a line. Returns where it ends; a single aircraft takes no room.</summary>
        public float Place(IReadOnlyList<ListEntry> family, float x, float y, float w)
        {
            int n = family.Count > 1 ? family.Count : 0, columns = PanelFit.Columns(n);
            float each = (w - (columns - 1) * TileGap) / columns;
            while (picks.Count < n) picks.Add(Make());
            for (int i = 0; i < picks.Count; i++)
            {
                Pick p = picks[i];
                if (p.rt.gameObject.activeSelf != i < n) p.rt.gameObject.SetActive(i < n);
                p.entry = i < n ? family[i] : null;
                if (i >= n) continue;
                MenuKit.Move(p.rt, x + i % columns * (each + TileGap), y + i / columns * (PickH + TileGap), each, PickH);
                p.name.rectTransform.sizeDelta = new Vector2(each - 2f * Side, 46f);
                p.note.rectTransform.sizeDelta = new Vector2(each - 2f * Side, 38f);
            }
            return n == 0 ? y : y + PanelFit.Rows(n, columns) * (PickH + TileGap) - TileGap;
        }

        /// <param name="look">The quiet line under a version's name, and whether it is out of the player's reach.</param>
        public void Paint(ListEntry current, Func<ListEntry, (string note, bool faint)> look)
        {
            foreach (Pick p in picks)
            {
                if (p.entry == null) continue;
                (string note, bool faint) = look(p.entry);
                bool on = p.entry == current;
                Ui.SetText(p.name, MissionsScreen.Esc(p.entry.name));
                Ui.SetText(p.note, MissionsScreen.Esc(note));
                p.plate.SetFill(on ? S.ButtonOn : p.hit.hover ? S.ButtonHot : S.Button);
                p.name.color = faint && !on ? S.Dim : S.White;
                p.note.color = on ? S.Body : S.Dim;
            }
        }

        private Pick Make()
        {
            var p = new Pick { rt = MenuKit.TL(parent, "Version" + picks.Count, 0, 0, 10, PickH) };
            p.plate = p.rt.gameObject.AddComponent<Plate>();
            p.hit = MenuKit.Hit(p.plate, () => { if (p.entry != null) pick(p.entry); });
            p.name = H.Cut(p.rt, "Name", Fc.TextMedium, 32f, S.White, Side, 9f, 10, 46f);
            H.ShrinkToFit(p.name, 20f);
            p.note = H.Cut(p.rt, "Note", Fc.Text, Caption, S.Dim, Side, 55f, 10, 38f);
            H.ShrinkToFit(p.note, 20f);
            return p;
        }
    }
}
