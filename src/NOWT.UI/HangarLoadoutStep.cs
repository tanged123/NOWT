using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using C = NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Hangar step 2, Loadout: the stations at the left (with CNO-EVIL's countermeasures and the livery under them),
    /// beside them the weapons of the open station, and at the right the weapon under the pointer with its figures
    /// (HangarWeaponPanel). Every type of weapon (guidance) is a button over the list, and the search looks through all types.
    /// The liveries are searched the same way, those with a star stand first.
    /// Each panel is as tall as what is in it, so the aircraft stands free between them.
    /// </summary>
    internal static partial class HangarScreen
    {
        /// <summary>The stations' panel and the cards in it, then the weapons' panel.</summary>
        private const float CardX = 16f, CardW = 428f, CardIn = 16f, HpW = CardW + 2f * CardX;
        private const float WListX = C.Edge + HpW + C.Gap, WListW = 660f, ListIn = WListW - 2f * C.Pad;
        private const float QtyW = 88f, ValueW = 124f, RowPad = 14f;
        private const float CardH = 78f, CardLeastH = 58f, CardGap = 6f, CardStripH = 32f;
        private const string AllTypes = "ALL";

        private static readonly List<Slot> slots = new List<Slot>();
        private static int selSlot = 1, listScroll;
        private static string selType, listKey = "";
        private static AircraftDefinition slotsFor;
        private static RectTransform hpRoot, listBox, listRows;
        private static TextMeshProUGUI listTitle, listSide, listNone;
        private static TMP_InputField weaponSearch;
        private static string weaponQuery = "";
        private static Hit listHit;
        private static float listViewH;
        private static Scrollbar listBar; // shown when the weapons don't fit
        private static readonly List<OptRow> optRows = new List<OptRow>();
        private static readonly List<TypeBtn> typeBtns = new List<TypeBtn>(); // ALL first
        private static string typesLaidOut = "";
        private static float typesH;
        private static readonly List<string> optNames = new List<string>();
        private static SBtn toCheckBtn;
        private static C.KeyStrip loadoutKeys;

        /// <summary>A station's card (slot 0 is the livery: no card, it's the last line of the panel).</summary>
        private class Slot
        {
            public RectTransform rt;
            public Image bg;
            public Neon neon;
            public TextMeshProUGUI label, value;
            public Hit hit;
            public WeaponSelector sel; // null = livery
            public bool usable;
            public string valueText = "";
            public SBtn split;            // SPLIT: shown while the selector stands for a linked left / right pair
            public SBtn cargo;            // LOAD / EDIT: shown when the fitted mount carries units (custom cargo)
            public TextMeshProUGUI units; // "3 UNITS" at the right of the name strip, for a cargo mount
        }

        private class OptRow
        {
            public RectTransform rt;
            public Image bg, bar;
            public GameObject optPart, headPart;
            public TextMeshProUGUI name, qty, price, head, count;
            public Hit hit;
            public LineMark star; // liveries only
            public Hit starHit;
            public int option;
        }

        private class TypeBtn
        {
            public SBtn btn;
            public Image dot;  // on the type of the fitted weapon
            public string key; // a group or AllTypes
        }

        /// <summary>One line of the list: an option of the game's dropdown, or (option -1) a group heading.</summary>
        private struct Entry { public int option; public string head; public int count; }
        private static readonly List<Entry> entries = new List<Entry>();

        /// <summary>The types on the open pylon: each group with how many weapons, in heading order.</summary>
        private static readonly List<(string group, int count)> types = new List<(string, int)>();
        private static int emptyOption = -1, weaponTotal;
        private static string fittedType;

        private static void BuildLoadoutStep(RectTransform p)
        {
            hpRoot = C.Panel(p, "Stations", C.Edge, C.PanelY, HpW, 200f);
            BuildCountermeasures(hpRoot);

            listBox = C.Panel(p, "Weapons", WListX, C.PanelY, WListW, 200f);
            listHit = MenuKit.Hit(listBox.GetComponent<Image>(), null);
            listTitle = S.Label(listBox, "Title", Fc.Wide, C.Label, S.Gold, C.Pad, 14, ListIn, C.HeadingH, 0.05f);
            ShrinkToFit(listTitle, 13f); // some mods give a station a long name
            listSide = S.Label(listBox, "Side", Fc.Text, 28, S.Dim, C.Pad, 14, ListIn, C.HeadingH, 0f, TextAlignmentOptions.MidlineRight);
            weaponSearch = SearchField(listBox, "Search", C.Pad, SearchY, ListIn, C.ButtonH, SearchWeapons, 28, clear: true);
            weaponSearch.onValueChanged.AddListener(s => { weaponQuery = (s ?? "").Trim(); listScroll = 0; });
            listRows = MenuKit.TL(listBox, "Rows", C.Pad, 60, ListIn, 100);
            listRows.gameObject.AddComponent<RectMask2D>();
            listBar = MakeScrollbar(listBox, "RowsBar", WListW - 13f, 60, 100);
            listBar.onValueChanged.AddListener(v => listScroll = Mathf.RoundToInt((1f - v) * MaxListScroll()));
            listNone = S.Label(listBox, "NoMatch", Fc.Text, C.Reading, S.Dim, C.Pad, 0, ListIn, C.RowH, 0f, TextAlignmentOptions.Center);

            BuildCargo(p);
            BuildWeaponPanel(p);
            BuildWeaponDrag(p);

            loadoutKeys = new C.KeyStrip(p, "‹ AIRCRAFT", () => GoTo(0), 340f, ("DRAG", "COPY WEAPON"), ("RIGHT CLICK", "EMPTY"), ("H", "HIDE PANELS"));
            toCheckBtn = CornerBtn(p, "ToCheck", "NEXT: FUEL & CHECK", NextH, () => GoTo(2));
        }

        private const string SearchWeapons = "Search every weapon for this station", SearchLiveries = "Search liveries";
        private const float SearchY = 14f + C.HeadingH + 4f, TypesY = SearchY + C.ButtonH + C.Gap;

        /// <summary>A one-line Sortie text field in a lit tube, with a magnifier and/or a clear ✕ (weapon search, loadout names).</summary>
        internal static TMP_InputField SearchField(Transform p, string name, float x, float y, float w, float h, string placeholder, float size,
            bool magnifier = true, bool clear = false)
        {
            Image field = MenuKit.Box(p, name, x, y, w, h, Color.clear);
            field.raycastTarget = true;
            Neon.Add(field.transform, behind: true).SetFill(S.Inset);
            float left = magnifier ? 48f : 20f, right = clear ? 48f : 16f;
            if (magnifier) LineMark.Lens(field.transform, 26f, h / 2f, 26f, S.Dim);
            RectTransform area = Ui.Rect("Text Area", field.transform);
            Ui.Fill(area, left, 2, right, 2);
            area.gameObject.AddComponent<RectMask2D>();
            var ph = S.Label(area, "Placeholder", Fc.Text, size, S.Dim, 0, 0, 10, 10);
            Ui.Fill(ph.rectTransform);
            ph.text = placeholder;
            var txt = S.Label(area, "Text", Fc.Text, size, S.White, 0, 0, 10, 10);
            Ui.Fill(txt.rectTransform);
            var f = field.gameObject.AddComponent<TMP_InputField>();
            f.textViewport = area;
            f.textComponent = txt;
            f.placeholder = ph;
            f.fontAsset = txt.font;
            f.pointSize = size;
            f.caretColor = S.Gold;
            f.selectionColor = MenuKit.A(S.Gold, 0.35f);
            f.lineType = TMP_InputField.LineType.SingleLine;
            if (clear)
            {
                // shown while there's text
                Image hit = MenuKit.Box(field.transform, "Clear", w - 44, (h - 36f) / 2f, 36, 36, Color.clear);
                LineMark.Cross(hit.transform, 18f, 18f, 16f, S.Dim);
                MenuKit.Hit(hit, () => f.text = "");
                f.onValueChanged.AddListener(s => hit.gameObject.SetActive(!string.IsNullOrEmpty(s)));
                hit.gameObject.SetActive(false);
            }
            return f;
        }

        private static List<WeaponSelector> ActiveSelectors(LoadoutSelector loadout)
        {
            var sels = F<List<WeaponSelector>>(loadout, "weaponSelectors");
            var active = new List<WeaponSelector>();
            if (sels != null)
                foreach (WeaponSelector s in sels)
                    if (s != null && s.gameObject.activeSelf && HasWeapons(s)) active.Add(s);
            return active;
        }

        /// <summary>
        /// Some mods leave stations without a single weapon on an aircraft, such as those of its transport version: no card
        /// for them. One whose weapons aren't available at this base still has its card.
        /// </summary>
        private static bool HasWeapons(WeaponSelector s)
        {
            HardpointSet set = F<HardpointSet>(s, "hardpointSet");
            return set?.weaponOptions == null || set.weaponOptions.Exists(m => m != null) || s.GetValue() != null;
        }

        private static void DrawLoadout(LoadoutSelector loadout, AircraftDefinition selected)
        {
            List<WeaponSelector> active = ActiveSelectors(loadout);
            int n = active.Count + 1; // + livery
            if (slotsFor != selected) { slotsFor = selected; selSlot = n > 1 ? 1 : 0; selType = null; weaponSearch.text = ""; }
            if (selSlot >= n) { selSlot = n > 1 ? 1 : 0; selType = null; }

            // read every slot: the livery (slot 0) and the pylons
            for (int i = 0; i < n; i++)
            {
                if (i >= slots.Count) slots.Add(MakeSlot(i));
                Slot s = slots[i];
                TMP_Dropdown dd;
                if (i == 0)
                {
                    s.sel = null;
                    dd = F<TMP_Dropdown>(loadout, "liveryDropdown");
                    Ui.SetText(s.label, "LIVERY");
                    s.usable = dd != null && dd.options.Count > 1;
                }
                else
                {
                    s.sel = active[i - 1];
                    dd = F<TMP_Dropdown>(s.sel, "dropdown");
                    s.usable = dd != null && dd.interactable;
                    string label = Txt(s.sel, "hardpointName").ToUpperInvariant();
                    if (string.IsNullOrWhiteSpace(label) && IsLinkedPair(s.sel)) label = PairName(s.sel);
                    Ui.SetText(s.label, label);
                }
                string value = dd != null && dd.options.Count > 0 ? dd.options[Mathf.Clamp(dd.value, 0, dd.options.Count - 1)].text : "-";
                s.valueText = i == 0 ? value : Pretty(value);
            }

            // countermeasures and livery under the cards, which share what those leave
            float cmH = DrawCountermeasures(loadout, slots[0]);
            int cards = n - 1;
            float ch = cards > 0 ? Mathf.Clamp((PanelMostH - CardX - C.Gap - cmH) / cards - CardGap, CardLeastH, CardH) : CardH;
            for (int i = 1; i < n; i++)
            {
                Slot s = slots[i];
                if (!s.rt.gameObject.activeSelf) s.rt.gameObject.SetActive(true);
                MenuKit.Move(s.rt, CardX, CardX + (i - 1) * (ch + CardGap), CardW, ch);
                bool on = i == selSlot;
                Ui.SetText(s.value, s.valueText);
                s.label.color = Refuses(i) ? S.Faint : on ? S.Gold : S.Dim;
                s.value.color = !s.usable || Refuses(i) || s.valueText == "Empty" || s.valueText == "-" ? S.Faint : S.White;
                s.neon.SetGold(Dragging ? WouldTake(i) : on);
                s.neon.SetFill(s.hit.hover && !on && s.usable && !Refuses(i) ? S.Hover : S.BoxBg);
                float stripRight = DrawSlotSplit(s);
                float bodyRight = DrawSlotCargo(s, ch, ref stripRight);
                MenuKit.Move(s.label.rectTransform, CardIn, 2, stripRight - CardIn, CardStripH);
                MenuKit.Move(s.value.rectTransform, CardIn, CardStripH - 4f, bodyRight - CardIn, ch - CardStripH);
            }
            for (int i = n; i < slots.Count; i++)
                if (slots[i].rt.gameObject.activeSelf) slots[i].rt.gameObject.SetActive(false);
            if (slots[0].rt.gameObject.activeSelf) slots[0].rt.gameObject.SetActive(false);
            float cmY = CardX + (cards > 0 ? cards * (ch + CardGap) + C.Gap - CardGap : 0f);
            cmBox.anchoredPosition = new Vector2(CardX, -cmY);
            hpRoot.sizeDelta = new Vector2(HpW, cmY + cmH + 4f);

            TMP_Dropdown open = SlotDropdown(selSlot);
            ScanTypes(open);
            if (selType == null) selType = fittedType ?? (types.Count > 0 ? types[0].group : AllTypes);
            if (selType != AllTypes && types.FindIndex(t => t.group == selType) < 0) selType = types.Count > 0 ? types[0].group : AllTypes;
            DrawTypes();
            DrawList();
            DrawCargo(); // over the weapons while it is open
            DrawWeaponPanel();
            DrawWeaponDrag();

            string code = selected != null ? selected.code : "";
            Ui.SetText(loadoutKeys.info, $"{code} · {Txt(menu, "loadoutWeight")}".ToUpperInvariant());
            loadoutKeys.Paint();
            Paint(toCheckBtn, true);
        }

        private static Slot MakeSlot(int i)
        {
            var s = new Slot();
            s.bg = MenuKit.Box(hpRoot, "Slot" + i, CardX, 0, CardW, CardH, Color.clear);
            s.rt = s.bg.rectTransform;
            int idx = i;
            s.hit = MenuKit.Hit(s.bg, () => SelectSlot(idx));
            WireWeaponDrag(s, idx);
            s.neon = Neon.Add(s.rt, behind: true);
            // the station's name, under it the fitted weapon
            s.label = Cut(s.rt, "Label", Fc.Text, 24, S.Dim, CardIn, 2, CardW - 2f * CardIn, CardStripH);
            ShrinkToFit(s.label, 18f);
            s.value = Cut(s.rt, "Value", Fc.Text, C.Reading, S.White, CardIn, CardStripH, CardW - 2f * CardIn, CardH - CardStripH);
            ShrinkToFit(s.value, 19f); // long mount names, and less room beside LOAD / EDIT
            MakeSlotCargo(s);
            MakeSlotSplit(s);
            return s;
        }

        private static void SelectSlot(int idx)
        {
            if (idx >= slots.Count || !slots[idx].usable) return;
            CloseCargo();
            if (selSlot != idx) { selSlot = idx; selType = null; weaponSearch.text = ""; }
        }

        private static TMP_Dropdown SlotDropdown(int i)
        {
            if (i == 0) return F<TMP_Dropdown>(F<LoadoutSelector>(menu, "loadoutSelector"), "liveryDropdown");
            Slot s = i < slots.Count ? slots[i] : null;
            return s?.sel != null ? F<TMP_Dropdown>(s.sel, "dropdown") : null;
        }

        // ---------- the types ----------

        /// <summary>Reads the open pylon's options into types (with counts), the Empty option and the fitted type.</summary>
        private static void ScanTypes(TMP_Dropdown dd)
        {
            types.Clear();
            emptyOption = -1;
            weaponTotal = 0;
            fittedType = null;
            if (dd == null || selSlot == 0) return;
            for (int i = 0; i < dd.options.Count; i++)
            {
                string g = GroupOf(MountAt(selSlot, i));
                if (g == null)
                {
                    if (dd.options[i].text == "Empty") emptyOption = i;
                    continue;
                }
                weaponTotal++;
                if (i == dd.value) fittedType = g;
                int k = types.FindIndex(t => t.group == g);
                if (k < 0) types.Add((g, 1)); else types[k] = (g, types[k].count + 1);
            }
            types.Sort((a, b) =>
            {
                int c = GroupRank(a.group).CompareTo(GroupRank(b.group));
                return c != 0 ? c : string.CompareOrdinal(a.group, b.group);
            });
        }

        private static TypeBtn MakeType()
        {
            var t = new TypeBtn();
            t.btn = MakeBtn(listBox, "Type", C.Pad, TypesY, C.ChipH, "", false, () => { selType = t.key; weaponSearch.text = ""; listScroll = 0; }, 10f, TypeSize, 0.04f);
            t.dot = MenuKit.Box(t.btn.rt, "Fitted", 6, 6, 8, 8, S.Gold);
            t.dot.sprite = Ui.Disc;
            return t;
        }

        private const float TypeSize = 18f, TypeLeast = 14f, TypePad = 26f;

        /// <summary>The types as buttons over the list, ALL first, each with its number of weapons, in as many lines as they need.</summary>
        private static void DrawTypes()
        {
            bool livery = selSlot == 0;
            if (!livery) LayOutTypes();
            bool searching = weaponQuery.Length > 0; // that looks through every type
            for (int i = 0; i < typeBtns.Count; i++)
            {
                TypeBtn t = typeBtns[i];
                bool shown = !livery && i <= types.Count;
                if (t.btn.rt.gameObject.activeSelf != shown) t.btn.rt.gameObject.SetActive(shown);
                if (!shown) continue;
                C.PaintFilter(t.btn, !searching && t.key == selType);
                t.dot.enabled = t.key == fittedType;
            }
        }

        private static void LayOutTypes()
        {
            string key = AllTypes + weaponTotal;
            foreach ((string group, int count) in types) key += "/" + group + count;
            if (key == typesLaidOut) return;
            typesLaidOut = key;
            var row = new List<SBtn>();
            for (int i = 0; i <= types.Count; i++)
            {
                if (i >= typeBtns.Count) typeBtns.Add(MakeType());
                TypeBtn t = typeBtns[i];
                t.key = i == 0 ? AllTypes : types[i - 1].group;
                t.btn.label.fontSize = TypeSize;
                t.btn.label.text = $"{t.key} <color=#8C9096>{(i == 0 ? weaponTotal : types[i - 1].count)}</color>";
                row.Add(t.btn);
            }
            float y = TypesY;
            int from = 0;
            foreach (int n in PanelFit.Lines(row.ConvertAll(b => S.Width(b.label) + TypePad), C.TileGap, ListIn))
            {
                List<SBtn> line = row.GetRange(from, n);
                foreach (SBtn b in line) b.rt.anchoredPosition = new Vector2(C.Pad, -y);
                SpreadFilters(line, C.Pad, ListIn, TypeSize, TypeLeast);
                from += n;
                y += C.ChipH + C.TileGap;
            }
            typesH = y - TypesY;
        }

        // ---------- the weapon list ----------

        private static readonly Regex Multi = new Regex(@"^(.*?)\s*[x×]\s*(\d+)$", RegexOptions.IgnoreCase);
        private static readonly Regex Rounds = new Regex(@"^(.*?)\s*\((\d+)\s*rounds?\)$", RegexOptions.IgnoreCase);

        /// <summary>"AGM-48 x2" → ("AGM-48", "2"); "12.7mm Machine Gun (500 rounds)" → (…, "500"); single → "1".</summary>
        internal static void Split(string text, bool weapons, out string name, out string qty)
        {
            name = text;
            qty = "";
            if (!weapons || text == "Empty" || text == "-") return;
            Match m = Rounds.Match(text);
            if (!m.Success) m = Multi.Match(text);
            if (m.Success) { name = m.Groups[1].Value; qty = m.Groups[2].Value; }
            else qty = "1";
        }

        /// <summary>The open station's weapons, or the liveries: a virtual list, only the rows in view exist.</summary>
        private static void DrawList()
        {
            bool livery = selSlot == 0, searching = !livery && weaponQuery.Length > 0, all = !livery && (searching || selType == AllTypes);
            Ui.SetText((TextMeshProUGUI)weaponSearch.placeholder, livery ? SearchLiveries : SearchWeapons);
            Ui.SetText(listNone, livery ? "No liveries match" : "No weapons match");
            float top = livery ? TypesY : TypesY + typesH + 4f;

            TMP_Dropdown dd = SlotDropdown(selSlot);
            bool none = dd == null || selSlot >= slots.Count;
            int shown = 0;
            optNames.Clear();
            if (none) entries.Clear();
            else
            {
                foreach (TMP_Dropdown.OptionData o in dd.options) optNames.Add(o.text);
                shown = BuildEntries(dd, all);
            }

            float rowsH = 0f;
            for (int e = 0; e < entries.Count; e++) rowsH += EntryH(e);
            bool nothing = entries.Count == 0;
            listViewH = PanelFit.Height(rowsH, Mathf.Min(C.PanelMost, PanelMostH) - top - C.Pad);
            listBox.sizeDelta = new Vector2(WListW, top + (nothing ? C.RowH : listViewH) + C.Pad);
            MenuKit.Move(listRows, C.Pad, top, ListIn, listViewH);
            listNone.gameObject.SetActive(nothing);
            listNone.rectTransform.anchoredPosition = new Vector2(C.Pad, -top);
            bool scrolls = MaxListScroll() > 0;
            if (listBar.gameObject.activeSelf != scrolls) listBar.gameObject.SetActive(scrolls);

            Ui.SetText(listTitle, none ? "" : livery ? "LIVERY" : slots[selSlot].label.text);
            Ui.SetText(listSide, none ? "" : $"{shown} of {(livery ? optNames.Count : weaponTotal)}");
            listTitle.rectTransform.sizeDelta = new Vector2(ListIn - S.Width(listSide) - C.Pad, C.HeadingH);
            if (none)
            {
                foreach (OptRow r0 in optRows) if (r0.rt.gameObject.activeSelf) r0.rt.gameObject.SetActive(false);
                return;
            }

            // a new station or type opens with its fitted weapon in view
            string key = selSlot + "/" + selType;
            if (key != listKey)
            {
                listKey = key;
                int cur = entries.FindIndex(e => e.option == dd.value);
                listScroll = Mathf.Clamp(cur - 6, 0, MaxListScroll());
            }
            if (listHit.hover && Input.mouseScrollDelta.y != 0f)
                listScroll -= (int)Mathf.Sign(Input.mouseScrollDelta.y) * 2;
            listScroll = Mathf.Clamp(listScroll, 0, MaxListScroll());
            if (scrolls)
            {
                MenuKit.Move((RectTransform)listBar.transform, WListW - 13f, top, 6f, listViewH);
                listBar.size = listViewH / rowsH;
                listBar.SetValueWithoutNotify(1f - (float)listScroll / MaxListScroll());
            }

            IList mounts = !livery && slots[selSlot].sel != null ? F<IList>(slots[selSlot].sel, "dropdownOptions") : null;
            int hardpoints = Hardpoints(selSlot);
            float nameW = ListIn - 2f * RowPad - (livery ? StarW : ValueW + QtyW + 2f * C.TileGap);
            int r = 0;
            float y = 0f;
            for (int e = listScroll; e < entries.Count && y < listViewH; e++, r++)
            {
                if (r >= optRows.Count) optRows.Add(MakeOptRow(r));
                OptRow row = optRows[r];
                if (!row.rt.gameObject.activeSelf) row.rt.gameObject.SetActive(true);
                Entry en = entries[e];
                bool isHead = en.option < 0;
                float rowH = isHead ? C.HeadingH : C.RowH;
                MenuKit.Move(row.rt, 0, y, ListIn, rowH);
                y += rowH;
                row.option = en.option;
                if (row.headPart.activeSelf != isHead) row.headPart.SetActive(isHead);
                if (row.optPart.activeSelf == isHead) row.optPart.SetActive(!isHead);
                if (isHead)
                {
                    Ui.SetText(row.head, en.head);
                    Ui.SetText(row.count, en.count.ToString());
                    row.bg.color = Color.clear;
                    continue;
                }
                int o = en.option;
                bool fitted = o == dd.value, empty = !livery && optNames[o] == "Empty";
                Split(optNames[o], !livery, out string name, out string qty);
                Ui.SetText(row.name, name);
                row.name.rectTransform.sizeDelta = new Vector2(nameW, C.RowH);
                Ui.SetText(row.qty, qty.Length > 0 ? "×" + qty : "");
                Ui.SetText(row.price, livery ? "" : Price(mounts, o, hardpoints));
                row.name.color = fitted ? S.Gold : empty ? S.Dim : S.White;
                row.qty.color = fitted ? S.Gold : S.Dim;
                row.price.color = fitted ? S.Gold : S.Body;
                row.bg.color = fitted ? MenuKit.A(S.Gold, 0.14f) : row.hit.hover ? MenuKit.A(S.White, 0.07f) : Color.clear;
                row.bar.enabled = fitted;
                if (row.starHit.gameObject.activeSelf != livery) row.starHit.gameObject.SetActive(livery);
                if (!livery) continue;
                row.star.Filled = StarredLiveries.Names.Has(slotsFor.name, optNames[o]);
                row.star.color = row.star.Filled ? S.Gold : row.starHit.hover ? S.White : S.Faint;
            }
            for (; r < optRows.Count; r++)
                if (optRows[r].rt.gameObject.activeSelf) optRows[r].rt.gameObject.SetActive(false);
        }

        private static int Hardpoints(int slot)
        {
            if (slot < 1 || slot >= slots.Count || slots[slot].sel == null) return 1;
            var set = F<HardpointSet>(slots[slot].sel, "hardpointSet");
            return set != null && set.hardpoints != null ? Mathf.Max(set.hardpoints.Count, 1) : 1;
        }

        private const float StarW = 56f;

        private static OptRow MakeOptRow(int r)
        {
            var row = new OptRow();
            row.bg = MenuKit.Box(listRows, "Opt" + r, 0, 0, ListIn, C.RowH, Color.clear);
            row.rt = row.bg.rectTransform;
            row.hit = MenuKit.Hit(row.bg, () => { if (row.option >= 0) PickOption(row.option); }); // headings do nothing
            RectTransform op = MenuKit.TL(row.rt, "Option", 0, 0, ListIn, C.RowH);
            row.optPart = op.gameObject;
            row.bar = MenuKit.Box(op, "Bar", 0, 0, 6, C.RowH, S.Gold);
            MenuKit.Box(op, "Line", 0, C.RowH - 2f, ListIn, 2f, S.Line);
            const float valueX = ListIn - RowPad - ValueW;
            row.name = Cut(op, "Name", Fc.Text, C.Reading, S.White, RowPad, 0, 200, C.RowH);
            ShrinkToFit(row.name, 20f);
            row.qty = Cut(op, "Qty", Fc.Text, C.Reading, S.Dim, valueX - C.TileGap - QtyW, 0, QtyW, C.RowH, TextAlignmentOptions.MidlineRight);
            row.price = Cut(op, "Price", Fc.Text, C.Reading, S.Body, valueX, 0, ValueW, C.RowH, TextAlignmentOptions.MidlineRight);
            Image star = MenuKit.Box(op, "StarButton", ListIn - StarW, 0, StarW, C.RowH - 2f, Color.clear);
            row.star = LineMark.Star(star.transform, StarW / 2f, C.RowH / 2f, 28f, S.Faint);
            row.starHit = MenuKit.Hit(star, () => StarredLiveries.Toggle(slotsFor.name, optNames[row.option]));
            star.gameObject.SetActive(false);
            RectTransform hp = MenuKit.TL(row.rt, "Heading", 0, 0, ListIn, C.HeadingH);
            row.headPart = hp.gameObject;
            row.head = S.Label(hp, "Group", Fc.Wide, C.Caption, S.Blue, 2, 0, 400, C.HeadingH, 0.05f);
            row.count = S.Label(hp, "Count", Fc.Text, 26, S.Dim, ListIn - RowPad - 100, 0, 100, C.HeadingH, 0f, TextAlignmentOptions.MidlineRight);
            row.headPart.SetActive(false);
            return row;
        }

        private static void PickOption(int option)
        {
            TMP_Dropdown dd = SlotDropdown(selSlot);
            if (dd == null || option < 0 || option >= dd.options.Count || !slots[selSlot].usable) return;
            if (dd.value != option) dd.value = option; // fires the game's own change handler
            if (selSlot == 0) F<LoadoutSelector>(menu, "loadoutSelector")?.SelectLivery();
        }

        // ---------- grouping by guidance ----------

        // Types in this order; a label a mod invents goes after these (A-Z), then OTHER last.
        private static readonly string[] GroupOrder = { "IR", "ARH", "SARH", "ARAD", "LASER", "OPTICAL", "INS", "GUN", "ENERGY", NavalStores.Torpedo, NavalStores.DepthCharge, NavalStores.Sonobuoy, "POD", "CARGO" };
        private static readonly Dictionary<WeaponMount, string> groupCache = new Dictionary<WeaponMount, string>();

        /// <summary>
        /// The type a mount goes under: the guidance label the game itself shows on the weapon card
        /// (AircraftSelectionMenu: the seeker's GetSeekerType(), or Gun / Laser without a missile prefab), so modded
        /// weapons sort by what their seeker reports. Jammers, radar and countermeasure pods, drop tanks and other
        /// non-firing stores go under POD; the energy weapons under ENERGY (the game calls them "Laser" too); weapons
        /// against submarines under their own types.
        /// </summary>
        internal static string GroupOf(WeaponMount m)
        {
            if (m == null) return null;
            if (groupCache.TryGetValue(m, out string g)) return g;
            g = "OTHER";
            try
            {
                WeaponInfo info = m.info;
                string naval = NavalStores.TypeOf(m);
                if (naval != null) g = naval;
                else if (m.Cargo || m.Troops || (info != null && (info.cargo || info.troops))) g = "CARGO";
                else if (m.radar || m.countermeasure || (info != null && info.jammer)) g = "POD";
                else if (info == null) g = "OTHER";
                else if (info.weaponPrefab == null) g = info.energy ? "ENERGY" : info.gun ? "GUN" : "POD";
                else
                {
                    var seeker = info.weaponPrefab.GetComponent<MissileSeeker>();
                    string s = seeker != null ? seeker.GetSeekerType() : null;
                    if (!string.IsNullOrWhiteSpace(s))
                    {
                        s = s.Trim().ToUpperInvariant();
                        g = s.StartsWith("INS") ? "INS" : s; // "INS / Opt." (cruise missiles) with the INS ones
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: weapon group for {m.name}: {e.Message}"); }
            groupCache[m] = g;
            return g;
        }

        private static int GroupRank(string g)
        {
            int i = Array.IndexOf(GroupOrder, g);
            if (i >= 0) return i;
            return g == "OTHER" ? 1000 : 500; // unknown labels between the known ones and OTHER
        }

        private static WeaponMount MountAt(int slot, int option)
        {
            if (slot < 1 || slot >= slots.Count || slots[slot].sel == null) return null;
            var list = F<IList>(slots[slot].sel, "dropdownOptions");
            if (list == null || option < 0 || option >= list.Count) return null;
            object tuple = list[option];
            return tuple?.GetType().GetField("Item2")?.GetValue(tuple) as WeaponMount;
        }

        /// <summary>
        /// The list as shown. Livery: those the search finds, in the game's order with the starred ones first. A type: Empty, then its weapons in the game's A-Z order. ALL or a
        /// search: the weapons under their types' headings, only those the search finds. Returns how many weapons or liveries are listed.
        /// </summary>
        private static int BuildEntries(TMP_Dropdown dd, bool all)
        {
            entries.Clear();
            int n = dd.options.Count;
            if (selSlot == 0)
            {
                foreach (int i in StarredLiveries.Names.Order(slotsFor.name, optNames, weaponQuery)) entries.Add(new Entry { option = i });
                return entries.Count;
            }
            if (emptyOption >= 0 && (!all || weaponQuery.Length == 0)) entries.Add(new Entry { option = emptyOption });
            var picked = new List<(int rank, string group, int option)>();
            for (int i = 0; i < n; i++)
            {
                string g = GroupOf(MountAt(selSlot, i));
                if (g == null) continue; // Empty stands over them
                if (!all && g != selType) continue;
                if (all && weaponQuery.Length > 0 && optNames[i].IndexOf(weaponQuery, StringComparison.OrdinalIgnoreCase) < 0) continue;
                picked.Add((GroupRank(g), g, i));
            }
            if (!all)
            {
                foreach (var p in picked) entries.Add(new Entry { option = p.option });
                return picked.Count;
            }
            picked.Sort((a, b) =>
            {
                int c = a.rank.CompareTo(b.rank);
                if (c == 0) c = string.CompareOrdinal(a.group, b.group);
                return c != 0 ? c : a.option.CompareTo(b.option);
            });
            for (int k = 0; k < picked.Count; k++)
            {
                if (k == 0 || picked[k].group != picked[k - 1].group)
                {
                    int count = 0;
                    for (int j = k; j < picked.Count && picked[j].group == picked[k].group; j++) count++;
                    entries.Add(new Entry { option = -1, head = picked[k].group, count = count });
                }
                entries.Add(new Entry { option = picked[k].option });
            }
            return picked.Count;
        }

        private static float EntryH(int e) => entries[e].option < 0 ? C.HeadingH : C.RowH;

        /// <summary>Furthest scroll (first entry shown) that still fills the list to the bottom.</summary>
        private static int MaxListScroll()
        {
            float fromEnd = 0f;
            int s = entries.Count;
            while (s > 0 && fromEnd + EntryH(s - 1) <= listViewH + 0.01f) { fromEnd += EntryH(s - 1); s--; }
            return Mathf.Min(s, Mathf.Max(0, entries.Count - 1));
        }

        /// <summary>
        /// What an option adds to the loadout, as the game charges it (WeaponChecker): the mount and its full
        /// ammo, on every hardpoint of the set. "" for Empty or when the game's option list can't be read.
        /// </summary>
        private static string Price(IList mounts, int option, int hardpoints)
        {
            if (mounts == null || option < 0 || option >= mounts.Count) return "";
            object tuple = mounts[option];
            var mount = tuple?.GetType().GetField("Item2")?.GetValue(tuple) as WeaponMount;
            if (mount == null) return "";
            return Price(mount, hardpoints);
        }

        /// <summary>What a weapon costs on that many hardpoints, with its rounds.</summary>
        internal static string Price(WeaponMount mount, int hardpoints) =>
            UnitConverter.ValueReading((mount.emptyCost + (mount.info != null ? mount.info.costPerRound * mount.ammo : 0f)) * hardpoints);

        private const float FilterGap = 8f, FilterPad = 12f;

        /// <summary>
        /// Lays buttons side by side over a width, each as wide as its text and an equal margin. When that gets tight the
        /// text gets smaller.
        /// </summary>
        internal static void SpreadFilters(List<SBtn> row, float x, float width, float most, float least)
        {
            if (row.Count == 0) return;
            float room = width - FilterGap * (row.Count - 1), size = most;
            float Measure()
            {
                float sum = 0f;
                foreach (SBtn b in row) { b.label.fontSize = size; sum += S.Width(b.label); }
                return sum;
            }
            float text = Measure();
            while (size > least && text + row.Count * FilterPad > room) { size -= 1f; text = Measure(); }

            float pad = (room - text) / row.Count;
            foreach (SBtn b in row)
            {
                float w = S.Width(b.label) + pad;
                b.rt.anchoredPosition = new Vector2(x, b.rt.anchoredPosition.y);
                b.rt.sizeDelta = new Vector2(w, b.rt.sizeDelta.y);
                b.label.rectTransform.sizeDelta = b.rt.sizeDelta;
                x += w + FilterGap;
            }
        }
    }
}
