using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using static NOWT.UI.Compact;
using static NOWT.UI.EncyclopediaKit;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The aircraft page's loadout: pick a station, then a weapon, and it hangs on the aircraft (AircraftFitting). The
    /// figures under the list are the aircraft's own. Loadouts saved here are the hangar's (SavedLoadouts).
    /// </summary>
    internal static partial class EncyclopediaAircraft
    {
        private const float LoadY = 8f, ColH = 800f, ListRowH = 64f, InfoH = 108f, TotalsH = 92f, SavedRowH = 64f, SavedHeadH = HeadingH, SavedShown = 3f;
        private const float TotalsY = LoadY + ColH + Gap, SavedY = TotalsY + TotalsH + Gap, SavedListY = SavedY + SavedHeadH + 4f,
            SaveY = SavedListY + SavedShown * SavedRowH + TileGap, LoadoutH = SaveY + ButtonH + Pad, NoStationsH = 120f;
        private const float InnerW = LoadoutW - 2f * Pad, PylonW = 330f, WeaponX = Pad + PylonW + Pad, WeaponW = InnerW - PylonW - Pad;
        private const float SettleTime = 0.3f; // an aircraft stands this long before its weapons go on, so leafing through stays quick

        private static AircraftFitting fitting;
        private static bool armed; // its whole loadout hangs on it, not only the parts of its own shape
        private static float fitAt;
        private static bool noStations, ownPartsDone;
        private static readonly Dictionary<AircraftDefinition, WeaponMount[]> lastFit = new Dictionary<AircraftDefinition, WeaponMount[]>(); // for the session
        private static readonly HashSet<int> split = new HashSet<int>();
        private static List<PylonRow> rows = new List<PylonRow>();
        private static int selected; // a hardpoint set

        private class Pylon
        {
            public RectTransform rt;
            public Plate plate;
            public TextMeshProUGUI name, weapon;
            public H.SBtn split;
            public Hit hit;
        }
        private static readonly List<Pylon> pylons = new List<Pylon>();
        private static RectTransform pylonContent;
        private static ScrollRect pylonScroll;

        private class WeaponRow
        {
            public RectTransform rt;
            public Plate plate;
            public TextMeshProUGUI name, qty, price;
            public Hit hit;
            public int entry;
        }
        private static readonly List<WeaponRow> weaponRows = new List<WeaponRow>();
        private static readonly List<WeaponMount> entries = new List<WeaponMount>(); // the first is none: an empty station
        private static string entriesFor;
        private static TMP_InputField weaponSearch;
        private static ScrollRect weaponScroll;
        private static RectTransform weaponContent;
        private static TextMeshProUGUI infoName, infoText, loadNote;
        private static readonly TextMeshProUGUI[] totals = new TextMeshProUGUI[4];
        private static TextMeshProUGUI pushLabel;
        private static float nextTotals;

        private static void BuildLoadout(RectTransform p)
        {
            pylonScroll = Scroller(p, "Pylons", Pad, LoadY, PylonW, ColH, out pylonContent);
            weaponSearch = H.SearchField(p, "WeaponSearch", WeaponX, LoadY, WeaponW, ButtonH, "Search weapons", Reading);
            weaponSearch.onValueChanged.AddListener(_ => weaponContent.anchoredPosition = Vector2.zero);
            float y = LoadY + ButtonH + TileGap;
            float h = LoadY + ColH - InfoH - Gap - y;
            weaponScroll = Scroller(p, "Weapons", WeaponX - RowSide, y, WeaponRowW, h, out weaponContent);
            for (int i = 0; i < Mathf.CeilToInt(h / ListRowH) + 1; i++) weaponRows.Add(MakeWeaponRow(i));

            RectTransform info = MenuKit.TL(p, "Info", WeaponX, LoadY + ColH - InfoH, WeaponW, InfoH);
            infoName = H.Cut(info, "Name", Fc.TextMedium, Reading, S.White, 0, 10, WeaponW, 48);
            H.ShrinkToFit(infoName, 22f);
            infoText = H.Cut(info, "Text", Fc.Text, Caption, S.Dim, 0, 58, WeaponW, 44);
            H.ShrinkToFit(infoText, 20f);

            RectTransform sum = MenuKit.TL(p, "Totals", Pad, TotalsY, InnerW, TotalsH);
            string[] labels = { "Price", "Load", "T/W", "Radar" };
            for (int i = 0; i < totals.Length; i++)
            {
                float x = i * InnerW / totals.Length, w = InnerW / totals.Length - 16f;
                TextMeshProUGUI l = S.Label(sum, "L", Fc.Text, Caption, S.Dim, x, 0, w, 40);
                l.text = labels[i];
                H.ShrinkToFit(l, 20f);
                if (i == 2) pushLabel = l;
                totals[i] = H.Cut(sum, "V", Fc.TextMedium, 34, S.White, x, 40, w, 46);
            }
            loadNote = S.Label(p, "Note", Fc.Text, Reading, S.Dim, Pad, 30f, InnerW, 60f, 0f, TextAlignmentOptions.Center);
            BuildSaved(p);
        }

        private const float RowSide = 14f, WeaponRowW = WeaponW + 2f * RowSide, PriceW = 130f, PriceX = RowSide + PriceW, QtyW = 92f, QtyX = PriceX + QtyW; // from the right edge

        private static WeaponRow MakeWeaponRow(int i)
        {
            var r = new WeaponRow { rt = MenuKit.TL(weaponContent, "Row" + i, 0, 0, WeaponRowW, ListRowH) };
            r.plate = r.rt.gameObject.AddComponent<Plate>();
            r.name = H.Cut(r.rt, "Name", Fc.Text, Reading, S.White, RowSide, 0, WeaponRowW - QtyX - RowSide, ListRowH);
            H.ShrinkToFit(r.name, 21f);
            r.qty = S.Label(r.rt, "Qty", Fc.Text, Reading, S.Dim, WeaponRowW - QtyX, 0, QtyW, ListRowH, 0f, TextAlignmentOptions.MidlineRight);
            r.price = S.Label(r.rt, "Price", Fc.Text, Reading, S.Body, WeaponRowW - PriceX, 0, PriceW, ListRowH, 0f, TextAlignmentOptions.MidlineRight);
            r.hit = MenuKit.Hit(r.plate, () => { if (r.entry < entries.Count) PickWeapon(entries[r.entry]); });
            return r;
        }

        // ---------- the aircraft's weapons ----------

        /// <summary>For a newly shown aircraft: only the parts of its own shape hang on it until its loadout is open.</summary>
        private static void StartLoadout()
        {
            selected = 0;
            split.Clear();
            noStations = ownPartsDone = false;
            fitAt = Time.unscaledTime + SettleTime;
            entriesFor = null;
            weaponSearch.text = "";
            status = null;
            pendingDelete = null;
        }

        private static void DropFitting()
        {
            if (fitting == null) return;
            fitting.Clear();
            fitting = null;
            armed = false;
        }

        /// <summary>What the aircraft last carried here, or else its first loadout.</summary>
        private static WeaponMount[] Wanted => lastFit.TryGetValue(current, out WeaponMount[] last) ? last : AircraftFitting.Default(shown);

        /// <summary>True once the aircraft stands there with its weapons.</summary>
        private static bool ReadyToFit()
        {
            if (armed) return true;
            if (noStations || shown == null || Time.unscaledTime < fitAt) return false;
            fitting ??= AircraftFitting.For(shown);
            if (fitting == null) { noStations = true; return false; }
            armed = true;
            fitting.OpenBays(true);
            if (!fitting.Fit(Wanted)) Say("The game couldn't mount its loadout", true);
            nextTotals = 0f;
            return true;
        }

        /// <summary>
        /// Beside the facts the aircraft carries no weapons, but it has its radome or turret, which the game counts among
        /// them. One that was taken off on the loadout page stays off.
        /// </summary>
        private static void WearOwnParts()
        {
            if (ownPartsDone || shown == null || Time.unscaledTime < fitAt) return;
            ownPartsDone = true;
            if (fitting != null) return;
            WeaponMount[] parts = AircraftFitting.OwnParts(shown, Wanted);
            if (parts == null) return;
            fitting = AircraftFitting.For(shown);
            fitting.Fit(parts); // a failure is in the log, and the aircraft stands there without them
        }

        private static PylonRow SelectedRow => rows.Find(r => r.first == selected || r.second == selected);

        private static void PickWeapon(WeaponMount weapon)
        {
            if (fitting == null || fitting.BlockedBy(selected) >= 0) return;
            PylonRow row = SelectedRow;
            split.Remove(row.first);     // once both sides carry the same again, they are a pair again
            split.Remove(row.first - 1);
            if (fitting.Fit(row, weapon)) lastFit[current] = fitting.Fitted;
            else Say("The game couldn't mount it", true);
            nextTotals = 0f;
        }

        // ---------- draw ----------

        private static void DrawLoadout()
        {
            bool ready = ReadyToFit();
            Ui.SetText(loadNote, noStations ? "This one carries no weapons." : "");
            foreach (Transform t in loadoutPage)
                if (t != loadNote.transform && t.gameObject.activeSelf == noStations && !IsScrollbar(t)) t.gameObject.SetActive(!noStations);
            if (!ready) return;
            rows = PylonRows.Build(Array.ConvertAll(fitting.sets, s => s.SymmetryWithPrev),
                Enumerable.Range(0, fitting.sets.Length).Select(i => fitting[i] != null ? fitting[i].name : "").ToList(), split);
            DrawPylons();
            DrawWeapons();
            DrawTotals();
            DrawSaved();
        }

        /// <summary>The scroll areas switch their own bars on and off.</summary>
        private static bool IsScrollbar(Transform t) => t.GetComponent<Scrollbar>() != null;

        private static string StationName(PylonRow row) => AircraftFitting.StationName(fitting.sets, row);

        private static void DrawPylons()
        {
            float h = Mathf.Clamp((ColH + TileGap) / rows.Count - TileGap, PylonLeast, 100f);
            for (int i = 0; i < Mathf.Max(rows.Count, pylons.Count); i++)
            {
                if (i >= pylons.Count) pylons.Add(MakePylon(i));
                Pylon p = pylons[i];
                bool use = i < rows.Count;
                if (p.rt.gameObject.activeSelf != use) p.rt.gameObject.SetActive(use);
                if (!use) continue;
                PylonRow row = rows[i];
                bool on = row.first == selected || row.second == selected;
                int blocked = fitting.BlockedBy(row.first);
                WeaponMount w = fitting[row.first];
                MenuKit.Move(p.rt, 0, i * (h + TileGap), PylonW, h);
                p.weapon.rectTransform.sizeDelta = new Vector2(PylonW - 2f * RowSide, h - PylonHeadH - 6f);
                Ui.SetText(p.name, MissionsScreen.Esc(StationName(row)));
                Ui.SetText(p.weapon, blocked >= 0 ? $"Blocked by {MissionsScreen.Esc(fitting.sets[blocked].name ?? "another station")}"
                    : w != null ? MissionsScreen.Esc(H.Pretty(w.mountName)) : "Empty");
                p.weapon.color = blocked < 0 && w != null ? S.White : S.Faint;
                p.name.color = S.Dim;
                p.plate.SetPicked(on);
                p.plate.SetFill(p.hit.hover ? S.Hover : Color.clear);
                if (p.split.rt.gameObject.activeSelf != row.Pair) p.split.rt.gameObject.SetActive(row.Pair);
                if (row.Pair) H.Paint(p.split, true);
                p.name.rectTransform.sizeDelta = new Vector2(PylonW - 2f * RowSide - (row.Pair ? SplitW + 6f : 0f), PylonHeadH);
            }
            pylonContent.sizeDelta = new Vector2(PylonW, rows.Count * (h + TileGap) - TileGap);
        }

        private const float PylonHeadH = 42f, PylonLeast = 84f, SplitW = 90f;

        private static Pylon MakePylon(int i)
        {
            var p = new Pylon { rt = MenuKit.TL(pylonContent, "Pylon" + i, 0, 0, PylonW, 100) };
            p.plate = p.rt.gameObject.AddComponent<Plate>();
            p.hit = MenuKit.Hit(p.plate, () => { if (i < rows.Count) SelectStation(rows[i].first); });
            p.name = H.Cut(p.rt, "Name", Fc.Text, Caption, S.Dim, RowSide, 4, PylonW - 2f * RowSide, PylonHeadH);
            H.ShrinkToFit(p.name, 20f);
            p.weapon = H.Cut(p.rt, "Weapon", Fc.TextMedium, Reading, S.White, RowSide, PylonHeadH, PylonW - 2f * RowSide, 60);
            H.ShrinkToFit(p.weapon, 20f);
            p.split = H.MakeBtn(p.rt, "Split", PylonW - SplitW - 6f, 4, 42, "Split", false, () => { if (fitting != null && i < rows.Count) split.Add(rows[i].first); }, SplitW, Caption);
            return p;
        }

        private static void SelectStation(int set)
        {
            if (fitting == null || selected == set) return;
            selected = set;
            weaponSearch.text = "";
        }

        private static void DrawWeapons()
        {
            PylonRow row = SelectedRow;
            bool usable = fitting.BlockedBy(row.first) < 0;
            List<WeaponMount> options = fitting.options[row.first];
            string typed = (weaponSearch.text ?? "").Trim(), key = $"{row.first} {usable} {typed}";
            if (key != entriesFor)
            {
                bool other = entriesFor == null || entriesFor.Split(' ')[0] != row.first.ToString();
                entriesFor = key;
                entries.Clear();
                if (usable)
                {
                    if (typed.Length == 0) entries.Add(null);
                    foreach (WeaponMount m in options)
                        if (typed.Length == 0 || Contains(m.mountName, typed) || Contains(H.GroupOf(m), typed)) entries.Add(m);
                }
                ((TextMeshProUGUI)weaponSearch.placeholder).text = options.Count == 1 ? "Search 1 weapon" : $"Search {options.Count} weapons";
                weaponContent.sizeDelta = new Vector2(WeaponRowW, entries.Count * ListRowH);
                if (other)
                {
                    // start at the fitted weapon
                    float most = Mathf.Max(0f, weaponContent.sizeDelta.y - weaponScroll.viewport.sizeDelta.y);
                    weaponScroll.StopMovement();
                    weaponContent.anchoredPosition = new Vector2(0f, Mathf.Clamp((entries.IndexOf(fitting[row.first]) - 4) * ListRowH, 0f, most));
                }
            }

            int points = fitting.sets[row.first].hardpoints.Count + (row.Pair ? fitting.sets[row.second].hardpoints.Count : 0);
            int top = Mathf.Max(0, Mathf.FloorToInt(weaponContent.anchoredPosition.y / ListRowH));
            WeaponMount inspected = fitting[row.first];
            for (int i = 0; i < weaponRows.Count; i++)
            {
                WeaponRow r = weaponRows[i];
                r.entry = top + i;
                bool use = r.entry < entries.Count;
                if (r.rt.gameObject.activeSelf != use) r.rt.gameObject.SetActive(use);
                if (!use) continue;
                WeaponMount m = entries[r.entry];
                r.rt.anchoredPosition = new Vector2(0f, -r.entry * ListRowH);
                string name = "Empty", qty = "", price = "";
                if (m != null)
                {
                    H.Split(m.mountName ?? m.name, true, out name, out qty);
                    if (qty.Length > 0) qty = "×" + qty;
                    price = H.Price(m, points);
                }
                bool on = m == fitting[row.first];
                Ui.SetText(r.name, MissionsScreen.Esc(name));
                Ui.SetText(r.qty, qty);
                Ui.SetText(r.price, price);
                r.name.color = m == null && !on ? S.Dim : S.White;
                r.plate.SetPicked(on);
                r.plate.SetFill(r.hit.hover ? S.Hover : Color.clear);
                if (r.hit.hover && m != null) inspected = m;
            }
            DrawInfo(usable ? inspected : null, usable);
        }

        private static bool Contains(string s, string part) => s != null && s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        private static WeaponMount infoFor;
        private static void DrawInfo(WeaponMount m, bool usable)
        {
            if (m == null)
            {
                infoFor = null;
                Ui.SetText(infoName, usable ? "Empty station" : "Blocked station");
                Ui.SetText(infoText, usable ? "Pick a weapon, and it hangs on the aircraft." : "Empty the other station to use this one.");
                return;
            }
            if (m == infoFor) return;
            infoFor = m;
            WeaponInfo info = m.info;
            string name = info != null && !string.IsNullOrEmpty(info.weaponName) ? info.weaponName : m.mountName;
            infoName.text = $"{MissionsScreen.Esc(name)}  <size=78%><color=#6FA8DC>{H.GroupOf(m)}</color></size>";
            var parts = new List<string>();
            if (info != null)
            {
                if (info.costPerRound > 0f) parts.Add(UnitConverter.ValueReading(info.costPerRound) + (info.gun ? " a round" : " each"));
                if (info.targetRequirements.maxRange > 0f && !info.cargo && !info.troops) parts.Add(UnitConverter.DistanceReading(info.targetRequirements.maxRange));
                if (info.massPerRound > 0f && !info.gun) parts.Add(UnitConverter.WeightReading(info.massPerRound));
                float blast = WeaponFacts.Blast(m);
                if (blast > 0f) parts.Add(UnitConverter.YieldReading(blast) + " TNT");
            }
            infoText.text = string.Join(", ", parts);
        }

        private static void DrawTotals()
        {
            if (Time.unscaledTime < nextTotals) return;
            nextTotals = Time.unscaledTime + 0.5f;
            Ui.SetText(totals[0], fitting.Value);
            Ui.SetText(totals[1], fitting.Load);
            Ui.SetText(totals[2], fitting.Push(out bool power));
            Ui.SetText(totals[3], fitting.Rcs);
            Ui.SetText(pushLabel, $"{(power ? "P/W" : "T/W")}, {fitting.fuel * 100f:0}% fuel");
        }

        // ---------- saved loadouts ----------

        private class SavedRow { public RectTransform rt; public TextMeshProUGUI name, summary; public H.SBtn load, delete; public SavedLoadout data; }
        private static readonly List<SavedRow> savedRows = new List<SavedRow>();
        private static List<SavedLoadout> saved = new List<SavedLoadout>();
        private static AircraftDefinition savedFor;
        private static int savedVersion = -1;
        private static RectTransform savedContent;
        private static TextMeshProUGUI savedHead, savedSide;
        private static TMP_InputField saveName;
        private static H.SBtn saveBtn;
        private static SavedLoadout pendingDelete;
        private static float pendingUntil, statusUntil;
        private static string status;
        private static bool statusBad;

        private static void BuildSaved(RectTransform p)
        {
            const float saveW = 140f;
            savedHead = S.Label(p, "SavedHead", Fc.TextMedium, Title, S.White, Pad, SavedY, 400, SavedHeadH);
            savedSide = H.Cut(p, "SavedSide", Fc.Text, Caption, S.Dim, Pad + 380f, SavedY, InnerW - 380f, SavedHeadH, TextAlignmentOptions.MidlineRight);
            Scroller(p, "Saved", Pad, SavedListY, InnerW, SavedShown * SavedRowH, out savedContent);
            saveName = H.SearchField(p, "SaveName", Pad, SaveY, InnerW - saveW - Gap, ButtonH, "Name this loadout", Reading, magnifier: false);
            saveName.characterLimit = 40;
            saveName.onSubmit.AddListener(_ => Save());
            saveBtn = H.MakeBtn(p, "Save", Pad + InnerW - saveW, SaveY, ButtonH, "Save", false, Save, saveW, Label);
        }

        private static void DrawSaved()
        {
            if (savedFor != current || savedVersion != SavedLoadouts.Version)
            {
                savedFor = current;
                savedVersion = SavedLoadouts.Version;
                saved = SavedLoadouts.Read(current);
                savedContent.sizeDelta = new Vector2(InnerW, saved.Count * SavedRowH);
            }
            if (pendingDelete != null && Time.unscaledTime > pendingUntil) pendingDelete = null;
            Ui.SetText(savedHead, "Saved for " + (current.code ?? ""));
            bool news = status != null && Time.unscaledTime < statusUntil;
            Ui.SetText(savedSide, news ? MissionsScreen.Esc(status) : saved.Count > 0 ? "also in the hangar's list" : "none yet; the hangar will list them too");
            savedSide.color = !news ? S.Dim : statusBad ? S.Red : S.White;
            H.Paint(saveBtn, !string.IsNullOrWhiteSpace(saveName.text));

            for (int i = 0; i < Mathf.Max(saved.Count, savedRows.Count); i++)
            {
                if (i >= savedRows.Count) savedRows.Add(MakeSavedRow(i));
                SavedRow r = savedRows[i];
                bool use = i < saved.Count;
                if (r.rt.gameObject.activeSelf != use) r.rt.gameObject.SetActive(use);
                if (!use) continue;
                r.data = saved[i];
                Ui.SetText(r.name, MissionsScreen.Esc(r.data.name));
                Ui.SetText(r.summary, MissionsScreen.Esc(r.data.summary));
                float nameW = Mathf.Min(S.Width(r.name) + 4f, InnerW * 0.4f), end = InnerW - LoadW - DeleteW - TileGap - 10f;
                r.name.rectTransform.sizeDelta = new Vector2(nameW, SavedRowH);
                MenuKit.Move(r.summary.rectTransform, nameW + 14f, 0, end - nameW - 26f, SavedRowH);
                bool sure = pendingDelete == r.data;
                Ui.SetText(r.delete.label, sure ? "Sure?" : "Delete");
                r.delete.alarm = sure;
                H.Paint(r.load, true);
                H.Paint(r.delete, true);
            }
        }

        private const float LoadW = 110f, DeleteW = 132f;

        private static SavedRow MakeSavedRow(int i)
        {
            var r = new SavedRow { rt = MenuKit.TL(savedContent, "Saved" + i, 0, i * SavedRowH, InnerW, SavedRowH) };
            r.name = H.Cut(r.rt, "Name", Fc.Text, Reading, S.White, 0, 0, 10, SavedRowH);
            r.summary = H.Cut(r.rt, "Summary", Fc.Text, Caption, S.Dim, 0, 0, 10, SavedRowH);
            r.load = H.MakeBtn(r.rt, "Load", InnerW - DeleteW - TileGap - LoadW, 6, 52, "Load", false, () => Load(r.data), LoadW, 30f);
            r.delete = H.MakeBtn(r.rt, "Delete", InnerW - DeleteW, 6, 52, "Delete", false, () =>
            {
                if (pendingDelete != r.data) { pendingDelete = r.data; pendingUntil = Time.unscaledTime + 4f; return; }
                pendingDelete = null;
                try { SavedLoadouts.Delete(r.data); Say($"Deleted {r.data.name}", false); }
                catch (Exception e) { Plugin.Log.LogWarning($"Deleting saved loadout {r.data.path}: {e.Message}"); Say("Couldn't delete it", true); }
            }, DeleteW, 30f);
            return r;
        }

        private static void Say(string text, bool bad)
        {
            status = text;
            statusBad = bad;
            statusUntil = Time.unscaledTime + 4f;
        }

        private static void Load(SavedLoadout d)
        {
            if (fitting == null || d == null) return;
            int missing = 0;
            var want = new WeaponMount[fitting.sets.Length];
            for (int i = 0; i < want.Length && i < d.mounts.Count; i++)
            {
                string name = d.mounts[i] ?? "";
                if (name.Length == 0) continue;
                want[i] = fitting.options[i].Find(m => m.name == name);
                if (want[i] == null) missing++;
            }
            split.Clear();
            if (!fitting.Fit(want)) { Say("The game couldn't mount it", true); return; }
            lastFit[current] = fitting.Fitted;
            if (d.fuel >= 0f) fitting.fuel = Mathf.Clamp01(d.fuel);
            int livery = liveries.FindIndex(l => l.label == d.livery);
            if (livery >= 0 && livery != paint) SetPaint(livery);
            nextTotals = 0f;
            Say(missing == 0 ? $"Loaded {d.name}" : $"Loaded {d.name}, {missing} no longer fit", missing > 0);
        }

        private static void Save()
        {
            string name = (saveName.text ?? "").Trim();
            if (fitting == null || name.Length == 0) return;
            try
            {
                var d = new SavedLoadout { name = name, fuel = fitting.fuel, value = fitting.Value };
                for (int i = 0; i < fitting.sets.Length; i++)
                {
                    d.mounts.Add(fitting[i] != null ? fitting[i].name : "");
                    d.hardpoints.Add(fitting.sets[i].name ?? "");
                }
                if (paint < liveries.Count) d.livery = liveries[paint].label;
                var parts = rows.Where(r => fitting[r.first] != null).Select(r => H.Pretty(fitting[r.first].mountName)).ToList();
                parts.Add($"{fitting.fuel * 100f:0}% fuel");
                d.summary = string.Join(", ", parts);
                SavedLoadouts.Write(current, d);
                saveName.text = "";
                Say($"Saved {name}", false);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Saving loadout '{name}': {e}");
                Say("Couldn't save it: " + e.Message, true);
            }
        }

        // ---------- marks on the aircraft ----------

        private static RectTransform marks, markBox;
        private static Image markLine;
        private static TextMeshProUGUI markText;
        private static readonly List<Image> dots = new List<Image>();

        private const float MarkH = 52f;

        private static void BuildPylonMarks(Transform t)
        {
            marks = MenuKit.TL(t, "Marks", 0, 0, 10, 10);
            markLine = MenuKit.Box(marks, "Line", 0, 0, 2, 90, S.White);
            markBox = H.SBox(marks, "Label", 0, 0, 10, MarkH);
            markText = H.Cut(markBox, "T", Fc.Text, Caption, S.White, 16, 0, 10, MarkH);
        }

        /// <summary>A dot at every station of the aircraft, and a label over the selected one.</summary>
        private static void DrawPylonMarks()
        {
            bool on = onLoadout && fitting != null && shown != null && cam != null;
            if (marks.gameObject.activeSelf != on) marks.gameObject.SetActive(on);
            if (!on) return;
            int n = 0;
            Vector2 label = Vector2.zero;
            bool labelled = false;
            PylonRow row = SelectedRow;
            for (int i = 0; i < fitting.sets.Length; i++)
            {
                bool picked = i == row.first || i == row.second;
                foreach (Hardpoint h in fitting.sets[i].hardpoints)
                {
                    if (h == null || h.transform == null || !OnCanvas(h.transform.position, out Vector2 at)) continue;
                    if (n >= dots.Count)
                    {
                        Image d = MenuKit.Box(marks, "Dot", 0, 0, 10, 10, S.Body);
                        d.sprite = Ui.Disc;
                        dots.Add(d);
                    }
                    float size = picked ? 20f : 13f;
                    dots[n].color = picked ? S.White : MenuKit.A(S.Body, 0.75f);
                    dots[n].gameObject.SetActive(true);
                    MenuKit.Move(dots[n++].rectTransform, at.x - size / 2f, at.y - size / 2f, size, size);
                    if (picked && (!labelled || at.y < label.y)) { labelled = true; label = at; }
                }
            }
            for (int i = n; i < dots.Count; i++) dots[i].gameObject.SetActive(false);
            markLine.gameObject.SetActive(labelled);
            markBox.gameObject.SetActive(labelled);
            if (!labelled) return;
            WeaponMount w = fitting[row.first];
            Ui.SetText(markText, $"{MissionsScreen.Esc(StationName(row))}: {(w != null ? MissionsScreen.Esc(H.Pretty(w.mountName)) : "Empty")}");
            FreeArea room = UnitRoom(curtain, LoadoutW, card.top);
            float width = Mathf.Min(S.Width(markText) + 36f, room.w - 20f), top = Mathf.Max(room.y + 12f, label.y - 240f);
            MenuKit.Move(markBox, Mathf.Clamp(label.x - 24f, room.x, room.x + room.w - width), top, width, MarkH);
            markText.rectTransform.sizeDelta = new Vector2(width - 32f, MarkH);
            MenuKit.Move(markLine.rectTransform, label.x - 1f, top + MarkH, 2f, Mathf.Max(0f, label.y - top - MarkH));
        }

        /// <summary>Where a point of the world is on the page, if it is in the part the boxes leave free.</summary>
        private static bool OnCanvas(Vector3 world, out Vector2 at)
        {
            at = default;
            Vector3 p = cam.WorldToViewportPoint(world);
            if (p.z <= 0f) return false;
            Vector2 size = ((RectTransform)root.transform).rect.size;
            at = new Vector2(p.x * size.x, (1f - p.y) * size.y);
            FreeArea room = UnitRoom(curtain, LoadoutW, card.top);
            return at.x > room.x && at.x < room.x + room.w && at.y > room.y && at.y < room.y + room.h;
        }
    }
}
