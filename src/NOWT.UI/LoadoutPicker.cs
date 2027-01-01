using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The hangar's and encyclopedia's weapon picker for an aircraft that isn't there yet: Theater Command opens it beside
    /// its Buy window, by name (its licence keeps the two apart, so only .NET, Unity and game types cross over). Every
    /// change goes back at once. What may be carried, why not, and what it costs stay the other mod's to say. It lies over
    /// a running battle, so nothing is mounted (<see cref="PrefabFitting"/>), and it is only drawn anew when something
    /// changed or the mouse moved. LoadoutPickerView has the layout.
    /// </summary>
    internal static partial class LoadoutPicker
    {
        private const float RecheckEvery = 1f; // seconds: stock and prices change while it is open
        private const float DrawEvery = 0.25f;
        private const float Settle = 0.12f;    // a weapon is under the pointer this long before its model is loaded
        private const float Pictures = 30f;    // of the turning weapon, a second at most

        private static PrefabFitting fit;
        private static AircraftDefinition aircraft;
        private static Func<int, WeaponMount, string> refuse;
        private static Func<Loadout, float> priceOf;
        private static Action<Loadout, float, string> changed;
        private static Action closed;

        private static readonly HashSet<int> split = new HashSet<int>();
        private static List<PylonRow> rows = new List<PylonRow>();
        private static int selected; // a hardpoint set
        private static readonly List<WeaponMount> offered = new List<WeaponMount>(); // beside entries: the first is none
        private static List<SavedLoadout> loadouts = new List<SavedLoadout>();       // beside cards
        private static readonly List<Loadout.Mount[]> wanted = new List<Loadout.Mount[]>();
        private static readonly Dictionary<(int set, WeaponMount weapon), string> refusals = new Dictionary<(int set, WeaponMount weapon), string>();
        private static int loadoutsVersion = -1;
        private static SavedLoadout pendingDelete;
        private static float pendingUntil, noteUntil, recheckAt, drawAt, inspectedAt;
        private static bool dirty;
        private static bool owed; // the loadout it was opened with had weapons that don't fit: the other mod hears of it
        private static Vector3 mouse;
        private static WeaponMount inspected, described;
        private static string query = "";
        private static PickerShape layout;
        private static int longest; // the most weapons any station offers
        private static readonly FrameCost cost = new FrameCost();

        // ---------- called by the other mod ----------

        /// <summary>
        /// Shows the panel in the free part of the screen. False when the aircraft has no stations or the room is too
        /// small; then the caller keeps its own. Opening again replaces what was open, without calling closed.
        /// </summary>
        /// <param name="side">May be null, like from: then only what fits the aircraft counts.</param>
        /// <param name="start">The loadout to begin with; null for an empty aircraft. Cargo in it is kept.</param>
        /// <param name="fuel">0 to 1, what the flight leaves with. The figures are for this much; the fuel of a picked loadout isn't taken over.</param>
        /// <param name="room">Screen pixels, y from the top.</param>
        /// <param name="refuse">Hardpoint set and weapon: "" when it may be carried, a few words why not, null to leave it out.</param>
        /// <param name="price">Of a loadout, in millions; null for the game's value.</param>
        /// <param name="changed">After every change: the whole loadout, the fuel, and the name of the ready-made or saved loadout it is, or "".</param>
        /// <param name="closed">The player closed it.</param>
        public static bool Open(AircraftDefinition aircraft, FactionHQ side, Airbase from, Loadout start, float fuel, Rect room,
            Func<int, WeaponMount, string> refuse, Func<Loadout, float> price, Action<Loadout, float, string> changed, Action closed)
        {
            Close();
            try
            {
                if (!RoomFor(room)) return false;
                fit = PrefabFitting.For(aircraft, side, from);
                if (fit == null) return false;
                LoadoutPicker.aircraft = aircraft;
                LoadoutPicker.refuse = refuse;
                priceOf = price;
                LoadoutPicker.changed = changed;
                LoadoutPicker.closed = closed;
                fit.fuel = Mathf.Clamp01(fuel);
                var want = new Loadout.Mount[fit.sets.Length];
                for (int i = 0; start != null && i < want.Length && i < start.mounts.Count; i++) want[i] = start.mounts[i].Clone();
                fit.Fit(want);
                owed = !PrefabFitting.Same(want, fit.mounts);
                split.Clear();
                selected = 0;
                query = "";
                note = "";
                inspected = described = null;
                pendingDelete = null;
                cost.Clear();
                if (root == null) root = MenuKit.Canvas("NOWT.LoadoutPicker", 90, S.Scale, menu: false, follow: true);
                root.SetActive(true);
                loadoutsVersion = SavedLoadouts.Version;
                loadouts = SavedLoadouts.ReadyMade(aircraft).Concat(SavedLoadouts.Read(aircraft)).ToList();
                refusals.Clear();
                rows = RowsOf(fit, split);
                longest = Longest();
                Build(ShapeFor(room));
                PanelRoom.Place(panel, room);
                Recheck();
                ScrollToFitted();
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Weapon picker: could not open: {e}");
                Close();
                return false;
            }
        }

        public static bool IsOpen() => root != null && root.activeSelf;

        /// <summary>The free part of the screen changed. Closes the panel, and says so, when it no longer fits.</summary>
        public static void Move(Rect room)
        {
            if (!IsOpen()) return;
            if (!RoomFor(room)) { CloseByPlayer(); return; }
            PickerShape fits = ShapeFor(room);
            if (fits.W != layout.W || fits.H != layout.H) { Build(fits); dirty = true; }
            PanelRoom.Place(panel, room);
        }

        /// <summary>Hides the panel without calling closed.</summary>
        public static void Close()
        {
            if (IsOpen())
            {
                root.SetActive(false);
                WeaponTurntable.Hide();
                if (cost.Frames > 0) Plugin.Log.LogInfo($"Weapon picker: {cost.Summary()}.");
            }
            fit = null;
            aircraft = null;
            refuse = null; priceOf = null; changed = null; closed = null;
        }

        /// <summary>The part of the screen under the panel, pixels with y from the top; empty when closed.</summary>
        public static Rect Covered() => IsOpen() && panel != null ? PanelRoom.Covered(panel) : default;

        /// <summary>
        /// Takes over one loadout the other mod has saved: a weapon key per hardpoint set, "" for none. 1: saved. 0: the
        /// aircraft has a loadout of that name already. -1: it can't be read.
        /// </summary>
        public static int Adopt(string aircraftJsonKey, string name, string[] weaponKeys)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(name) || weaponKeys == null || !Encyclopedia.Lookup.TryGetValue(aircraftJsonKey ?? "", out UnitDefinition unit)) return -1;
                PrefabFitting f = PrefabFitting.For(unit as AircraftDefinition);
                if (f == null) return -1;
                name = name.Trim();
                if (SavedLoadouts.Read(f.kind).Any(d => string.Equals(d.name, name, StringComparison.OrdinalIgnoreCase))) return 0;
                var want = new Loadout.Mount[f.sets.Length];
                int missing = 0;
                for (int i = 0; i < want.Length && i < weaponKeys.Length; i++)
                {
                    if (string.IsNullOrEmpty(weaponKeys[i])) continue;
                    WeaponMount m = f.options[i].Find(o => o.jsonKey == weaponKeys[i]);
                    if (m == null) missing++;
                    want[i] = Loadout.Mount.FromWeaponMountSafe(m);
                }
                f.Fit(want);
                if (f.mounts.All(m => m.WeaponMount == null)) return -1;
                if (missing > 0) Plugin.Log.LogInfo($"Weapon picker: '{name}' for {f.kind.unitName} is taken over without {missing} weapons that are gone.");
                SavedLoadouts.Write(f.kind, f.ToSaved(name, RowsOf(f, new HashSet<int>())));
                return 1;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Weapon picker: loadout '{name}' can't be taken over: {e}");
                return -1;
            }
        }

        // ---------- the loadout ----------

        private static List<PylonRow> RowsOf(PrefabFitting f, HashSet<int> split) =>
            PylonRows.Build(Array.ConvertAll(f.sets, s => s.SymmetryWithPrev), Array.ConvertAll(f.mounts, m => m.WeaponMount != null ? m.WeaponMount.name : ""), split);

        private static bool RoomFor(Rect room) =>
            room.width / PanelRoom.PixelsPerUnit() >= PickerShape.Widest && room.height / PanelRoom.PixelsPerUnit() >= PickerShape.NeedH;

        private static PickerShape ShapeFor(Rect room)
        {
            Vector2 free = PanelRoom.Size(room);
            return PickerShape.Of(free.x, free.y, loadouts.Count, rows.Count, longest);
        }

        private static int Longest()
        {
            int most = 0;
            foreach (PylonRow row in rows) most = Math.Max(most, fit.options[row.first].Count(m => !m.Cargo && Refusal(row, m) != null));
            return most;
        }

        private static PylonRow SelectedRow => rows.Find(r => r.first == selected || r.second == selected);

        /// <summary>Asked once a second for each weapon in question, not every frame: the other mod has to look it up.</summary>
        private static string Refusal(int set, WeaponMount m)
        {
            if (refuse == null) return "";
            if (!refusals.TryGetValue((set, m), out string why)) refusals[(set, m)] = why = refuse(set, m);
            return why;
        }

        private static string Refusal(PylonRow row, WeaponMount m)
        {
            string why = Refusal(row.first, m);
            return why != null && why.Length == 0 && row.Pair ? Refusal(row.second, m) : why;
        }

        private static float PriceOf(Loadout l) => priceOf != null ? priceOf(l) : fit.Value(l);

        /// <summary>Everything that may have changed outside: what is refused, prices, and the list of saved loadouts.</summary>
        private static void Recheck()
        {
            recheckAt = Time.unscaledTime + RecheckEvery;
            refusals.Clear();
            if (loadoutsVersion != SavedLoadouts.Version)
            {
                loadoutsVersion = SavedLoadouts.Version;
                loadouts = SavedLoadouts.ReadyMade(aircraft).Concat(SavedLoadouts.Read(aircraft)).ToList();
            }
            Refresh();
        }

        /// <summary>Puts what is shown in words, after a change.</summary>
        private static void Refresh()
        {
            dirty = true;
            rows = RowsOf(fit, split);
            FillCards();
            FillStations();
            FillEntries();
            totals[0] = UnitConverter.ValueReading(PriceOf(fit.ToLoadout()));
            totals[1] = UnitConverter.WeightReading(fit.Load);
            totals[2] = fit.Push(out bool byPower);
            totals[3] = fit.Rcs;
            pushLabel = $"{(byPower ? "P/W" : "T/W")}, {fit.fuel * 100f:0}% FUEL";
        }

        private static void FillCards()
        {
            cards.Clear();
            wanted.Clear();
            bool found = false;
            foreach (SavedLoadout d in loadouts)
            {
                Loadout.Mount[] want = fit.From(d, out int missing);
                wanted.Add(want);
                string why = missing > 0 ? $"{missing} of its weapons no longer fit" : "";
                for (int i = 0; i < want.Length && why.Length == 0; i++)
                {
                    WeaponMount m = want[i].WeaponMount;
                    string no = m != null ? Refusal(i, m) ?? "Not available" : "";
                    if (no.Length > 0) why = $"{H.Pretty(m.mountName)}: {no}";
                }
                bool on = !found && missing == 0 && PrefabFitting.Same(want, fit.mounts);
                found |= on;
                cards.Add(new Card
                {
                    Name = Esc(d.name), Summary = Esc(why.Length > 0 ? why : d.ReadyMade ? d.summary.Replace("Ready-made: ", "") : "Saved: " + d.summary),
                    Warn = why.Length > 0, On = on, Mine = !d.ReadyMade, Sure = pendingDelete == d,
                    Price = UnitConverter.ValueReading(PriceOf(new Loadout(want.ToList()))),
                });
            }
        }

        private static string Current()
        {
            int i = cards.FindIndex(c => c.On);
            return i >= 0 ? loadouts[i].name : "";
        }

        private static void FillStations()
        {
            stations.Clear();
            foreach (PylonRow row in rows)
            {
                int blocked = fit.BlockedBy(row.first);
                stations.Add(new Station
                {
                    Name = Esc(AircraftFitting.StationName(fit.sets, row)),
                    Weapon = Esc(blocked >= 0 ? $"Blocked by {fit.sets[blocked].name ?? "another station"}" : PrefabFitting.Describe(fit.mounts[row.first])),
                    Bare = blocked >= 0 || fit[row.first] == null, On = row.first == selected || row.second == selected, Pair = row.Pair,
                });
            }
        }

        private static void FillEntries()
        {
            entries.Clear();
            offered.Clear();
            weaponCount = 0;
            PylonRow row = SelectedRow;
            blockedStation = fit.BlockedBy(row.first) >= 0;
            if (blockedStation) return;
            WeaponMount on = fit[row.first];
            if (query.Length == 0) Offer(null, "", on == null);
            foreach (WeaponMount m in fit.options[row.first])
            {
                string why = Refusal(row, m);
                // a cargo bay is loaded in the cargo panel
                if ((why == null || m.Cargo) && m != on) continue;
                weaponCount++;
                if (query.Length > 0 && !Contains(m.mountName) && !Contains(H.GroupOf(m))) continue;
                Offer(m, why ?? "Not available", m == on);
            }

            void Offer(WeaponMount m, string why, bool isOn)
            {
                var e = new Entry { Name = "Empty", Qty = "", Price = "", Why = why, On = isOn, None = m == null };
                if (m != null)
                {
                    H.Split(m.mountName ?? m.name, true, out e.Name, out e.Qty);
                    e.Name = Esc(e.Name);
                    if (e.Qty.Length > 0) e.Qty = "×" + e.Qty;
                    e.Price = UnitConverter.ValueReading(PriceOf(fit.Only(row, m)));
                }
                offered.Add(m);
                entries.Add(e);
            }
        }

        private static string AircraftName() => Esc(aircraft.unitName);

        private static bool Contains(string s) => s != null && s.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        private static string Esc(string s) => MissionsScreen.Esc(s ?? "");

        /// <summary>The weapons changed: shows it and hands them over.</summary>
        private static void Changed()
        {
            Refresh();
            changed?.Invoke(fit.ToLoadout(), fit.fuel, Current());
        }

        // ---------- what the player does ----------

        private static void PickEntry(int i)
        {
            if (i >= entries.Count) return;
            PylonRow row = SelectedRow;
            if (entries[i].On && (!row.Pair || fit[row.first] == fit[row.second])) return;
            if (entries[i].Why.Length > 0) { Say(entries[i].Why, true); return; }
            split.Remove(row.first);     // once both sides carry the same again, they are a pair again
            split.Remove(row.first - 1);
            fit.Fit(row, offered[i]);
            Changed();
        }

        private static void PickCard(int i)
        {
            if (i >= cards.Count) return;
            int asked = wanted[i].Count(m => m.WeaponMount != null);
            fit.Fit(wanted[i], allowed: (set, m) => Refusal(set, m) == "");
            split.Clear();
            int off = asked - fit.mounts.Count(m => m.WeaponMount != null);
            string name = loadouts[i].name;
            Changed();
            if (off > 0) Say($"{name}, {off} {(off == 1 ? "weapon" : "weapons")} left off", true);
        }

        private static void DeleteCard(int i)
        {
            if (i >= cards.Count || !cards[i].Mine) return;
            SavedLoadout d = loadouts[i];
            if (pendingDelete != d) { pendingDelete = d; pendingUntil = Time.unscaledTime + 4f; Refresh(); return; }
            pendingDelete = null;
            try { SavedLoadouts.Delete(d); Say($"Deleted {d.name}", false); }
            catch (Exception e) { Plugin.Log.LogWarning($"Deleting saved loadout {d.path}: {e.Message}"); Say("Couldn't delete it", true); }
            Recheck();
        }

        private static void PickStation(int i)
        {
            if (i >= rows.Count || rows[i].first == selected) return;
            selected = rows[i].first;
            query = "";
            ClearSearch();
            Refresh();
            ScrollToFitted();
        }

        private static void SplitStation(int i)
        {
            if (i >= rows.Count || !rows[i].Pair) return;
            split.Add(rows[i].first);
            Refresh();
        }

        private static void Search(string text)
        {
            query = (text ?? "").Trim();
            if (fit != null) Refresh();
        }

        private static void Save(string name)
        {
            name = (name ?? "").Trim();
            if (fit == null || name.Length == 0) return;
            try
            {
                SavedLoadouts.Write(aircraft, fit.ToSaved(name, rows));
                ClearName();
                Say($"Saved {name}", false);
                Recheck();
                changed?.Invoke(fit.ToLoadout(), fit.fuel, Current()); // it has a name now
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Saving loadout '{name}': {e}");
                Say("Couldn't save it", true);
            }
        }

        private static void Say(string text, bool bad)
        {
            note = Esc(text);
            noteBad = bad;
            noteUntil = Time.unscaledTime + 4f;
            dirty = true;
        }

        private static void CloseByPlayer()
        {
            Action tell = closed;
            Close();
            tell?.Invoke();
        }

        // ---------- per frame ----------

        public static void LateUpdate()
        {
            if (!IsOpen()) return;
            // a match that ended took the aircraft with it
            if (aircraft == null || (GameManager.gameState != GameState.SinglePlayer && GameManager.gameState != GameState.Multiplayer)) { Close(); return; }
            long begin = Stopwatch.GetTimestamp();
            try
            {
                float now = Time.unscaledTime;
                if (pendingDelete != null && now > pendingUntil) { pendingDelete = null; Refresh(); }
                if (note.Length > 0 && now > noteUntil) { note = ""; dirty = true; }
                if (now >= recheckAt) Recheck();
                if (owed) { owed = false; changed?.Invoke(fit.ToLoadout(), fit.fuel, Current()); }
                DrawOutline();
                if (Input.mousePosition != mouse || Input.mouseScrollDelta.y != 0f || Input.GetMouseButton(0) || now >= drawAt) dirty = true;
                if (dirty)
                {
                    dirty = false;
                    mouse = Input.mousePosition;
                    drawAt = now + DrawEvery;
                    Draw();
                    Inspect();
                }
                Film(now);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Weapon picker: closed after an error: {e}");
                CloseByPlayer();
                return;
            }
            cost.Add((Stopwatch.GetTimestamp() - begin) * 1000.0 / Stopwatch.Frequency);
        }

        /// <summary>The weapon under the pointer, else the one on the selected station.</summary>
        private static void Inspect()
        {
            if (hoveredCard >= 0 && hoveredCard < cards.Count) { InspectCard(cards[hoveredCard]); return; }
            bool pointed = hovered >= 0 && hovered < offered.Count && offered[hovered] != null;
            string tag = pointed && offered[hovered] != fit[SelectedRow.first] ? "Under the pointer" : Fitted;
            WeaponMount m = hovered >= 0 && hovered < offered.Count && offered[hovered] != null ? offered[hovered] : fit[SelectedRow.first];
            if (m == inspected && m == described && m != null && tag == infoTag) return;
            if (m != inspected) inspectedAt = Time.unscaledTime;
            inspected = described = m;
            info.Clear();
            infoTag = m != null ? tag : "";
            infoWords = "";
            infoWarns = false;
            if (m == null)
            {
                infoName = blockedStation ? "Blocked station" : "Empty station";
                DrawInfo();
                return;
            }
            WeaponInfo w = m.info;
            infoName = Esc(w != null && !string.IsNullOrEmpty(w.weaponName) ? w.weaponName : m.mountName);
            if (w != null && !m.Cargo)
            {
                if (w.costPerRound > 0f) info.Add((w.gun ? "Each round" : "Each", UnitConverter.ValueReading(w.costPerRound)));
                if (w.targetRequirements.maxRange > 0f && !w.cargo && !w.troops) info.Add(("Range", UnitConverter.DistanceReading(w.targetRequirements.maxRange)));
                if (w.massPerRound > 0f && !w.gun) info.Add(("Weight", UnitConverter.WeightReading(w.massPerRound)));
                float rate = w.gun ? WeaponFacts.RoundsPerMinute(m, aircraft.unitPrefab) : 0f, blast = WeaponFacts.Blast(m);
                if (rate > 0f) info.Add(("Rate of fire", $"{rate:#,0} / min"));
                if (blast > 0f) info.Add(("Warhead", UnitConverter.YieldReading(blast) + " TNT"));
            }
            bool guided = w != null && w.weaponPrefab != null && w.weaponPrefab.GetComponent<MissileSeeker>() != null;
            info.Add(H.HitsSatellites(m) ? ("Type", H.CardType(m)) : (guided ? "Guided by" : "Type", Esc(H.GroupOf(m))));
            DrawInfo();
        }

        /// <summary>What a loadout consists of, or why it can't be had, in the place of a weapon.</summary>
        private static void InspectCard(Card c)
        {
            inspected = described = null;
            info.Clear();
            infoName = c.Name;
            infoTag = c.On ? Fitted : "Under the pointer";
            infoWords = c.Summary;
            infoWarns = c.Warn;
            DrawInfo();
        }

        private static void Film(float now)
        {
            if (inspected == null) { WeaponTurntable.Hide(); ShowPicture(null, null); return; }
            if (now - inspectedAt < Settle) return;
            Vector2 size = pictureBox.sizeDelta;
            bool model = WeaponTurntable.Show(inspected, size.x, size.y, PanelRoom.PixelsPerUnit(), Pictures);
            if (WeaponTurntable.Loading) return;
            ShowPicture(model ? WeaponTurntable.Picture : null, model ? null : WeaponFacts.Drawing(inspected));
        }

        // ---------- the aircraft from above ----------

        private static AircraftDefinition outlineOf;
        private static SpectatorShapes.Shape shape;
        private static Task<byte[]> painting;
        private static Texture2D outline;

        /// <summary>The same drawing the spectator band makes, off the main thread, with a dot at each station.</summary>
        private static void DrawOutline()
        {
            if (outlineOf != aircraft)
            {
                outlineOf = aircraft;
                shape = null;
                painting = null;
                ShowOutline(null);
            }
            if (shape == null || (shape.View == null && !shape.Failed))
            {
                shape = SpectatorShapes.Of(aircraft);
                if (shape?.View == null) return;
                TopView view = shape.View;
                Color32 ink = S.Good;
                var whole = Enumerable.Repeat(1f, shape.Parts.Count + 1).ToArray();
                painting = Task.Run(() => view.Paint(whole, ink.r, ink.g, ink.b));
            }
            if (painting == null || !painting.IsCompleted) return;
            Task<byte[]> done = painting;
            painting = null;
            if (done.IsFaulted) { Plugin.Log.LogWarning($"Weapon picker: no outline of {aircraft.unitName}: {done.Exception?.InnerException?.Message}"); return; }
            if (outline == null) outline = new Texture2D(TopView.PictureSize, TopView.PictureSize, TextureFormat.RGBA32, false) { name = "NOWT.LoadoutPicker", wrapMode = TextureWrapMode.Clamp };
            outline.LoadRawTextureData(done.Result);
            outline.Apply(false);
            ShowOutline(outline);
            dirty = true;
        }

        /// <summary>Where the hardpoints of a row are in the outline, from 0 to 1 across and down.</summary>
        private static IEnumerable<Vector2> Points(int station)
        {
            if (shape?.View == null || station >= rows.Count) yield break;
            PylonRow row = rows[station];
            Transform body = aircraft.unitPrefab.transform;
            foreach (int set in row.Pair ? new[] { row.first, row.second } : new[] { row.first })
                foreach (Hardpoint h in fit.sets[set].hardpoints)
                {
                    if (h == null || h.transform == null) continue;
                    Vector3 at = body.InverseTransformPoint(h.transform.position);
                    (float x, float y) = shape.View.Place(at.x, at.z);
                    if (x >= 0f && x <= 1f && y >= 0f && y <= 1f) yield return new Vector2(x, y);
                }
        }
    }
}
