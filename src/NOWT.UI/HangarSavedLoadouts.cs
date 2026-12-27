using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using C = NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Saved loadouts (hangar canvas, HangarFlow boards 1 and 3): saved on step 3 under a name, listed for the
    /// selected aircraft on step 1, in the bar under it: one click loads one. The player's own, which have a ✕ to delete them,
    /// stand before the ones that come with the aircraft. Loading sets the game's own hardpoint dropdowns the way the game applies its remembered loadout (SetValue, then UpdateWeapons and SaveDefaults),
    /// plus livery, fuel and CNO-EVIL's countermeasures. A weapon the base can't supply stays as it was.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float LoadTileH = C.RowH, LoadTileLeast = 370f;
        private const int LoadRowsMost = 2; // then they scroll

        private static List<SavedLoadout> saved = new List<SavedLoadout>();
        private static AircraftDefinition savedFor;
        private static int savedVersion = -1; // SavedLoadouts.Version of the list read
        private static RectTransform savedContent;
        private static ScrollRect savedScroll;
        private static readonly List<LoadTile> loadTiles = new List<LoadTile>();
        private static string loadedName; // the one loaded last, until something else is picked
        private static bool loadedReady;
        private static string pendingDelete;
        private static float pendingDeleteUntil, statusUntil;
        private static string status;
        private static bool statusBad;

        private class LoadTile
        {
            public RectTransform rt;
            public Neon neon;
            public Hit hit;
            public TextMeshProUGUI name, value;
            public SBtn delete;
            public GameObject cross;
            public SavedLoadout data;
        }

        // ---------- step 1: the list ----------

        private static void BuildSavedList(RectTransform bar) =>
            savedScroll = C.Scroller(bar, "Loadouts", C.Pad, 0, BarInner, LoadTileH, out savedContent);

        /// <summary>The player's own loadouts first, then the ones that come with the aircraft.</summary>
        private static void ReadSaved(AircraftDefinition def)
        {
            saved = SavedLoadouts.Read(def);
            try { saved.AddRange(SavedLoadouts.ReadyMade(def)); }
            catch (Exception e) { Plugin.Log.LogWarning($"Ready-made loadouts of {(def != null ? def.name : "no aircraft")}: {e.Message}"); }
        }

        /// <summary>Draws the loadouts from y down, and what the bar says about them. Returns the height they take.</summary>
        private static float DrawSavedList(AircraftDefinition def, float y)
        {
            if (def != savedFor) loadedName = null;
            if (def != savedFor || savedVersion != SavedLoadouts.Version)
            {
                savedFor = def;
                savedVersion = SavedLoadouts.Version;
                ReadSaved(def);
                savedScroll.StopMovement();
                savedContent.anchoredPosition = Vector2.zero;
            }
            if (pendingDelete != null && Time.unscaledTime > pendingDeleteUntil) pendingDelete = null;

            int perRow = WideLayout.Columns(BarInner, LoadTileLeast, C.TileGap, 1), rows = (saved.Count + perRow - 1) / perRow;
            float w = (BarInner - (perRow - 1) * C.TileGap) / perRow, pitch = LoadTileH + C.TileGap;
            float shownH = Mathf.Max(0f, Mathf.Min(rows, LoadRowsMost) * pitch - C.TileGap);
            C.MoveScroller(savedScroll, C.Pad, y, BarInner, shownH);
            savedContent.sizeDelta = new Vector2(BarInner, Mathf.Max(0f, rows * pitch - C.TileGap));

            SavedLoadout pointed = null;
            for (int i = 0; i < saved.Count; i++)
            {
                if (i >= loadTiles.Count) loadTiles.Add(MakeLoadTile(i));
                LoadTile t = loadTiles[i];
                if (!t.rt.gameObject.activeSelf) t.rt.gameObject.SetActive(true);
                t.data = saved[i];
                MenuKit.Move(t.rt, i % perRow * (w + C.TileGap), i / perRow * pitch, w, LoadTileH);
                DrawLoadTile(t, w);
                if (t.hit.hover || t.delete.hit.hover) pointed = t.data;
            }
            for (int i = saved.Count; i < loadTiles.Count; i++)
                if (loadTiles[i].rt.gameObject.activeSelf) loadTiles[i].rt.gameObject.SetActive(false);

            // under them: what the pointed one carries, what just happened, or what they are
            bool news = status != null && Time.unscaledTime < statusUntil;
            Ui.SetText(loadoutNote, MissionsScreen.Esc(pointed != null ? pointed.summary : news ? status
                : saved.Count > 0 ? "Click a loadout to put it on, or build your own next" : def != null ? "No loadouts yet: build one next and save it" : ""));
            loadoutNote.color = pointed != null ? S.Body : !news ? S.Dim : statusBad ? S.Red : S.Gold;
            return shownH > 0f ? shownH + C.Gap : 0f;
        }

        private static void DrawLoadTile(LoadTile t, float w)
        {
            bool own = !t.data.ReadyMade, sure = own && pendingDelete == t.data.path, on = t.data.name == loadedName && t.data.ReadyMade == loadedReady;
            t.neon.SetGold(on);
            t.neon.SetFill(t.hit.hover && !on ? S.Hover : S.BoxBg);
            Ui.SetText(t.name, MissionsScreen.Esc(t.data.name));
            t.name.color = on ? S.Gold : S.White;
            Ui.SetText(t.value, t.data.value);

            // the ✕ of the player's own, then SURE? in red to confirm
            if (t.delete.rt.gameObject.activeSelf != own) t.delete.rt.gameObject.SetActive(own);
            float right = w - 14f;
            if (own)
            {
                float dw = sure ? 104f : 42f;
                Ui.SetText(t.delete.label, sure ? "SURE?" : "");
                t.delete.rt.sizeDelta = t.delete.label.rectTransform.sizeDelta = new Vector2(dw, 42f);
                t.delete.rt.anchoredPosition = new Vector2(w - 7f - dw, -7f);
                t.delete.tubeOverride = sure ? S.Red : (Color?)null;
                if (t.cross.activeSelf == sure) t.cross.SetActive(!sure);
                Paint(t.delete, true);
                right = w - 7f - dw - 12f;
            }
            float valueW = Mathf.Min(S.Width(t.value) + 2f, 140f);
            MenuKit.Move(t.value.rectTransform, right - valueW, 0, valueW, LoadTileH);
            t.name.rectTransform.sizeDelta = new Vector2(right - valueW - 12f - 14f, LoadTileH);
        }

        private static LoadTile MakeLoadTile(int i)
        {
            Image bg = MenuKit.Box(savedContent, "Loadout" + i, 0, 0, LoadTileLeast, LoadTileH, Color.clear);
            var t = new LoadTile { rt = bg.rectTransform, neon = Neon.Add(bg.transform, behind: true) };
            t.hit = MenuKit.Hit(bg, () => { if (t.data != null) Apply(t.data); });
            t.name = Cut(t.rt, "Name", Fc.Text, C.Reading, S.White, 14, 0, 100, LoadTileH);
            ShrinkToFit(t.name, 21f);
            t.value = Cut(t.rt, "Value", Fc.Text, 27, S.Dim, 0, 0, 100, LoadTileH, TextAlignmentOptions.MidlineRight);
            t.delete = MakeBtn(t.rt, "Delete", 0, 7, 42, "", false, () =>
            {
                if (t.data == null || t.data.ReadyMade) return;
                if (pendingDelete == t.data.path) { Delete(t.data); pendingDelete = null; }
                else { pendingDelete = t.data.path; pendingDeleteUntil = Time.unscaledTime + 4f; }
            }, 42f, 18f, 0.02f);
            // ✕ from two bars
            RectTransform x = MenuKit.TL(t.delete.rt, "Cross", 11, 11, 20, 20);
            for (int k = 0; k < 2; k++)
            {
                Image bar = Ui.Image(x, "Bar", S.Dim);
                bar.raycastTarget = false;
                Ui.Place(bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(22f, 2.5f));
                bar.rectTransform.localEulerAngles = new Vector3(0, 0, k == 0 ? 45f : -45f);
            }
            t.cross = x.gameObject;
            return t;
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
        private static TextMeshProUGUI saveNote;
        private const float SaveBoxH = 36f + 6f + C.ButtonH;

        /// <summary>A heading that also says what happened, over the name and SAVE.</summary>
        private static void BuildSaveBox(Transform panel, float y, float w)
        {
            const float saveW = 128f;
            Caption(panel, "SAVE LOADOUT", C.Pad, y + 6f, 220);
            saveNote = Cut(panel, "SaveNote", Fc.Text, 26, S.Dim, C.Pad + 220f, y, w - 220f, 36, TextAlignmentOptions.MidlineRight);
            y += 42f;
            saveName = SearchField(panel, "Name", C.Pad, y, w - saveW - C.Gap, C.ButtonH, "Name this loadout", 28, magnifier: false);
            saveName.characterLimit = 40;
            saveName.onSubmit.AddListener(_ => Save());
            saveBtn = PanelBtn(panel, "Save", C.Pad + w - saveW, y, "SAVE", false, Save, saveW);
        }

        private static void DrawSaveBox(AircraftDefinition def)
        {
            Paint(saveBtn, def != null && !string.IsNullOrWhiteSpace(saveName.text));
            bool recent = status != null && Time.unscaledTime < statusUntil;
            Ui.SetText(saveNote, MissionsScreen.Esc(recent ? status : def != null ? $"weapons, livery and fuel, for {def.code}" : ""));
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
                loadedName = d.name;
                loadedReady = d.ReadyMade;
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
