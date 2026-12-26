using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Hangar step 2, Loadout, as a stacked menu (hangar canvas, boards 2 and 2b): pick a pylon card on the left,
    /// then a weapon type (guidance) in the TYPE menu, then the weapon. ALL lists every weapon for the pylon,
    /// grouped, with a search field. The display shows the hovered weapon with its figures along the bottom, else
    /// the aircraft as loaded. Under the pylon cards: CNO-EVIL's countermeasures and the livery.
    /// Every box is a lit neon tube; the cards and the two menus have their bottom-right corner cut.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float HpW = 420f, S2RightX = Pad + HpW + Gap, InGap = 24f;
        private const float TypeW = 260f, TypeRowH = 60f, WListX = S2RightX + TypeW + InGap, WListW = 540f;
        private const float QtyW = 68f, ValueW = 124f, ColGap = 16f, HeadRowH = 40f;
        private const float DispW = 720f; // the weapon display, top right of the screen
        /// <summary>0 at 16:9, 1 on a 21:9 screen or wider.</summary>
        private static float WideShare => Mathf.Clamp01(ExtraW / 1000f);
        // lower at 16:9: the description goes under it, and the aircraft under that
        private static float DispH => Mathf.Lerp(540f, 800f, WideShare);
        private static float DispX => W - Pad - DispW;
        private const float OptH = 52f, GroupH = 40f, StripH = 148f;
        private const float CardH = 92f, CardGap = 8f, CardStripH = 34f, CardCutX = 52f;
        private const float MenuCutX = 40f, MenuCutY = 56f, MenuPadB = 48f, NoteH = 60f;
        private const string AllTypes = "ALL";
        private static readonly Color CardStrip = new Color32(0x1E, 0x21, 0x25, 255), CardStripSel = new Color32(0x24, 0x23, 0x1C, 255);

        private static readonly List<Slot> slots = new List<Slot>();
        private static int selSlot = 1, listScroll;
        private static string selType, listKey = "";
        private static AircraftDefinition slotsFor;
        private static RectTransform hpRoot, typeBox, listBox, listRows;
        private static NeonRule typeDivider;
        private static TextMeshProUGUI listTitle, listSide, loadoutLine, headName, headQty, headValue, listNote;
        private static RectTransform listHead;
        private static TMP_InputField weaponSearch;
        private static string weaponQuery = "";
        private static Hit listHit;
        private static float listViewH;
        private static Scrollbar listBar; // shown when the weapons don't fit the full column
        private static readonly List<OptRow> optRows = new List<OptRow>();
        private static readonly List<TypeRow> typeRows = new List<TypeRow>();
        private static TypeRow emptyRow, allRow;
        private static readonly List<string> optNames = new List<string>();
        private static SBtn toAircraftBtn, toCheckBtn;

        /// <summary>A pylon card (slot 0 is the livery: no card, it's the button under the countermeasures).</summary>
        private class Slot
        {
            public RectTransform rt;
            public Image bg, strip, stripLine;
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
            public Image bg;
            public GameObject optPart, headPart;
            public TextMeshProUGUI name, qty, price, head, count;
            public Hit hit;
            public int option;
        }

        private class TypeRow
        {
            public RectTransform rt;
            public Image bg, dot;
            public Neon neon;
            public TextMeshProUGUI name, count, chev;
            public Hit hit;
            public string key; // a group, AllTypes, or null for Empty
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
            hpRoot = MenuKit.TL(p, "Hardpoints", Pad, BodyY, HpW, BodyH);
            BuildCountermeasures(p);

            // TYPE menu: Empty, the types, ALL at the bottom; as tall as its rows
            typeBox = SBox(p, "Types", S2RightX, BodyY, TypeW, 400, MenuCutX, MenuCutY);
            Lbl(typeBox, "TYPE", 0, 16, TypeW, TextAlignmentOptions.Center);
            NeonRule.Add(typeBox, 20, 46, TypeW - 40);
            emptyRow = MakeTypeRow(null);
            allRow = MakeTypeRow(AllTypes);
            typeDivider = NeonRule.Add(typeBox, 20, 0, TypeW - 40);

            // weapon list
            listBox = SBox(p, "Weapons", WListX, BodyY, WListW, BodyH, MenuCutX, MenuCutY);
            listHit = MenuKit.Hit(listBox.GetComponent<Image>(), null);
            listTitle = S.Label(listBox, "Title", Fc.Wide, 16, S.Gold, 20, 16, WListW - 40, 24, 0.18f);
            listTitle.overflowMode = TextOverflowModes.Ellipsis;
            listSide = S.Label(listBox, "Side", Fc.Wide, 16, S.Dim, 20, 16, WListW - 40, 24, 0.18f, TextAlignmentOptions.MidlineRight);
            listSide.overflowMode = TextOverflowModes.Ellipsis;
            ShrinkToFit(listSide, 11f); // some mods give a station a long name
            weaponSearch = SearchField(listBox, "Search", 20, 52, WListW - 40, 56, "Search weapons", 26, clear: true);
            weaponSearch.onValueChanged.AddListener(s => { weaponQuery = (s ?? "").Trim(); listScroll = 0; });
            // column headings, each centred over its column: WEAPON · QTY · VALUE
            listHead = MenuKit.TL(listBox, "Head", 0, 52, WListW, HeadRowH);
            headName = Lbl(listHead, "WEAPON", 20, 4, 200, TextAlignmentOptions.Center);
            headQty = Lbl(listHead, "QTY", 0, 4, QtyW, TextAlignmentOptions.Center);
            headValue = Lbl(listHead, "VALUE", 0, 4, ValueW, TextAlignmentOptions.Center);
            NeonRule.Add(listHead, 20, HeadRowH - 4, WListW - 40);
            listRows = MenuKit.TL(listBox, "Rows", 0, 60, WListW, 100);
            listRows.gameObject.AddComponent<RectMask2D>();
            listBar = MakeScrollbar(listBox, "RowsBar", WListW - 12, 60, 100);
            listBar.onValueChanged.AddListener(v => listScroll = Mathf.RoundToInt((1f - v) * MaxListScroll()));
            listNote = S.Label(listBox, "Note", Fc.Text, 24, S.Dim, 20, 0, WListW - 40, NoteH, 0f, TextAlignmentOptions.BottomLeft);
            listNote.enableWordWrapping = true;
            listNote.lineSpacing = -10f;
            listNote.text = "Every weapon for this pylon, grouped by type. Typing filters by name.";

            BuildCargo(p);
            BuildDisplay(p, 1, DispX, BodyY, DispW, DispH);
            BuildStrip(displays[1]);
            BuildWeaponText(p);

            toAircraftBtn = MakeBtn(p, "ToAircraft", Pad, FootY, BtnH, "‹ AIRCRAFT", false, () => GoTo(0), shape: Shape.Back);
            loadoutLine = S.Label(p, "Summary", Fc.Wide, 20, S.Dim, 560, FootY, W - 1120, BtnH, 0.14f, TextAlignmentOptions.Center);
            toCheckBtn = MakeBtn(p, "ToCheck", 0, FootY, BtnH, "NEXT: FUEL & CHECK", true, () => GoTo(2), shape: Shape.Next);
            toCheckBtn.rt.anchoredPosition = new Vector2(W - Pad - toCheckBtn.rt.sizeDelta.x, -FootY);
        }

        /// <summary>A one-line Sortie text field in a lit tube, with a magnifier and/or a clear ✕ (weapon search, loadout names).</summary>
        internal static TMP_InputField SearchField(Transform p, string name, float x, float y, float w, float h, string placeholder, float size,
            bool magnifier = true, bool clear = false)
        {
            Image field = MenuKit.Box(p, name, x, y, w, h, Color.clear);
            field.raycastTarget = true;
            Neon.Add(field.transform, behind: true).SetFill(new Color32(0x0E, 0x10, 0x12, 255));
            float left = magnifier ? 48f : 20f, right = clear ? 48f : 16f;
            if (magnifier)
            {
                // ring from four bars plus a handle
                float my = (h - 18f) / 2f;
                RectTransform mag = MenuKit.TL(field.transform, "Magnifier", 16, my, 18, 18);
                MenuKit.Box(mag, "T", 4, 0, 8, 2, S.Dim);
                MenuKit.Box(mag, "B", 4, 12, 8, 2, S.Dim);
                MenuKit.Box(mag, "L", 0, 4, 2, 8, S.Dim);
                MenuKit.Box(mag, "R", 14, 4, 2, 8, S.Dim);
                Image handle = MenuKit.Box(mag, "Handle", 13, 13, 7, 2.4f, S.Dim);
                handle.rectTransform.pivot = new Vector2(0, 0.5f);
                handle.rectTransform.localEulerAngles = new Vector3(0, 0, -45f);
            }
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
            f.fontAsset = S.FontFor(Fc.Text);
            f.pointSize = size;
            f.caretColor = S.Gold;
            f.selectionColor = MenuKit.A(S.Gold, 0.35f);
            f.lineType = TMP_InputField.LineType.SingleLine;
            if (clear)
            {
                // ✕ from two bars, shown while there's text
                Image hit = MenuKit.Box(field.transform, "Clear", w - 44, (h - 36f) / 2f, 36, 36, Color.clear);
                for (int k = 0; k < 2; k++)
                {
                    Image bar = Ui.Image(hit.rectTransform, "Bar", S.Dim);
                    bar.raycastTarget = false;
                    Ui.Place(bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18f, 2.4f));
                    bar.rectTransform.localEulerAngles = new Vector3(0, 0, k == 0 ? 45f : -45f);
                }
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
            if (slotsFor != selected) { slotsFor = selected; selSlot = n > 1 ? 1 : 0; selType = null; }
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

            // countermeasures and livery under the cards; the cards share what's left (92 tall, smaller when many)
            float cmH = DrawCountermeasures(loadout, slots[0]);
            int cards = n - 1;
            float avail = BodyH - cmH - 16f;
            float ch = cards > 0 ? Mathf.Clamp((avail - CardGap * (cards - 1)) / cards, 60f, CardH) : CardH;
            for (int i = 1; i < n; i++)
            {
                Slot s = slots[i];
                if (!s.rt.gameObject.activeSelf) s.rt.gameObject.SetActive(true);
                MenuKit.Move(s.rt, 0, (i - 1) * (ch + CardGap), HpW, ch);
                s.neon.SetCuts(CardCutX, ch - CardStripH);
                bool on = i == selSlot;
                Ui.SetText(s.value, s.valueText);
                s.label.color = on ? S.Gold : S.Dim;
                s.value.color = !s.usable || s.valueText == "Empty" || s.valueText == "-" ? S.Faint : S.White;
                s.neon.SetGold(on);
                s.neon.SetFill(s.hit.hover && !on && s.usable ? HoverFill : S.BoxBg);
                s.strip.color = on ? CardStripSel : CardStrip;
                s.stripLine.color = on ? MenuKit.A(S.Gold, 0.55f) : Neon.Faint(0.5f);
                float stripRight = DrawSlotSplit(s);
                float bodyRight = DrawSlotCargo(s, ch, ref stripRight);
                MenuKit.Move(s.label.rectTransform, 20, 3, stripRight - 28, CardStripH - 2);
                MenuKit.Move(s.value.rectTransform, 20, CardStripH, bodyRight - 28, ch - CardStripH - 2);
            }
            for (int i = n; i < slots.Count; i++)
                if (slots[i].rt.gameObject.activeSelf) slots[i].rt.gameObject.SetActive(false);
            if (slots[0].rt.gameObject.activeSelf) slots[0].rt.gameObject.SetActive(false);
            cmBox.anchoredPosition = new Vector2(Pad, -(BodyY + (cards > 0 ? cards * (ch + CardGap) - CardGap + 16f : 0f)));

            float colH = BodyH;
            TMP_Dropdown open = SlotDropdown(selSlot);
            ScanTypes(open);
            if (selType == null) selType = fittedType ?? (types.Count > 0 ? types[0].group : AllTypes);
            if (selType != AllTypes && types.FindIndex(t => t.group == selType) < 0) selType = types.Count > 0 ? types[0].group : AllTypes;
            DrawTypes(colH, open);
            DrawList(colH);
            DrawCargo(); // over the type menu and the list while it is open
            SetDisplaySize(1, DispW, DispH);
            previewInset = DrawStrip() ? StripH : 0f;
            ShowWeaponText(previewHover);

            string code = selected != null ? selected.code : "";
            Ui.SetText(loadoutLine, $"{code} · {Txt(menu, "loadoutWeight")}".ToUpperInvariant());
            Paint(toAircraftBtn, true);
            Paint(toCheckBtn, true);
        }

        private static Slot MakeSlot(int i)
        {
            var s = new Slot();
            s.bg = MenuKit.Box(hpRoot, "Slot" + i, 0, 0, HpW, CardH, Color.clear);
            s.rt = s.bg.rectTransform;
            int idx = i;
            s.hit = MenuKit.Hit(s.bg, () => SelectSlot(idx));
            s.neon = Neon.Add(s.rt, behind: true);
            // the name strip on top, the fitted weapon below
            s.strip = MenuKit.Box(s.rt, "Strip", 2, 2, HpW - 4, CardStripH - 2, CardStrip);
            s.stripLine = MenuKit.Box(s.rt, "StripLine", 2, CardStripH, HpW - 4, 2, Neon.Faint(0.5f));
            s.label = S.Label(s.rt, "Label", Fc.Wide, 16, S.Dim, 20, 3, HpW - 40, CardStripH - 2, 0.18f);
            s.label.overflowMode = TextOverflowModes.Ellipsis;
            ShrinkToFit(s.label, 11f);
            s.value = Cut(s.rt, "Value", Fc.Text, 28, S.White, 20, CardStripH, HpW - 80, CardH - CardStripH);
            ShrinkToFit(s.value, 18f); // long mount names, and less room beside LOAD / EDIT
            MakeSlotCargo(s);
            MakeSlotSplit(s);
            return s;
        }

        private static void SelectSlot(int idx)
        {
            if (idx >= slots.Count || !slots[idx].usable) return;
            CloseCargo();
            if (selSlot != idx) { selSlot = idx; selType = null; }
        }

        private static TMP_Dropdown SlotDropdown(int i)
        {
            if (i == 0) return F<TMP_Dropdown>(F<LoadoutSelector>(menu, "loadoutSelector"), "liveryDropdown");
            Slot s = i < slots.Count ? slots[i] : null;
            return s?.sel != null ? F<TMP_Dropdown>(s.sel, "dropdown") : null;
        }

        // ---------- the TYPE menu ----------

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

        private static TypeRow MakeTypeRow(string key)
        {
            var r = new TypeRow { key = key };
            r.bg = MenuKit.Box(typeBox, "Type", 0, 0, TypeW, TypeRowH, Color.clear);
            r.rt = r.bg.rectTransform;
            r.hit = MenuKit.Hit(r.bg, () => ClickType(r.key));
            r.neon = Neon.Add(r.rt, gold: true, behind: true);
            r.neon.enabled = false;
            r.dot = MenuKit.Box(r.rt, "Dot", 20, TypeRowH / 2f - 5f, 10, 10, S.Gold);
            r.dot.sprite = Ui.Disc;
            if (key == null)
            {
                r.name = Cut(r.rt, "Name", Fc.Text, 28, S.Faint, 44, 4, TypeW - 64, 52);
                r.name.text = "Empty";
            }
            else
            {
                r.name = S.Label(r.rt, "Name", Fc.Wide, 18, S.White, 44, 0, TypeW - 124, TypeRowH, 0.14f);
                r.name.overflowMode = TextOverflowModes.Ellipsis;
                r.name.enableAutoSizing = true; r.name.fontSizeMin = 13; r.name.fontSizeMax = 18;
                r.name.text = key;
            }
            r.count = S.Label(r.rt, "Count", Fc.Text, 24, S.Faint, TypeW - 116, 0, 56, TypeRowH, 0f, TextAlignmentOptions.MidlineRight);
            r.chev = S.Label(r.rt, "Chev", Fc.Text, 30, S.Faint, TypeW - 50, 0, 30, TypeRowH, 0f, TextAlignmentOptions.Center);
            r.chev.text = key == null ? "" : "›";
            return r;
        }

        private static void ClickType(string key)
        {
            if (key == null) { if (emptyOption >= 0) PickOption(emptyOption); return; }
            if (selType != key) { selType = key; listScroll = 0; }
        }

        private static void DrawTypes(float colH, TMP_Dropdown dd)
        {
            bool livery = selSlot == 0 || cargoSel != null; // the cargo editor stands in its place
            if (typeBox.gameObject.activeSelf == livery) typeBox.gameObject.SetActive(!livery);
            if (livery) return;
            float y = 56f;
            bool emptyFitted = dd != null && dd.value == emptyOption;
            PaintType(emptyRow, y, false, emptyFitted, "", emptyOption >= 0);
            y += TypeRowH;
            for (int i = 0; i < types.Count; i++, y += TypeRowH)
            {
                if (i >= typeRows.Count) typeRows.Add(MakeTypeRow(""));
                TypeRow r = typeRows[i];
                if (r.key != types[i].group) { r.key = types[i].group; r.name.text = r.key; }
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                PaintType(r, y, r.key == selType, r.key == fittedType, types[i].count.ToString(), true);
            }
            for (int i = types.Count; i < typeRows.Count; i++)
                if (typeRows[i].rt.gameObject.activeSelf) typeRows[i].rt.gameObject.SetActive(false);
            // the divider, ALL, then room for the cut corner: the menu is as tall as that, at most the column
            typeDivider.rectTransform.anchoredPosition = new Vector2(20f, -(y + 8f));
            float ay = y + 20f;
            PaintType(allRow, ay, selType == AllTypes, false, weaponTotal.ToString(), true);
            typeBox.sizeDelta = new Vector2(TypeW, Mathf.Min(colH, ay + TypeRowH + MenuPadB));
        }

        private static void PaintType(TypeRow r, float y, bool sel, bool fitted, string count, bool usable)
        {
            r.rt.anchoredPosition = new Vector2(0f, -y);
            if (r.neon.enabled != sel) r.neon.enabled = sel;
            r.bg.color = sel ? MenuKit.A(S.Gold, 0.10f) : r.hit.hover && usable ? MenuKit.A(S.White, 0.07f) : Color.clear;
            r.dot.enabled = fitted;
            if (r.key != null) r.name.color = sel ? S.Gold : S.White;
            else r.name.color = fitted ? S.Gold : usable ? S.Dim : S.Faint;
            if (r.count.text != count)
            {
                Ui.SetText(r.count, count);
                // the name gets what the count leaves: "OPTICAL" beside a three-digit count shrinks a little
                if (r.key != null) r.name.rectTransform.sizeDelta = new Vector2(TypeW - 60f - 44f - 10f - r.count.preferredWidth, TypeRowH);
            }
            r.count.color = sel ? S.Gold : S.Faint;
            r.chev.color = sel ? S.Gold : (Color)new Color32(0x55, 0x59, 0x5E, 255);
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

        private static void DrawList(float colH)
        {
            bool livery = selSlot == 0, all = !livery && selType == AllTypes;
            float x = livery ? S2RightX : WListX, w = livery ? TypeW + InGap + WListW : WListW;
            if (weaponSearch.gameObject.activeSelf != all)
            {
                weaponSearch.gameObject.SetActive(all);
                if (!all && weaponSearch.isFocused) weaponSearch.DeactivateInputField();
            }
            if (listNote.gameObject.activeSelf != all) listNote.gameObject.SetActive(all);
            // title, the search field (ALL), the column headings (weapons), the rows, the note (ALL)
            float headY = all ? 52f + 56f + 12f : 52f;
            bool heads = !livery;
            if (listHead.gameObject.activeSelf != heads) listHead.gameObject.SetActive(heads);
            float valueX = w - 20f - ValueW, qtyX = valueX - ColGap - QtyW, nameW = qtyX - ColGap - 20f;
            if (heads)
            {
                MenuKit.Move(listHead, 0, headY, w, HeadRowH);
                MenuKit.Move(headName.rectTransform, 20f, 4f, nameW, 24f);
                headQty.rectTransform.anchoredPosition = new Vector2(qtyX, -4f);
                headValue.rectTransform.anchoredPosition = new Vector2(valueX, -4f);
            }
            float top = heads ? headY + HeadRowH + 4f : 56f;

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

            // the box is as tall as its rows (at least one), at most the column: then the rows scroll
            float rowsH = 0f, under = MenuPadB + (all ? NoteH + 8f : 0f);
            for (int e = 0; e < entries.Count; e++) rowsH += EntryH(e);
            listViewH = Mathf.Min(Mathf.Max(rowsH, OptH), colH - under - top);
            float boxH = top + listViewH + under;
            MenuKit.Move(listBox, x, BodyY, w, boxH);
            MenuKit.Move(listRows, 0, top, w, listViewH);
            if (all) listNote.rectTransform.anchoredPosition = new Vector2(20f, -(boxH - MenuPadB - NoteH));
            bool scrolls = MaxListScroll() > 0;
            if (listBar.gameObject.activeSelf != scrolls) listBar.gameObject.SetActive(scrolls);

            if (none)
            {
                Ui.SetText(listTitle, "");
                Ui.SetText(listSide, "");
                foreach (OptRow r0 in optRows) if (r0.rt.gameObject.activeSelf) r0.rt.gameObject.SetActive(false);
                return;
            }
            Ui.SetText(listTitle, livery ? "LIVERY" : all ? "ALL WEAPONS" : selType);
            Ui.SetText(listSide, all ? $"{shown} OF {weaponTotal}" : livery ? "" : slots[selSlot].label.text);
            // the title takes what it needs, up to half the line, and the station's name the rest
            float titleW = Mathf.Min(listTitle.preferredWidth + 2f, (w - 40f) / 2f);
            listTitle.rectTransform.sizeDelta = new Vector2(titleW, 24f);
            MenuKit.Move(listSide.rectTransform, 20f + titleW + 16f, 16f, w - 56f - titleW, 24f);

            // a new pylon or type opens with its fitted weapon in view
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
                MenuKit.Move((RectTransform)listBar.transform, w - 12f, top, 6f, listViewH);
                listBar.size = listViewH / rowsH;
                listBar.SetValueWithoutNotify(1f - (float)listScroll / MaxListScroll());
            }

            IList mounts = !livery && slots[selSlot].sel != null ? F<IList>(slots[selSlot].sel, "dropdownOptions") : null;
            int hardpoints = Hardpoints(selSlot);
            if (livery) nameW = w - 40f;
            int r = 0;
            float y = 0f;
            for (int e = listScroll; e < entries.Count && y < listViewH; e++, r++)
            {
                if (r >= optRows.Count) optRows.Add(MakeOptRow(r));
                OptRow row = optRows[r];
                if (!row.rt.gameObject.activeSelf) row.rt.gameObject.SetActive(true);
                Entry en = entries[e];
                bool isHead = en.option < 0;
                float rowH = isHead ? GroupH : OptH;
                MenuKit.Move(row.rt, 0, y, w, rowH);
                y += rowH;
                row.option = en.option;
                if (row.headPart.activeSelf != isHead) row.headPart.SetActive(isHead);
                if (row.optPart.activeSelf == isHead) row.optPart.SetActive(!isHead);
                if (isHead)
                {
                    Ui.SetText(row.head, en.head);
                    Ui.SetText(row.count, en.count.ToString());
                    row.count.rectTransform.anchoredPosition = new Vector2(w - 120f, -12f);
                    row.bg.color = Color.clear;
                    continue;
                }
                int o = en.option;
                bool fitted = o == dd.value;
                Split(optNames[o], !livery, out string name, out string qty);
                Ui.SetText(row.name, name);
                MenuKit.Move(row.name.rectTransform, 20f, 4f, nameW, 44f);
                row.name.alignment = livery ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
                Ui.SetText(row.qty, qty);
                row.qty.rectTransform.anchoredPosition = new Vector2(qtyX, -4f);
                Ui.SetText(row.price, livery ? "" : Price(mounts, o, hardpoints));
                row.price.rectTransform.anchoredPosition = new Vector2(valueX, -4f);
                row.name.color = fitted ? S.Gold : S.White;
                row.qty.color = fitted ? S.Gold : S.Dim;
                row.price.color = fitted ? S.Gold : S.Dim;
                row.bg.color = fitted ? MenuKit.A(S.Gold, 0.14f) : row.hit.hover ? MenuKit.A(S.White, 0.07f) : Color.clear;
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

        private static OptRow MakeOptRow(int r)
        {
            var row = new OptRow();
            row.bg = MenuKit.Box(listRows, "Opt" + r, 0, 0, WListW, OptH, Color.clear);
            row.rt = row.bg.rectTransform;
            row.hit = MenuKit.Hit(row.bg, () => { if (row.option >= 0) PickOption(row.option); }); // headings do nothing
            RectTransform op = MenuKit.TL(row.rt, "Option", 0, 0, WListW, OptH);
            row.optPart = op.gameObject;
            row.name = Cut(op, "Name", Fc.Text, 28, S.White, 20, 4, 200, 44, TextAlignmentOptions.Center);
            ShrinkToFit(row.name, 18f);
            row.qty = Cut(op, "Qty", Fc.Text, 28, S.Dim, 0, 4, QtyW, 44, TextAlignmentOptions.Center);
            row.price = Cut(op, "Price", Fc.Text, 28, S.Dim, 0, 4, ValueW, 44, TextAlignmentOptions.Center);
            RectTransform hp = MenuKit.TL(row.rt, "Heading", 0, 0, WListW, GroupH);
            row.headPart = hp.gameObject;
            row.head = S.Label(hp, "Group", Fc.Wide, 16, S.Blue, 20, 12, 300, 24, 0.18f);
            row.count = S.Label(hp, "Count", Fc.Wide, 16, S.Faint, WListW - 120, 12, 100, 24, 0.1f, TextAlignmentOptions.MidlineRight);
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
        /// The list as shown. Livery: the game's list. A type: its weapons in the game's A-Z order. SHOW ALL: every
        /// weapon under its type's heading, filtered by the search text. Returns how many weapons are listed.
        /// </summary>
        private static int BuildEntries(TMP_Dropdown dd, bool all)
        {
            entries.Clear();
            int n = dd.options.Count;
            if (selSlot == 0)
            {
                for (int i = 0; i < n; i++) entries.Add(new Entry { option = i });
                return n;
            }
            var picked = new List<(int rank, string group, int option)>();
            for (int i = 0; i < n; i++)
            {
                string g = GroupOf(MountAt(selSlot, i));
                if (g == null) continue; // Empty is in the type column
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

        private static float EntryH(int e) => entries[e].option < 0 ? GroupH : OptH;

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

        // ---------- the hovered weapon's figures, along the bottom of the display ----------

        private static RectTransform strip;
        private static readonly TextMeshProUGUI[] stripVals = new TextMeshProUGUI[6];
        private static readonly string[] StripLabels = { "RANGE", "AP", "HE", "COST", "MASS", "RCS" };
        private static (WeaponMount m, int option) stripFor;

        private static void BuildStrip(RectTransform display)
        {
            Image bg = MenuKit.Box(display, "Figures", 0, 0, 10, StripH, new Color(22 / 255f, 24 / 255f, 27 / 255f, 0.92f));
            strip = bg.rectTransform;
            strip.anchorMin = Vector2.zero;
            strip.anchorMax = new Vector2(1, 0);
            strip.pivot = new Vector2(0.5f, 0);
            strip.offsetMin = Vector2.zero;
            strip.offsetMax = new Vector2(0, StripH);
            NeonRule.Add(strip, 0, 0, 4000);
            float colW = (DispW - 48f) / 3f;
            for (int i = 0; i < 6; i++)
            {
                float x = 24f + (i % 3) * colW, y = 16f + (i / 3) * 62f;
                Lbl(strip, StripLabels[i], x, y, colW - 16);
                stripVals[i] = Cut(strip, "V" + i, Fc.Text, 26, S.White, x, y + 24f, colW - 16, 34);
            }
            strip.gameObject.SetActive(false);
        }

        /// <summary>
        /// The display shows weapons only: the weapon row under the pointer, else the open pylon's fitted weapon, with
        /// its figures along the bottom. No weapon, no display. True while shown.
        /// </summary>
        private static bool DrawStrip()
        {
            WeaponMount m = null;
            int option = -1;
            if (selSlot > 0)
            {
                foreach (OptRow row in optRows)
                    if (row.rt.gameObject.activeSelf && row.option >= 0 && row.hit.hover) { option = row.option; m = MountAt(selSlot, option); break; }
                TMP_Dropdown dd = m == null ? SlotDropdown(selSlot) : null;
                if (dd != null && dd.value >= 0) { option = dd.value; m = MountAt(selSlot, option); }
            }
            previewHover = m; // some have no weapon data: ECM pods, power modules, tail hooks
            bool show = previewHover != null;
            if (displays[1].gameObject.activeSelf != show) { displays[1].gameObject.SetActive(show); displayNeon[1].gameObject.SetActive(show); }
            if (!show)
            {
                if (strip.gameObject.activeSelf) strip.gameObject.SetActive(false);
                return false;
            }
            if (!strip.gameObject.activeSelf) strip.gameObject.SetActive(true);
            if (stripFor.m != m || stripFor.option != option) { stripFor = (m, option); FillStrip(m, option); }
            return true;
        }

        private static void FillStrip(WeaponMount m, int option)
        {
            WeaponInfo info = m.info;
            string name = info != null && !string.IsNullOrEmpty(info.weaponName) ? info.weaponName : m.mountName ?? m.name;
            Ui.SetText(displayLabels[1], $"{name.ToUpperInvariant()}  <color=#6FA8DC>{GroupOf(m) ?? "OTHER"}</color>");

            // the same sources as the game's own weapon card (AircraftSelectionMenu): the missile prefab when there
            // is one, else the WeaponInfo; cargo, troops, sonobuoys and pods without weapon data have no figures
            string[] v = { "-", "-", "-", "-", "-", "-" };
            try
            {
                IList mounts = F<IList>(slots[selSlot].sel, "dropdownOptions");
                string price = Price(mounts, option, Hardpoints(selSlot));
                if (price.Length > 0) v[3] = price;
                if (info != null && !(info.cargo || info.troops || m.Cargo || m.Troops) && GroupOf(m) != NavalStores.Sonobuoy)
                {
                    Missile missile = info.weaponPrefab != null ? info.weaponPrefab.GetComponent<Missile>() : null;
                    if (info.targetRequirements.maxRange > 0f) v[0] = UnitConverter.DistanceReading(info.targetRequirements.maxRange);
                    float ap = missile != null ? missile.GetPierce() : info.pierceDamage;
                    float he = missile != null ? missile.GetYield() : info.blastDamage;
                    if (he <= 0f) he = NavalStores.YieldOf(m);
                    v[1] = ap.ToString("0.#");
                    v[2] = UnitConverter.YieldReading(he);
                    if (info.massPerRound > 0f) v[4] = UnitConverter.WeightReading(info.massPerRound);
                    if (missile != null && missile.definition != null) v[5] = missile.definition.radarSize.ToString("0.0###");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: weapon figures for {m.name}: {e.Message}"); }
            for (int i = 0; i < 6; i++) Ui.SetText(stripVals[i], v[i]);
        }
    }
}
