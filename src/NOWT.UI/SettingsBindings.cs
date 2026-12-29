using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The key bindings: every key of the game, NOWT and other mods by group, with a search over all of them, and the
    /// picked action at the right with its conflict, if it has one.
    /// </summary>
    internal static partial class SettingsScreen
    {
        private const float BindW = 1160f, BindPanelW = ListX + BindW + Pad, SlotW = 290f;
        private const float SlotX = BindW - SlotSide - 2f * SlotW - TileGap, SlotSide = 16f, ActionW = SlotX - SlotSide - 24f;
        private const float WarnY = 52f; // under the action's name
        private const float BindTop = Pad + ButtonH + Gap;
        private const float DetailW = 720f, DetailIn = DetailW - 2f * Pad, CapW = (DetailIn - TileGap) / 2f;

        private class BindRowUi
        {
            public RectTransform rt;
            public Plate bg;
            public TextMeshProUGUI label, warn;
            public Hit hit;
            public BindRow row;
            public readonly SlotUi[] slots = new SlotUi[2];
        }
        private class SlotUi { public RectTransform rt; public Plate plate; public TextMeshProUGUI text; public Hit hit; }

        private static readonly List<RailRow> bindGroupRows = new List<RailRow>();
        private static readonly List<BindRowUi> bindRows = new List<BindRowUi>();
        private static List<BindRow> shownRows = new List<BindRow>();
        private static RectTransform bindPanel, bindContent, detail, dListen, dCaps, dConflictBox;
        private static ScrollRect bindScroll;
        private static TextMeshProUGUI listTitle, listNote, emptyText, dTitle, dNote, dListenFor, dConflict;
        private static readonly TextMeshProUGUI[] dCapText = new TextMeshProUGUI[2];
        private static HangarScreen.SBtn dUnbind, dKeep, dClear, dDefault;

        private static void BuildBindings(Transform t)
        {
            bindPanel = Panel(t, "Keys", Edge, PanelY, BindPanelW, 200f);
            search = H.SearchField(bindPanel, "Search", Pad, Pad, BindPanelW - 2f * Pad, ButtonH, "Find an action or key", Reading, clear: true);
            search.onValueChanged.AddListener(s => { query = s ?? ""; layoutDirty = true; });
            for (int i = 0; i < BindModel.Groups.Length; i++)
            {
                int idx = i;
                bindGroupRows.Add(new RailRow(bindPanel, "Group", RailW, () => PickBindGroup(idx)));
                bindGroupRows[i].name.text = BindModel.Groups[i];
            }

            listTitle = H.Cut(bindPanel, "Title", Fc.TextMedium, Compact.Title, S.White, ListX, BindTop, SlotX, HeadingH);
            listNote = H.Cut(bindPanel, "Note", Fc.Text, Compact.Caption, S.Dim, ListX, BindTop + HeadingH, SlotX - 24f, HeadingH);
            H.ShrinkToFit(listNote, 22f);
            for (int i = 0; i < 2; i++)
                Caps(bindPanel, "Column", ListX + SlotX + i * (SlotW + TileGap), SlotW, HeadingH, i == 0 ? "Primary" : "Secondary").rectTransform.anchoredPosition =
                    new Vector2(ListX + SlotX + i * (SlotW + TileGap), -(BindTop + HeadingH));
            bindScroll = Scroller(bindPanel, "Rows", ListX, BindTop + 2f * HeadingH + TileGap, BindW, 100f, out bindContent);
            emptyText = S.Label(bindPanel, "Empty", Fc.Text, Reading, S.Dim, ListX, BindTop + 2f * HeadingH + TileGap, BindW, RowH);
            BuildDetail(t);
        }

        private static void PickBindGroup(int i)
        {
            KeyCapture.Cancel();
            bindGroup = i;
            search.text = "";
            selected = null;
            bindContent.anchoredPosition = Vector2.zero;
            layoutDirty = true;
        }

        private static void BuildDetail(Transform t)
        {
            detail = Panel(t, "Detail", ScreenW - Edge - DetailW, PanelY, DetailW, 200f);
            dTitle = S.Label(detail, "Title", Fc.TextMedium, Compact.Title, S.White, Pad, Pad, DetailIn, HeadingH, 0f, TextAlignmentOptions.TopLeft);
            dTitle.enableWordWrapping = true;
            dNote = S.Label(detail, "Note", Fc.Text, 30f, S.Body, Pad, 0, DetailIn, 10f, 0f, TextAlignmentOptions.TopLeft);
            dNote.enableWordWrapping = true;

            dListen = H.SBox(detail, "Listen", Pad, 0, DetailIn, 144f);
            dListen.GetComponent<Plate>().SetFill(S.Button);
            S.Label(dListen, "Press", Fc.TextMedium, Compact.Title, S.White, 0, 12f, DetailIn, 44f, 0f, TextAlignmentOptions.Center).text = "Press a key";
            dListenFor = S.Label(dListen, "For", Fc.Text, Compact.Caption, S.Body, 0, 56f, DetailIn, 40f, 0f, TextAlignmentOptions.Center);
            S.Label(dListen, "Cancel", Fc.Text, Compact.Caption, S.Dim, 0, 94f, DetailIn, 40f, 0f, TextAlignmentOptions.Center).text = "Esc cancels";

            dCaps = MenuKit.TL(detail, "Caps", Pad, 0, DetailIn, 40f + ButtonH);
            for (int i = 0; i < 2; i++)
            {
                float x = i * (CapW + TileGap);
                S.Label(dCaps, "Name", Fc.Text, Compact.Caption, S.Dim, x, 0, CapW, 34f).text = i == 0 ? "Primary" : "Secondary";
                Plate cap = NBtn(dCaps, "Cap", x, 40f, CapW, ButtonH);
                dCapText[i] = KeyName(cap.transform, CapW, ButtonH);
            }

            dConflictBox = H.SBox(detail, "Conflict", Pad, 0, DetailIn, 100f);
            dConflictBox.GetComponent<Plate>().SetFill(S.Button);
            S.Label(dConflictBox, "Head", Fc.TextMedium, Compact.Caption, S.Red, Pad, Gap, 400f, 40f).text = "Key conflict";
            dConflict = S.Label(dConflictBox, "Text", Fc.Text, 30f, S.White, Pad, 70f, DetailIn - 2f * Pad, 10f, 0f, TextAlignmentOptions.TopLeft);
            dConflict.enableWordWrapping = true;
            const float inner = DetailIn - 2f * Pad, keepW = 200f;
            dUnbind = FixedButton(dConflictBox, "Unbind", Pad, inner - keepW - TileGap, "Unbind", UnbindOther);
            dKeep = FixedButton(dConflictBox, "Keep", Pad + inner - keepW, keepW, "Keep both", KeepBoth);
            dClear = FixedButton(detail, "Clear", Pad, CapW, "Clear keys", () => ChangeSelected(BindModel.Clear));
            dDefault = FixedButton(detail, "Default", Pad + CapW + TileGap, CapW, "Default", () => ChangeSelected(BindModel.ResetRow));
        }

        private static void ChangeSelected(Action<BindRow> change)
        {
            if (selected == null) return;
            KeyCapture.Cancel();
            change(selected);
            Changed();
        }

        private static BindRowUi MakeBindRow()
        {
            var u = new BindRowUi();
            u.bg = NBox(bindContent, "Row", 0, 0, BindW, RowH, Color.clear);
            u.rt = u.bg.rectTransform;
            u.hit = MenuKit.Hit(u.bg, () => { KeyCapture.Cancel(); selected = u.row; layoutDirty = true; });
            u.label = H.Cut(u.rt, "Label", Fc.Text, Reading, S.White, SlotSide, 0, ActionW, RowH);
            H.ShrinkToFit(u.label, 24f);
            H.ShrinkToFit(u.label, 24f);
            u.warn = S.Label(u.rt, "Warn", Fc.Text, Compact.Caption, S.Red, SlotSide, WarnY, ActionW, 10f, 0f, TextAlignmentOptions.TopLeft);
            u.warn.enableWordWrapping = true;
            for (int i = 0; i < 2; i++)
            {
                int slot = i;
                var s = new SlotUi();
                s.plate = RowButton(u.rt, "Slot", SlotX + i * (SlotW + TileGap), SlotW, "", () => { if (u.row != null) { listenHit = s.hit; ListenBind(u.row, slot); } },
                    out s.hit, out _);
                s.rt = s.plate.rectTransform;
                s.text = KeyName(s.rt, SlotW, CtlH);
                u.slots[i] = s;
            }
            bindRows.Add(u);
            return u;
        }

        private static void UnbindOther()
        {
            if (selected == null) return;
            foreach (BindSlot s in selected.Slots)
            {
                List<BindRow> c = BindModel.Clashes(selected, s);
                if (c.Count == 0) continue;
                BindRow other = c[0];
                BindSlot os = other.Slots.FirstOrDefault(x => x.Id == s.Id);
                if (os != null) BindModel.ClearSlot(other, os);
                Changed();
                return;
            }
        }

        private static void KeepBoth()
        {
            if (selected == null) return;
            foreach (BindSlot s in selected.Slots)
                foreach (BindRow o in BindModel.Clashes(selected, s))
                    BindModel.KeepBoth.Add(BindModel.PairKey(selected, o, s.Id));
            Changed();
        }

        // ----- layout -----

        private static void LayoutBindings()
        {
            string q = query.Trim().ToUpperInvariant();
            float y = BindTop;
            for (int i = 0; i < bindGroupRows.Count; i++)
            {
                RailRow g = bindGroupRows[i];
                List<BindRow> own = BindModel.Rows.Where(r => r.Group == BindModel.Groups[i]).ToList();
                g.rt.gameObject.SetActive(own.Count > 0);
                if (own.Count == 0) continue;
                g.Number = own.Count;
                g.alarm = own.Any(BindModel.HasClash);
                g.rt.anchoredPosition = new Vector2(g.rt.anchoredPosition.x, -y);
                y += RailRow.Height;
            }
            float rail = y;

            int gi = Mathf.Clamp(bindGroup, 0, BindModel.Groups.Length - 1);
            string group = BindModel.Groups[gi];
            shownRows = q.Length > 0
                ? BindModel.Rows.Where(r => r.Label.ToUpperInvariant().Contains(q) || r.Slots.Any(s => s.Text == q || s.Text.StartsWith(q + " ") || s.Text.EndsWith(" " + q))).ToList()
                : BindModel.Rows.Where(r => r.Group == group).ToList();
            if (selected == null || !BindModel.Rows.Contains(selected)) selected = shownRows.FirstOrDefault();
            listTitle.text = q.Length > 0 ? "Search" : group;
            listNote.text = q.Length > 0 ? shownRows.Count + " found" : BindModel.GroupNotes[gi];
            emptyText.gameObject.SetActive(shownRows.Count == 0);
            emptyText.text = $"No action or key matches “{MissionsScreen.Esc(query.Trim())}”.";

            while (bindRows.Count < shownRows.Count) MakeBindRow();
            y = 0;
            for (int i = 0; i < bindRows.Count; i++)
            {
                BindRowUi u = bindRows[i];
                u.row = i < shownRows.Count ? shownRows[i] : null;
                u.rt.gameObject.SetActive(u.row != null);
                if (u.row != null) y += LayoutBindRow(u, u.row, y, q.Length > 0);
            }
            bindContent.sizeDelta = new Vector2(BindW, y);
            float top = BindTop + 2f * HeadingH + TileGap, view = PanelFit.Height(y, Lowest - top);
            MoveScroller(bindScroll, ListX, top, BindW, view);
            bindContent.anchoredPosition = new Vector2(0, Mathf.Clamp(bindContent.anchoredPosition.y, 0f, Mathf.Max(0f, y - view)));
            float bottom = Mathf.Max(rail, top + Mathf.Max(view, RowH));
            bindPanel.sizeDelta = new Vector2(BindPanelW, bottom + Pad);
            LayoutDetail();
        }

        private static float LayoutBindRow(BindRowUi u, BindRow r, float y, bool searching)
        {
            var notes = new List<string>();
            if (r.Hold) notes.Add("hold");
            if (r.IsOurs) notes.Add("NOWT");
            if (searching && !(r.IsOurs && r.Group == "NOWT")) notes.Add(r.Group);
            u.label.text = r.Label + (notes.Count > 0 ? $"<size=80%><color={Ui.Hex(S.Dim)}>   {string.Join(", ", notes)}</color></size>" : "");
            string warn = WarnText(r);
            u.warn.text = warn ?? "";
            float warnH = warn != null ? Mathf.Ceil(MenuKit.Height(u.warn, warn, ActionW)) : 0f, h = warn != null ? WarnY + warnH + 8f : RowH;
            u.warn.rectTransform.sizeDelta = new Vector2(ActionW, warnH);
            MenuKit.Move(u.rt, 0, y, BindW, h);
            foreach (SlotUi s in u.slots) s.rt.anchoredPosition = new Vector2(s.rt.anchoredPosition.x, -(h - CtlH) / 2f);
            return h;
        }

        private static string WarnText(BindRow r)
        {
            var names = new List<string>();
            foreach (BindSlot s in r.Slots)
                foreach (BindRow o in BindModel.Clashes(r, s))
                {
                    string n = o.Label + (o.Group != r.Group ? " (" + o.Group + ")" : "");
                    if (!names.Contains(n)) names.Add(n);
                }
            if (names.Count == 0) return null;
            const int most = 4;
            return "Same key as " + string.Join(", ", names.Take(most)) + (names.Count > most ? $" and {names.Count - most} more" : "");
        }

        private static void LayoutDetail()
        {
            BindRow r = selected;
            detail.gameObject.SetActive(r != null);
            if (r == null) return;
            float y = Pad;
            y = Lines(dTitle, r.Label, Pad, y, DetailIn) + 4f;
            string note = r.Group + ". " + (r.Hold ? "Hold the key. " : "") + CtxNote(r.Ctx);
            if (r.SharesWith != null) note += $" Shares {r.SharesWith.Label} on purpose: holding it gives full throttle and afterburner.";
            note += r.Mod != null ? $" Set by {r.Mod}; saved in its cfg file." : r.IsNowt ? " Set by NOWT; saved in its cfg file." : " Saved in the game's own bindings.";
            if (r.IsNowt) note += " One key.";
            note += $" Default: {BindModel.DefaultText(r)}.";
            y = Lines(dNote, note, Pad, y, DetailIn) + Gap;

            bool listening = KeyCapture.Active && listeningBind.row == r;
            dListen.gameObject.SetActive(listening);
            if (listening)
            {
                dListenFor.text = $"for the {(listeningBind.slot == 0 ? "primary" : "secondary")} key; a mouse button or the wheel works too";
                dListen.anchoredPosition = new Vector2(Pad, -y);
                y += dListen.sizeDelta.y + Gap;
            }
            dCaps.anchoredPosition = new Vector2(Pad, -y);
            y += 40f + ButtonH + Gap;

            BindSlot cs = r.Slots.FirstOrDefault(s => BindModel.Clashes(r, s).Count > 0);
            dConflictBox.gameObject.SetActive(cs != null);
            if (cs != null)
            {
                BindRow other = BindModel.Clashes(r, cs)[0];
                bool gameVsNowt = ((r.IsOurs && !other.IsNowt) || (other.IsOurs && !r.IsNowt)) && BindFixer.Frees(cs.Key);
                BindRow gameRow = r.IsNowt ? other : r;
                float by = Lines(dConflict, $"{cs.Text} also does {other.Label} ({other.Group}). " +
                    (gameVsNowt ? $"While flying NOWT takes the key and the game's {gameRow.Label} is off." : "Pressing it does both."), Pad, 70f, DetailIn - 2f * Pad) + Gap;
                dUnbind.label.text = "Unbind " + other.Label;
                dUnbind.rt.anchoredPosition = new Vector2(dUnbind.rt.anchoredPosition.x, -by);
                dKeep.rt.anchoredPosition = new Vector2(dKeep.rt.anchoredPosition.x, -by);
                float bh = by + ButtonH + Pad;
                MenuKit.Move(dConflictBox, Pad, y, DetailIn, bh);
                y += bh + Gap;
            }
            dClear.rt.anchoredPosition = new Vector2(dClear.rt.anchoredPosition.x, -y);
            dDefault.rt.anchoredPosition = new Vector2(dDefault.rt.anchoredPosition.x, -y);
            detail.sizeDelta = new Vector2(DetailW, y + ButtonH + Pad);
        }

        private static string CtxNote(string ctx)
        {
            switch (ctx)
            {
                case "free": return "Only while the free camera is on, so it can share keys with flying.";
                case "chat": return "Only while the chat box is open.";
                case "edit": return "Only in the mission editor.";
                default: return "Works in flight.";
            }
        }

        // ----- paint -----

        private static void PaintBindings()
        {
            bool searching = query.Trim().Length > 0;
            for (int i = 0; i < bindGroupRows.Count; i++) bindGroupRows[i].Paint(!searching && i == bindGroup);
            foreach (BindRowUi u in bindRows)
            {
                if (u.row == null) continue;
                bool sel = u.row == selected;
                u.bg.SetPicked(sel);
                u.bg.SetFill(u.hit.hover ? S.Hover : Color.clear);
                for (int i = 0; i < 2; i++) PaintSlot(u.row, u.slots[i], i);
            }

            foreach (HangarScreen.SBtn b in new[] { dUnbind, dKeep, dClear, dDefault }) H.Paint(b, true);
            BindRow r = selected;
            if (r == null) return;
            bool listenHere = KeyCapture.Active && listeningBind.row == r;
            if (listenHere != dListen.gameObject.activeSelf) layoutDirty = true;
            for (int i = 0; i < 2; i++)
            {
                BindSlot b = i < r.Slots.Count ? r.Slots[i] : null;
                Ui.SetText(dCapText[i], r.IsNowt && i > 0 ? "—" : b != null ? b.Text : "Not set");
                dCapText[i].color = b != null && BindModel.Clashes(r, b).Count > 0 ? S.Red : b != null ? S.White : S.Faint;
            }
        }

        private static void PaintSlot(BindRow row, SlotUi s, int i)
        {
            BindSlot b = i < row.Slots.Count ? row.Slots[i] : null;
            bool listening = KeyCapture.Active && listeningBind.row == row && listeningBind.slot == i;
            bool clash = b != null && BindModel.Clashes(row, b).Count > 0;
            bool never = row.IsNowt && i > 0; // NOWT's take one key
            if (s.rt.gameObject.activeSelf == never) s.rt.gameObject.SetActive(!never);
            string txt = listening ? "Press a key…" : b != null ? b.Text : "—";
            if (i == 1 && row.Slots.Count > 2 && !listening) txt += $"  +{row.Slots.Count - 2}";
            Ui.SetText(s.text, txt);
            s.text.color = listening ? S.White : clash ? S.Red : b != null ? S.White : S.Faint;
            PaintPlate(s.plate, listening, s.hit.hover);
        }
    }
}
