using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>One saved loadout, one JSON file next to our DLLs ("Loadout - CI-22 Cricket - Ground strike.json").</summary>
    [Serializable]
    internal class SavedHangarLoadout
    {
        public int version = 1;
        public string name = "";
        public string aircraft = "";      // the aircraft's asset name: only that aircraft lists the file
        public string aircraftName = "";  // its display name, for people reading the file
        public List<string> hardpoints = new List<string>(); // per hardpoint set, in the game's order
        public List<string> mounts = new List<string>();     // the fitted mount's asset name per set, "" = empty
        public string livery = "";
        public float fuel = -1f;
        public int flares = -1, chaff = -1, decoys = -1;   // CNO-EVIL's counts, -1 = not saved
        public string value = "", summary = "";
        [NonSerialized] public string path;
    }

    /// <summary>
    /// Saved loadouts (hangar canvas, HangarFlow boards 1 and 3): saved on step 3 under a name, listed for the
    /// selected aircraft under the tiles on step 1 to load or delete. Loading sets the game's own hardpoint
    /// dropdowns the way the game applies its remembered loadout (SetValue, then UpdateWeapons and SaveDefaults),
    /// plus livery, fuel and CNO-EVIL's countermeasures. A weapon the base can't supply stays as it was.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float SavedRowH = 80f, SavedHead = 56f, SavedFoot = 24f, SavedEmptyH = 64f;
        private const int SavedMostRows = 4; // then the list scrolls
        private const string FilePrefix = "Loadout - ";

        private static readonly List<SavedHangarLoadout> saved = new List<SavedHangarLoadout>();
        private static AircraftDefinition savedFor;
        private static bool savedDirty = true;
        private static RectTransform savedBox, savedContent;
        private static ScrollRect savedScroll;
        private static TextMeshProUGUI savedSide;
        private static readonly List<SavedRow> savedRows = new List<SavedRow>();
        private static string pendingDelete;
        private static float pendingDeleteUntil, statusUntil;
        private static string status;
        private static bool statusBad;

        private class SavedRow
        {
            public RectTransform rt;
            public TextMeshProUGUI name, summary, value;
            public SBtn load, delete;
            public GameObject cross;
            public SavedHangarLoadout data;
        }

        private static string LoadoutDir => Path.GetDirectoryName(typeof(HangarScreen).Assembly.Location);

        // ---------- step 1: the list ----------

        private static void BuildSavedList(RectTransform p)
        {
            // sits at the bottom of the column, as tall as its rows (DrawSavedList); bottom-right corner cut at 45°
            savedBox = SBox(p, "SavedLoadouts", Pad, 0, S1LeftW, SavedEmptyH, 24f, 24f);
            Lbl(savedBox, "SAVED LOADOUTS", 24, 20);
            savedSide = Cut(savedBox, "Side", Fc.Text, 24, S.Dim, 300, 12, S1LeftW - 324, 40, TextAlignmentOptions.MidlineRight);
            savedScroll = Scroller(savedBox, "Rows", 0, SavedHead, S1LeftW, SavedRowH, out savedContent);
        }

        private static float SavedHeight(int rows) => rows == 0 ? SavedEmptyH : SavedHead + Mathf.Min(rows, SavedMostRows) * SavedRowH + SavedFoot;

        /// <summary>Draws the list and returns where its top edge is: it takes only the height its rows need.</summary>
        private static float DrawSavedList(AircraftDefinition def)
        {
            if (def != savedFor || savedDirty) { savedFor = def; savedDirty = false; ReadSaved(def); }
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
            ((RectTransform)savedScroll.verticalScrollbar.transform).sizeDelta = new Vector2(6f, rowsH);

            for (int i = 0; i < saved.Count; i++)
            {
                if (i >= savedRows.Count) savedRows.Add(MakeSavedRow(i));
                SavedRow r = savedRows[i];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                r.rt.anchoredPosition = new Vector2(0f, -i * SavedRowH);
                r.data = saved[i];
                Ui.SetText(r.name, r.data.name);
                Ui.SetText(r.summary, r.data.summary);
                Ui.SetText(r.value, r.data.value);

                // ✕, then DELETE in red to confirm; the row's texts end before the buttons
                bool confirm = pendingDelete == r.data.path;
                float dw = Relabel(r.delete, confirm ? "DELETE" : "");
                if (!confirm && dw != 52f) { r.delete.rt.sizeDelta = new Vector2(52f, 52f); r.delete.label.rectTransform.sizeDelta = r.delete.rt.sizeDelta; dw = 52f; }
                r.delete.tubeOverride = confirm ? S.Red : (Color?)null;
                if (r.cross.activeSelf == confirm) r.cross.SetActive(!confirm);
                float dx = S1LeftW - 24f - dw;
                r.delete.rt.anchoredPosition = new Vector2(dx, -14f);
                float lx = dx - 16f - r.load.rt.sizeDelta.x;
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
            NeonRule.Add(r.rt, 0, 0, S1LeftW);
            r.name = Cut(r.rt, "Name", Fc.Text, 28, S.White, 24, 6, 300, 40);
            r.summary = Cut(r.rt, "Summary", Fc.Text, 22, S.Dim, 24, 42, 300, 32);
            r.value = Cut(r.rt, "Value", Fc.Text, 24, S.Body, 0, 0, 150, SavedRowH, TextAlignmentOptions.MidlineRight);
            r.load = MakeBtn(r.rt, "Load", 0, 14, 52, "LOAD", true, () => { if (r.data != null) Apply(r.data); }, 0f, 18f);
            r.delete = MakeBtn(r.rt, "Delete", 0, 18, 52, "", false, () =>
            {
                if (r.data == null) return;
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

        // ---------- files ----------

        private static void ReadSaved(AircraftDefinition def)
        {
            saved.Clear();
            if (def == null) return;
            try
            {
                foreach (string file in Directory.GetFiles(LoadoutDir, FilePrefix + "*.json"))
                {
                    try
                    {
                        var d = JsonUtility.FromJson<SavedHangarLoadout>(File.ReadAllText(file));
                        if (d == null || d.aircraft != def.name) continue;
                        d.path = file;
                        saved.Add(d);
                    }
                    catch (Exception e) { Plugin.Log.LogWarning($"Saved loadout {Path.GetFileName(file)} can't be read: {e.Message}"); }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Saved loadouts: {e.Message}"); }
            saved.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// The file to save this loadout in. The same name replaces the old one, but two names can clean up to one file
        /// name ("CAS/SEAD" and "CAS_SEAD"): then the second gets a number instead of overwriting the first.
        /// </summary>
        private static string FileFor(AircraftDefinition def, string name)
        {
            string raw = $"{FilePrefix}{def.unitName ?? def.name} - {name}";
            foreach (char c in Path.GetInvalidFileNameChars()) raw = raw.Replace(c, '_');
            string path = Path.Combine(LoadoutDir, raw + ".json");
            for (int n = 2; HoldsAnother(path, def, name); n++) path = Path.Combine(LoadoutDir, $"{raw} ({n}).json");
            return path;
        }

        private static bool HoldsAnother(string path, AircraftDefinition def, string name)
        {
            if (!File.Exists(path)) return false;
            try
            {
                var d = JsonUtility.FromJson<SavedHangarLoadout>(File.ReadAllText(path));
                return d != null && (d.aircraft != def.name || !string.Equals(d.name, name, StringComparison.OrdinalIgnoreCase));
            }
            catch (ArgumentException) { return false; } // not a readable loadout: replace it
        }

        private static void Delete(SavedHangarLoadout d)
        {
            try { File.Delete(d.path); Status($"Deleted {d.name}", false); }
            catch (Exception e) { Plugin.Log.LogWarning($"Deleting saved loadout {d.path}: {e.Message}"); Status("Couldn't delete it", true); }
            savedDirty = true;
        }

        // ---------- saving (step 3) ----------

        private static TMP_InputField saveName;
        private static SBtn saveBtn;
        private static TextMeshProUGUI saveFor, saveNote;
        private const string SaveNoteText = "Weapons, livery, fuel and countermeasures. The same name replaces the old one.";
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
                var d = new SavedHangarLoadout { name = name, aircraft = def.name, aircraftName = def.unitName ?? def.name };
                var sels = F<List<WeaponSelector>>(loadout, "weaponSelectors") ?? new List<WeaponSelector>();
                foreach (WeaponSelector s in sels)
                {
                    WeaponMount m = s.GetValue();
                    d.mounts.Add(m != null ? m.name : "");
                    d.hardpoints.Add(F<HardpointSet>(s, "hardpointSet")?.name ?? "");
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

                string path = FileFor(def, name);
                File.WriteAllText(path, JsonUtility.ToJson(d, true));
                Plugin.Log.LogInfo($"Saved loadout '{name}' for {def.name} to {path}");
                Status($"Saved {name}", false);
                savedDirty = true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Saving loadout '{name}': {e}");
                Status("Couldn't save it: " + e.Message, true);
            }
        }

        // ---------- loading (step 1) ----------

        private static void Apply(SavedHangarLoadout d)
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
