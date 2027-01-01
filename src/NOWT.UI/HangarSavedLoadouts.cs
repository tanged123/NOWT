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
    /// Saved loadouts: picked on step 1, or over the stations of step 2, from one dropdown that says which one the aircraft
    /// carries. It lists the player's own, which have a ✕ to delete them, before the ones that come with the aircraft. One
    /// put together by hand is saved under a name beside the dropdown on step 2, and any on step 3. Loading sets the game's
    /// own hardpoint dropdowns the way the game applies its remembered loadout (SetValue, then UpdateWeapons and
    /// SaveDefaults), plus livery, fuel and CNO-EVIL's countermeasures. A weapon the base can't supply stays as it was.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float LoadTileH = 72f, LoadSide = 24f, LoadHeadH = 56f, LoadIn = 8f; // LoadIn: round what the open list holds

        private static List<SavedLoadout> saved = new List<SavedLoadout>();
        private static AircraftDefinition savedFor;
        private static int savedVersion = -1; // SavedLoadouts.Version of the list read
        private static RectTransform savedContent, loadField, loadMenu;
        private static Plate loadFieldPlate;
        private static Hit loadFieldHit;
        private static LineMark loadFieldMark;
        private static TextMeshProUGUI loadFieldName, loadFieldValue, loadMenuNote;
        private static readonly TextMeshProUGUI[] loadHeads = new TextMeshProUGUI[2]; // the player's own, the ready-made
        private static bool loadMenuOpen;
        private static ScrollRect savedScroll;
        private static readonly List<LoadTile> loadTiles = new List<LoadTile>();
        private static string loadedName; // the one loaded last, until something else is picked
        private static bool loadedReady; // it is a ready-made one
        private static List<string> loadedMounts; // what hung on the aircraft after that: less than it says if the base lacks something
        private static string pendingDelete;
        private static float pendingDeleteUntil, statusUntil;
        private static string status;
        private static bool statusBad;

        private class LoadTile
        {
            public RectTransform rt;
            public Plate plate;
            public Hit hit;
            public TextMeshProUGUI name, value;
            public SBtn delete;
            public GameObject cross;
            public SavedLoadout data;
        }

        // ---------- the dropdown ----------

        private static void BuildLoadoutField(RectTransform panel)
        {
            loadField = MenuKit.TL(panel, "Loadout", C.Pad, 0, InfoIn, LoadTileH);
            loadFieldPlate = loadField.gameObject.AddComponent<Plate>();
            loadFieldHit = MenuKit.Hit(loadFieldPlate, () => { if (saved.Count > 0) OpenLoadouts(!loadMenuOpen); });
            loadFieldName = Cut(loadField, "Name", Fc.TextMedium, 32f, S.White, LoadSide, 0, 100, LoadTileH);
            ShrinkToFit(loadFieldName, 21f);
            loadFieldValue = Cut(loadField, "Value", Fc.Text, 30f, S.Dim, 0, 0, 100, LoadTileH, TextAlignmentOptions.MidlineRight);
            loadFieldMark = LineMark.Down(loadField, InfoIn - LoadSide - 10f, LoadTileH / 2f, S.Body, 1.7f);
        }

        /// <summary>What the field opens. It stands on the page, over all of its panels.</summary>
        private static void BuildLoadoutMenu(Transform page)
        {
            loadMenu = MenuKit.Box(page, "Loadouts", 0, 0, InfoIn, LoadTileH, S.Button).rectTransform;
            loadMenu.GetComponent<Image>().raycastTarget = true; // what lies under it can't be clicked
            savedScroll = C.Scroller(loadMenu, "List", LoadIn, LoadIn, InfoIn - 2f * LoadIn, LoadTileH, out savedContent);
            for (int i = 0; i < loadHeads.Length; i++)
            {
                loadHeads[i] = S.Label(savedContent, "Head", Fc.Text, C.Caption, S.Dim, LoadSide - LoadIn, 0, 400f, LoadHeadH);
                loadHeads[i].text = i == 0 ? "Saved" : "Ready-made";
            }
            loadMenuNote = S.Label(loadMenu, "Note", Fc.Text, C.Caption, S.Body, LoadSide, 0, InfoIn - 2f * LoadSide, NoteH, 0f, TextAlignmentOptions.TopLeft);
            loadMenuNote.enableWordWrapping = true;
            loadMenuNote.overflowMode = TextOverflowModes.Ellipsis;
            OpenLoadouts(false);
        }

        private static void OpenLoadouts(bool open)
        {
            loadMenuOpen = open;
            pendingDelete = null;
            if (open) NameLoadout(false);
            if (loadMenu == null) return;
            loadMenu.gameObject.SetActive(open);
            savedScroll.StopMovement();
            savedContent.anchoredPosition = Vector2.zero;
        }

        /// <summary>The player's own loadouts first, then the ones that come with the aircraft.</summary>
        private static void ReadSaved(AircraftDefinition def)
        {
            saved = SavedLoadouts.Read(def);
            try { saved.AddRange(SavedLoadouts.ReadyMade(def)); }
            catch (Exception e) { Plugin.Log.LogWarning($"Ready-made loadouts of {(def != null ? def.name : "no aircraft")}: {e.Message}"); }
        }

        /// <summary>Keeps the list of loadouts up to date, and closes it when it should. Returns the one the aircraft carries.</summary>
        private static SavedLoadout ReadLoadouts(AircraftDefinition def)
        {
            if (def != savedFor)
            {
                loadedName = null;
                OpenLoadouts(false);
                NameLoadout(false);
            }
            if (def != savedFor || savedVersion != SavedLoadouts.Version)
            {
                savedFor = def;
                savedVersion = SavedLoadouts.Version;
                ReadSaved(def);
            }
            if (pendingDelete != null && Time.unscaledTime > pendingDeleteUntil) pendingDelete = null;
            if (loadMenuOpen && (saved.Count == 0 || ClosesLoadouts())) OpenLoadouts(false);
            return Carried();
        }

        private static bool News => status != null && Time.unscaledTime < statusUntil;

        /// <summary>The field in a panel of either step, and the list under it while that is open.</summary>
        /// <param name="roomy">There is room for the price; and a line under the field says what goes wrong.</param>
        private static void DrawLoadoutField(RectTransform panel, SavedLoadout carried, float x, float y, float w, bool roomy)
        {
            bool any = saved.Count > 0, trouble = !roomy && News && statusBad;
            if (loadField.parent != panel) loadField.SetParent(panel, false);
            MenuKit.Move(loadField, x, y, w, LoadTileH);
            loadFieldPlate.SetFill(!any ? S.Inset : loadMenuOpen ? S.ButtonOn : loadFieldHit.hover ? S.ButtonHot : S.Button);
            Ui.SetText(loadFieldName, trouble ? MissionsScreen.Esc(status) : carried != null ? MissionsScreen.Esc(carried.name)
                : !any ? "No loadouts yet" : Armed() ? "Custom loadout" : "Choose a loadout");
            loadFieldName.color = trouble ? S.Red : any ? S.White : S.Dim;
            bool priced = roomy && carried != null;
            Ui.SetText(loadFieldValue, priced ? carried.value : "");
            loadFieldMark.gameObject.SetActive(any);
            loadFieldMark.rectTransform.anchoredPosition = new Vector2(w - LoadSide - 10f - loadFieldMark.rectTransform.sizeDelta.x / 2f, loadFieldMark.rectTransform.anchoredPosition.y);
            float right = w - LoadSide - (any ? 44f : 0f), valueW = priced ? Mathf.Min(S.Width(loadFieldValue) + 2f, 140f) : 0f;
            MenuKit.Move(loadFieldValue.rectTransform, right - valueW, 0, valueW, LoadTileH);
            loadFieldName.rectTransform.sizeDelta = new Vector2(right - valueW - 12f - LoadSide, LoadTileH);

            if (loadMenuOpen) DrawLoadoutMenu(panel, carried, x, y + LoadTileH + 8f);
        }

        /// <summary>Step 1, under the field: what just happened, or what is on.</summary>
        private static void DrawLoadoutNote(AircraftDefinition def, SavedLoadout carried, float y)
        {
            bool any = saved.Count > 0, news = News;
            Ui.SetText(loadoutNote, MissionsScreen.Esc(news ? status : carried != null ? Carries(carried)
                : any ? "Open it to pick one, or build your own next." : def != null ? "Build one next and save it." : ""));
            loadoutNote.color = !news ? S.Dim : statusBad ? S.Red : S.White;
            loadoutNote.rectTransform.anchoredPosition = new Vector2(C.Pad, -y);
        }

        // ---------- step 2: over the stations ----------

        private const float NameSaveW = 140f;
        private static SBtn nameBtn, nameSaveBtn;
        private static TMP_InputField loadName;
        private static bool naming; // the row asks for a name in place of the dropdown

        private static void BuildStationsLoadout(RectTransform panel)
        {
            nameBtn = PanelBtn(panel, "SaveLoadout", CardX + CardW - NameSaveW, CardX, "Save", false, () => NameLoadout(true), NameSaveW, LoadTileH);
            nameSaveBtn = PanelBtn(panel, "SaveNamed", CardX + CardW - NameSaveW, CardX, "Save", false, SaveNamed, NameSaveW, LoadTileH);
            loadName = SearchField(panel, "LoadoutName", CardX, CardX, CardW - NameSaveW - C.TileGap, LoadTileH, "Name this loadout", C.Reading, magnifier: false);
            loadName.characterLimit = NameMost;
            loadName.onSubmit.AddListener(_ => SaveNamed());
            NameLoadout(false);
        }

        /// <summary>
        /// The dropdown over the stations. Weapons that are no loadout yet have Save beside it, which asks for a name in
        /// the same row. Returns where the stations begin.
        /// </summary>
        private static float DrawStationsLoadout(AircraftDefinition def, bool stations)
        {
            SavedLoadout carried = ReadLoadouts(def);
            bool custom = stations && carried == null && Armed();
            if (naming && (!custom || StopsNaming())) NameLoadout(false);
            Show(loadField.gameObject, stations && !naming);
            Show(nameBtn.rt.gameObject, custom && !naming);
            if (!stations) return CardX;
            if (naming)
            {
                string name = LoadoutName;
                Ui.SetText(nameSaveBtn.label, saved.Exists(d => !d.ReadyMade && string.Equals(d.name, name, StringComparison.OrdinalIgnoreCase)) ? "Replace" : "Save");
                Paint(nameSaveBtn, name.Length > 0);
            }
            else
            {
                DrawLoadoutField(hpRoot, carried, CardX, CardX, custom ? CardW - NameSaveW - C.TileGap : CardW, roomy: false);
                Paint(nameBtn, true);
            }
            return CardX + LoadTileH + 12f;
        }

        private static void Show(GameObject o, bool on)
        {
            if (o.activeSelf != on) o.SetActive(on);
        }

        private static string LoadoutName => (loadName.text ?? "").Trim();

        private static void NameLoadout(bool on)
        {
            naming = on;
            if (loadName == null) return;
            if (!on && loadName.isFocused) loadName.DeactivateInputField();
            Show(loadName.gameObject, on);
            Show(nameSaveBtn.rt.gameObject, on);
            if (!on) return;
            // changed from one of the player's own: most likely the same again
            loadName.text = loadedName != null && !loadedReady ? loadedName : "";
            loadName.ActivateInputField();
        }

        /// <summary>Esc, or a click beside the row.</summary>
        private static bool StopsNaming()
        {
            NowtCore.EscOwnedFrame = Time.frameCount;
            if (Input.GetKeyDown(KeyCode.Escape)) return true;
            return Input.GetMouseButtonDown(0) && !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)loadName.transform, Input.mousePosition, null)
                && !RectTransformUtility.RectangleContainsScreenPoint(nameSaveBtn.rt, Input.mousePosition, null);
        }

        private static void SaveNamed()
        {
            string name = LoadoutName;
            if (name.Length == 0) return;
            NameLoadout(false);
            Save(name);
        }

        // ---------- the open list ----------

        /// <summary>Esc, or a click beside the open list. The field closes it by itself.</summary>
        private static bool ClosesLoadouts()
        {
            NowtCore.EscOwnedFrame = Time.frameCount; // Esc closes the list, not the hangar
            if (Input.GetKeyDown(KeyCode.Escape)) return true;
            return Input.GetMouseButtonDown(0) && !RectTransformUtility.RectangleContainsScreenPoint(loadMenu, Input.mousePosition, null)
                && !RectTransformUtility.RectangleContainsScreenPoint(loadField, Input.mousePosition, null);
        }

        /// <summary>The open list from (x, y) in the panel down, no lower than a panel reaches: the loadouts, and what the pointed one carries.</summary>
        private static void DrawLoadoutMenu(RectTransform panel, SavedLoadout carried, float x, float y)
        {
            if (loadMenu.parent != panel.parent) loadMenu.SetParent(panel.parent, false);
            loadMenu.SetAsLastSibling();
            int own = saved.FindIndex(d => d.ReadyMade);
            if (own < 0) own = saved.Count;
            bool both = own > 0 && own < saved.Count; // one kind alone needs no caption
            float contentH = saved.Count * LoadTileH + (both ? 2f * LoadHeadH : 0f);
            float under = LoadIn + 12f + NoteH, viewH = PanelFit.Height(contentH, PanelMostH - y - LoadIn - under);
            float w = InfoIn - 2f * LoadIn - (contentH > viewH ? C.Pad - LoadIn : 0f); // room for the scrollbar
            C.MoveScroller(savedScroll, LoadIn, LoadIn, w, viewH);
            savedContent.sizeDelta = new Vector2(w, contentH);

            SavedLoadout pointed = null;
            float at = 0f;
            foreach (TextMeshProUGUI head in loadHeads) head.gameObject.SetActive(both);
            for (int i = 0; i < saved.Count; i++)
            {
                if (both && (i == 0 || i == own))
                {
                    loadHeads[i == 0 ? 0 : 1].rectTransform.anchoredPosition = new Vector2(LoadSide - LoadIn, -at);
                    at += LoadHeadH;
                }
                if (i >= loadTiles.Count) loadTiles.Add(MakeLoadTile(i));
                LoadTile t = loadTiles[i];
                if (!t.rt.gameObject.activeSelf) t.rt.gameObject.SetActive(true);
                t.data = saved[i];
                MenuKit.Move(t.rt, 0, at, w, LoadTileH);
                DrawLoadTile(t, t.data == carried, w);
                if (t.hit.hover || t.delete.hit.hover) pointed = t.data;
                at += LoadTileH;
            }
            for (int i = saved.Count; i < loadTiles.Count; i++)
                if (loadTiles[i].rt.gameObject.activeSelf) loadTiles[i].rt.gameObject.SetActive(false);

            SavedLoadout told = pointed ?? carried;
            Ui.SetText(loadMenuNote, told != null ? MissionsScreen.Esc(Carries(told)) : "Point at one to see what it carries.");
            loadMenuNote.color = told != null ? S.Body : S.Dim;
            loadMenuNote.rectTransform.anchoredPosition = new Vector2(LoadSide, -(LoadIn + viewH + 12f));
            MenuKit.Move(loadMenu, panel.anchoredPosition.x + x, y - panel.anchoredPosition.y, InfoIn, LoadIn + viewH + under);
        }

        /// <summary>
        /// The loadout the aircraft carries now, whether it was picked here or is what it comes with: its weapons are those
        /// on the aircraft. One that was picked stays it even if the base couldn't supply all of it, until a station changes.
        /// </summary>
        private static SavedLoadout Carried()
        {
            var sels = F<List<WeaponSelector>>(F<LoadoutSelector>(menu, "loadoutSelector"), "weaponSelectors");
            SavedLoadout picked = loadedName != null ? saved.Find(d => d.name == loadedName && d.ReadyMade == loadedReady) : null;
            if (picked != null && (Fits(picked.mounts, sels) || Fits(loadedMounts, sels))) return picked;
            return saved.Find(d => Fits(d.mounts, sels));
        }

        /// <summary>Whether any weapon hangs on the aircraft.</summary>
        private static bool Armed() =>
            F<List<WeaponSelector>>(F<LoadoutSelector>(menu, "loadoutSelector"), "weaponSelectors")?.Exists(s => s != null && s.GetValue() != null) == true;

        private static string Carries(SavedLoadout d) => d.summary.Replace("Ready-made: ", "");

        private static bool Fits(List<string> mounts, List<WeaponSelector> sels)
        {
            if (sels == null || sels.Count == 0 || mounts == null || mounts.Count < sels.Count) return false;
            for (int i = 0; i < sels.Count; i++)
                if (MountName(sels[i]) != (mounts[i] ?? "")) return false;
            return true;
        }

        private static string MountName(WeaponSelector s)
        {
            WeaponMount m = s != null ? s.GetValue() : null;
            return m != null ? m.name : "";
        }

        /// <summary>This is the loadout on the aircraft now, with what its stations hold.</summary>
        private static void Remember(SavedLoadout d, List<WeaponSelector> sels)
        {
            loadedName = d.name;
            loadedReady = d.ReadyMade;
            loadedMounts = sels.ConvertAll(MountName);
        }

        private static void DrawLoadTile(LoadTile t, bool on, float w)
        {
            bool own = !t.data.ReadyMade, sure = own && pendingDelete == t.data.path;
            t.plate.SetFill(on ? S.ButtonOn : t.hit.hover ? S.ButtonHot : Color.clear);
            Ui.SetText(t.name, MissionsScreen.Esc(t.data.name));
            t.value.color = on ? S.Body : S.Dim;
            Ui.SetText(t.value, t.data.value);

            // the ✕ of the player's own, then SURE? in red to confirm
            if (t.delete.rt.gameObject.activeSelf != own) t.delete.rt.gameObject.SetActive(own);
            float right = w - LoadSide + LoadIn; // the values stand under the field's
            if (own)
            {
                float dw = sure ? 110f : 56f;
                Ui.SetText(t.delete.label, sure ? "Sure?" : "");
                t.delete.rt.sizeDelta = t.delete.label.rectTransform.sizeDelta = new Vector2(dw, 56f);
                t.delete.rt.anchoredPosition = new Vector2(w - 8f - dw, -8f);
                t.delete.alarm = sure;
                if (t.cross.activeSelf == sure) t.cross.SetActive(!sure);
                Paint(t.delete, true);
                right = w - 8f - dw - 12f;
            }
            float valueW = Mathf.Min(S.Width(t.value) + 2f, 140f);
            MenuKit.Move(t.value.rectTransform, right - valueW, 0, valueW, LoadTileH);
            t.name.rectTransform.sizeDelta = new Vector2(right - valueW - 12f - (LoadSide - LoadIn), LoadTileH);
        }

        private static LoadTile MakeLoadTile(int i)
        {
            var t = new LoadTile { rt = MenuKit.TL(savedContent, "Loadout" + i, 0, 0, InfoIn, LoadTileH) };
            t.plate = t.rt.gameObject.AddComponent<Plate>();
            t.hit = MenuKit.Hit(t.plate, () => { if (t.data == null) return; CloseCargo(); Apply(t.data); selType = null; OpenLoadouts(false); }); // step 2 turns to the type now fitted
            t.name = Cut(t.rt, "Name", Fc.TextMedium, 32f, S.White, LoadSide - LoadIn, 0, 100, LoadTileH);
            ShrinkToFit(t.name, 21f);
            t.value = Cut(t.rt, "Value", Fc.Text, 30f, S.Dim, 0, 0, 100, LoadTileH, TextAlignmentOptions.MidlineRight);
            t.delete = MakeBtn(t.rt, "Delete", 0, 8, 56, "", false, () =>
            {
                if (t.data == null || t.data.ReadyMade) return;
                if (pendingDelete == t.data.path) { Delete(t.data); pendingDelete = null; }
                else { pendingDelete = t.data.path; pendingDeleteUntil = Time.unscaledTime + 4f; }
            }, 56f, 28f, 8f);
            t.cross = LineMark.Cross(t.delete.rt, 28f, 28f, 18f, S.Dim).gameObject;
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

        // ---------- saving ----------

        private static TMP_InputField saveName;
        private static SBtn saveBtn;
        private static TextMeshProUGUI saveNote;
        private const float SaveBoxH = C.HeadingH + 10f + C.ButtonH;
        private const int NameMost = 40; // letters

        /// <summary>Step 3: a heading that also says what happened, over the name and SAVE.</summary>
        private static void BuildSaveBox(Transform panel, float y, float w)
        {
            const float saveW = 140f;
            Heading(panel, "Save loadout", y);
            saveNote = Cut(panel, "SaveNote", Fc.Text, C.Caption, S.Dim, C.Pad + 240f, y, w - 240f, C.HeadingH, TextAlignmentOptions.MidlineRight);
            ShrinkToFit(saveNote, 20f);
            y += C.HeadingH + 10f;
            saveName = SearchField(panel, "Name", C.Pad, y, w - saveW - C.TileGap, C.ButtonH, "Name this loadout", C.Reading, magnifier: false);
            saveName.characterLimit = NameMost;
            saveName.onSubmit.AddListener(_ => Save(saveName.text));
            saveBtn = PanelBtn(panel, "Save", C.Pad + w - saveW, y, "Save", false, () => Save(saveName.text), saveW);
        }

        private static void DrawSaveBox(AircraftDefinition def)
        {
            Paint(saveBtn, def != null && !string.IsNullOrWhiteSpace(saveName.text));
            bool recent = News;
            Ui.SetText(saveNote, MissionsScreen.Esc(recent ? status : def != null ? $"weapons, livery and fuel, for {def.code}" : ""));
            saveNote.color = recent ? (statusBad ? S.Red : S.White) : S.Dim;
        }

        private static void Save(string name)
        {
            var inv = F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu");
            var def = F<AircraftDefinition>(inv, "selectedType");
            var loadout = F<LoadoutSelector>(menu, "loadoutSelector");
            name = (name ?? "").Trim();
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
                d.summary = string.Join(", ", parts);

                SavedLoadouts.Write(def, d);
                Remember(d, sels);
                loadedReady = false; // it has no path until its file is read
                Status($"Saved {name}", false);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Saving loadout '{name}': {e}");
                Status("Couldn't save it: " + e.Message, true);
            }
        }

        // ---------- loading ----------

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
                if (li >= 0) ChooseLivery(li);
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
                Remember(d, sels);
                Status(missing == 0 ? $"Loaded {d.name}" : step == 1 ? $"{missing} not available here" : $"Loaded {d.name}, {missing} not available here", missing > 0);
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
