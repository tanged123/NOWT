using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Custom cargo (Nuclear Option 0.35) on the hangar screen. A cargo mount ("Custom Cargo") carries units the
    /// player picks in the game's cargo editor (CargoManagerUI), which lives in the loadout panel this screen hides.
    /// The game's editor still does the work: LOAD on the slot calls the game's own WeaponSelector.ManageCargo, which
    /// opens the (hidden) editor, works out which units fit and what the base can supply, and turns the camera to the
    /// cargo bay. This panel draws that editor's state in NOWT's style and calls its methods: TryAddToCargo to load a
    /// unit, ClearCargo to empty the bay, ManageCargo again to close. Taking one unit out (which the game has no
    /// button for) empties the bay and loads the rest back in order.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float CargoW = 700f, CargoH = 520f, CargoHeadH = 34f, CargoPad = 12f, CargoFootH = 44f;
        private const float BayAreaW = 190f, CargoRowH = 28f, CargoSecH = 24f;
        private const int LoadedRows = 4;
        private const float SlotCargoW = 50f; // more kinds than this scroll
        private static readonly float CargoRX = CargoPad + BayAreaW + 16f;
        private static readonly float CargoRW = CargoW - CargoRX - CargoPad;
        private static readonly Color CargoBg = new Color(14 / 255f, 18 / 255f, 22 / 255f, 0.96f);

        private static RectTransform cargoRoot, bayArea, bayBounds, loadedRows, addRows;
        private static Image cargoBlocker, massFill;
        private static TextMeshProUGUI cargoTitle, cargoWeight, bayDims, loadedCount, loadedEmpty, addCount, addEmpty;
        private static Btn clearBtn, doneBtn;
        private static readonly List<Image> bayRects = new List<Image>();
        private static readonly List<TextMeshProUGUI> bayLabels = new List<TextMeshProUGUI>();
        private static readonly List<CargoRow> loaded = new List<CargoRow>();
        private static readonly List<CargoRow> adds = new List<CargoRow>();
        private static int addScroll, loadedScroll, hoverLoaded = -1;

        // what the panel shows this frame (rebuilt each frame while it is open)
        private static WeaponSelector cargoSel;
        private static CargoManagerUI cargoUi;
        private static readonly List<UnitDefinition> loadedDefs = new List<UnitDefinition>();
        private static readonly List<int> loadedCounts = new List<int>();
        private static readonly List<UnitDefinition> addDefs = new List<UnitDefinition>();

        private class CargoRow
        {
            public RectTransform rt;
            public Image bg, bar, chip;
            public TextMeshProUGUI name, mass, extra, chipText;
            public Btn minus;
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

        /// <summary>A LOAD / EDIT button in the slot's body, right of the mount name, and the unit count in its head.</summary>
        private static void MakeSlotCargo(Slot s)
        {
            s.cargo = MakeBtn(s.rt, "Cargo", 0, 0, SlotCargoW, 26, new Color(1f, 181 / 255f, 71 / 255f, 0.16f),
                new Color(1f, 181 / 255f, 71 / 255f, 0.32f), new Color(1, 1, 1, 0.06f), () => OpenCargo(s.sel));
            Vector2 br = new Vector2(1, 0);
            Ui.Place(s.cargo.rt, br, br, new Vector2(-8f, (SlotH - 24f - 26f) / 2f), new Vector2(SlotCargoW, 26f));
            s.cargo.label = Text(s.cargo.rt, "Label", 12, Ui.Amber, TextAlignmentOptions.Center, 0, 0, SlotCargoW, 26);
            s.cargo.rt.gameObject.SetActive(false);
            s.units = Ui.Label(s.head.rectTransform, "Units", 11, Ui.CDim, TextAlignmentOptions.MidlineRight, bold: true);
            Ui.Fill(s.units.rectTransform, 0, 0, 10, 0);
            s.units.gameObject.SetActive(false);
        }

        private static void DrawSlotCargo(Slot s, bool usable)
        {
            bool cargo = s.sel != null && usable && HasCargo(s.sel);
            if (s.cargo.rt.gameObject.activeSelf != cargo) s.cargo.rt.gameObject.SetActive(cargo);
            int n = cargo ? CargoUnits(s.sel) : 0;
            bool showUnits = cargo && n > 0;
            if (s.units.gameObject.activeSelf != showUnits) s.units.gameObject.SetActive(showUnits);
            // the mount name stops short of the button
            float right = cargo ? 8f + SlotCargoW + 6f : 8f;
            if (!Mathf.Approximately(s.value.rectTransform.offsetMax.x, -right)) Ui.Fill(s.value.rectTransform, 12, 24, right, 0);
            if (!cargo) return;
            bool open = cargoSel == s.sel && cargoRoot.gameObject.activeSelf;
            Ui.SetText(s.cargo.label, $"<cspace=0.08em>{(n > 0 ? "EDIT" : "LOAD")}</cspace>");
            s.cargo.bg.color = open ? Ui.Amber : s.cargo.hit.hover ? s.cargo.hover : s.cargo.normal;
            s.cargo.label.color = open ? Ui.CInk : Ui.Amber;
            if (showUnits)
            {
                Ui.SetText(s.units, $"<cspace=0.06em>{n} UNIT{(n == 1 ? "" : "S")}</cspace>");
                s.units.color = openSlot == slots.IndexOf(s) ? Ui.CInk : Ui.CDim;
            }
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

        /// <summary>Opens the game's cargo editor for this hardpoint (the same call as its cargo button).</summary>
        private static void OpenCargo(WeaponSelector sel)
        {
            if (sel == null || !HasCargo(sel)) return;
            CloseList();
            if (FindOpenCargo(out WeaponSelector cur, out _))
            {
                Toggle(cur);
                if (cur == sel) return; // its button again: close
            }
            addScroll = 0; loadedScroll = 0;
            Toggle(sel);
        }

        /// <summary>Closes the game's cargo editor if it is open (DONE, a click outside the panel, leaving the hangar).</summary>
        private static void CloseCargo()
        {
            if (menu != null && FindOpenCargo(out WeaponSelector cur, out _)) Toggle(cur);
            if (cargoRoot != null) cargoRoot.gameObject.SetActive(false);
            if (cargoBlocker != null) cargoBlocker.gameObject.SetActive(false);
            cargoSel = null; cargoUi = null;
        }

        /// <summary>A label that steps its font down (to min) before it cuts a long name short.</summary>
        private static void ShrinkToFit(TextMeshProUGUI t, float min)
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

        private static void AddUnit(int i)
        {
            if (cargoUi == null || i < 0 || i >= addDefs.Count) return;
            try { cargoUi.TryAddToCargo(addDefs[i]); }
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
                // Each add notifies the game: its editor redraws and recounts base supply, and the weapon selector
                // passes it on to the loadout (price, weight), as when the game's own editor adds a unit.
                if (Reload(uc, keep)) return;
                // The packer couldn't place the rest in a fresh bay: put the whole load back as it was. The same
                // units in the same order into a fresh packer land where they were before.
                Plugin.Log.LogWarning("Hangar: taking that unit out would make others no longer fit; load left as it was");
                Reload(uc, before);
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: unloading cargo: {e.Message}"); }
        }

        /// <summary>Empties the bay and loads these units in order. False if any no longer fits.</summary>
        private static bool Reload(UnitCargo uc, List<UnitDefinition> units)
        {
            uc.Clear(notify: units.Count == 0);
            bool all = true;
            foreach (UnitDefinition d in units) all &= uc.TryAddUnit(d);
            return all;
        }

        private static void ClearAll()
        {
            try { cargoUi?.ClearCargo(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: clearing cargo: {e.Message}"); }
        }

        // ---------- per frame ----------

        private static void DrawCargo()
        {
            bool open = FindOpenCargo(out WeaponSelector sel, out CargoManagerUI ui);
            if (cargoRoot.gameObject.activeSelf != open) cargoRoot.gameObject.SetActive(open);
            if (cargoBlocker.gameObject.activeSelf != open) cargoBlocker.gameObject.SetActive(open);
            cargoSel = sel; cargoUi = ui;
            if (!open) return;
            UnitCargo uc = ui.GetUnitCargo();
            if (uc == null) return;

            // place it over the cargo slot, like the weapon list
            Slot slot = slots.Find(x => x.sel == sel && x.rt.gameObject.activeSelf);
            float canvasW = Mathf.Max(1920f, ((RectTransform)root.transform).rect.width);
            float cx = slot != null ? SlotsX + slot.rt.anchoredPosition.x + slot.rt.sizeDelta.x / 2f : canvasW / 2f;
            float left = Mathf.Clamp(cx - CargoW / 2f, 8f, canvasW - CargoW - 8f);
            cargoRoot.anchoredPosition = new Vector2(left, -(SlotsY - 10f - CargoH));

            // head: title and weight
            string hp = slot != null ? slot.title.text : "";
            Ui.SetText(cargoTitle, string.IsNullOrEmpty(hp) ? "<cspace=0.08em>CARGO</cspace>" : hp);
            CargoLimits lim = uc.CargoLimits;
            Ui.SetText(cargoWeight, $"{UnitConverter.WeightReading(uc.currentMass)} <color=#{Hex(Dim)}>/ {UnitConverter.WeightReading(lim.massLimit)}</color>");
            float frac = lim.massLimit > 0f ? Mathf.Clamp01(uc.currentMass / lim.massLimit) : 0f;
            massFill.rectTransform.sizeDelta = new Vector2((CargoW - 2f * CargoPad) * frac, 3f);
            massFill.color = frac > 0.95f ? Ui.Orange : Ui.Amber;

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
            SetBtn(clearBtn, total > 0);
            SetBtn(doneBtn, true);
            doneBtn.label.color = Ui.CInk;
            clearBtn.label.color = total > 0 ? Ui.CText : Dim;
        }

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        /// <summary>
        /// The bay seen from above, as the game's editor draws it: its floor (width across, length up) and each
        /// unit where the game's packer put it. Units of the hovered LOADED row light up.
        /// </summary>
        private static void DrawBay(UnitCargo uc)
        {
            Vector3 dim = uc.CargoLimits.dimensions;
            float areaH = bayArea.rect.height - 44f; // BAY label above, dimensions below
            float scale = dim.x > 0f && dim.z > 0f ? Mathf.Min((BayAreaW - 16f) / dim.x, areaH / dim.z) : 1f;
            Vector2 size = new Vector2(dim.x * scale, dim.z * scale);
            bayBounds.sizeDelta = size;
            bayBounds.anchoredPosition = new Vector2(0f, -(22f + (areaH - size.y) / 2f));
            Ui.SetText(bayDims, $"{dim.x:0.0} x {dim.z:0.0} x {dim.y:0.0} m");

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
                    img.color = lit ? new Color(1f, 181 / 255f, 71 / 255f, 0.55f) : Blue.WithAlphaC(0.32f);
                    TextMeshProUGUI label = bayLabels[n];
                    bool fits = r.height * scale >= 16f && r.width * scale >= 28f;
                    if (label.gameObject.activeSelf != fits) label.gameObject.SetActive(fits);
                    if (fits) Ui.SetText(label, Short(units[n]));
                }
            }
            for (int i = n; i < bayRects.Count; i++)
                if (bayRects[i].gameObject.activeSelf) bayRects[i].gameObject.SetActive(false);
        }

        private static string Short(UnitDefinition d) => string.IsNullOrEmpty(d.code) ? d.unitName : d.code;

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
                row.bg.color = hover ? new Color(1, 1, 1, 0.08f) : Color.clear;
                row.bar.color = hover ? Ui.Amber : Color.clear;
                row.minus.bg.color = row.minus.hit.hover ? Ui.Orange.WithAlphaC(0.45f) : new Color(1, 1, 1, 0.08f);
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
                Ui.SetText(row.extra, supply);
                bool drop = d.IsAirdroppable;
                if (row.chip.gameObject.activeSelf != drop) row.chip.gameObject.SetActive(drop);
                row.bg.color = row.hit.hover ? new Color(1, 1, 1, 0.10f) : Color.clear;
                row.bar.color = row.hit.hover ? Blue : Color.clear;
            }
            for (; r < adds.Count; r++)
                if (adds[r].rt.gameObject.activeSelf) adds[r].rt.gameObject.SetActive(false);
        }

        // ---------- building ----------

        private static void BuildCargo(Transform t)
        {
            // full-screen click catcher: a click outside the panel closes the editor (the cargo bay view stays clear)
            cargoBlocker = Ui.Image(t, "CargoBlocker", Color.clear);
            Ui.Fill(cargoBlocker.rectTransform);
            cargoBlocker.raycastTarget = true;
            cargoBlocker.gameObject.AddComponent<Hit>().click = CloseCargo;
            cargoBlocker.gameObject.SetActive(false);

            Image bg = Box(t, "CargoEditor", 0, 0, CargoW, CargoH, CargoBg);
            bg.raycastTarget = true;
            cargoRoot = bg.rectTransform;

            // head
            RectTransform head = TL(cargoRoot, "Head", 0, 0, CargoW, CargoHeadH);
            cargoTitle = Text(head, "Title", 13, Ui.CText, TextAlignmentOptions.MidlineLeft, 14, 0, 260, CargoHeadH);
            cargoWeight = Text(head, "Weight", 15, Ui.CText, TextAlignmentOptions.MidlineRight, CargoW - 14 - 300, 0, 300, CargoHeadH);
            Box(cargoRoot, "MassTrack", CargoPad, CargoHeadH, CargoW - 2f * CargoPad, 3, new Color(1, 1, 1, 0.10f));
            massFill = Box(cargoRoot, "MassFill", CargoPad, CargoHeadH, 0, 3, Ui.Amber);

            // left: the bay floor
            float bodyY = CargoHeadH + 14f, bodyH = CargoH - bodyY - CargoFootH;
            Image area = Box(cargoRoot, "Bay", CargoPad, bodyY, BayAreaW, bodyH, new Color(1, 1, 1, 0.03f));
            bayArea = area.rectTransform;
            Text(bayArea, "Label", 10, Blue, TextAlignmentOptions.MidlineLeft, 10, 4, 120, 18).text = "<cspace=0.1em>BAY</cspace>";
            Image floor = Ui.Image(bayArea, "Floor", new Color(1, 1, 1, 0.05f));
            bayBounds = floor.rectTransform;
            Vector2 top = new Vector2(0.5f, 1);
            Ui.Place(bayBounds, top, top, Vector2.zero, new Vector2(100, 100));
            Ui.Border(bayBounds, Line, 1f);
            bayDims = Ui.Label(bayArea, "Dims", 10, Ui.CDim, TextAlignmentOptions.Center);
            Vector2 bottom = new Vector2(0.5f, 0);
            Ui.Place(bayDims.rectTransform, bottom, bottom, new Vector2(0, 2), new Vector2(BayAreaW, 18));

            // right: loaded, then what can be added
            float y = bodyY;
            loadedCount = Section(cargoRoot, "LOADED", y);
            y += CargoSecH;
            loadedRows = TL(cargoRoot, "LoadedRows", CargoRX, y, CargoRW, LoadedRows * CargoRowH);
            loadedEmpty = Text(loadedRows, "Empty", 13, Dim, TextAlignmentOptions.MidlineLeft, 14, 0, CargoRW - 20, CargoRowH, bold: false);
            loadedEmpty.text = "Nothing loaded. Pick units below.";
            y += LoadedRows * CargoRowH + 10f;
            addCount = Section(cargoRoot, "ADD", y);
            y += CargoSecH;
            addRows = TL(cargoRoot, "AddRows", CargoRX, y, CargoRW, bodyY + bodyH - y);
            addRows.gameObject.AddComponent<RectMask2D>();
            addEmpty = Text(addRows, "Empty", 13, Dim, TextAlignmentOptions.TopLeft, 14, 6, CargoRW - 20, 40, bold: false);
            addEmpty.enableWordWrapping = true;
            addEmpty.text = "Nothing else fits, or this base has no vehicle depot.";

            // foot
            float fy = CargoH - CargoFootH + 8f;
            clearBtn = MakeBtn(cargoRoot, "Clear", CargoRX, fy, 110, 28, new Color(1, 1, 1, 0.08f), Ui.Orange.WithAlphaC(0.4f),
                new Color(1, 1, 1, 0.04f), ClearAll);
            clearBtn.label = Text(clearBtn.rt, "Label", 12, Ui.CText, TextAlignmentOptions.Center, 0, 0, 110, 28);
            clearBtn.label.text = "<cspace=0.08em>CLEAR ALL</cspace>";
            doneBtn = MakeBtn(cargoRoot, "Done", CargoW - CargoPad - 120, fy, 120, 28, Ui.Amber, new Color(1f, 0.82f, 0.45f, 1f),
                Ui.Amber, CloseCargo);
            doneBtn.label = Text(doneBtn.rt, "Label", 12, Ui.CInk, TextAlignmentOptions.Center, 0, 0, 120, 28);
            doneBtn.label.text = "<cspace=0.08em>DONE</cspace>";

            Ui.Border(cargoRoot, Ui.Amber, 2f);
            cargoRoot.gameObject.SetActive(false);
        }

        /// <summary>A group heading in the list style: blue label, rule, count at the right.</summary>
        private static TextMeshProUGUI Section(Transform parent, string label, float y)
        {
            RectTransform h = TL(parent, label, CargoRX, y, CargoRW, CargoSecH);
            var l = Text(h, "Label", 11, Blue, TextAlignmentOptions.MidlineLeft, 14, 0, 80, CargoSecH);
            l.text = $"<cspace=0.1em>{label}</cspace>";
            float x0 = 14f + l.GetPreferredValues(l.text).x + 10f;
            Box(h, "Rule", x0, CargoSecH / 2f, CargoRW - x0 - 60f, 1, Blue.WithAlphaC(0.25f));
            return Text(h, "Count", 11, Dim, TextAlignmentOptions.MidlineRight, CargoRW - 52, 0, 40, CargoSecH);
        }

        private static void MakeBayRect(int i)
        {
            Image img = Ui.Image(bayBounds, "Unit" + i, Blue.WithAlphaC(0.32f));
            Vector2 bl = Vector2.zero;
            Ui.Place(img.rectTransform, bl, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, 10));
            Ui.Border(img.rectTransform, Blue.WithAlphaC(0.8f), 1f);
            var label = Ui.Label(img.rectTransform, "Name", 9, Ui.CText, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(label.rectTransform, 2, 0, 2, 0);
            bayRects.Add(img);
            bayLabels.Add(label);
        }

        private static CargoRow Row(RectTransform parent, string name, int r)
        {
            var row = new CargoRow();
            row.bg = Box(parent, name + r, 0, r * CargoRowH, CargoRW, CargoRowH, Color.clear);
            row.bg.raycastTarget = true;
            row.rt = row.bg.rectTransform;
            row.hit = row.bg.gameObject.AddComponent<Hit>();
            row.bar = Box(row.rt, "Bar", 0, 0, 4, CargoRowH, Color.clear);
            return row;
        }

        private static CargoRow MakeLoadedRow(int r)
        {
            CargoRow row = Row(loadedRows, "Loaded", r);
            row.name = Text(row.rt, "Name", 15, Ui.CText, TextAlignmentOptions.MidlineLeft, 14, 0, CargoRW - 14 - 190, CargoRowH);
            ShrinkToFit(row.name, 11f);
            row.extra = Text(row.rt, "Count", 14, Ui.Amber, TextAlignmentOptions.MidlineRight, CargoRW - 186, 0, 44, CargoRowH);
            row.mass = Text(row.rt, "Mass", 13, Ui.CDim, TextAlignmentOptions.MidlineRight, CargoRW - 136, 0, 90, CargoRowH, bold: false);
            row.minus = MakeBtn(row.rt, "Remove", CargoRW - 36, 4, 28, CargoRowH - 8, new Color(1, 1, 1, 0.08f),
                Ui.Orange.WithAlphaC(0.45f), new Color(1, 1, 1, 0.04f), () => RemoveOne(row.index));
            row.minus.label = Text(row.minus.rt, "Label", 16, Ui.CText, TextAlignmentOptions.Center, 0, 0, 28, CargoRowH - 8);
            row.minus.label.text = "\u2212";
            return row;
        }

        private static CargoRow MakeAddRow(int r)
        {
            CargoRow row = Row(addRows, "Add", r);
            row.hit.click = () => AddUnit(row.index);
            // columns from the right: mass 60, supply 56, AIRDROP 60; the name gets the rest and shrinks to fit
            row.name = Text(row.rt, "Name", 15, Ui.CText, TextAlignmentOptions.MidlineLeft, 14, 0, CargoRW - 14 - 200, CargoRowH);
            ShrinkToFit(row.name, 11f);
            row.chip = Box(row.rt, "Airdrop", CargoRW - 192, 6, 60, CargoRowH - 12, Blue.WithAlphaC(0.22f));
            row.chipText = Text(row.chip.rectTransform, "T", 10, Blue, TextAlignmentOptions.Center, 0, 0, 60, CargoRowH - 12);
            row.chipText.text = "<cspace=0.06em>AIRDROP</cspace>";
            row.extra = Text(row.rt, "Supply", 12, Ui.CDim, TextAlignmentOptions.MidlineRight, CargoRW - 128, 0, 56, CargoRowH);
            row.mass = Text(row.rt, "Mass", 13, Ui.CDim, TextAlignmentOptions.MidlineRight, CargoRW - 68, 0, 60, CargoRowH, bold: false);
            return row;
        }
    }
}
