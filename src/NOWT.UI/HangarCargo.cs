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
    /// units back in, in the order that gives the wanted places.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float CargoW = 960f, CargoH = C.PanelMost, CargoPad = 20f, CargoFootH = C.ButtonH + 40f;
        private const float CargoBodyY = 76f, BayAreaW = 250f, CargoRowH = 52f, CargoSecH = 40f;
        private const float BayName = 18f, BayNameMin = 14f; // unit codes on the bay floor
        private const int LoadedRows = 6; // more kinds than this scroll
        private const float SlotCargoW = 92f, SlotCargoH = 38f;
        private const float CargoRX = CargoPad + BayAreaW + 20f, CargoRW = CargoW - CargoRX - CargoPad;
        private const string CourierOverlay = "CourierOverlay"; // the name the Courier mod gives its organizer
        private static readonly Color CargoRed = S.Red;

        private static RectTransform cargoRoot, bayArea, bayBounds, loadedRows, addRows;
        private static Image massFill;
        private static TextMeshProUGUI cargoTitle, cargoWeight, bayDims, loadedCount, loadedEmpty, addCount, addEmpty;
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
        private static readonly List<UnitDefinition> addDefs = new List<UnitDefinition>();

        private class CargoRow
        {
            public RectTransform rt;
            public Image bg, chip;
            public TextMeshProUGUI name, mass, extra;
            public SBtn minus;
            public Hit hit;
            public int index;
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
            s.cargo = MakeBtn(s.rt, "Cargo", 0, 0, SlotCargoH, "LOAD", true, () => OpenCargo(s), SlotCargoW, 17f, 0.02f);
            s.units = S.Label(s.rt, "Units", Fc.Wide, 15, S.Dim, 0, 3, 116, CardStripH - 2, 0.1f, TextAlignmentOptions.MidlineRight);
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
            float right = CardW - 6f;
            if (!cargo) return right;
            if (showUnits)
            {
                Ui.SetText(s.units, $"{n} UNIT{(n == 1 ? "" : "S")}");
                s.units.rectTransform.anchoredPosition = new Vector2(stripRight - 118f, -3f);
                stripRight -= 122f;
            }
            float body = cardH - CardStripH, h = Mathf.Min(SlotCargoH, body - 6f);
            right -= SlotCargoW;
            MenuKit.Move(s.cargo.rt, right, CardStripH + (body - h) / 2f, SlotCargoW, h);
            s.cargo.label.rectTransform.sizeDelta = new Vector2(SlotCargoW, h);
            Ui.SetText(s.cargo.label, n > 0 ? "EDIT" : "LOAD");
            s.cargo.fill = cargoSel == s.sel && cargoRoot.gameObject.activeSelf ? 0.3f : 0f;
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
            addScroll = 0; loadedScroll = 0; cargoNoteUntil = 0f;
            Toggle(sel);
        }

        /// <summary>Closes the game's cargo editor if it is open (DONE, another pylon, another step, leaving the hangar).</summary>
        private static void CloseCargo()
        {
            if (menu != null && FindOpenCargo(out WeaponSelector cur, out _)) Toggle(cur);
            if (cargoRoot != null) cargoRoot.gameObject.SetActive(false);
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
        private static void AddUnit(int i)
        {
            UnitCargo uc = cargoUi != null ? cargoUi.GetUnitCargo() : null;
            if (uc == null || i < 0 || i >= addDefs.Count) return;
            UnitDefinition unit = addDefs[i];
            try
            {
                if (cargoUi.TryAddToCargo(unit)) { cargoNoteUntil = 0f; return; }
                var before = new List<UnitDefinition>(uc.GetCargoDefinitions());
                var with = new List<UnitDefinition>(before) { unit };
                int[] order = BestOrder(uc, with);
                if (order == null) Note("NO ROOM FOR IT");
                else if (ReloadOr(uc, InOrder(with, order), before)) Note("REARRANGED TO FIT");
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
                if (SameOrder(before, after)) Note("ALREADY TIGHT");
                else if (ReloadOr(uc, after, before)) Note("REARRANGED");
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
            Ui.SetText(cargoTitle, slot != null ? "CARGO · " + slot.label.text : "CARGO");
            CargoLimits lim = uc.CargoLimits;
            Ui.SetText(cargoWeight, $"{UnitConverter.WeightReading(uc.currentMass)} <color=#{Hex(S.Dim)}>/ {UnitConverter.WeightReading(lim.massLimit)}</color>");
            float frac = lim.massLimit > 0f ? Mathf.Clamp01(uc.currentMass / lim.massLimit) : 0f;
            massFill.rectTransform.sizeDelta = new Vector2((CargoW - 2f * CargoPad) * frac, 4f);
            massFill.color = frac > 0.95f ? CargoRed : S.Gold;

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
            DrawBay(uc);
            DrawLoaded(total);

            // what can go in: the game's own list (fits the bay and the weight left, and the base can supply it)
            addDefs.Clear();
            var avail = F<List<UnitDefinition>>(ui, "availableUnitList");
            if (avail != null) addDefs.AddRange(avail);
            addDefs.Sort((a, b) => b.mass.CompareTo(a.mass)); // heaviest first: tanks above jeeps
            if (Input.mouseScrollDelta.y != 0f && RectTransformUtility.RectangleContainsScreenPoint(addRows, Input.mousePosition, null))
                addScroll -= (int)Mathf.Sign(Input.mouseScrollDelta.y);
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
            bayDims.color = note ? S.Gold : S.Dim;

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
                    img.color = lit ? MenuKit.A(S.Gold, 0.55f) : MenuKit.A(S.Blue, 0.32f);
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
                Ui.SetText(row.name, d.unitName);
                Ui.SetText(row.extra, $"x{loadedCounts[i]}");
                Ui.SetText(row.mass, UnitConverter.WeightReading(d.mass * loadedCounts[i]));
                bool hover = row.hit.hover || row.minus.hit.hover;
                if (hover) hoverLoaded = i;
                row.bg.color = hover ? MenuKit.A(S.White, 0.07f) : Color.clear;
                Paint(row.minus, true);
            }
        }

        private static void DrawAdds(CargoManagerUI ui)
        {
            Ui.SetText(addCount, addDefs.Count.ToString());
            bool none = addDefs.Count == 0;
            if (addEmpty.gameObject.activeSelf != none) addEmpty.gameObject.SetActive(none);
            int visible = Mathf.Max(1, Mathf.FloorToInt(addRows.rect.height / CargoRowH));
            addScroll = Mathf.Clamp(addScroll, 0, Mathf.Max(0, addDefs.Count - visible));

            var requested = F<Dictionary<VehicleDefinition, int>>(ui, "requestedVehicles");
            var airbase = F<Airbase>(ui, "airbase");
            FactionHQ hq = airbase != null ? airbase.CurrentHQ : null;
            bool checkSupply = GameManager.gameState != GameState.Editor && hq != null && !hq.ignoreCargoSupply;

            int r = 0;
            for (int i = addScroll; i < addDefs.Count && r < visible; i++, r++)
            {
                if (r >= adds.Count) adds.Add(MakeAddRow(r));
                CargoRow row = adds[r];
                if (!row.rt.gameObject.activeSelf) row.rt.gameObject.SetActive(true);
                row.index = i;
                UnitDefinition d = addDefs[i];
                Ui.SetText(row.name, d.unitName);
                Ui.SetText(row.mass, UnitConverter.WeightReading(d.mass));
                string supply = "";
                if (checkSupply && d is VehicleDefinition v)
                {
                    int taken = requested != null && requested.TryGetValue(v, out int t) ? t : 0;
                    supply = $"{hq.GetVehicleSupplyRemaining(v) - taken} LEFT";
                }
                else if (HasPrice(d)) supply = UnitConverter.ValueReading(d.value);
                Ui.SetText(row.extra, supply);
                bool drop = d.IsAirdroppable;
                if (row.chip.gameObject.activeSelf != drop) row.chip.gameObject.SetActive(drop);
                row.bg.color = row.hit.hover ? MenuKit.A(S.White, 0.07f) : Color.clear;
            }
            for (; r < adds.Count; r++)
                if (adds[r].rt.gameObject.activeSelf) adds[r].rt.gameObject.SetActive(false);
        }

        // ---------- building ----------

        private static void BuildCargo(Transform t)
        {
            cargoRoot = C.Panel(t, "CargoEditor", WListX, C.PanelY, CargoW, CargoH);

            // head
            cargoTitle = S.Label(cargoRoot, "Title", Fc.Wide, C.Label, S.Gold, CargoPad, 14, 560, 32, 0.04f);
            cargoTitle.overflowMode = TextOverflowModes.Ellipsis;
            ShrinkToFit(cargoTitle, 16f);
            cargoWeight = S.Label(cargoRoot, "Weight", Fc.TextBold, C.Reading, S.White, CargoW - CargoPad - 320, 14, 320, 32, 0f, TextAlignmentOptions.MidlineRight);
            cargoWeight.richText = true;
            MenuKit.Box(cargoRoot, "MassTrack", CargoPad, 56, CargoW - 2f * CargoPad, 4, S.Line);
            massFill = MenuKit.Box(cargoRoot, "MassFill", CargoPad, 56, 0, 4, S.Gold);

            // left: the bay floor
            const float bodyH = CargoH - CargoBodyY - CargoFootH;
            Image area = MenuKit.Box(cargoRoot, "Bay", CargoPad, CargoBodyY, BayAreaW, bodyH, S.Inset);
            bayArea = area.rectTransform;
            Caption(bayArea, "BAY", 0, 10, BayAreaW, TextAlignmentOptions.Center);
            Image floor = Ui.Image(bayArea, "Floor", MenuKit.A(S.White, 0.05f));
            floor.raycastTarget = false;
            bayBounds = floor.rectTransform;
            Vector2 top = new Vector2(0.5f, 1);
            Ui.Place(bayBounds, top, top, Vector2.zero, new Vector2(100, 100));
            S.Outline(bayBounds, S.Edge);
            bayDims = S.Label(bayArea, "Dims", Fc.Text, 25, S.Dim, 0, bodyH - 36, BayAreaW, 28, 0f, TextAlignmentOptions.Center);

            // right: loaded, then what can be added
            float y = CargoBodyY;
            loadedCount = Section(cargoRoot, "LOADED", y);
            y += CargoSecH;
            loadedRows = MenuKit.TL(cargoRoot, "LoadedRows", CargoRX, y, CargoRW, LoadedRows * CargoRowH);
            loadedEmpty = S.Label(loadedRows, "Empty", Fc.Text, 28, S.Dim, 12, 0, CargoRW - 24, CargoRowH);
            loadedEmpty.text = "Nothing loaded. Pick units below.";
            y += LoadedRows * CargoRowH + 16f;
            addCount = Section(cargoRoot, "ADD", y);
            y += CargoSecH;
            addRows = MenuKit.TL(cargoRoot, "AddRows", CargoRX, y, CargoRW, CargoBodyY + bodyH - y);
            addRows.gameObject.AddComponent<RectMask2D>();
            addEmpty = S.Label(addRows, "Empty", Fc.Text, 28, S.Dim, 12, 8, CargoRW - 24, 90, 0f, TextAlignmentOptions.TopLeft);
            addEmpty.enableWordWrapping = true;
            addEmpty.text = "Nothing else fits, or this base has no vehicle depot.";

            // foot
            const float fh = C.ButtonH, fy = CargoH - CargoPad - fh;
            arrangeBtn = MakeBtn(cargoRoot, "Arrange", CargoPad, fy, fh, "ARRANGE", false, ArrangeCargo, BayAreaW, C.Label, 0.04f);
            clearBtn = MakeBtn(cargoRoot, "Clear", CargoRX, fy, fh, "CLEAR ALL", false, ClearAll, size: C.Label, spacing: 0.04f, padding: 24f);
            doneBtn = MakeBtn(cargoRoot, "Done", 0, fy, fh, "DONE", true, CloseCargo, 180f, C.Label, 0.04f);
            MenuKit.Move(doneBtn.rt, CargoW - CargoPad - 180f, fy, 180f, fh);
            cargoRoot.gameObject.SetActive(false);
        }

        /// <summary>A heading over one of the lists: label, count at the right, a rule under them.</summary>
        private static TextMeshProUGUI Section(Transform parent, string label, float y)
        {
            Caption(parent, label, CargoRX + 12, y + 4, 200);
            NeonRule.Add(parent, CargoRX, y + CargoSecH - 6, CargoRW);
            return S.Label(parent, label + "Count", Fc.Wide, C.Caption, S.Dim, CargoRX + CargoRW - 112, y + 4, 100, 24, 0.1f, TextAlignmentOptions.MidlineRight);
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
            row.name = Cut(row.rt, "Name", Fc.Text, C.Reading, S.White, 12, 0, CargoRW - 12 - 272, CargoRowH);
            ShrinkToFit(row.name, 20f);
            row.extra = S.Label(row.rt, "Count", Fc.TextBold, C.Reading, S.Gold, CargoRW - 262, 0, 58, CargoRowH, 0f, TextAlignmentOptions.MidlineRight);
            row.mass = Cut(row.rt, "Mass", Fc.Text, 28, S.Dim, CargoRW - 196, 0, 134, CargoRowH, TextAlignmentOptions.MidlineRight);
            row.minus = MakeBtn(row.rt, "Remove", CargoRW - 50, 6, 40, "-", false, () => RemoveOne(row.index), 40f, 20f, 0f);
            return row;
        }

        private static CargoRow MakeAddRow(int r)
        {
            CargoRow row = Row(addRows, "Add", r);
            row.hit.click = () => AddUnit(row.index);
            // Columns from the right: mass, supply, AIRDROP. The name gets the rest and shrinks to fit: at its smallest
            // it holds the pack's longest, "HLT Hypersonic Nuclear Missile Launcher".
            const float massX = CargoRW - 12f - 98f, supplyX = massX - 6f - 100f, chipW = 100f, chipX = supplyX - 6f - chipW;
            row.name = Cut(row.rt, "Name", Fc.Text, C.Reading, S.White, 12, 0, chipX - 8f - 12f, CargoRowH);
            ShrinkToFit(row.name, C.Caption);
            row.chip = MenuKit.Box(row.rt, "Airdrop", chipX, 11, chipW, CargoRowH - 22, MenuKit.A(S.Blue, 0.2f));
            S.Label(row.chip.rectTransform, "T", Fc.Wide, 13, S.Blue, 0, 0, chipW, CargoRowH - 22, 0.06f, TextAlignmentOptions.Center).text = "AIRDROP";
            row.extra = S.Label(row.rt, "Supply", Fc.Text, 24, S.Dim, supplyX, 0, 100, CargoRowH, 0f, TextAlignmentOptions.MidlineRight);
            row.mass = Cut(row.rt, "Mass", Fc.Text, 26, S.Dim, massX, 0, 98, CargoRowH, TextAlignmentOptions.MidlineRight);
            return row;
        }
    }
}
