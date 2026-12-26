using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Saved loadouts (hangar canvas, HangarFlow boards 1 and 3): saved on step 3 under a name, listed for the
    /// selected aircraft under the tiles on step 1 to load or delete, before the ones that come with the aircraft. Loading sets the game's own hardpoint
    /// dropdowns the way the game applies its remembered loadout (SetValue, then UpdateWeapons and SaveDefaults),
    /// plus livery, fuel and CNO-EVIL's countermeasures. A weapon the base can't supply stays as it was.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float SavedRowH = 80f, SavedHead = 56f, SavedFoot = 24f, SavedEmptyH = 64f;
        private const int SavedMostRows = 4; // then the list scrolls
        private const float SavedLaneW = 60f; // the scroll bar's lane, right of the buttons

        private static List<SavedLoadout> saved = new List<SavedLoadout>();
        private static AircraftDefinition savedFor;
        private static int savedVersion = -1; // SavedLoadouts.Version of the list read
        private static RectTransform savedBox, savedContent;
        private static ScrollRect savedScroll;
        private static RectTransform savedLane;
        private static Image savedLaneLine;
        private static SBtn savedUp, savedDown;
        private static HudB.Caret savedUpMark, savedDownMark;
        private static TextMeshProUGUI savedSide;
        private static readonly List<SavedRow> savedRows = new List<SavedRow>();
        private static string pendingDelete;
        private static float pendingDeleteUntil, statusUntil;
        private static string status;
        private static bool statusBad;

        private class SavedRow
        {
            public RectTransform rt;
            public NeonRule rule;
            public TextMeshProUGUI name, summary, value;
            public SBtn load, delete;
            public GameObject cross;
            public SavedLoadout data;
        }

        // ---------- step 1: the list ----------

        private static void BuildSavedList(RectTransform p)
        {
            // sits at the bottom of the column, as tall as its rows (DrawSavedList); bottom-right corner cut at 45°
            savedBox = SBox(p, "SavedLoadouts", Pad, 0, S1LeftW, SavedEmptyH, 24f, 24f);
            Lbl(savedBox, "SAVED LOADOUTS", 24, 20);
            savedSide = Cut(savedBox, "Side", Fc.Text, 24, S.Dim, 300, 12, S1LeftW - 324, 40, TextAlignmentOptions.MidlineRight);
            savedScroll = Scroller(savedBox, "Rows", 0, SavedHead, S1LeftW, SavedRowH, out savedContent);
            StyleSavedBar(savedScroll.verticalScrollbar);
            BuildSavedLane(); // after the rows, whose wheel area would take the arrows' clicks
        }

        /// <summary>The scroll bar's lane (canvas, "Saved loadouts · B"): a line, and an arrow button over and under the bar.</summary>
        private static void BuildSavedLane()
        {
            savedLane = MenuKit.TL(savedBox, "Lane", S1LeftW - SavedLaneW, SavedHead, SavedLaneW, SavedRowH);
            savedLaneLine = MenuKit.Box(savedLane, "Line", 0, 0, 2, SavedRowH, S.Line);
            savedUp = MakeBtn(savedLane, "Up", 10, 10, 40, "", false, () => StepSaved(-1), 40f);
            savedDown = MakeBtn(savedLane, "Down", 10, 0, 40, "", false, () => StepSaved(1), 40f);
            savedUpMark = Arrow(savedUp.rt, 90f);
            savedDownMark = Arrow(savedDown.rt, -90f);
            savedLane.gameObject.SetActive(false);
        }

        private static HudB.Caret Arrow(Transform p, float turn)
        {
            HudB.Caret c = HudB.CaretAt(p, "Arrow", 0, 0, 10, 14);
            var mid = new Vector2(0.5f, 0.5f);
            Ui.Place(c.rectTransform, mid, mid, Vector2.zero, new Vector2(10f, 14f));
            c.rectTransform.localEulerAngles = new Vector3(0f, 0f, turn);
            c.raycastTarget = false;
            return c;
        }

        /// <summary>A gold handle, 2 in from the edges of a black track.</summary>
        private static void StyleSavedBar(Scrollbar bar)
        {
            bar.GetComponent<Image>().color = Color.clear; // still the pointer target
            Neon.Add(bar.transform, behind: true).SetFill(new Color32(0x08, 0x09, 0x0A, 255));
            Ui.Fill(bar.handleRect, 2, 2, 2, 2);
            bar.handleRect.GetComponent<Image>().color = S.Gold;
            ColorBlock cb = bar.colors;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            cb.pressedColor = Color.white;
            bar.colors = cb;
        }

        /// <summary>An arrow button: one row up or down, landing on a whole row.</summary>
        private static void StepSaved(int by)
        {
            float at = savedContent.anchoredPosition.y / SavedRowH;
            int row = by > 0 ? Mathf.FloorToInt(at + 0.01f) + 1 : Mathf.CeilToInt(at - 0.01f) - 1;
            savedScroll.StopMovement();
            savedContent.anchoredPosition = new Vector2(0f, Mathf.Clamp(row, 0, Mathf.Max(0, saved.Count - SavedMostRows)) * SavedRowH);
        }

        private static void DrawSavedLane(bool scrolls, float rowsH)
        {
            if (savedLane.gameObject.activeSelf != scrolls) savedLane.gameObject.SetActive(scrolls);
            if (!scrolls) return;
            float x = S1LeftW - SavedLaneW, at = savedContent.anchoredPosition.y;
            MenuKit.Move(savedLane, x, SavedHead, SavedLaneW, rowsH);
            savedLaneLine.rectTransform.sizeDelta = new Vector2(2f, rowsH);
            savedDown.rt.anchoredPosition = new Vector2(10f, -(rowsH - 50f));
            MenuKit.Move((RectTransform)savedScroll.verticalScrollbar.transform, x + 18f, SavedHead + 56f, 24f, rowsH - 112f);
            bool up = at > 0.5f, down = at < saved.Count * SavedRowH - rowsH - 0.5f;
            Paint(savedUp, up);
            Paint(savedDown, down);
            savedUpMark.color = up ? S.Gold : S.Faint;
            savedDownMark.color = down ? S.Gold : S.Faint;
        }

        private static float SavedHeight(int rows) => rows == 0 ? SavedEmptyH : SavedHead + Mathf.Min(rows, SavedMostRows) * SavedRowH + SavedFoot;

        /// <summary>The player's own loadouts first, then the ones that come with the aircraft.</summary>
        private static void ReadSaved(AircraftDefinition def)
        {
            saved = SavedLoadouts.Read(def);
            try { saved.AddRange(SavedLoadouts.ReadyMade(def)); }
            catch (Exception e) { Plugin.Log.LogWarning($"Ready-made loadouts of {(def != null ? def.name : "no aircraft")}: {e.Message}"); }
        }

        /// <summary>Draws the list and returns where its top edge is: it takes only the height its rows need.</summary>
        private static float DrawSavedList(AircraftDefinition def)
        {
            if (def != savedFor || savedVersion != SavedLoadouts.Version) { savedFor = def; savedVersion = SavedLoadouts.Version; ReadSaved(def); }
            if (pendingDelete != null && Time.unscaledTime > pendingDeleteUntil) pendingDelete = null;

            string code = def != null ? def.code : "";
            if (status != null && Time.unscaledTime < statusUntil)
            {
                Ui.SetText(savedSide, status);
                savedSide.color = statusBad ? S.Red : S.Gold;
            }
            else
            {
                Ui.SetText(savedSide, saved.Count > 0 ? $"for {code} · {saved.Count}" : def != null ? $"none for {code} yet, save one on step 3" : "");
                savedSide.color = S.Dim;
            }

            float rowsH = Mathf.Min(saved.Count, SavedMostRows) * SavedRowH;
            float h = SavedHeight(saved.Count), top = BodyY + BodyH - h;
            MenuKit.Move(savedBox, Pad, top, S1LeftW, h);
            savedScroll.viewport.sizeDelta = new Vector2(S1LeftW, rowsH);
            bool scrolls = saved.Count > SavedMostRows;
            DrawSavedLane(scrolls, rowsH);
            // the texts and buttons end before the lane
            float ruleW = scrolls ? S1LeftW - SavedLaneW : S1LeftW, right = scrolls ? ruleW - 16f : S1LeftW - 24f;
            savedSide.rectTransform.sizeDelta = new Vector2(right - 300f, 40f);

            for (int i = 0; i < saved.Count; i++)
            {
                if (i >= savedRows.Count) savedRows.Add(MakeSavedRow(i));
                SavedRow r = savedRows[i];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                r.rt.anchoredPosition = new Vector2(0f, -i * SavedRowH);
                r.data = saved[i];
                r.rule.rectTransform.sizeDelta = new Vector2(ruleW, 12f);
                Ui.SetText(r.name, r.data.name);
                Ui.SetText(r.summary, r.data.summary);
                Ui.SetText(r.value, r.data.value);

                // ✕, then DELETE in red to confirm; the row's texts end before the buttons
                bool ready = r.data.ReadyMade, confirm = !ready && pendingDelete == r.data.path;
                if (r.delete.rt.gameObject.activeSelf == ready) r.delete.rt.gameObject.SetActive(!ready);
                float dw = Relabel(r.delete, confirm ? "DELETE" : "");
                if (!confirm && dw != 52f) { r.delete.rt.sizeDelta = new Vector2(52f, 52f); r.delete.label.rectTransform.sizeDelta = r.delete.rt.sizeDelta; dw = 52f; }
                r.delete.tubeOverride = confirm ? S.Red : (Color?)null;
                if (r.cross.activeSelf == confirm) r.cross.SetActive(!confirm);
                float dx = right - dw;
                r.delete.rt.anchoredPosition = new Vector2(dx, -14f);
                float lx = (ready ? right : dx - 16f) - r.load.rt.sizeDelta.x;
                r.load.rt.anchoredPosition = new Vector2(lx, -14f);
                MenuKit.Move(r.value.rectTransform, lx - 16f - 150f, 0, 150f, SavedRowH);
                float tw = lx - 16f - 150f - 24f - 12f;
                r.name.rectTransform.sizeDelta = new Vector2(tw, 40f);
                r.summary.rectTransform.sizeDelta = new Vector2(tw, 32f);
                Paint(r.load, true);
                Paint(r.delete, true);
            }
            for (int i = saved.Count; i < savedRows.Count; i++)
                if (savedRows[i].rt.gameObject.activeSelf) savedRows[i].rt.gameObject.SetActive(false);
            savedContent.sizeDelta = new Vector2(S1LeftW, saved.Count * SavedRowH);
            return top;
        }

        private static SavedRow MakeSavedRow(int i)
        {
            var r = new SavedRow { rt = MenuKit.TL(savedContent, "Saved" + i, 0, 0, S1LeftW, SavedRowH) };
            r.rule = NeonRule.Add(r.rt, 0, 0, S1LeftW);
            r.name = Cut(r.rt, "Name", Fc.Text, 28, S.White, 24, 6, 300, 40);
            r.summary = Cut(r.rt, "Summary", Fc.Text, 22, S.Dim, 24, 42, 300, 32);
            r.value = Cut(r.rt, "Value", Fc.Text, 24, S.Body, 0, 0, 150, SavedRowH, TextAlignmentOptions.MidlineRight);
            r.load = MakeBtn(r.rt, "Load", 0, 14, 52, "LOAD", true, () => { if (r.data != null) Apply(r.data); }, 0f, 18f);
            r.delete = MakeBtn(r.rt, "Delete", 0, 18, 52, "", false, () =>
            {
                if (r.data == null || r.data.ReadyMade) return;
                if (pendingDelete == r.data.path) { Delete(r.data); pendingDelete = null; }
                else { pendingDelete = r.data.path; pendingDeleteUntil = Time.unscaledTime + 4f; }
            }, 52f, 18f);
            r.delete.padL = r.delete.padR = 20f;
            // ✕ from two bars
            RectTransform x = MenuKit.TL(r.delete.rt, "Cross", 16, 16, 20, 20);
            for (int k = 0; k < 2; k++)
            {
                Image bar = Ui.Image(x, "Bar", S.Dim);
                bar.raycastTarget = false;
                Ui.Place(bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24f, 2.5f));
                bar.rectTransform.localEulerAngles = new Vector3(0, 0, k == 0 ? 45f : -45f);
            }
            r.cross = x.gameObject;
            return r;
        }

        private static void Status(string text, bool bad)
        {
            status = text;
            statusBad = bad;
            statusUntil = Time.unscaledTime + 4f;
        }

        private static void Delete(SavedLoadout d)
        {
            try { SavedLoadouts.Delete(d); Status($"Deleted {d.name}", false); }
            catch (Exception e) { Plugin.Log.LogWarning($"Deleting saved loadout {d.path}: {e.Message}"); Status("Couldn't delete it", true); }
        }

        // ---------- saving (step 3) ----------

        private static TMP_InputField saveName;
        private static SBtn saveBtn;
        private static TextMeshProUGUI saveFor, saveNote;
        private const string SaveNoteText = "Weapons, cargo, livery, fuel and countermeasures. The same name replaces the old one.";
        private const float SaveBoxH = 236f;

        private static void BuildSaveBox(Transform p, float y)
        {
            RectTransform box = SBox(p, "SaveLoadout", Pad, y, S3LeftW, SaveBoxH);
            Lbl(box, "SAVE LOADOUT", 24, 22);
            saveFor = Cut(box, "For", Fc.Text, 22, S.Dim, 260, 12, S3LeftW - 284, 40, TextAlignmentOptions.MidlineRight);
            saveBtn = MakeBtn(box, "Save", 0, 64, 68, "SAVE", false, Save);
            float bw = saveBtn.rt.sizeDelta.x;
            saveBtn.rt.anchoredPosition = new Vector2(S3LeftW - 24 - bw, -64f);
            saveName = SearchField(box, "Name", 24, 64, S3LeftW - 48 - 16 - bw, 68, "Name this loadout", 26, magnifier: false);
            saveName.characterLimit = 40;
            saveName.onSubmit.AddListener(_ => Save());
            saveNote = S.Label(box, "Note", Fc.Text, 22, S.Dim, 24, 148, S3LeftW - 48, 76, 0f, TextAlignmentOptions.TopLeft);
            saveNote.enableWordWrapping = true;
            saveNote.lineSpacing = -8f;
            saveNote.text = SaveNoteText;
        }

        private static void DrawSaveBox(AircraftDefinition def)
        {
            Ui.SetText(saveFor, def != null ? "for " + def.code : "");
            Paint(saveBtn, def != null && !string.IsNullOrWhiteSpace(saveName.text));
            bool recent = status != null && Time.unscaledTime < statusUntil;
            Ui.SetText(saveNote, recent ? status : SaveNoteText);
            saveNote.color = recent ? (statusBad ? S.Red : S.Gold) : S.Dim;
        }

        private static void Save()
        {
            var inv = F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu");
            var def = F<AircraftDefinition>(inv, "selectedType");
            var loadout = F<LoadoutSelector>(menu, "loadoutSelector");
            string name = (saveName.text ?? "").Trim();
            if (def == null || loadout == null || name.Length == 0) return;
            try
            {
                var d = new SavedLoadout { name = name };
                var sels = F<List<WeaponSelector>>(loadout, "weaponSelectors") ?? new List<WeaponSelector>();
                foreach (WeaponSelector s in sels)
                {
                    WeaponMount m = s.GetValue();
                    d.mounts.Add(m != null ? m.name : "");
                    d.hardpoints.Add(F<HardpointSet>(s, "hardpointSet")?.name ?? "");
                    d.cargo.Add(m != null && m.Cargo && s.TryGetUnitCargo(out UnitCargo bay)
                        ? string.Join(",", bay.GetCargoDefinitions().Select(unit => unit.jsonKey)) : "");
                }
                var lv = F<TMP_Dropdown>(loadout, "liveryDropdown");
                if (lv != null && lv.options.Count > 0) d.livery = lv.options[Mathf.Clamp(lv.value, 0, lv.options.Count - 1)].text;
                var fuel = F<Slider>(loadout, "fuelLevel");
                if (fuel != null) d.fuel = fuel.value;
                if (FindCountermeasureRows(loadout))
                {
                    int Count(int i) => cmRows[i].src != null && cmRows[i].src.activeSelf && cmRows[i].slider != null ? Mathf.RoundToInt(cmRows[i].slider.value) : -1;
                    d.flares = Count(0); d.chaff = Count(1); d.decoys = Count(2);
                }
                d.value = Txt(menu, "loadoutValue");
                var parts = new List<string>();
                foreach (WeaponSelector s in ActiveSelectors(loadout))
                {
                    var dd = F<TMP_Dropdown>(s, "dropdown");
                    string v = dd != null && dd.options.Count > 0 ? dd.options[Mathf.Clamp(dd.value, 0, dd.options.Count - 1)].text : "";
                    if (v.Length > 0 && v != "Empty" && v != "-") parts.Add(Pretty(v));
                }
                parts.Add(Txt(loadout, "fuelPercentage") + " fuel");
                d.summary = string.Join(" · ", parts);

                SavedLoadouts.Write(def, d);
                Status($"Saved {name}", false);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Saving loadout '{name}': {e}");
                Status("Couldn't save it: " + e.Message, true);
            }
        }

        // ---------- loading (step 1) ----------

        private static void Apply(SavedLoadout d)
        {
            var loadout = F<LoadoutSelector>(menu, "loadoutSelector");
            var sels = F<List<WeaponSelector>>(loadout, "weaponSelectors");
            if (loadout == null || sels == null) return;
            int missing = 0;
            try
            {
                for (int i = 0; i < sels.Count && i < d.mounts.Count; i++)
                {
                    WeaponSelector s = sels[i];
                    if (s == null) continue;
                    string want = d.mounts[i] ?? "";
                    if (want.Length == 0) { s.SetValue(null); continue; }
                    WeaponMount found = null;
                    var options = F<IList>(s, "dropdownOptions");
                    if (options != null)
                        foreach (object tuple in options)
                        {
                            var m = tuple?.GetType().GetField("Item2")?.GetValue(tuple) as WeaponMount;
                            if (m != null && m.name == want) { found = m; break; }
                        }
                    if (found != null) s.SetValue(found);
                    else missing++; // not supplied here (base, rank, faction): keep what's fitted
                }
                loadout.UpdateWeapons(respawnWeapons: true);
                missing += LoadCargo(loadout, sels, d);

                var lv = F<TMP_Dropdown>(loadout, "liveryDropdown");
                int li = lv != null ? lv.options.FindIndex(o => o.text == d.livery) : -1;
                if (li >= 0)
                {
                    lv.SetValueWithoutNotify(li);
                    lv.RefreshShownValue();
                    loadout.SelectLivery();
                }
                if (d.fuel >= 0f) SetFuelValue(d.fuel);
                loadout.SaveDefaults();

                if (FindCountermeasureRows(loadout))
                {
                    int[] want = { d.flares, d.chaff, d.decoys };
                    for (int i = 0; i < 3; i++)
                    {
                        Slider s = cmRows[i].slider;
                        if (want[i] >= 0 && s != null) s.value = Mathf.Clamp(want[i], s.minValue, s.maxValue);
                    }
                }
                RetakePreview(0.6f);
                Status(missing == 0 ? $"Loaded {d.name}" : $"Loaded {d.name} · {missing} not available here", missing > 0);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Loading saved loadout '{d.name}': {e}");
                Status("Couldn't load it", true);
            }
        }

        /// <summary>
        /// Fills the cargo bays with the loadout's units. The bays exist only once the weapons are spawned. Vehicles come
        /// out of the base's supply, as in the game's own cargo editor. Returns how many units stayed behind.
        /// </summary>
        private static int LoadCargo(LoadoutSelector loadout, List<WeaponSelector> sels, SavedLoadout d)
        {
            Airbase airbase = F<Airbase>(loadout, "airbase");
            FactionHQ hq = airbase != null ? airbase.CurrentHQ : null;
            var taken = new Dictionary<VehicleDefinition, int>();
            int missing = 0;
            bool any = false;
            for (int i = 0; i < sels.Count && i < d.cargo.Count; i++)
            {
                WeaponMount mount = sels[i] != null ? sels[i].GetValue() : null;
                if (mount == null || !mount.Cargo || string.IsNullOrEmpty(d.cargo[i]) || !sels[i].TryGetUnitCargo(out UnitCargo bay)) continue;
                any = true;
                bay.Clear(notify: false);
                foreach (string key in d.cargo[i].Split(','))
                {
                    if (Encyclopedia.Lookup.TryGetValue(key, out UnitDefinition unit) && CargoManagerUI.AllowedAndFits(bay.CargoLimits, bay.currentMass, unit)
                        && Supplied(airbase, hq, unit, taken) && bay.TryAddUnit(unit))
                    {
                        if (unit is VehicleDefinition vehicle) { taken.TryGetValue(vehicle, out int n); taken[vehicle] = n + 1; }
                    }
                    else missing++;
                }
            }
            // The game reads the bays' content back into the aircraft's loadout.
            if (any) loadout.UpdateWeapons(respawnWeapons: false);
            return missing;
        }

        private static bool Supplied(Airbase airbase, FactionHQ hq, UnitDefinition unit, Dictionary<VehicleDefinition, int> taken)
        {
            if (!(unit is VehicleDefinition vehicle)) return true;
            if (airbase == null || hq == null || !airbase.HasVehicleDepot()) return false;
            taken.TryGetValue(vehicle, out int n);
            return hq.ignoreCargoSupply || hq.CanWithdrawVehicles(vehicle, n + 1);
        }

        /// <summary>Sets the game's fuel slider(s) to a 0..1 fuel level (their listeners refuel and update the figures).</summary>
        private static void SetFuelValue(float v)
        {
            var a = F<Slider>(F<LoadoutSelector>(menu, "loadoutSelector"), "fuelLevel");
            var b = F<Slider>(menu, "fuelLevel");
            if (a != null) a.value = Mathf.Clamp(v, a.minValue, a.maxValue);
            if (b != null && b != a) b.value = Mathf.Clamp(v, b.minValue, b.maxValue);
        }
    }
}
