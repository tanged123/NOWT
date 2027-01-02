using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using C = NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Custom cargo (Nuclear Option 0.35) on the hangar screen. A cargo mount ("Custom Cargo") carries units the
    /// player picks in the game's cargo editor (CargoManagerUI), which lives in the loadout panel this screen hides.
    /// The game's editor still does the work: LOAD on the slot calls the game's own WeaponSelector.ManageCargo, which
    /// opens the (hidden) editor, works out which units fit and what the base can supply, and turns the camera to the
    /// cargo bay. This panel draws that editor's state in NOWT's style and calls its methods: TryAddToCargo to load a
    /// unit, ClearCargo to empty the bay, ManageCargo again to close. The game places each unit as it comes and never
    /// moves it again, so taking one out and rearranging (which it has no buttons for) empty the bay and load the
    /// units back in, in the order that gives the wanted places. What can go in stands in groups with a search and filters
    /// over it, like the units of the encyclopedia (ListFilter, ListPlan; the groups are CargoGroups').
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float CargoW = 1210f, CargoH = C.PanelMost, CargoPad = C.Pad, CargoFootH = C.ButtonH + C.Pad + C.Gap;
        private const float CargoBodyY = HeadY + C.HeadingH + 36f, BayAreaW = 270f, CargoRowH = 64f, CargoSecH = C.HeadingH;
        private const float CargoBodyH = CargoH - CargoBodyY - CargoFootH;
        private const float BayName = 18f, BayNameMin = 14f; // unit codes on the bay floor
        private const int LoadedRows = 6; // more kinds than this scroll; fewer leave their room to the list over them
        private const float CargoIconX = 12f, CargoIcon = 44f, CargoNameX = CargoIconX + CargoIcon + 12f;
        private const float SlotCargoW = 100f, SlotCargoH = 46f;
        private const float CargoRX = CargoPad + BayAreaW + C.Gap, CargoRW = CargoW - CargoRX - CargoPad;
        private const string CourierOverlay = "CourierOverlay"; // the name the Courier mod gives its organizer
        private static readonly Color CargoRed = S.Red;

        private static RectTransform cargoRoot, bayArea, bayBounds, loadedRows, addRows;
        private static Image massFill;
        private static TextMeshProUGUI cargoTitle, cargoWeight, bayDims, loadedCount, loadedEmpty, loadedTitle, addEmpty;
        private static SBtn clearBtn, doneBtn, arrangeBtn;
        private static readonly List<Image> bayRects = new List<Image>();
        private static readonly List<TextMeshProUGUI> bayLabels = new List<TextMeshProUGUI>();
        private static readonly List<CargoRow> loaded = new List<CargoRow>();
        private static readonly List<CargoRow> adds = new List<CargoRow>();
        private static int addScroll, loadedScroll, hoverLoaded = -1;
        private static string cargoNote; // what the last click did, in place of the bay's size for a moment
        private static float cargoNoteUntil;

        // what the panel shows this frame (rebuilt each frame while it is open)
        private static WeaponSelector cargoSel;
        private static CargoManagerUI cargoUi;
        private static readonly List<UnitDefinition> loadedDefs = new List<UnitDefinition>();
        private static readonly List<int> loadedCounts = new List<int>();

        /// <summary>A unit that can go in, as the search and the groups see it.</summary>
        private sealed class CargoEntry : ListEntry { public UnitDefinition def; }

        private static TMP_InputField cargoSearch;
        private static ListWord dropOnly, cargoSort, everyCargo;
        private static readonly ListWord[] cargoGroups = new ListWord[CargoGroups.Names.Length];
        private static Scrollbar addBar;
        private static readonly ListFilter cargoFilter = new ListFilter();
        private static bool onlyDrops, cargoByWeight, cargoDirty;
        private static readonly Dictionary<UnitDefinition, CargoEntry> cargoEntries = new Dictionary<UnitDefinition, CargoEntry>();
        private static readonly List<UnitDefinition> addDefs = new List<UnitDefinition>(); // the game's list as it was read last
        private static List<ListLine> addLines = new List<ListLine>();
        private static float addsY; // where the units begin, under the words

        private class CargoRow
        {
            public RectTransform rt;
            public Image bg, icon;
            public TextMeshProUGUI name, mass, extra, drop, head;
            public GameObject unitPart;
            public SBtn minus;
            public Hit hit;
            public int index;
            public UnitDefinition def;
        }

        // ---------- the slot ----------

        /// <summary>The game shows its cargo button exactly when the fitted mount's prefab carries units.</summary>
        private static bool HasCargo(WeaponSelector sel)
        {
            var b = F<Button>(sel, "cargoButton");
            return b != null && b.gameObject.activeSelf;
        }

        private static int CargoUnits(WeaponSelector sel)
        {
            try { return sel.TryGetUnitCargo(out UnitCargo uc) ? uc.GetCargoDefinitions()?.Count ?? 0 : 0; }
            catch { return 0; } // prefab not spawned yet
        }

        /// <summary>A LOAD / EDIT button on the pylon card, right of the mount name, and the unit count in its strip.</summary>
        private static void MakeSlotCargo(Slot s)
        {
            s.cargo = MakeBtn(s.rt, "Cargo", 0, 0, SlotCargoH, "Load", false, () => OpenCargo(s), SlotCargoW, C.Caption);
            s.units = S.Label(s.rt, "Units", Fc.TextMedium, 28f, S.Dim, 0, 6, 116, CardStripH, 0f, TextAlignmentOptions.MidlineRight);
            s.cargo.rt.gameObject.SetActive(false);
            s.units.gameObject.SetActive(false);
        }

        /// <summary>Returns the x where the mount name's room ends; the unit count takes its part of the strip.</summary>
        private static float DrawSlotCargo(Slot s, float cardH, ref float stripRight)
        {
            bool cargo = s.sel != null && s.usable && HasCargo(s.sel);
            if (s.cargo.rt.gameObject.activeSelf != cargo) s.cargo.rt.gameObject.SetActive(cargo);
            int n = cargo ? CargoUnits(s.sel) : 0;
            bool showUnits = n > 0;
            if (s.units.gameObject.activeSelf != showUnits) s.units.gameObject.SetActive(showUnits);
            float right = CardW - CardIn;
            if (!cargo) return right;
            if (showUnits)
            {
                Ui.SetText(s.units, $"{n} unit{(n == 1 ? "" : "s")}");
                s.units.rectTransform.anchoredPosition = new Vector2(stripRight - 118f, -6f);
                stripRight -= 122f;
            }
            float body = cardH - CardStripH, h = Mathf.Min(SlotCargoH, body - 6f);
            right -= SlotCargoW;
            MenuKit.Move(s.cargo.rt, right, CardStripH + (body - h) / 2f, SlotCargoW, h);
            s.cargo.label.rectTransform.sizeDelta = new Vector2(SlotCargoW, h);
            Ui.SetText(s.cargo.label, n > 0 ? "Edit" : "Load");
            s.cargo.picked = cargoSel == s.sel && cargoRoot.gameObject.activeSelf;
            Paint(s.cargo, true);
            return right - 8f;
        }

        // ---------- opening and closing ----------

        /// <summary>The selector whose game cargo editor is open, if any.</summary>
        private static bool FindOpenCargo(out WeaponSelector sel, out CargoManagerUI ui)
        {
            sel = null; ui = null;
            var sels = F<List<WeaponSelector>>(F<LoadoutSelector>(menu, "loadoutSelector"), "weaponSelectors");
            if (sels == null) return false;
            foreach (WeaponSelector s in sels)
            {
                if (s == null || !s.gameObject.activeSelf) continue;
                var c = F<CargoManagerUI>(s, "cargoManagerUI");
                if (c != null && c.gameObject.activeSelf && c.GetUnitCargo() != null) { sel = s; ui = c; return true; }
            }
            return false;
        }

        /// <summary>
        /// True while an aircraft mod shows its own cargo editor in place of the game's, so ours stays away. The
        /// JFD-28 Courier does: opening the game's editor puts its Cargo Organizer (exact places, drop order,
        /// parachute or landing rockets per unit) on the game's root canvas, above this screen. It closes the
        /// game's editor itself when it is done.
        /// </summary>
        private static bool HasOwnOrganizer(CargoManagerUI ui)
        {
            Canvas c = ui.GetComponentInParent<Canvas>();
            Transform overlay = c != null ? c.rootCanvas.transform.Find(CourierOverlay) : null;
            return overlay != null && overlay.gameObject.activeInHierarchy;
        }

        /// <summary>Opens the game's cargo editor for this hardpoint (the same call as its cargo button).</summary>
        private static void OpenCargo(Slot s)
        {
            WeaponSelector sel = s.sel;
            if (sel == null || !HasCargo(sel)) return;
            int idx = slots.IndexOf(s);
            if (selSlot != idx) { selSlot = idx; selType = null; weaponSearch.text = ""; }
            if (FindOpenCargo(out WeaponSelector cur, out _))
            {
                Toggle(cur);
                if (cur == sel) return; // its button again: close
            }
            loadedScroll = 0; cargoNoteUntil = 0f;
            onlyDrops = false;
            cargoFilter.Clear();
            cargoSearch.text = "";
            Relist();
            Toggle(sel);
        }

        /// <summary>Closes the game's cargo editor if it is open (DONE, another pylon, another step, leaving the hangar).</summary>
        private static void CloseCargo()
        {
            if (menu != null && FindOpenCargo(out WeaponSelector cur, out _)) Toggle(cur);
            if (cargoRoot != null)
            {
                if (cargoSearch.isFocused) cargoSearch.DeactivateInputField();
                cargoRoot.gameObject.SetActive(false);
            }
            cargoSel = null; cargoUi = null;
        }

        /// <summary>A label that steps its font down (to min) before it cuts a long name short.</summary>
        internal static void ShrinkToFit(TextMeshProUGUI t, float min)
        {
            t.fontSizeMax = t.fontSize;
            t.fontSizeMin = min;
            t.enableAutoSizing = true;
        }

        private static void Toggle(WeaponSelector sel)
        {
            try { sel.ManageCargo(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: cargo editor: {e.Message}"); }
        }

        // ---------- actions ----------

        /// <summary>Loads a unit, and if the floor has no room for it as it stands, rearranges the load to make some.</summary>
        private static void AddUnit(UnitDefinition unit)
        {
            UnitCargo uc = cargoUi != null ? cargoUi.GetUnitCargo() : null;
            if (uc == null || unit == null) return;
            try
            {
                if (cargoUi.TryAddToCargo(unit)) { cargoNoteUntil = 0f; return; }
                var before = new List<UnitDefinition>(uc.GetCargoDefinitions());
                var with = new List<UnitDefinition>(before) { unit };
                int[] order = BestOrder(uc, with);
                if (order == null) Note("No room for it");
                else if (ReloadOr(uc, InOrder(with, order), before)) Note("Rearranged to fit");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: loading cargo: {e.Message}"); }
        }

        /// <summary>Takes one unit of this kind out: empties the bay and loads the rest back in their order.</summary>
        private static void RemoveOne(int group)
        {
            UnitCargo uc = cargoUi != null ? cargoUi.GetUnitCargo() : null;
            if (uc == null || group < 0 || group >= loadedDefs.Count) return;
            try
            {
                var before = new List<UnitDefinition>(uc.GetCargoDefinitions());
                var keep = new List<UnitDefinition>(before);
                int last = keep.LastIndexOf(loadedDefs[group]);
                if (last < 0) return;
                keep.RemoveAt(last);
                cargoNoteUntil = 0f;
                if (Reload(uc, keep)) return;
                // Without that unit the others fall into places that don't hold them all: look for an order that does.
                int[] order = BestOrder(uc, keep);
                ReloadOr(uc, order != null ? InOrder(keep, order) : before, before);
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: unloading cargo: {e.Message}"); }
        }

        /// <summary>Packs the load into as little of the bay's length as it can, which leaves the most room for more.</summary>
        private static void ArrangeCargo()
        {
            UnitCargo uc = cargoUi != null ? cargoUi.GetUnitCargo() : null;
            if (uc == null) return;
            try
            {
                var before = new List<UnitDefinition>(uc.GetCargoDefinitions());
                if (before.Count == 0) return;
                int[] order = BestOrder(uc, before);
                List<UnitDefinition> after = order != null ? InOrder(before, order) : before;
                if (SameOrder(before, after)) Note("Already tight");
                else if (ReloadOr(uc, after, before)) Note("Rearranged");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: arranging cargo: {e.Message}"); }
        }

        private static void Note(string text)
        {
            cargoNote = text;
            cargoNoteUntil = Time.unscaledTime + 3f;
        }

        private static int[] BestOrder(UnitCargo uc, List<UnitDefinition> units)
        {
            Vector3 bay = uc.CargoLimits.dimensions;
            return CargoOrder.Best(bay.x, bay.z, units.ConvertAll(d => (d.width, d.length)));
        }

        private static List<UnitDefinition> InOrder(List<UnitDefinition> units, int[] order)
        {
            var sorted = new List<UnitDefinition>(order.Length);
            foreach (int i in order) sorted.Add(units[i]);
            return sorted;
        }

        private static bool SameOrder(List<UnitDefinition> a, List<UnitDefinition> b)
        {
            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>
        /// Loads these units, or puts the old load back if they don't all go in. The same units in the same order into
        /// an empty bay land where they were before.
        /// </summary>
        private static bool ReloadOr(UnitCargo uc, List<UnitDefinition> units, List<UnitDefinition> old)
        {
            if (Reload(uc, units)) return true;
            Plugin.Log.LogWarning("Hangar: the bay did not take the new load; the old one was put back");
            Reload(uc, old);
            return false;
        }

        /// <summary>
        /// Empties the bay and loads these units in order. False if any no longer fits. Each add tells the game: its
        /// editor redraws and recounts base supply, and the weapon selector passes it on to the loadout (price, weight),
        /// as when the game's own editor adds a unit.
        /// </summary>
        private static bool Reload(UnitCargo uc, List<UnitDefinition> units)
        {
            // The editor rebuilds its hidden list of units on each add but moves the pick in it only a frame later. When
            // several adds shorten the list within one frame, it reads past the end, so the pick starts at the top.
            var pick = F<TMP_Dropdown>(cargoUi, "unitSelector");
            uc.Clear(notify: units.Count == 0);
            bool all = true;
            foreach (UnitDefinition d in units)
            {
                if (pick != null) pick.SetValueWithoutNotify(0);
                all &= uc.TryAddUnit(d);
            }
            return all;
        }

        private static void ClearAll()
        {
            cargoNoteUntil = 0f;
            try { cargoUi?.ClearCargo(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: clearing cargo: {e.Message}"); }
        }

        // ---------- per frame ----------

        private static void DrawCargo()
        {
            bool open = FindOpenCargo(out WeaponSelector sel, out CargoManagerUI ui) && !HasOwnOrganizer(ui);
            if (!open) { sel = null; ui = null; }
            if (!open && !listBox.gameObject.activeSelf) listBox.gameObject.SetActive(true);
            if (cargoRoot.gameObject.activeSelf != open) cargoRoot.gameObject.SetActive(open);
            cargoSel = sel; cargoUi = ui;
            if (!open) return;
            // it takes the place of the weapon list
            if (listBox.gameObject.activeSelf) listBox.gameObject.SetActive(false);
            UnitCargo uc = ui.GetUnitCargo();
            if (uc == null) return;

            // head: title and weight
            Slot slot = slots.Find(x => x.sel == sel && x.rt.gameObject.activeSelf);
            Ui.SetText(cargoTitle, slot != null ? "Cargo, " + slot.label.text : "Cargo");
            CargoLimits lim = uc.CargoLimits;
            Ui.SetText(cargoWeight, $"{UnitConverter.WeightReading(uc.currentMass)} <color=#{Hex(S.Dim)}>/ {UnitConverter.WeightReading(lim.massLimit)}</color>");
            float frac = lim.massLimit > 0f ? Mathf.Clamp01(uc.currentMass / lim.massLimit) : 0f;
            massFill.rectTransform.sizeDelta = new Vector2((CargoW - 2f * CargoPad) * frac, 4f);
            massFill.color = frac > 0.95f ? CargoRed : S.White;

            // what is loaded, grouped by kind in load order
            loadedDefs.Clear(); loadedCounts.Clear();
            List<UnitDefinition> defs = uc.GetCargoDefinitions();
            int total = defs?.Count ?? 0;
            for (int i = 0; i < total; i++)
            {
                int g = loadedDefs.IndexOf(defs[i]);
                if (g < 0) { loadedDefs.Add(defs[i]); loadedCounts.Add(1); }
                else loadedCounts[g]++;
            }
            // what can go in: the game's own list (fits the bay and the weight left, and the base can supply it)
            ReadAdds(F<List<UnitDefinition>>(ui, "availableUnitList"));
            DrawBay(uc);
            DrawLoaded(total);

            DrawAdds(ui);
            Paint(arrangeBtn, total > 0);
            Paint(clearBtn, total > 0);
            Paint(doneBtn, true);
        }

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        /// <summary>
        /// The bay seen from above, as the game's editor draws it: its floor (width across, length up) and each
        /// unit where the game's packer put it. Units of the hovered LOADED row light up.
        /// </summary>
        private static void DrawBay(UnitCargo uc)
        {
            Vector3 dim = uc.CargoLimits.dimensions;
            float areaH = bayArea.rect.height - 88f; // BAY label above, dimensions below
            float scale = dim.x > 0f && dim.z > 0f ? Mathf.Min((BayAreaW - 24f) / dim.x, areaH / dim.z) : 1f;
            Vector2 size = new Vector2(dim.x * scale, dim.z * scale);
            bayBounds.sizeDelta = size;
            bayBounds.anchoredPosition = new Vector2(0f, -(44f + (areaH - size.y) / 2f));
            bool note = Time.unscaledTime < cargoNoteUntil;
            Ui.SetText(bayDims, note ? cargoNote : $"{dim.x:0.0} x {dim.z:0.0} x {dim.y:0.0} m");
            bayDims.color = note ? S.White : S.Dim;

            int n = 0;
            if (uc.TryGetCargoRects(out IReadOnlyList<UnitDefinition> units, out IReadOnlyList<Rect> rects))
            {
                for (; n < units.Count && n < rects.Count; n++)
                {
                    if (n >= bayRects.Count) MakeBayRect(n);
                    Image img = bayRects[n];
                    if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
                    Rect r = rects[n];
                    Vector2 c = (r.center + uc.centeringOffset) * scale;
                    img.rectTransform.anchoredPosition = c;
                    img.rectTransform.sizeDelta = new Vector2(Mathf.Max(2f, r.width * scale - 2f), Mathf.Max(2f, r.height * scale - 2f));
                    bool lit = hoverLoaded >= 0 && hoverLoaded < loadedDefs.Count && units[n] == loadedDefs[hoverLoaded];
                    img.color = lit ? MenuKit.A(S.White, 0.55f) : MenuKit.A(S.Blue, 0.32f);
                    TextMeshProUGUI label = bayLabels[n];
                    Ui.SetText(label, Short(units[n]));
                    // a name too long for its box is left out: pointing at the unit's row in LOADED lights the box up
                    bool fits = r.height * scale >= 24f && S.Width(label) * BayNameMin / BayName <= r.width * scale - 6f;
                    if (label.gameObject.activeSelf != fits) label.gameObject.SetActive(fits);
                }
            }
            for (int i = n; i < bayRects.Count; i++)
                if (bayRects[i].gameObject.activeSelf) bayRects[i].gameObject.SetActive(false);
        }

        /// <summary>
        /// Most cargo comes from the base's stock. The Rapid Dragon plugin's missile pallets are bought with the
        /// aircraft instead, so their price takes the place of the stock.
        /// </summary>
        private static bool HasPrice(UnitDefinition d) => d.jsonKey != null && d.jsonKey.StartsWith("MissilePallet_", System.StringComparison.Ordinal);

        /// <summary>The unit's code without what stands in brackets behind it ("MPQ-62 (MIM-23)").</summary>
        private static string Short(UnitDefinition d)
        {
            string s = string.IsNullOrEmpty(d.code) ? d.unitName : d.code;
            int bracket = s.IndexOf(" (", StringComparison.Ordinal);
            return bracket > 0 ? s.Substring(0, bracket) : s;
        }

        private static void DrawLoaded(int total)
        {
            Ui.SetText(loadedCount, total.ToString());
            // at the bottom, as tall as what is loaded: it grows upwards, so the list over it stands still under the mouse
            int lines = Mathf.Clamp(loadedDefs.Count, 1, LoadedRows);
            float rowsY = CargoBodyY + CargoBodyH - lines * CargoRowH, headY = rowsY - CargoSecH;
            MenuKit.Move(loadedRows, CargoRX, rowsY, CargoRW, lines * CargoRowH);
            loadedTitle.rectTransform.anchoredPosition = new Vector2(CargoRX + 12f, -headY - 8f);
            loadedCount.rectTransform.anchoredPosition = new Vector2(CargoRX + CargoRW - 112f, -headY - 8f);
            MenuKit.Move(addRows, CargoRX, addsY, CargoRW, headY - 12f - addsY);
            bool none = loadedDefs.Count == 0;
            if (loadedEmpty.gameObject.activeSelf != none) loadedEmpty.gameObject.SetActive(none);
            hoverLoaded = -1;
            // more kinds than rows: the wheel over the list scrolls it
            if (Input.mouseScrollDelta.y != 0f && RectTransformUtility.RectangleContainsScreenPoint(loadedRows, Input.mousePosition, null))
                loadedScroll -= (int)Mathf.Sign(Input.mouseScrollDelta.y);
            loadedScroll = Mathf.Clamp(loadedScroll, 0, Mathf.Max(0, loadedDefs.Count - LoadedRows));
            for (int r = 0; r < LoadedRows; r++)
            {
                if (r >= loaded.Count) loaded.Add(MakeLoadedRow(r));
                CargoRow row = loaded[r];
                int i = loadedScroll + r;
                bool on = i < loadedDefs.Count;
                if (row.rt.gameObject.activeSelf != on) row.rt.gameObject.SetActive(on);
                if (!on) continue;
                row.index = i;
                UnitDefinition d = loadedDefs[i];
                Show(row, d);
                Ui.SetText(row.extra, $"x{loadedCounts[i]}");
                Ui.SetText(row.mass, UnitConverter.WeightReading(d.mass * loadedCounts[i]));
                bool hover = row.hit.hover || row.minus.hit.hover;
                if (hover) hoverLoaded = i;
                row.bg.color = hover ? S.Hover : Color.clear;
                Paint(row.minus, true);
            }
        }

        // ---------- what can go in ----------

        /// <summary>Shows the row's unit: its map symbol and its name.</summary>
        private static void Show(CargoRow row, UnitDefinition d)
        {
            if (row.def == d) return;
            row.def = d;
            row.icon.sprite = Ui.LineIcon(d.mapIcon, onlyOnBlack: true);
            row.icon.enabled = row.icon.sprite != null;
            Ui.SetText(row.name, d.unitName);
        }

        private static CargoEntry EntryOf(UnitDefinition d)
        {
            if (cargoEntries.TryGetValue(d, out CargoEntry e)) return e;
            UnitFacts facts = ModCompat.ModpackBalance.UnitFactsOf(d.jsonKey);
            int group = CargoGroups.Of(d.jsonKey, d is VehicleDefinition, facts.Kind, d.code, d is VehicleDefinition v ? v.vehicleType.ToString() : "");
            return cargoEntries[d] = new CargoEntry
            {
                def = d, name = d.unitName, group = group, strength = -d.mass, // heaviest first
                words = new[] { d.unitName, d.code, facts.Kind, CargoGroups.Names[group] },
            };
        }

        /// <summary>Another search, group or order: the list begins at its top.</summary>
        private static void Relist()
        {
            cargoDirty = true;
            addScroll = 0;
        }

        /// <summary>A second click on a group lets go of it.</summary>
        private static void PickCargoGroup(int g)
        {
            cargoFilter.ShowGroup(cargoFilter.Group == g ? -1 : g);
            Relist();
        }

        /// <summary>Lists anew when the game's list or what is asked of it changed.</summary>
        private static void ReadAdds(List<UnitDefinition> avail)
        {
            bool same = avail != null && avail.Count == addDefs.Count;
            for (int i = 0; same && i < addDefs.Count; i++) same = avail[i] == addDefs[i];
            if (same && !cargoDirty) return;

            // units that no longer fit leave the list: the one under the mouse stays where it is
            CargoRow under = cargoDirty ? null : adds.Find(a => a.rt.gameObject.activeSelf && a.def != null && a.hit.hover);
            int at = under != null ? under.index - addScroll : 0;
            cargoDirty = false;
            addDefs.Clear();
            if (avail != null) addDefs.AddRange(avail);

            var entries = new List<CargoEntry>();
            foreach (UnitDefinition d in addDefs)
                if ((!onlyDrops || d.IsAirdroppable)) entries.Add(EntryOf(d));
            addLines = ListPlan.Lines(ListPlan.Listed(entries, cargoFilter, cargoByWeight ? ListOrder.Strength : ListOrder.Name), cargoFilter, sections: false);
            if (under != null)
            {
                int now = addLines.FindIndex(l => l.entry is CargoEntry e && e.def == under.def);
                if (now >= 0) addScroll = now - at;
            }
            LayOutCargoWords(ListPlan.GroupCounts(addDefs.ConvertAll(EntryOf), new ListFilter(), cargoGroups.Length),
                ListPlan.GroupCounts(entries, cargoFilter, cargoGroups.Length));
        }

        /// <summary>Under the search: airdrop and the order, then the groups, as many on a line as fit. One in which the
        /// search or the filter finds nothing is faint.</summary>
        private static void LayOutCargoWords(int[] whole, int[] counts)
        {
            float y = CargoBodyY + C.ButtonH + 10f, right = CargoRX + CargoRW;
            dropOnly.Place(CargoRX, y, dropOnly.Say("Airdrop only"));
            float w = cargoSort.Say(cargoByWeight ? "By weight" : "By name");
            cargoSort.Place(right - w, y, w);
            y += C.ChipH;

            int total = 0;
            foreach (int n in counts) total += n;
            float x = CargoRX;
            for (int i = -1; i < cargoGroups.Length; i++)
            {
                ListWord word = i < 0 ? everyCargo : cargoGroups[i];
                int n = i < 0 ? total : counts[i];
                if (i >= 0 && whole[i] == 0 && i != cargoFilter.Group) { word.Hide(); continue; }
                word.none = n == 0;
                string name = i < 0 ? "All" : CargoGroups.Names[i];
                w = word.Say(word.none ? name : $"{name} {S.DimTag}{n}</color>");
                if (x + w > right) { x = CargoRX; y += C.ChipH; }
                word.Place(x, y, w);
                x += w;
            }
            addsY = y + C.ChipH + 8f;
        }

        private static float AddH(int line) => addLines[line].entry == null ? C.HeadingH : CargoRowH;

        /// <summary>How far the list scrolls, in lines: to where the last one is whole.</summary>
        private static int MaxAddScroll()
        {
            float room = addRows.sizeDelta.y;
            int first = addLines.Count;
            while (first > 0 && room >= AddH(first - 1)) room -= AddH(--first);
            return first;
        }

        private static void DrawAdds(CargoManagerUI ui)
        {
            dropOnly.Paint(onlyDrops);
            cargoSort.Paint(false);
            everyCargo.Paint(cargoFilter.Group < 0);
            for (int g = 0; g < cargoGroups.Length; g++) cargoGroups[g].Paint(cargoFilter.Group == g);

            bool none = addLines.Count == 0;
            if (addEmpty.gameObject.activeSelf != none) addEmpty.gameObject.SetActive(none);
            if (none) Ui.SetText(addEmpty, addDefs.Count > 0 ? "No units match" : "Nothing else fits, or this base has no vehicle depot.");
            int most = MaxAddScroll();
            if (Input.mouseScrollDelta.y != 0f && RectTransformUtility.RectangleContainsScreenPoint(addRows, Input.mousePosition, null))
                addScroll -= (int)Mathf.Sign(Input.mouseScrollDelta.y) * 2;
            addScroll = Mathf.Clamp(addScroll, 0, most);
            float view = addRows.sizeDelta.y;
            if (addBar.gameObject.activeSelf != most > 0) addBar.gameObject.SetActive(most > 0);
            if (most > 0)
            {
                MenuKit.Move((RectTransform)addBar.transform, CargoRX + CargoRW + 14f, addsY, 8f, view);
                addBar.size = (float)(addLines.Count - most) / addLines.Count;
                addBar.SetValueWithoutNotify(1f - (float)addScroll / most);
            }

            var requested = F<Dictionary<VehicleDefinition, int>>(ui, "requestedVehicles");
            var airbase = F<Airbase>(ui, "airbase");
            FactionHQ hq = airbase != null ? airbase.CurrentHQ : null;
            bool checkSupply = GameManager.gameState != GameState.Editor && hq != null && !hq.ignoreCargoSupply;

            int r = 0;
            float y = 0f;
            for (int i = addScroll; i < addLines.Count && y + AddH(i) <= view; i++, r++)
            {
                if (r >= adds.Count) adds.Add(MakeAddRow(r));
                CargoRow row = adds[r];
                if (!row.rt.gameObject.activeSelf) row.rt.gameObject.SetActive(true);
                row.index = i;
                row.rt.anchoredPosition = new Vector2(0f, -y);
                y += AddH(i);
                UnitDefinition d = (addLines[i].entry as CargoEntry)?.def;
                bool isHead = d == null;
                if (row.unitPart.activeSelf == isHead) row.unitPart.SetActive(!isHead);
                if (row.head.gameObject.activeSelf != isHead) row.head.gameObject.SetActive(isHead);
                row.bg.color = row.hit.hover && !isHead ? S.Hover : Color.clear;
                if (isHead)
                {
                    row.def = null;
                    Ui.SetText(row.head, CargoGroups.Names[addLines[i].section]);
                    continue;
                }
                Show(row, d);
                Ui.SetText(row.mass, UnitConverter.WeightReading(d.mass));
                string supply = "";
                if (checkSupply && d is VehicleDefinition v)
                {
                    int taken = requested != null && requested.TryGetValue(v, out int t) ? t : 0;
                    supply = $"{hq.GetVehicleSupplyRemaining(v) - taken} left";
                }
                else if (HasPrice(d)) supply = UnitConverter.ValueReading(d.value);
                Ui.SetText(row.extra, supply);
                Ui.SetText(row.drop, d.IsAirdroppable ? "Airdrop" : "");
            }
            for (; r < adds.Count; r++)
                if (adds[r].rt.gameObject.activeSelf) adds[r].rt.gameObject.SetActive(false);
        }

        // ---------- building ----------

        private static void BuildCargo(Transform t)
        {
            cargoRoot = C.Panel(t, "CargoEditor", WListX, C.PanelY, CargoW, CargoH);

            // head
            cargoTitle = S.Label(cargoRoot, "Title", Fc.TextMedium, C.Title, S.White, CargoPad, HeadY, 660, C.HeadingH);
            S.CutLine(cargoTitle);
            ShrinkToFit(cargoTitle, 22f);
            cargoWeight = S.Label(cargoRoot, "Weight", Fc.TextBold, C.Reading, S.White, CargoW - CargoPad - 340, HeadY, 340, C.HeadingH, 0f, TextAlignmentOptions.MidlineRight);
            cargoWeight.richText = true;
            MenuKit.Box(cargoRoot, "MassTrack", CargoPad, HeadY + C.HeadingH + 12f, CargoW - 2f * CargoPad, 4, S.Line);
            massFill = MenuKit.Box(cargoRoot, "MassFill", CargoPad, HeadY + C.HeadingH + 12f, 0, 4, S.White);

            // left: the bay floor
            const float bodyH = CargoBodyH;
            Image area = MenuKit.Box(cargoRoot, "Bay", CargoPad, CargoBodyY, BayAreaW, bodyH, S.Inset);
            bayArea = area.rectTransform;
            Caption(bayArea, "Bay", 0, 8, BayAreaW, TextAlignmentOptions.Center);
            Image floor = Ui.Image(bayArea, "Floor", MenuKit.A(S.White, 0.05f));
            floor.raycastTarget = false;
            bayBounds = floor.rectTransform;
            Vector2 top = new Vector2(0.5f, 1);
            Ui.Place(bayBounds, top, top, Vector2.zero, new Vector2(100, 100));
            bayDims = S.Label(bayArea, "Dims", Fc.Text, 25, S.Dim, 0, bodyH - 36, BayAreaW, 28, 0f, TextAlignmentOptions.Center);

            // right: what can go in, with the search and the filters over it; what is loaded stands at the bottom (DrawLoaded)
            cargoSearch = SearchField(cargoRoot, "CargoSearch", CargoRX, CargoBodyY, CargoRW, C.ButtonH, "Search every unit that fits", C.Reading, clear: true);
            cargoSearch.onValueChanged.AddListener(q => { cargoFilter.Search(q); Relist(); });
            dropOnly = new ListWord(cargoRoot, "AirdropOnly", () => { onlyDrops = !onlyDrops; Relist(); });
            cargoSort = new ListWord(cargoRoot, "CargoSort", () => { cargoByWeight = !cargoByWeight; Relist(); });
            everyCargo = new ListWord(cargoRoot, "AllCargo", () => { cargoFilter.ShowGroup(-1); Relist(); });
            for (int i = 0; i < cargoGroups.Length; i++)
            {
                int g = i;
                cargoGroups[i] = new ListWord(cargoRoot, "CargoGroup" + i, () => PickCargoGroup(g));
            }
            addRows = MenuKit.TL(cargoRoot, "AddRows", CargoRX, CargoBodyY, CargoRW, 100f);
            addRows.gameObject.AddComponent<RectMask2D>();
            addBar = MakeScrollbar(cargoRoot, "AddBar", 0, 0, 100f);
            addBar.onValueChanged.AddListener(v => addScroll = Mathf.RoundToInt((1f - v) * MaxAddScroll()));
            addEmpty = S.Label(addRows, "Empty", Fc.Text, C.Caption, S.Dim, 12, 8, CargoRW - 24, 90, 0f, TextAlignmentOptions.TopLeft);
            addEmpty.enableWordWrapping = true;

            loadedTitle = Caption(cargoRoot, "Loaded", 0, 0, 200);
            loadedCount = S.Label(cargoRoot, "LoadedCount", Fc.TextMedium, C.Caption, S.Dim, 0, 0, 100, 36, 0f, TextAlignmentOptions.MidlineRight);
            loadedRows = MenuKit.TL(cargoRoot, "LoadedRows", CargoRX, CargoBodyY, CargoRW, CargoRowH);
            loadedEmpty = S.Label(loadedRows, "Empty", Fc.Text, C.Caption, S.Dim, 12, 0, CargoRW - 24, CargoRowH);
            loadedEmpty.text = "Nothing loaded. Pick units above.";

            // foot
            const float fh = C.ButtonH, fy = CargoH - CargoPad - fh;
            arrangeBtn = MakeBtn(cargoRoot, "Arrange", CargoPad, fy, fh, "Arrange", false, ArrangeCargo, BayAreaW, C.Label);
            clearBtn = MakeBtn(cargoRoot, "Clear", CargoRX, fy, fh, "Clear all", false, ClearAll, size: C.Label, padding: 24f);
            doneBtn = MakeBtn(cargoRoot, "Done", 0, fy, fh, "Done", false, CloseCargo, 180f, C.Label);
            MenuKit.Move(doneBtn.rt, CargoW - CargoPad - 180f, fy, 180f, fh);
            cargoRoot.gameObject.SetActive(false);
        }

        private static void MakeBayRect(int i)
        {
            Image img = Ui.Image(bayBounds, "Unit" + i, MenuKit.A(S.Blue, 0.32f));
            img.raycastTarget = false;
            Ui.Place(img.rectTransform, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, 10));
            S.Outline(img.rectTransform, MenuKit.A(S.Blue, 0.8f));
            var label = S.Label(img.rectTransform, "Name", Fc.Text, BayName, S.White, 0, 0, 10, 10, 0f, TextAlignmentOptions.Center);
            Ui.Fill(label.rectTransform, 2, 0, 2, 0);
            ShrinkToFit(label, BayNameMin);
            bayRects.Add(img);
            bayLabels.Add(label);
        }

        private static CargoRow Row(RectTransform parent, string name, int r)
        {
            var row = new CargoRow();
            row.bg = MenuKit.Box(parent, name + r, 0, r * CargoRowH, CargoRW, CargoRowH, Color.clear);
            row.rt = row.bg.rectTransform;
            row.hit = MenuKit.Hit(row.bg, null);
            return row;
        }

        private static CargoRow MakeLoadedRow(int r)
        {
            CargoRow row = Row(loadedRows, "Loaded", r);
            row.name = Cut(row.rt, "Name", Fc.Text, C.Reading, S.White, CargoNameX, 0, CargoRW - CargoNameX - 272, CargoRowH);
            ShrinkToFit(row.name, 20f);
            row.icon = MenuKit.Picture(row.rt, "Icon", CargoIconX, (CargoRowH - CargoIcon) / 2f, CargoIcon, CargoIcon, S.Body);
            row.extra = S.Label(row.rt, "Count", Fc.TextBold, C.Reading, S.White, CargoRW - 262, 0, 58, CargoRowH, 0f, TextAlignmentOptions.MidlineRight);
            row.mass = Cut(row.rt, "Mass", Fc.Text, 28, S.Dim, CargoRW - 196, 0, 134, CargoRowH, TextAlignmentOptions.MidlineRight);
            row.minus = MakeBtn(row.rt, "Remove", CargoRW - 56, 8, 48, "-", false, () => RemoveOne(row.index), 48f, C.Reading);
            return row;
        }

        /// <summary>A line of the list: a unit, or the name of a group.</summary>
        private static CargoRow MakeAddRow(int r)
        {
            CargoRow row = Row(addRows, "Add", r);
            row.hit.click = () => AddUnit(row.def); // a heading has none
            row.head = S.Label(row.rt, "Group", Fc.Text, C.Caption, S.Dim, 12, 0, 500, C.HeadingH);
            RectTransform unit = MenuKit.TL(row.rt, "Unit", 0, 0, CargoRW, CargoRowH);
            row.unitPart = unit.gameObject;
            row.icon = MenuKit.Picture(unit, "Icon", CargoIconX, (CargoRowH - CargoIcon) / 2f, CargoIcon, CargoIcon, S.Body);
            // Columns from the right: mass, supply, "Airdrop". The name gets the rest and shrinks to fit: at its smallest
            // it holds the pack's longest, "HLT Hypersonic Nuclear Missile Launcher".
            const float massX = CargoRW - 12f - 98f, supplyX = massX - 6f - 100f, dropW = 90f, dropX = supplyX - 6f - dropW;
            row.name = Cut(unit, "Name", Fc.Text, C.Reading, S.White, CargoNameX, 0, dropX - 8f - CargoNameX, CargoRowH);
            ShrinkToFit(row.name, 26f);
            row.drop = S.Label(unit, "Airdrop", Fc.Text, 26f, S.Dim, dropX, 0, dropW, CargoRowH, 0f, TextAlignmentOptions.MidlineRight);
            row.extra = S.Label(unit, "Supply", Fc.Text, 26, S.Dim, supplyX, 0, 100, CargoRowH, 0f, TextAlignmentOptions.MidlineRight);
            row.mass = Cut(unit, "Mass", Fc.Text, 26, S.Dim, massX, 0, 98, CargoRowH, TextAlignmentOptions.MidlineRight);
            return row;
        }
    }
}
