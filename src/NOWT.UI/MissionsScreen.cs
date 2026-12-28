using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using NuclearOption.SceneLoading;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Single-player mission select over the menu world: the list at the left with its search, groups and tags in view,
    /// the picked mission at the right, the world between them (sizes: Compact).
    /// Nothing is a fixed list: it reads what the game's own picker reads (MissionGroup.MissionSelectGroups:
    /// built-in, the user folder, subscribed Workshop missions, Recent), with the game's quick load and auto tags,
    /// and keeps the single-player rule (Single Player tag required).
    ///
    /// Customize opens NOWT's page (CustomizeScreen) over this one; its changes stay with that mission until another is
    /// customized. Start hands over to the game: the world is left, the game's Missions scene is opened behind the
    /// loading curtain, the mission is selected in the game's own MissionPicker (a customized one is swapped in as the
    /// game's temp copy) and its Start button is pressed, so Recent and anything hooking the picker behave as in the game.
    /// </summary>
    internal static class MissionsScreen
    {
        private static GameObject root;
        private static bool open, failed;
        private static int openedFrame = -1;

        public static bool IsOpen => open && !failed;

        private static Action<Mission> host; // picking a mission to host, over the server browser; null in the single player menu

        internal static bool Hosting => host != null;

        /// <summary>There is a menu to draw over: the menu world, or the server browser when hosting.</summary>
        internal static bool CanShow => Hosting ? ServersScreen.Active && !ServersScreen.GameLoading : MainMenuWorld.WorldShown;

        internal static string StartText => Hosting ? "NEXT ›" : "START MISSION ›";

        /// <summary>Pick a multiplayer mission from the server browser; it is handed over loaded, with any changes made to it.</summary>
        internal static void OpenToHost(Action<Mission> onPick)
        {
            if (failed) return;
            host = onPick;
            Open();
        }

        /// <summary>The server browser is gone.</summary>
        internal static void StopHosting()
        {
            if (Hosting) Close();
        }

        /// <summary>The menu entry: open over the world, or the game's own Missions screen if this one is broken.</summary>
        public static void Open()
        {
            if (failed) { MainMenuWorld.Go(MainMenuWorld.Dest.Missions); return; }
            open = true;
            needScan = true;
            openedFrame = Time.frameCount; // the key that opened it isn't for this screen
        }

        public static void Close()
        {
            open = false;
            host = null;
            if (root != null) root.SetActive(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        public static void LateUpdate()
        {
            try { Handoff(); }
            catch (Exception e) { Plugin.Log.LogError($"Missions hand-over error: {e}"); handKey = null; }
            if (failed) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                open = false;
                host = null;
                Plugin.Log.LogError($"Missions screen error, using the game's Missions screen from now on: {e}");
                if (root != null) root.SetActive(false);
            }
        }

        private static void Tick()
        {
            bool show = open && CanShow && !CustomizeScreen.IsOpen;
            if (!show)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }
            if (root == null) Build();
            if (!root.activeSelf) root.SetActive(true);
            if (needScan) Scan();
            if (labelledFor != Hosting) Relabel();
            if (HostDialog.IsOpen) openedFrame = Time.frameCount; // it has the keys
            if (Time.frameCount != openedFrame && !GameNotices.Showing) Keys();
            if (!open) return;
            if (dirty) Layout();
            Paint();
            CheckLoad();
        }

        // ---------- data: the game's mission groups ----------

        private sealed class Entry
        {
            public MissionKey key;
            public MissionQuickLoad quick;
            public List<MissionTag> tags;   // all tags, as the game's preview shows them
            public List<MissionTag> listTags; // MissionTag.MissionSelectTags only, as the game's list rows show them
            public string name, nameLower, source;
        }

        private sealed class GroupData { public MissionGroup group; public List<Entry> items = new List<Entry>(); }

        private static readonly List<GroupData> groupData = new List<GroupData>();
        private static readonly List<MissionTag> filterTags = new List<MissionTag>();
        private static readonly HashSet<string> onTags = new HashSet<string>();
        private static int groupIndex = -1;
        private static string query = "";
        private static bool byName; // else in the game's order
        private static bool needScan, dirty;
        private static readonly List<Entry> shown = new List<Entry>();
        private static Entry selected;
        private static string selectedId; // kept across rescans

        private static string Id(MissionKey k) => (k.Group?.Name ?? "") + "|" + k.Key;

        private static MapLoader FindMapLoader() => GameScenes.Loader;

        /// <summary>Read every group again, as the game does on each group change: new user folders and Workshop subscriptions show up.</summary>
        private static void Scan()
        {
            needScan = false;
            loadErrors.Clear(); // a mission fixed on disk or updated through the Workshop gets checked again
            loadChecked = false;
            MissionGroup.Init();
            MapLoader ml = FindMapLoader();
            if (ml != null) MissionTag.SetupMapTags(); // the game's map tags join the filter list (it does this in MissionSelectPanel.Awake)

            var cache = new Dictionary<string, Entry>();
            groupData.Clear();
            int skipped = 0;
            MissionTag needed = Hosting ? MissionTag.Multiplayer : MissionTag.SinglePlayer; // as the game's own two pickers
            foreach (MissionGroup g in MissionGroup.MissionSelectGroups)
            {
                if (Hosting && g == MissionGroup.Tutorial) continue;
                var gd = new GroupData { group = g };
                IEnumerable<MissionKey> keys;
                try { keys = g.GetMissions().ToList(); }
                catch (Exception e) { Plugin.Log.LogWarning($"Missions: could not list group '{g.Name}': {e.Message}"); keys = Enumerable.Empty<MissionKey>(); }
                foreach (MissionKey k in keys)
                {
                    string id = Id(k);
                    if (!cache.TryGetValue(id, out Entry en))
                    {
                        en = Read(k, ml);
                        if (en == null) { skipped++; continue; }
                        cache[id] = en;
                    }
                    if (en.tags.Any(t => t.Equals(needed)) && !(Hosting && k.Group == MissionGroup.Tutorial)) gd.items.Add(en);
                }
                groupData.Add(gd);
            }
            if (skipped > 0) Plugin.Log.LogInfo($"Missions: {skipped} mission file(s) could not be read and are not listed (as in the game's picker).");

            filterTags.Clear();
            filterTags.AddRange(MissionTag.MissionSelectTags.Where(t => !t.Equals(needed)));
            onTags.RemoveWhere(s => !filterTags.Any(t => t.Tag == s));

            if (groupIndex < 0 || groupIndex >= groupData.Count || scannedFor != needed)
            {
                // the game opens on Recent when it has anything, else All
                groupIndex = groupData.FindIndex(d => d.group is RecentGroup && d.items.Count > 0);
                if (groupIndex < 0) groupIndex = Math.Max(0, groupData.FindIndex(d => d.group is MissionGroup.AllGroup));
            }
            scannedFor = needed;
            EnsureGroupRows();
            dirty = true;
            Plugin.Log.LogInfo("Missions: " + string.Join(", ", groupData.Select(d => $"{d.group.Name} {d.items.Count}")));
        }

        private static MissionTag scannedFor;

        private static Entry Read(MissionKey k, MapLoader ml)
        {
            if (!MissionSaveLoad.QuickLoadOne(k, out MissionQuickLoad q, out string _)) return null;
            try { MissionTag.AddAutoTags(q); }
            catch (Exception e) { Plugin.Log.LogInfo($"Missions: auto tags failed for {k}: {e.Message}"); }
            List<MissionTag> tags = q.missionSettings?.Tags ?? new List<MissionTag>();
            var en = new Entry
            {
                key = k, quick = q, tags = tags,
                listTags = MissionTag.FilterMissionSelectTags(tags).Where(t => !t.Equals(MissionTag.SinglePlayer)).ToList(),
                name = k.Name ?? "", source = k.Group is MissionGroup.WorkshopGroup ? "Workshop" : k.Group is MissionGroup.UserGroup ? "User" : null,
            };
            en.nameLower = en.name.ToLowerInvariant();
            return en;
        }

        private static List<Entry> Pool => groupIndex >= 0 && groupIndex < groupData.Count ? groupData[groupIndex].items : new List<Entry>();

        private static MissionGroup CurrentGroup => groupIndex >= 0 && groupIndex < groupData.Count ? groupData[groupIndex].group : null;

        private static void Refilter()
        {
            shown.Clear();
            string q = query.Trim().ToLowerInvariant();
            foreach (Entry en in byName ? Pool.OrderBy(e => e.nameLower, StringComparer.Ordinal) : (IEnumerable<Entry>)Pool)
            {
                if (q.Length > 0 && !en.nameLower.Contains(q)) continue;
                bool ok = true;
                foreach (string t in onTags) if (!en.tags.Any(x => x.Tag == t)) { ok = false; break; }
                if (ok) shown.Add(en);
            }
            Entry keep = shown.FirstOrDefault(e => Id(e.key) == selectedId);
            Select(keep ?? shown.FirstOrDefault(), false);
        }

        // ---------- build ----------

        private class Row { public Image bg, bar, line; public TextMeshProUGUI name, tags; public Hit hit; public Entry entry; }
        private class Fact { public TextMeshProUGUI k, v; }

        private const float PanelW = 1040f, RailW = 292f, RailIn = RailW - 2f * Pad, ListX = RailW + Pad, ListW = PanelW - ListX - Pad;
        private const float TopY = Pad + ButtonH + Gap, HeadH = 48f, RowsY = TopY + HeadH + Gap;
        private const float EmptyH = 260f, TagsMost = 340f;
        private const float DetailW = 800f, DetailIn = DetailW - 2f * Pad, ImgH = 404f;

        private static readonly List<RailRow> groupRows = new List<RailRow>();
        private static readonly List<ListChip> tagChips = new List<ListChip>();
        private static readonly List<Row> rows = new List<Row>();
        private static readonly List<Fact> facts = new List<Fact>();
        private static RectTransform listBox, rule, listContent, detail, descContent;
        private static ScrollRect listScroll, descScroll;
        private static TextMeshProUGUI crumb, title, status, listCount, emptyTitle, emptyText, groupsLbl, tagsLbl, selName, selTags, selDesc, imgNote;
        private static ListChip sort;
        private static Image preview;
        private static AspectRatioFitter previewFit;
        private static TMP_InputField search;
        private static HangarScreen.SBtn folderB, rescanB, custB, startB;
        private static KeyStrip menuKeys, hostKeys; // the way back to the main menu, or to the server browser
        private static RectTransform menuFoot, hostFoot;
        private static GameObject backdrop;
        private static bool labelledFor; // the page is built for single player
        private static float rescanFlash = -10f;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.MissionsScreen", 121, Scale);
            Transform t = root.transform;
            backdrop = ServersScreen.Backdrop(t);
            backdrop.SetActive(false);
            MenuKit.Clicks(t); // the world stays clear behind the boxes

            MenuKit.HeadStrip(t, Strip);
            crumb = S.Label(t, "Crumb", Fc.Wide, Label, S.Dim, Edge, 0, 600, Strip, 0.04f);
            title = S.Label(t, "Title", Fc.Wide, Label, S.Gold, Edge, 0, 600, Strip, 0.04f);
            status = S.Label(t, "Status", Fc.Text, 26f, S.Dim, ScreenW - Edge - 1800f, 0, 1800f, Strip, 0f, TextAlignmentOptions.MidlineRight);

            BuildList(t);
            BuildDetail(t);

            menuFoot = Foot(t, "‹ MAIN MENU", out menuKeys);
            hostFoot = Foot(t, "‹ SERVERS", out hostKeys);
            startB = H.MakeBtn(t, "Start", 0, GoY, GoH, StartText, true, () => HandOver(true), size: 22f, spacing: 0.04f, shape: H.Shape.Next);
            custB = H.MakeBtn(t, "Customize", 0, GoY, GoH, "CUSTOMIZE", false, Customize, size: 22f, spacing: 0.04f);
            Relabel();
            Plugin.Log.LogInfo("Missions screen built.");
        }

        private static RectTransform Foot(Transform t, string back, out KeyStrip keys)
        {
            RectTransform foot = Ui.Rect("Foot", t);
            Ui.Fill(foot);
            keys = new KeyStrip(foot, back, Close, (Has("↑↓") ? "↑ ↓" : "UP DOWN", "SELECT"), ("ENTER", "START"), ("C", "CUSTOMIZE"));
            return foot;
        }

        /// <summary>The same page picks the mission for a single player game and for hosting one.</summary>
        private static void Relabel()
        {
            labelledFor = Hosting;
            backdrop.SetActive(Hosting);
            menuFoot.gameObject.SetActive(!Hosting);
            hostFoot.gameObject.SetActive(Hosting);
            crumb.text = Hosting ? "MULTIPLAYER /" : "MENU /";
            title.text = Hosting ? "HOST A GAME" : "MISSIONS";
            title.rectTransform.anchoredPosition = new Vector2(Edge + S.Width(crumb) + 16f, 0);
            float sw = H.Relabel(startB, StartText), cw = custB.rt.sizeDelta.x;
            MenuKit.Move(startB.rt, ScreenW - Edge - sw, GoY, sw, GoH);
            MenuKit.Move(custB.rt, ScreenW - Edge - sw - Gap - cw, GoY, cw, GoH);
        }

        /// <summary>A key and its action, centred in a 56 high footer; returns the right edge.</summary>
        internal static float KeyHint(Transform p, float x, string key, string what) => S.KeyHint(p, x, 11, key, what, out _, 34f);

        private static TextMeshProUGUI Caption(Transform p, string text)
        {
            TextMeshProUGUI l = S.Label(p, "Lbl", Fc.Wide, Compact.Caption, S.Dim, Pad, 0, RailIn, HeadingH, 0.04f);
            l.text = text;
            return l;
        }

        private static void BuildList(Transform t)
        {
            listBox = Panel(t, "List", Edge, PanelY, PanelW, 200f);
            search = H.SearchField(listBox, "Search", Pad, Pad, PanelW - 2f * Pad, ButtonH, "Search missions", 28f, clear: true);
            search.onValueChanged.AddListener(s => { query = s ?? ""; dirty = true; });
            rule = MenuKit.Box(listBox, "Rule", RailW, TopY, 2f, 10f, S.Line).rectTransform;

            groupsLbl = Caption(listBox, "GROUPS");
            tagsLbl = Caption(listBox, "TAGS");
            folderB = H.MakeBtn(listBox, "Folder", Pad, 0, ChipH, "OPEN FOLDER", false, OpenFolder, w: RailIn, size: Compact.Caption, spacing: 0.04f);
            rescanB = H.MakeBtn(listBox, "Rescan", Pad, 0, ChipH, "RESCAN", false, () => { needScan = true; rescanFlash = Time.unscaledTime; },
                w: RailIn, size: Compact.Caption, spacing: 0.04f);

            listCount = S.Label(listBox, "Count", Fc.Text, 28f, S.Body, ListX, TopY, 340f, HeadH);
            sort = new ListChip(listBox, "Sort", () => { byName = !byName; dirty = true; });
            listScroll = Scroller(listBox, "Rows", ListX, RowsY, ListW, 100f, out listContent);
            emptyTitle = S.Label(listBox, "EmptyTitle", Fc.Text, Reading, S.Body, ListX, RowsY + 8f, ListW, RowH);
            emptyText = S.Label(listBox, "EmptyText", Fc.Text, 26f, S.Dim, ListX, RowsY + 8f + RowH, ListW, EmptyH - RowH - 8f, 0f, TextAlignmentOptions.TopLeft);
            emptyText.enableWordWrapping = true;
        }

        private static void OpenFolder()
        {
            try { MissionGroup.UserGroup.OpenFolder(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Missions: open folder: {e.Message}"); }
        }

        private static void BuildDetail(Transform t)
        {
            detail = Panel(t, "Detail", ScreenW - Edge - DetailW, PanelY, DetailW, 200f);

            Image img = MenuKit.Box(detail, "Picture", Pad, Pad, DetailIn, ImgH, S.Inset);
            img.gameObject.AddComponent<RectMask2D>();
            imgNote = S.Label(img.transform, "Map", Fc.Wide, 40f, MenuKit.A(S.White, 0.08f), 0, 0, DetailIn, ImgH, 0.04f, TextAlignmentOptions.Center);
            imgNote.enableWordWrapping = true;
            preview = Ui.Image(img.transform, "Preview", Color.white);
            preview.raycastTarget = false;
            RectTransform prt = preview.rectTransform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = Vector2.zero;
            previewFit = preview.gameObject.AddComponent<AspectRatioFitter>();
            previewFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            previewFit.aspectRatio = 16f / 9f;

            selName = S.Label(detail, "Name", Fc.Wide, 26f, S.Gold, Pad, 0, DetailIn, 40f, 0.04f, TextAlignmentOptions.TopLeft);
            selName.enableWordWrapping = true;
            selTags = S.Label(detail, "Tags", Fc.Text, 26f, S.Dim, Pad, 0, DetailIn, 40f, 0f, TextAlignmentOptions.TopLeft);
            selTags.enableWordWrapping = true;
            for (int i = 0; i < 4; i++)
            {
                var f = new Fact
                {
                    k = S.Label(detail, "FactK", Fc.Text, 24f, S.Dim, 0, 0, 100, 32f),
                    v = H.Cut(detail, "FactV", Fc.Text, Reading, S.White, 0, 0, 100, FactH),
                };
                H.ShrinkToFit(f.v, 22f);
                facts.Add(f);
            }
            descScroll = Scroller(detail, "Description", Pad, 0, DetailIn, 200f, out descContent);
            selDesc = S.Label(descContent, "Desc", Fc.Text, 28f, S.Body, 0, 0, DetailIn, 10f, 0f, TextAlignmentOptions.TopLeft);
            selDesc.enableWordWrapping = true;
        }

        private static void EnsureGroupRows()
        {
            while (groupRows.Count < groupData.Count)
            {
                int idx = groupRows.Count;
                groupRows.Add(new RailRow(listBox, "Group", RailW, () => PickGroup(idx)));
            }
        }

        private static void PickGroup(int i)
        {
            if (groupIndex == i) return;
            groupIndex = i;
            needScan = true;
            listContent.anchoredPosition = Vector2.zero;
        }

        private static Row MakeRow()
        {
            var r = new Row();
            r.bg = MenuKit.Box(listContent, "Row", 0, 0, ListW, RowH, Color.clear);
            r.bar = MenuKit.Box(r.bg.transform, "Bar", 0, 0, 6f, RowH, S.Gold); // beside the picked mission
            r.line = MenuKit.Box(r.bg.transform, "Line", 0, RowH - 2f, ListW, 2f, S.Line);
            r.name = H.Cut(r.bg.transform, "Name", Fc.Text, Reading, S.White, 18f, 0, 400, RowH);
            H.ShrinkToFit(r.name, 22f);
            r.tags = S.Label(r.bg.transform, "Tags", Fc.Text, 26f, S.Dim, 0, 0, 300, RowH, 0f, TextAlignmentOptions.MidlineRight);
            Row rr = r;
            r.hit = MenuKit.Hit(r.bg, () => ClickRow(rr));
            rows.Add(r);
            return r;
        }

        private static float lastClick;
        private static Entry lastClicked;

        private static void ClickRow(Row r)
        {
            if (r.entry == null) return;
            bool dbl = lastClicked == r.entry && Time.unscaledTime - lastClick < 0.35f;
            lastClick = Time.unscaledTime;
            lastClicked = r.entry;
            Select(r.entry, false);
            if (dbl) HandOver(true);
        }

        private static string TagLine(IEnumerable<string> tags) => Esc(string.Join(" · ", tags));

        // ---------- layout (when the list or filters change) ----------

        private static void Layout()
        {
            dirty = false;
            Refilter();
            int all = groupData.FirstOrDefault(d => d.group is MissionGroup.AllGroup)?.items.Count ?? 0;
            int ws = groupData.FirstOrDefault(d => d.group is MissionGroup.WorkshopGroup)?.items.Count ?? 0;
            string folder = CurrentGroup is MissionGroup.UserGroup ? OwnFolder() : "";
            Ui.SetText(status, (folder.Length > 0 ? $"Your missions: {Esc(folder)} · " : "") + Missions(all) + (ws > 0 ? $" · {ws} from the Workshop" : ""));

            int total = Pool.Count;
            Ui.SetText(listCount, shown.Count == total ? Missions(total) : $"{shown.Count} of {Missions(total)}");
            string order = byName ? "Sort: name" : "Sort: as listed";
            float sw = sort.WidthFor(order);
            sort.Set(order, PanelW - Pad - sw, TopY, sw);

            // as tall as the longer of the two, down to the strip at most: then the list scrolls
            bool empty = shown.Count == 0;
            float content = LayOutRows(), rail = LayOutRail();
            float view = PanelFit.Height(content, Mathf.Min(PanelMost, FootY - Edge - PanelY) - RowsY - Pad);
            MoveScroller(listScroll, ListX, RowsY, ListW, view);
            float bottom = Mathf.Max(rail, RowsY + (empty ? EmptyH : view));
            listBox.sizeDelta = new Vector2(PanelW, bottom + Pad);
            rule.sizeDelta = new Vector2(2f, bottom - TopY);
            emptyTitle.gameObject.SetActive(empty);
            emptyText.gameObject.SetActive(empty);
            if (empty) SayWhyEmpty(total);
        }

        /// <summary>Where the player's own missions are, from LocalLow on: the way there has their name in it.</summary>
        private static string OwnFolder()
        {
            string dir = (MissionGroup.UserGroup.UserMissionDirectory ?? "").Replace('\\', '/');
            return dir.Substring(Math.Max(0, dir.IndexOf("LocalLow", StringComparison.OrdinalIgnoreCase)));
        }

        private static string Missions(int n) => n == 1 ? "1 mission" : n + " missions";

        /// <summary>The column beside the list: groups, tags, and the buttons for the player's own missions. Returns its bottom.</summary>
        private static float LayOutRail()
        {
            float y = TopY;
            groupsLbl.rectTransform.anchoredPosition = new Vector2(Pad, -y);
            y += HeadingH;
            for (int i = 0; i < groupRows.Count; i++)
            {
                RailRow row = groupRows[i];
                bool use = i < groupData.Count;
                row.rt.gameObject.SetActive(use);
                if (!use) continue;
                row.rt.anchoredPosition = new Vector2(row.rt.anchoredPosition.x, -y);
                Ui.SetText(row.name, Esc(groupData[i].group.Name));
                row.Number = groupData[i].items.Count;
                y += RailRow.Height;
            }

            y += Gap;
            tagsLbl.rectTransform.anchoredPosition = new Vector2(Pad, -y);
            y += HeadingH;
            while (tagChips.Count < filterTags.Count) tagChips.Add(new ListChip(listBox, "Tag", null));
            // two in a line; a longer one (a map's name) gets a line of its own
            const float half = (RailIn - TileGap) / 2f;
            bool second = false;
            for (int i = 0; i < tagChips.Count; i++)
            {
                ListChip c = tagChips[i];
                if (i >= filterTags.Count) { c.Hide(); continue; }
                string tag = filterTags[i].Tag, text = Esc(tag);
                c.click = () => ToggleTag(tag);
                c.none = !onTags.Contains(tag) && !AnyShown(tag);
                bool whole = c.SizeFor(text, half) < TagLeast;
                if (whole && second) { y += ChipH + TileGap; second = false; }
                float w = whole ? RailIn : half;
                c.Set(text, second ? Pad + half + TileGap : Pad, y, w, Mathf.Min(ListChip.Size, c.SizeFor(text, w)));
                second = !whole && !second;
                if (!second) y += ChipH + TileGap;
            }
            if (second) y += ChipH + TileGap;

            y += Gap;
            folderB.rt.anchoredPosition = new Vector2(Pad, -y);
            y += ChipH + TileGap;
            rescanB.rt.anchoredPosition = new Vector2(Pad, -y);
            return y + ChipH;
        }

        private const float TagLeast = 22f; // smaller than this, a tag gets the whole width

        /// <summary>One line for each mission. Returns how tall they are together.</summary>
        private static float LayOutRows()
        {
            while (rows.Count < shown.Count) MakeRow();
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                bool use = i < shown.Count;
                if (r.bg.gameObject.activeSelf != use) r.bg.gameObject.SetActive(use);
                r.entry = use ? shown[i] : null;
                if (!use) continue;
                r.bg.rectTransform.anchoredPosition = new Vector2(0, -i * RowH);
                Ui.SetText(r.name, Esc(r.entry.name));
                r.name.fontSize = r.name.fontSizeMax = Reading; // it is measured at the latter
                float name = Mathf.Ceil(S.Width(r.name)) + 4f;
                float tags = FitTags(r, Mathf.Min(TagsMost, ListW - 18f - name - 24f - 12f));
                MenuKit.Move(r.tags.rectTransform, ListW - 12f - tags, 0, tags, RowH);
                MenuKit.Move(r.name.rectTransform, 18f, 0, ListW - 18f - 12f - (tags > 0f ? tags + 24f : 0f), RowH);
            }
            float h = shown.Count * RowH;
            listContent.sizeDelta = new Vector2(ListW, h);
            return h;
        }

        /// <summary>
        /// The mission's tags, as many whole ones as the room beside the name holds; the panel at the right shows them all.
        /// Returns their width.
        /// </summary>
        private static float FitTags(Row r, float room)
        {
            var tags = new List<string>();
            if (r.entry.source != null && !(CurrentGroup is MissionGroup.UserGroup || CurrentGroup is MissionGroup.WorkshopGroup)) tags.Add(r.entry.source);
            tags.AddRange(r.entry.listTags.Select(t => t.Tag));
            for (; tags.Count > 0; tags.RemoveAt(tags.Count - 1))
            {
                r.tags.text = TagLine(tags);
                float w = Mathf.Ceil(S.Width(r.tags)) + 4f;
                if (w <= room) return w;
            }
            r.tags.text = "";
            return 0f;
        }

        private static void SayWhyEmpty(int total)
        {
            MissionGroup g = CurrentGroup;
            bool user = g is MissionGroup.UserGroup && total == 0, workshop = g is MissionGroup.WorkshopGroup && total == 0;
            Ui.SetText(emptyTitle, user ? "No missions of your own yet" : workshop ? "No Workshop missions" : total == 0 ? "No missions here" : "No missions match");
            Ui.SetText(emptyText, user
                ? "Missions saved from the Mission Editor, or mission folders you copy into the user folder (Missions/name/name.json), appear here. Press RESCAN after adding one."
                : workshop ? "Subscribe to missions on the Steam Workshop and they appear here. Press RESCAN once Steam has downloaded them."
                : total == 0 ? "" : "Clear the search or turn a tag off.");
        }

        private static bool AnyShown(string tag) => shown.Any(e => e.tags.Any(x => x.Tag == tag));

        private static void ToggleTag(string tag)
        {
            if (onTags.Remove(tag)) { dirty = true; return; }
            if (!AnyShown(tag)) return; // nothing to show with it
            onTags.Add(tag);
            dirty = true;
        }

        // ---------- selection ----------

        private static int previewTicket;
        private static CancellationTokenSource previewCancel;
        private static float selectedAt;
        private static bool loadChecked;
        private static readonly Dictionary<string, string> loadErrors = new Dictionary<string, string>();

        private static void Select(Entry en, bool scroll)
        {
            if (en == selected) return;
            selected = en;
            selectedId = en != null ? Id(en.key) : null;
            selectedAt = Time.unscaledTime;
            loadChecked = en == null || loadErrors.ContainsKey(selectedId);
            ShowDetail();
            if (scroll && en != null) ScrollTo(shown.IndexOf(en));
        }

        private static void ScrollTo(int i)
        {
            if (i < 0) return;
            float vh = listScroll.viewport.sizeDelta.y, top = listContent.anchoredPosition.y;
            float y0 = i * RowH, y1 = y0 + RowH;
            if (y0 < top) top = y0;
            else if (y1 > top + vh) top = y1 - vh;
            listContent.anchoredPosition = new Vector2(0, Mathf.Clamp(top, 0, Mathf.Max(0, shown.Count * RowH - vh)));
        }

        private static void ShowDetail()
        {
            Entry en = selected;
            int ticket = ++previewTicket;
            previewCancel?.Cancel();
            preview.gameObject.SetActive(false);
            foreach (Fact f in facts) { f.k.gameObject.SetActive(en != null); f.v.gameObject.SetActive(en != null); }
            descScroll.gameObject.SetActive(en != null);
            string name = en != null ? Esc(en.name.ToUpperInvariant()) : "NO MISSION PICKED", map = en != null ? MapName(en) : null;
            string tags = en != null ? TagLine(en.tags.OrderBy(x => x.SortOrder).Select(x => x.Tag)) : "";
            Ui.SetText(imgNote, Esc((map ?? "").ToUpperInvariant()));

            float y = Pad + ImgH + Gap;
            y = Wrapped(selName, name, y) + 4f;
            y = Wrapped(selTags, tags, y);
            if (en == null)
            {
                FitDetail(y, 0f);
                return;
            }
            previewCancel = new CancellationTokenSource();
            LoadPreview(en.key, ticket, previewCancel.Token).Forget();

            float tod = en.quick.environment != null ? en.quick.environment.timeOfDay : 12f;
            string[,] kv =
            {
                { "Map", map ?? "—" },
                { "Start time", $"{Clock(tod)} · {TimeName(tod)}" },
                { "Mode", Mode(en) },
                { "Source", en.key.Group is MissionGroup.WorkshopGroup ? "Steam Workshop" : en.key.Group is MissionGroup.UserGroup ? "User folder" : "Built in · " + en.key.Group?.Name },
            };
            y += Gap;
            const float colW = (DetailIn - Pad) / 2f, factPitch = 32f + FactH;
            for (int i = 0; i < facts.Count; i++)
            {
                float x = Pad + (i % 2) * (colW + Pad), fy = y + (i / 2) * factPitch;
                MenuKit.Move(facts[i].k.rectTransform, x, fy, colW, 32f);
                MenuKit.Move(facts[i].v.rectTransform, x, fy + 32f, colW, FactH);
                Ui.SetText(facts[i].k, kv[i, 0]);
                Ui.SetText(facts[i].v, Esc(kv[i, 1]));
            }
            descY = y + 2f * factPitch + Gap;
            ShowDescription();
        }

        /// <summary>Text over as many lines as it takes; returns its bottom.</summary>
        private static float Wrapped(TextMeshProUGUI t, string text, float y)
        {
            Ui.SetText(t, text);
            float h = text.Length > 0 ? Mathf.Ceil(MenuKit.Height(t, text, DetailIn)) : 0f;
            MenuKit.Move(t.rectTransform, Pad, y, DetailIn, h);
            return y + h;
        }

        private static float descY; // where the description starts

        private static void ShowDescription()
        {
            Entry en = selected;
            if (en == null) return;
            string err = selectedId != null && loadErrors.TryGetValue(selectedId, out string e) ? e : null;
            string desc = (en.quick.missionSettings?.description ?? "").Replace("\r", "").Replace('\v', '\n').Trim(); // the editor's line breaks
            string text = err != null ? Esc(err) : desc.Length > 0 ? desc : "This mission has no description.";
            selDesc.color = err != null ? S.Red : desc.Length > 0 ? S.Body : S.Dim;
            selDesc.text = text;
            float h = Mathf.Ceil(MenuKit.Height(selDesc, text, DetailIn)) + 4f;
            MenuKit.Move(selDesc.rectTransform, 0, 0, DetailIn, h);
            descContent.sizeDelta = new Vector2(DetailIn, h);
            descContent.anchoredPosition = Vector2.zero;
            FitDetail(descY, h);
        }

        /// <summary>The panel is as tall as what it says, up to a limit; then the description scrolls.</summary>
        private static void FitDetail(float y, float description)
        {
            float view = PanelFit.Height(description, Mathf.Min(PanelMost, GoY - Edge - PanelY) - y - Pad);
            MoveScroller(descScroll, Pad, y, DetailIn, view);
            detail.sizeDelta = new Vector2(DetailW, y + view + Pad);
        }

        /// <summary>A full load of the selected mission a moment after it settles, as the game's picker does on select: load errors show in place of the description.</summary>
        private static void CheckLoad()
        {
            if (loadChecked || selected == null || Time.unscaledTime - selectedAt < 0.2f) return;
            loadChecked = true;
            string err = null;
            try
            {
                if (!selected.key.TryLoad(out Mission _, out string error)) err = string.IsNullOrEmpty(error) ? "This mission could not be loaded." : error;
            }
            catch (Exception e) { err = "This mission could not be loaded: " + e.Message; }
            loadErrors[selectedId] = err;
            if (err != null) { Plugin.Log.LogWarning($"Missions: {selected.key} failed to load: {err}"); ShowDescription(); }
        }

        private static bool Startable => selected != null && loadChecked && (selectedId == null || !loadErrors.TryGetValue(selectedId, out string e) || e == null);

        private static async UniTaskVoid LoadPreview(MissionKey key, int ticket, CancellationToken token)
        {
            Sprite s = null;
            try { s = await key.GetPreview(token); }
            catch (Exception) { /* no image */ }
            if (ticket != previewTicket || token.IsCancellationRequested || preview == null) return;
            if (s == null) return;
            preview.sprite = s;
            Rect r = s.rect;
            previewFit.aspectRatio = r.height > 0 ? r.width / r.height : 16f / 9f;
            preview.gameObject.SetActive(true);
            preview.transform.SetSiblingIndex(1); // over the map name
        }

        /// <summary>The map's name as the game's mission list tags it; null if the map isn't known (yet).</summary>
        internal static string MapName(MapKey key)
        {
            try
            {
                MapLoader ml = FindMapLoader();
                if (ml != null && ml.TryResolveKey(key, out MapDetails d) && d != null) return d.GetMissionTag().Tag;
            }
            catch { }
            return null;
        }

        private static string MapName(Entry en)
        {
            string map = MapName(en.quick.MapKey);
            if (map != null) return map;
            MissionTag t = en.tags.FirstOrDefault(x => MissionTag.IsMissionSelectTag(x) && !x.Equals(MissionTag.SinglePlayer) && !x.Equals(MissionTag.Multiplayer)
                                                       && !x.Equals(MissionTag.PVE) && !x.Equals(MissionTag.PVP));
            return t.Tag;
        }

        private static string Mode(Entry en)
        {
            try
            {
                var fl = en.quick.factions;
                if (fl != null && fl.Count >= 2)
                {
                    if (MissionTag.GetPvpType(fl, out QuickLoadMissionFaction side) == NuclearOption.Networking.Lobbies.MissionPvpType.Pve)
                        return string.IsNullOrEmpty(side.factionName) ? "PvE" : "PvE · as " + side.factionName;
                    return "PvP · both sides";
                }
            }
            catch { }
            return en.tags.Any(x => x.Equals(MissionTag.PVE)) ? "PvE" : "PvP";
        }

        private static string Clock(float t)
        {
            t = Mathf.Repeat(t, 24f);
            int h = Mathf.FloorToInt(t), m = Mathf.FloorToInt((t - h) * 60f);
            return $"{h:00}:{m:00}";
        }

        /// <summary>"Dusk 18:00".</summary>
        internal static string TimeOfDay(float t) => TimeName(t) + " " + Clock(t);

        private static string TimeName(float t) => t < 5f ? "Night" : t < 8f ? "Dawn" : t < 16.5f ? "Day" : t < 18.5f ? "Dusk" : "Night";

        // ---------- customize ----------

        private static MissionOptions custom; // the mission customized last, kept while its changes are wanted
        private static string customId;

        private static bool SelectedIsCustom => custom != null && selectedId == customId && custom.Changed;

        private static void Customize()
        {
            if (selected == null) return;
            if (!loadChecked) CheckLoad();
            if (!Startable) return;
            if (CustomizeScreen.Failed) { if (!Hosting) HandOver(false); return; }
            if (custom == null || customId != selectedId)
            {
                if (!selected.key.TryLoad(out Mission mission, out string error)) { Plugin.Log.LogWarning($"Missions: could not load {selected.key} to customize it: {error}"); return; }
                custom = new MissionOptions(mission);
                customId = selectedId;
            }
            CustomizeScreen.Open(custom, () => openedFrame = Time.frameCount, () => HandOver(true));
        }

        // ---------- hand over to the game's Missions screen ----------

        private static MissionKey? handKey;
        private static bool handStart;
        private static MissionOptions handCustom; // the changes to start the mission with
        private static float handSince, pickerSince = -1f, startedHostAt = -1f;
        private static int handStep;

        /// <summary>A pick is being carried out in the game's own Missions scene: keep the loading curtain up.</summary>
        internal static bool HandingOff => handKey.HasValue;

        internal static bool HandStart => handStart;

        private static void HandOver(bool start)
        {
            if (selected == null) return;
            if (!loadChecked) CheckLoad();
            if (!Startable) return;
            if (Hosting) { if (start) PickToHost(); return; }
            handKey = selected.key;
            handStart = start;
            handCustom = start && SelectedIsCustom ? custom : null;
            handSince = Time.unscaledTime;
            pickerSince = -1f;
            startedHostAt = -1f;
            handStep = 0;
            Plugin.Log.LogInfo($"Missions: {(start ? "starting" : "customizing")} {selected.key}{(handCustom != null ? $", {handCustom.ChangedCount} settings changed" : "")}");
            Close();
            MainMenuWorld.Go(start ? MainMenuWorld.Dest.MissionStart : MainMenuWorld.Dest.MissionCustomize);
        }

        private static void PickToHost()
        {
            Mission mission;
            if (SelectedIsCustom) mission = CustomizeScreen.SaveCopy(custom);
            else if (!selected.key.TryLoad(out mission, out string error)) Plugin.Log.LogWarning($"Missions: could not load {selected.key} to host it: {error}");
            if (mission == null) return;
            RecentGroup.AddRecent(selected.key); // as the game's own picker
            host(mission);
        }

        private static void Handoff()
        {
            if (!handKey.HasValue) return;
            float now = Time.unscaledTime;
            if (now - handSince > 90f) { Plugin.Log.LogWarning("Missions: hand-over timed out"); handKey = null; return; }
            string scene = SceneManager.GetActiveScene().path;

            if (handStep == 1) // Start pressed: hold the curtain until the mission's map is loading in
            {
                bool net = NetworkManagerNuclearOption.i != null && (NetworkManagerNuclearOption.i.Server.Active || NetworkManagerNuclearOption.i.Client.Active);
                if (scene != GameScenes.MissionsMenu && scene != GameScenes.MainMenu) { handKey = null; return; }
                if (!net && now - startedHostAt > 4f) { Plugin.Log.LogWarning("Missions: the mission did not start"); handKey = null; }
                return;
            }

            if (scene != GameScenes.MissionsMenu) return;
            MissionPicker picker = SceneSingleton<MissionPicker>.i;
            if (picker == null || !picker.isActiveAndEnabled) return;
            if (pickerSince < 0f) { pickerSince = now; return; }
            if (now - pickerSince < 0.15f) return; // let the picker's Start subscribe to its list

            MissionKey key = handKey.Value;
            var panel = Traverse.Create(picker).Field("missionSelect").GetValue<MissionSelectPanel>();
            if (panel == null) { Plugin.Log.LogWarning("Missions: the game's mission list was not found"); handKey = null; return; }
            panel.SetSelectedMission(key); // the game's picker loads it (and shows its own error if it fails)
            if (picker.Mission == null)
            {
                Plugin.Log.LogWarning($"Missions: the game could not load {key}");
                handKey = null;
                return;
            }

            if (handStart)
            {
                Button confirm = Traverse.Create(picker).Field("confirmButton").GetValue<Button>();
                if (confirm == null || !confirm.interactable) { Plugin.Log.LogWarning("Missions: the game's Start button is not available"); handKey = null; return; }
                if (handCustom != null)
                {
                    Mission copy = CustomizeScreen.SaveCopy(handCustom);
                    if (copy == null) { handKey = null; return; } // stays on the game's Missions screen
                    picker.SetMissionWithoutNotify(copy);
                    RecentGroup.AddRecent(key); // the game leaves the copy itself out of Recent
                }
                confirm.onClick.Invoke(); // RecentGroup.AddRecent, then SinglePlayerMenu starts it
                handStep = 1;
                startedHostAt = now;
            }
            else
            {
                var cm = UnityEngine.Object.FindObjectOfType<CustomizeMissionMenu>();
                Button openBtn = cm != null ? Traverse.Create(cm).Field("openButton").GetValue<Button>() : null;
                if (openBtn != null && openBtn.interactable) openBtn.onClick.Invoke();
                else Plugin.Log.LogWarning("Missions: the game's Customize Mission window was not found");
                handKey = null;
            }
        }

        // ---------- input ----------

        private static bool typed;

        private static void Keys()
        {
            bool typing = search != null && search.isFocused, wasTyping = typed;
            typed = typing;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (typing || wasTyping) { // Esc has already taken the field's focus by now
                    EventSystem.current?.SetSelectedGameObject(null); return; }
                Close();
                return;
            }
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow))
            {
                if (shown.Count == 0) return;
                int i = shown.IndexOf(selected);
                i = Input.GetKeyDown(KeyCode.UpArrow) ? (i <= 0 ? shown.Count - 1 : i - 1) : (i + 1) % shown.Count;
                if (typing) EventSystem.current?.SetSelectedGameObject(null);
                Select(shown[i], true);
                return;
            }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) { if (typing) EventSystem.current?.SetSelectedGameObject(null); HandOver(true); return; }
            if (typing) return;
            if (Input.GetKeyDown(KeyCode.C)) Customize();
        }

        // ---------- paint (every frame) ----------

        private static void Paint()
        {
            for (int i = 0; i < groupRows.Count && i < groupData.Count; i++) groupRows[i].Paint(i == groupIndex);
            for (int i = 0; i < tagChips.Count && i < filterTags.Count; i++) tagChips[i].Paint(onTags.Contains(filterTags[i].Tag));
            sort.Paint(false);
            foreach (Row r in rows)
            {
                if (r.entry == null) continue;
                bool on = r.entry == selected;
                r.bg.color = on ? S.Picked : r.hit.hover ? S.Hover : Color.clear;
                r.bar.enabled = on;
                r.name.color = on ? S.Gold : S.White;
            }

            H.Relabel(rescanB, Time.unscaledTime - rescanFlash < 1.2f ? "DONE" : "RESCAN");
            rescanB.rt.sizeDelta = new Vector2(RailIn, ChipH);
            H.Paint(folderB, true);
            H.Paint(rescanB, true);
            (Hosting ? hostKeys : menuKeys).Paint();
            bool can = selected != null && (!loadChecked || Startable);
            custB.gold = SelectedIsCustom; // gold: starts with the changes made there
            H.Paint(custB, can);
            H.Paint(startB, can);
        }

        // ---------- helpers ----------

        /// <summary>Names and errors come from files: show them as written, not as rich text.</summary>
        internal static string Esc(string s) => string.IsNullOrEmpty(s) ? s ?? "" : "<noparse>" + s.Replace("</noparse>", "") + "</noparse>";

        internal static bool Has(string chars)
        {
            TMP_FontAsset f = Ui.Font;
            if (f == null) return false;
            foreach (char c in chars) if (!f.HasCharacter(c, true)) return false;
            return true;
        }
    }
}
