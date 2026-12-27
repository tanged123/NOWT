using System;
using System.Collections.Generic;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The hangar's cargo panel for a transport nobody sits in: Theater Command opens it beside its Buy window, by name
    /// (its licence keeps the two apart, so only .NET, Unity and game types cross over). There is no aircraft and so no
    /// game bay to ask: <see cref="CargoBay"/> packs by the game's rules, and the loadout goes back after every change.
    /// What may be loaded, why not, and what it costs stay the other mod's to say.
    /// </summary>
    internal static class CargoPicker
    {
        private const float MaxW = 1614f, MaxH = 1386f, MinW = 1080f, MinH = 860f;
        private const float Pad = 26f, RowH = 54f, FootH = 130f, TabH = 40f;
        private const int LoadedRows = 5;
        private const float RecheckEvery = 1f; // prices and stock change while it is open

        private sealed class Bay
        {
            public int Set;
            public string Name;
            public WeaponMount Mount;
            public CargoBay Load;
            public List<byte> Precludes;
        }

        private sealed class Choice
        {
            public UnitDefinition Unit;
            public CargoPiece Piece;
            public int Group;
            public string Refused;
            public float Price;
        }

        private sealed class Row
        {
            public RectTransform Root;
            public Image Back, Icon;
            public TextMeshProUGUI Name, Count, Mass, Price;
            public H.SBtn Less, More;
            public Hit Hit;
            public string Key;
        }

        private sealed class Tab
        {
            public TextMeshProUGUI Label;
            public Image Under;
            public Hit Hit;
            public int Value;
        }

        private static GameObject root;
        private static RectTransform panel, bayFloor, loadedArea, addArea;
        private static Image weightFill;
        private static TextMeshProUGUI weight, price, count, bayNote, loadedEmpty, addEmpty;
        private static H.SBtn arrange, clear, done, close;
        private static float bayAreaW, bayAreaH, weightW, colW;
        private static readonly List<Row> loadedRows = new List<Row>(), addRows = new List<Row>();
        private static readonly List<Tab> bayTabs = new List<Tab>(), groupTabs = new List<Tab>();
        private static readonly List<Image> boxes = new List<Image>();
        private static readonly List<Image> boxIcons = new List<Image>();
        private static readonly List<TextMeshProUGUI> boxNames = new List<TextMeshProUGUI>();

        private static AircraftDefinition aircraft;
        private static readonly List<Bay> bays = new List<Bay>();
        private static readonly List<Loadout.Mount> mounts = new List<Loadout.Mount>();
        private static readonly List<Choice> choices = new List<Choice>(), shown = new List<Choice>();
        private static readonly List<(string key, int count)> kinds = new List<(string key, int count)>();
        private static readonly Dictionary<string, UnitDefinition> units = new Dictionary<string, UnitDefinition>();
        private static Func<int, UnitDefinition, string> refuse;
        private static Func<UnitDefinition, float> priceOf;
        private static Action<Loadout> changed;
        private static Action closed;
        private static int bay, group, loadedScroll, addScroll;
        private static string note, litKey;
        private static float noteUntil, recheckAt;
        private static Vector2 builtSize;

        private static Bay Now => bays[bay];

        // ---------- called by the other mod ----------

        /// <summary>
        /// Shows the panel in the free part of the screen. False when the aircraft has no cargo bay to load or the room
        /// is too small; then the caller keeps its own. Opening again replaces what was open, without calling closed.
        /// </summary>
        /// <param name="start">The loadout to begin with; may be null. Weapons in it stay.</param>
        /// <param name="room">Screen pixels, y from the top.</param>
        /// <param name="refuse">Hardpoint set and unit: "" when it may be loaded, a few words why not, null to leave it out.</param>
        /// <param name="price">In millions; null for the game's value.</param>
        /// <param name="changed">The whole new loadout, after every change.</param>
        /// <param name="closed">The player closed it.</param>
        public static bool Open(AircraftDefinition aircraft, FactionHQ side, Airbase from, Loadout start, Rect room,
            Func<int, UnitDefinition, string> refuse, Func<UnitDefinition, float> price, Action<Loadout> changed, Action closed)
        {
            Close();
            try
            {
                if (!FindBays(aircraft, start) || !Fits(room)) return false;
                CargoPicker.aircraft = aircraft;
                CargoPicker.refuse = refuse;
                priceOf = price;
                CargoPicker.changed = changed;
                CargoPicker.closed = closed;
                bay = Math.Max(0, bays.FindIndex(b => b.Load.Load.Count > 0));
                group = -1;
                loadedScroll = addScroll = 0;
                note = null;
                if (root == null) root = MenuKit.Canvas("NOWT.CargoPicker", 90, S.Scale, menu: false);
                root.SetActive(true);
                Build(Size(room));
                Place(room);
                Recheck();
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Cargo panel: could not open: {e}");
                Close();
                return false;
            }
        }

        public static bool IsOpen() => root != null && root.activeSelf;

        /// <summary>The free part of the screen changed. Closes the panel, and says so, when it no longer fits.</summary>
        public static void Move(Rect room)
        {
            if (!IsOpen()) return;
            if (!Fits(room)) { CloseByPlayer(); return; }
            Vector2 size = Size(room);
            if (size != builtSize) Build(size);
            Place(room);
        }

        /// <summary>Hides the panel without calling closed.</summary>
        public static void Close()
        {
            if (root != null) root.SetActive(false);
            aircraft = null;
            refuse = null; priceOf = null; changed = null; closed = null;
        }

        /// <summary>The part of the screen under the panel, pixels with y from the top; empty when closed.</summary>
        public static Rect Covered()
        {
            if (!IsOpen() || panel == null) return default;
            float k = PixelsPerUnit();
            Vector2 at = panel.anchoredPosition;
            return new Rect(at.x * k, -at.y * k, panel.sizeDelta.x * k, panel.sizeDelta.y * k);
        }

        // ---------- the load ----------

        private static bool FindBays(AircraftDefinition of, Loadout start)
        {
            bays.Clear();
            mounts.Clear();
            var manager = of != null && of.unitPrefab != null ? of.unitPrefab.GetComponentInChildren<WeaponManager>(true) : null;
            if (manager == null || manager.hardpointSets == null) return false;
            for (int i = 0; i < manager.hardpointSets.Length; i++)
            {
                HardpointSet set = manager.hardpointSets[i];
                Loadout.Mount was = start != null && i < start.mounts.Count ? start.mounts[i].Clone() : Loadout.Mount.Empty;
                mounts.Add(was);
                WeaponMount cargo = set.weaponOptions.Find(w => w != null && w.Cargo);
                if (cargo == null || set.massLimit <= 0f) continue;
                var b = new Bay
                {
                    Set = i, Name = set.name, Mount = cargo, Precludes = set.precludingHardpointSets,
                    Load = new CargoBay(set.dimensions.x, set.dimensions.z, set.dimensions.y, set.massLimit),
                };
                if (was.MountType == MountType.Cargo) b.Load.Take(Pieces(was.CargoLoad.CarriedUnits));
                bays.Add(b);
            }
            return bays.Count > 0;
        }

        private static List<CargoPiece> Pieces(List<string> keys)
        {
            var list = new List<CargoPiece>();
            foreach (string key in keys)
                if (Encyclopedia.Lookup.TryGetValue(key, out UnitDefinition d)) list.Add(Piece(d));
            return list;
        }

        private static CargoPiece Piece(UnitDefinition d)
        {
            units[d.jsonKey] = d;
            return new CargoPiece(d.jsonKey, d.width, d.length, d.height, d.mass);
        }

        /// <summary>Which units this bay could carry when empty, what each costs and whether it may be loaded.</summary>
        private static void Recheck()
        {
            recheckAt = Time.unscaledTime + RecheckEvery;
            choices.Clear();
            var limits = new CargoLimits(new Vector3(Now.Load.Width, Now.Load.Height, Now.Load.Length), Now.Load.MassLimit);
            foreach (UnitDefinition d in Encyclopedia.Lookup.Values)
            {
                if (d == null || !CargoManagerUI.AllowedAndFits(limits, 0f, d)) continue;
                string why = refuse != null ? refuse(Now.Set, d) : "";
                if (why == null) continue;
                choices.Add(new Choice { Unit = d, Piece = Piece(d), Group = GroupOf(d), Refused = why, Price = PriceOf(d) });
            }
            choices.Sort((a, b) => a.Group != b.Group ? a.Group.CompareTo(b.Group)
                : string.Compare(a.Unit.unitName, b.Unit.unitName, StringComparison.OrdinalIgnoreCase));
            if (group < 0 || !choices.Exists(c => c.Group == group)) group = choices.Count > 0 ? choices[0].Group : 0;
        }

        private static float PriceOf(UnitDefinition d) => priceOf != null ? priceOf(d) : d.value;

        /// <summary>Supplies and trucks first, then the encyclopedia's groups.</summary>
        private static int GroupOf(UnitDefinition d) =>
            d is VehicleDefinition v ? (UnitGroups.Vehicle("", d.code, v.vehicleType.ToString()).group + 1) % UnitGroups.Vehicles.Length : 0;

        private static string GroupName(int g) =>
            g == 0 ? "SUPPLIES" : UnitGroups.Vehicles[g - 1].filter;

        private static void Load(string key, bool fill)
        {
            Choice c = choices.Find(x => x.Piece.Key == key);
            if (c == null) return;
            if (c.Refused.Length > 0) { Note(c.Refused); return; }
            int before = Now.Load.Load.Count;
            CargoFit fit = fill ? (Now.Load.Fill(c.Piece) > 0 ? CargoFit.Fits : CargoFit.NoRoom) : Now.Load.Add(c.Piece);
            if (Now.Load.Load.Count == before) { Note(Why(fit)); return; }
            if (fit == CargoFit.FitsRearranged) Note("REARRANGED TO FIT");
            Changed();
        }

        private static void Unload(string key)
        {
            if (Now.Load.Remove(key)) Changed();
        }

        private static void Tighten()
        {
            if (!Now.Load.Arrange()) { Note("ALREADY TIGHT"); return; }
            Note("REARRANGED");
            Changed();
        }

        private static void Empty()
        {
            Now.Load.Clear();
            Changed();
        }

        private static string Why(CargoFit fit) => fit == CargoFit.TooHeavy ? "Too heavy now" : fit == CargoFit.TooBig ? "Too big" : "No room left";

        private static void Note(string text)
        {
            note = text.ToUpperInvariant();
            noteUntil = Time.unscaledTime + 3f;
        }

        /// <summary>Puts the open bay's load in the loadout, empties what can't be fitted beside it, and hands it over.</summary>
        private static void Changed()
        {
            Bay b = Now;
            bool any = b.Load.Load.Count > 0;
            var keys = new List<string>();
            foreach (CargoPiece u in b.Load.Load) keys.Add(u.Key);
            mounts[b.Set] = any ? new Loadout.Mount(b.Mount, new CargoLoad(keys)) : Loadout.Mount.Empty;
            if (any)
            {
                HardpointSet[] sets = aircraft.unitPrefab.GetComponentInChildren<WeaponManager>(true).hardpointSets;
                for (int i = 0; i < mounts.Count; i++)
                {
                    if (i == b.Set || (!Excludes(b.Precludes, i) && !Excludes(sets[i].precludingHardpointSets, b.Set))) continue;
                    mounts[i] = Loadout.Mount.Empty;
                    bays.Find(o => o.Set == i)?.Load.Clear();
                }
            }
            var copy = new List<Loadout.Mount>();
            foreach (Loadout.Mount m in mounts) copy.Add(m.Clone());
            changed?.Invoke(new Loadout(copy));
        }

        private static bool Excludes(List<byte> list, int set) => list != null && list.Contains((byte)set);

        private static void CloseByPlayer()
        {
            Action tell = closed;
            Close();
            tell?.Invoke();
        }

        private static void PickBay(int i)
        {
            bay = i;
            loadedScroll = addScroll = 0;
            noteUntil = 0f;
            Recheck();
        }

        // ---------- per frame ----------

        public static void LateUpdate()
        {
            if (!IsOpen()) return;
            // a match that ended took the aircraft with it
            if (aircraft == null || (GameManager.gameState != GameState.SinglePlayer && GameManager.gameState != GameState.Multiplayer)) { Close(); return; }
            try { Draw(); }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Cargo panel: closed after an error: {e}");
                CloseByPlayer();
            }
        }

        private static void Draw()
        {
            if (Time.unscaledTime >= recheckAt) Recheck();
            foreach (Tab t in bayTabs) S.PaintTab(t.Label, t.Under, t.Value == bay, t.Hit.hover);

            CargoBay load = Now.Load;
            string full = load.MassLimit > 0f && load.Mass > 0.95f * load.MassLimit ? ColorUtility.ToHtmlStringRGB(S.Red) : "FFFFFF";
            Ui.SetText(weight, $"<color=#{full}>{UnitConverter.WeightReading(load.Mass)}</color> of {UnitConverter.WeightReading(load.MassLimit)}");
            weightFill.rectTransform.sizeDelta = new Vector2(weightW * Mathf.Clamp01(load.Mass / load.MassLimit), 5f);
            float cost = 0f;
            foreach (Bay b in bays)
                foreach (CargoPiece u in b.Load.Load) cost += PriceOf(units[u.Key]);
            Ui.SetText(price, UnitConverter.ValueReading(cost));

            DrawLoaded(load);
            DrawAdds(load);
            DrawBay(load);
            bool any = load.Load.Count > 0;
            H.Paint(arrange, any);
            H.Paint(clear, any);
            H.Paint(done, true);
            H.Paint(close, true);
        }

        private static int Wheel(RectTransform over, int at, int most)
        {
            float d = Input.mouseScrollDelta.y;
            if (d != 0f && RectTransformUtility.RectangleContainsScreenPoint(over, Input.mousePosition, null)) at -= (int)Mathf.Sign(d);
            return Mathf.Clamp(at, 0, Mathf.Max(0, most));
        }

        private static void DrawLoaded(CargoBay load)
        {
            kinds.Clear();
            foreach (CargoPiece u in load.Load)
            {
                int k = kinds.FindIndex(x => x.key == u.Key);
                if (k < 0) kinds.Add((u.Key, 1));
                else kinds[k] = (u.Key, kinds[k].count + 1);
            }
            Ui.SetText(count, load.Load.Count.ToString());
            Show(loadedEmpty.gameObject, kinds.Count == 0);
            loadedScroll = Wheel(loadedArea, loadedScroll, kinds.Count - LoadedRows);
            litKey = null;
            for (int r = 0; r < loadedRows.Count; r++)
            {
                Row row = loadedRows[r];
                int i = loadedScroll + r;
                Show(row.Root.gameObject, i < kinds.Count);
                if (i >= kinds.Count) continue;
                UnitDefinition d = units[kinds[i].key];
                int n = kinds[i].count;
                Fill(row, d, UnitConverter.WeightReading(d.mass * n), UnitConverter.ValueReading(PriceOf(d) * n));
                Ui.SetText(row.Count, "×" + n);
                bool hover = row.Hit.hover || row.Less.hit.hover || row.More.hit.hover;
                if (hover) litKey = row.Key;
                row.Back.color = hover ? S.Hover : Color.clear;
                Choice c = choices.Find(x => x.Piece.Key == row.Key);
                H.Paint(row.Less, true);
                H.Paint(row.More, c != null && c.Refused.Length == 0 && Answer(load, c.Piece) == null);
            }
        }

        private static int searches; // this frame: looking for another order takes a while, so at most one a frame

        /// <summary>Why one more of this unit doesn't go in, or null when it does or isn't known yet.</summary>
        private static string Answer(CargoBay load, CargoPiece piece)
        {
            if (!load.IsQuick(piece) && searches++ > 0) return null;
            CargoFit fit = load.Check(piece);
            return fit == CargoFit.Fits || fit == CargoFit.FitsRearranged ? null : Why(fit);
        }

        private static void DrawAdds(CargoBay load)
        {
            foreach (Tab t in groupTabs)
            {
                bool has = choices.Exists(c => c.Group == t.Value);
                S.PaintTab(t.Label, t.Under, has && t.Value == group, has && t.Hit.hover);
                if (!has) t.Label.color = S.Faint;
            }
            shown.Clear();
            foreach (Choice c in choices)
                if (c.Group == group) shown.Add(c);
            Show(addEmpty.gameObject, shown.Count == 0);
            addScroll = Wheel(addArea, addScroll, shown.Count - addRows.Count);
            for (int r = 0; r < addRows.Count; r++)
            {
                Row row = addRows[r];
                int i = addScroll + r;
                Show(row.Root.gameObject, i < shown.Count);
                if (i >= shown.Count) continue;
                Choice c = shown[i];
                string why = c.Refused.Length > 0 ? c.Refused : Answer(load, c.Piece);
                bool can = why == null;
                Fill(row, c.Unit, UnitConverter.WeightReading(c.Unit.mass), UnitConverter.ValueReading(c.Price));
                Ui.SetText(row.Count, why ?? "");
                row.Name.color = row.Price.color = can ? S.White : S.Dim;
                row.Icon.color = can ? S.Good : S.Dim;
                bool hover = row.Hit.hover || row.More.hit.hover;
                row.Back.color = hover && can ? S.Hover : Color.clear;
                Show(row.More.rt.gameObject, hover && can);
                H.Paint(row.More, can);
            }
            searches = 0;
        }

        private static void Fill(Row row, UnitDefinition d, string mass, string cost)
        {
            if (row.Key != d.jsonKey)
            {
                row.Key = d.jsonKey;
                row.Icon.sprite = Ui.LineIcon(d.mapIcon, onlyOnBlack: true);
                row.Icon.enabled = row.Icon.sprite != null;
            }
            Ui.SetText(row.Name, d.unitName);
            Ui.SetText(row.Mass, mass);
            Ui.SetText(row.Price, cost);
        }

        /// <summary>The bay from above, its width across and its nose up, with each unit where the game will put it.</summary>
        private static void DrawBay(CargoBay load)
        {
            float k = Mathf.Min((bayAreaW - 40f) / load.Width, (bayAreaH - 80f) / load.Length);
            float w = load.Width * k, h = load.Length * k;
            MenuKit.Move(bayFloor, (bayAreaW - w) / 2f, 20f + (bayAreaH - 80f - h) / 2f, w, h);
            bool noted = Time.unscaledTime < noteUntil;
            Ui.SetText(bayNote, noted ? note : $"{load.Width:0.0} × {load.Length:0.0} × {load.Height:0.0} m");
            bayNote.color = noted ? S.Gold : S.Dim;
            for (int i = 0; i < load.Load.Count; i++)
            {
                if (i >= boxes.Count) MakeBox();
                CargoPiece u = load.Load[i];
                (float x, float y) = load.Place(i);
                float bw = u.Width * k - 2f, bh = u.Length * k - 2f;
                Show(boxes[i].gameObject, true);
                MenuKit.Move(boxes[i].rectTransform, x * k + 1f, h - (y + u.Length) * k + 1f, bw, bh);
                boxes[i].color = u.Key == litKey ? MenuKit.A(S.Gold, 0.55f) : MenuKit.A(S.Blue, 0.32f);
                UnitDefinition d = units[u.Key];
                bool named = bw >= 44f && bh >= 26f, pictured = bw >= 40f && bh >= 74f;
                Show(boxNames[i].gameObject, named);
                Show(boxIcons[i].gameObject, pictured);
                float mid = bh / 2f;
                if (pictured)
                {
                    boxIcons[i].sprite = Ui.LineIcon(d.mapIcon, onlyOnBlack: true);
                    MenuKit.Move(boxIcons[i].rectTransform, bw / 2f - 18f, mid - 34f, 36f, 36f);
                }
                if (!named) continue;
                Ui.SetText(boxNames[i], string.IsNullOrEmpty(d.code) ? d.unitName : d.code);
                MenuKit.Move(boxNames[i].rectTransform, 3f, pictured ? mid + 4f : mid - 13f, bw - 6f, 26f);
            }
            for (int i = load.Load.Count; i < boxes.Count; i++) Show(boxes[i].gameObject, false);
        }

        private static void Show(GameObject go, bool on)
        {
            if (go.activeSelf != on) go.SetActive(on);
        }

        // ---------- placing and building ----------

        private static float PixelsPerUnit() =>
            WideLayout.MatchHeight(Screen.width, Screen.height, MenuKit.Wide / S.Scale, WideLayout.BaseHeight / S.Scale)
                ? Screen.height * S.Scale / WideLayout.BaseHeight : Screen.width * S.Scale / MenuKit.Wide;

        private static bool Fits(Rect room) => room.width / PixelsPerUnit() >= MinW && room.height / PixelsPerUnit() >= MinH;

        private static Vector2 Size(Rect room) =>
            new Vector2(Mathf.Floor(Mathf.Min(MaxW, room.width / PixelsPerUnit())), Mathf.Floor(Mathf.Min(MaxH, room.height / PixelsPerUnit())));

        private static void Place(Rect room) =>
            panel.anchoredPosition = new Vector2(room.x / PixelsPerUnit(), -room.y / PixelsPerUnit());

        private static void Build(Vector2 size)
        {
            if (panel != null) UnityEngine.Object.Destroy(panel.gameObject);
            loadedRows.Clear(); addRows.Clear(); bayTabs.Clear(); groupTabs.Clear();
            boxes.Clear(); boxIcons.Clear(); boxNames.Clear();
            builtSize = size;
            float w = size.x, h = size.y;
            panel = H.SBox(root.transform, "Panel", 0, 0, w, h, 26f, 26f);
            panel.GetComponent<Image>().raycastTarget = true;

            var title = S.Label(panel, "Title", Fc.Wide, 23, S.White, Pad, 18, 200, 34, 0.05f);
            title.text = "CARGO";
            float after = Pad + S.Width(title) + 24f;
            H.Cut(panel, "Aircraft", Fc.Text, 25, S.Body, after, 18, w - after - 100f, 34).text =
                bays.Count == 1 ? $"{aircraft.unitName}, {bays[0].Name}" : aircraft.unitName;
            close = H.MakeBtn(panel, "Close", w - Pad - 42f, 14, 42, "×", false, CloseByPlayer, 42f, 20f, 0f);

            float top = 68f;
            if (bays.Count > 1)
            {
                float x = Pad;
                for (int i = 0; i < bays.Count; i++)
                {
                    int to = i;
                    x += MakeTab(bayTabs, x, top, bays[i].Name.ToUpperInvariant(), i, () => PickBay(to)) + 30f;
                }
                top += TabH + 18f;
            }

            // left: the bay
            bayAreaW = Mathf.Min(428f, w * 0.27f);
            float foot = h - FootH;
            H.Lbl(panel, "THE BAY FROM ABOVE", Pad, top, bayAreaW);
            bayAreaH = foot - top - 32f - 16f;
            RectTransform area = MenuKit.Box(panel, "Bay", Pad, top + 32f, bayAreaW, bayAreaH, S.Inset).rectTransform;
            S.Outline(area, S.Line);
            bayFloor = MenuKit.Box(area, "Floor", 0, 0, 10, 10, MenuKit.A(S.White, 0.05f)).rectTransform;
            S.Outline(bayFloor, S.Edge);
            bayNote = S.Label(area, "Note", Fc.Text, 23, S.Dim, 0, bayAreaH - 44f, bayAreaW, 30, 0f, TextAlignmentOptions.Center);

            // right: what is loaded, then what can be
            float col = Pad + bayAreaW + 32f, y = top;
            colW = w - col - Pad;
            H.Lbl(panel, "LOADED", col, y);
            count = S.Label(panel, "Count", Fc.Wide, 16, S.Dim, col + colW - 100f, y, 100, 24, 0.1f, TextAlignmentOptions.MidlineRight);
            NeonRule.Add(panel, col, y + 30f, colW);
            y += 32f;
            loadedArea = MenuKit.TL(panel, "Loaded", col, y, colW, LoadedRows * RowH);
            loadedEmpty = S.Label(loadedArea, "Empty", Fc.Text, 24, S.Body, 12, 0, colW - 24f, RowH);
            loadedEmpty.text = "Nothing loaded. Pick units below.";
            for (int r = 0; r < LoadedRows; r++) loadedRows.Add(MakeRow(loadedArea, r, true));
            y += LoadedRows * RowH + 16f;

            H.Lbl(panel, "ADD", col, y);
            y += 30f;
            float tx = col;
            for (int g = 0; g < UnitGroups.Vehicles.Length; g++)
            {
                int to = g;
                tx += MakeTab(groupTabs, tx, y, GroupName(g), g, () => PickGroup(to)) + 24f;
            }
            NeonRule.Add(panel, col, y + TabH, colW);
            y += TabH + 4f;
            const float hintH = 44f;
            addArea = MenuKit.TL(panel, "Add", col, y, colW, foot - hintH - y);
            addEmpty = S.Label(addArea, "Empty", Fc.Text, 24, S.Body, 12, 0, colW - 24f, RowH);
            addEmpty.text = "Nothing here fits this bay.";
            int rows = Mathf.Max(1, Mathf.FloorToInt((foot - hintH - y) / RowH));
            for (int r = 0; r < rows; r++) addRows.Add(MakeRow(addArea, r, false));
            S.Label(panel, "Hint", Fc.Text, 23, S.Body, col, foot - hintH + 4f, colW, 32).text = "Click a row to load one. FILL loads as many as fit.";

            // foot
            NeonRule.Add(panel, Pad, foot, w - 2f * Pad);
            H.Lbl(panel, "WEIGHT", Pad, foot + 18f);
            weight = S.Label(panel, "Weight", Fc.TextMedium, 30, S.Dim, Pad, foot + 44f, bayAreaW, 40);
            weight.richText = true;
            weightW = bayAreaW;
            MenuKit.Box(panel, "WeightTrack", Pad, foot + 94f, weightW, 5, S.Line);
            weightFill = MenuKit.Box(panel, "WeightFill", Pad, foot + 94f, 0, 5, S.Gold);
            H.Lbl(panel, "CARGO PRICE", col, foot + 18f);
            price = S.Label(panel, "Price", Fc.TextMedium, 30, S.White, col, foot + 44f, 260, 40);
            const float bh = 60f;
            float bw = Mathf.Min(200f, (colW - 220f) / 3f - 12f), bx = w - Pad - bw, by = foot + 38f;
            done = H.MakeBtn(panel, "Done", bx, by, bh, "DONE", true, CloseByPlayer, bw, 16f, 0.06f);
            clear = H.MakeBtn(panel, "Clear", bx - bw - 14f, by, bh, "CLEAR ALL", false, Empty, bw, 16f, 0.06f);
            arrange = H.MakeBtn(panel, "Arrange", bx - 2f * (bw + 14f), by, bh, "ARRANGE", false, Tighten, bw, 16f, 0.06f);
        }

        private static void PickGroup(int g)
        {
            if (!choices.Exists(c => c.Group == g)) return;
            group = g;
            addScroll = 0;
        }

        private static float MakeTab(List<Tab> list, float x, float y, string text, int value, Action click)
        {
            Image hit = MenuKit.Box(panel, "Tab " + text, x, y, 10, TabH, Color.clear);
            var label = S.Label(hit.transform, "Label", Fc.Wide, 15, S.Dim, 0, 0, 10, TabH - 4f, 0.04f);
            label.text = text;
            float w = S.Width(label);
            hit.rectTransform.sizeDelta = new Vector2(w, TabH);
            label.rectTransform.sizeDelta = new Vector2(w, TabH - 4f);
            list.Add(new Tab { Label = label, Under = MenuKit.Box(hit.transform, "Under", 0, TabH - 3f, w, 3, Color.clear), Hit = MenuKit.Hit(hit, click), Value = value });
            return w;
        }

        private static Row MakeRow(RectTransform parent, int r, bool isLoaded)
        {
            var row = new Row { Back = MenuKit.Box(parent, "Row" + r, 0, r * RowH, colW, RowH - 2f, Color.clear) };
            row.Root = row.Back.rectTransform;
            row.Hit = MenuKit.Hit(row.Back, isLoaded ? null : (Action)(() => Load(row.Key, false)));
            MenuKit.Box(parent, "Line" + r, 0, (r + 1) * RowH - 2f, colW, 1, S.Hover);
            row.Icon = MenuKit.Box(row.Root, "Icon", 12, 7, 38, 38, S.Good);
            row.Icon.preserveAspect = true;
            // from the right: buttons 124, price 130, weight 110, count or reason 150, and the name has the rest
            float x = colW - 124f - 130f;
            row.Price = S.Label(row.Root, "Price", Fc.TextMedium, 24, S.White, x, 0, 116, RowH - 2f, 0f, TextAlignmentOptions.MidlineRight);
            x -= 110f;
            row.Mass = S.Label(row.Root, "Mass", Fc.Text, 24, S.Body, x, 0, 110, RowH - 2f, 0f, TextAlignmentOptions.MidlineRight);
            x -= 156f;
            row.Count = S.Label(row.Root, "Count", isLoaded ? Fc.TextMedium : Fc.Text, isLoaded ? 26 : 21, isLoaded ? S.Gold : S.Red, x, 0, 150, RowH - 2f, 0f, TextAlignmentOptions.MidlineRight);
            H.ShrinkToFit(row.Count, 15f);
            row.Name = H.Cut(row.Root, "Name", Fc.TextMedium, 25, S.White, 66, 0, x - 72f, RowH - 2f);
            H.ShrinkToFit(row.Name, 17f);
            if (isLoaded)
            {
                row.Less = H.MakeBtn(row.Root, "Less", colW - 104f, 6, 40, "–", false, () => Unload(row.Key), 46f, 18f, 0f);
                row.More = H.MakeBtn(row.Root, "More", colW - 52f, 6, 40, "+", false, () => Load(row.Key, false), 46f, 18f, 0f);
            }
            else row.More = H.MakeBtn(row.Root, "Fill", colW - 112f, 6, 40, "FILL", true, () => Load(row.Key, true), 106f, 14f, 0.06f);
            return row;
        }

        private static void MakeBox()
        {
            Image box = MenuKit.Box(bayFloor, "Unit" + boxes.Count, 0, 0, 10, 10, MenuKit.A(S.Blue, 0.32f));
            S.Outline(box.rectTransform, MenuKit.A(S.Blue, 0.8f));
            boxes.Add(box);
            Image icon = MenuKit.Box(box.transform, "Icon", 0, 0, 36, 36, S.Good);
            icon.preserveAspect = true;
            boxIcons.Add(icon);
            var name = S.Label(box.transform, "Name", Fc.Text, 19, S.White, 0, 0, 10, 26, 0f, TextAlignmentOptions.Center);
            H.ShrinkToFit(name, 11f);
            boxNames.Add(name);
        }
    }
}
