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

namespace NOWT.UI
{
    /// <summary>
    /// Style C single-player mission select over the menu world (design canvas "NOWT Main Menu", artboard
    /// Missions). Nothing is a fixed list: it reads what the game's own picker reads (MissionGroup.MissionSelectGroups:
    /// built-in, the user folder, subscribed Workshop missions, Recent), with the game's quick load and auto tags,
    /// and keeps the single-player rule (Single Player tag required).
    ///
    /// Start and Customize hand over to the game: the world is left, the game's Missions scene is opened behind
    /// the loading curtain, the mission is selected in the game's own MissionPicker and its Start (or Customize)
    /// button is pressed, so Recent, the temp copy from Customize and anything hooking the picker behave as in the game.
    /// </summary>
    internal static class MissionsScreen
    {
        private static GameObject root;
        private static bool open, failed;
        private static int openedFrame = -1;

        public static bool IsOpen => open && !failed;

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
                Plugin.Log.LogError($"Missions screen error, using the game's Missions screen from now on: {e}");
                if (root != null) root.SetActive(false);
            }
        }

        private static void Tick()
        {
            bool show = open && MainMenuWorld.WorldShown;
            if (!show)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }
            if (root == null) Build();
            if (!root.activeSelf) root.SetActive(true);
            if (needScan) Scan();
            if (Time.frameCount != openedFrame) Keys();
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
        private static MapLoader mapLoader;
        private static int groupIndex = -1;
        private static string query = "";
        private static bool needScan, dirty;
        private static readonly List<Entry> shown = new List<Entry>();
        private static Entry selected;
        private static string selectedId; // kept across rescans

        private static string Id(MissionKey k) => (k.Group?.Name ?? "") + "|" + k.Key;

        private static MapLoader FindMapLoader()
        {
            if (mapLoader != null) return mapLoader;
            try { mapLoader = Traverse.Create(NetworkManagerNuclearOption.i).Field("mapLoader").GetValue<MapLoader>(); } catch { }
            if (mapLoader == null) mapLoader = Resources.FindObjectsOfTypeAll<MapLoader>().FirstOrDefault();
            return mapLoader;
        }

        /// <summary>Read every group again, as the game does on each group change: new user folders and Workshop subscriptions show up.</summary>
        private static void Scan()
        {
            needScan = false;
            loadErrors.Clear(); // a mission fixed on disk or updated through the Workshop gets checked again
            loadChecked = false;
            MissionGroup.Init();
            MapLoader ml = FindMapLoader();
            if (ml != null) MissionTag.SetupMapTags(ml); // the game's map tags join the filter list (it does this in MissionSelectPanel.Awake)

            var cache = new Dictionary<string, Entry>();
            groupData.Clear();
            int skipped = 0;
            foreach (MissionGroup g in MissionGroup.MissionSelectGroups)
            {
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
                    if (en.tags.Any(t => t.Equals(MissionTag.SinglePlayer))) gd.items.Add(en); // SinglePlayerMenu's required tag
                }
                groupData.Add(gd);
            }
            if (skipped > 0) Plugin.Log.LogInfo($"Missions: {skipped} mission file(s) could not be read and are not listed (as in the game's picker).");

            filterTags.Clear();
            filterTags.AddRange(MissionTag.MissionSelectTags.Where(t => !t.Equals(MissionTag.SinglePlayer)));
            onTags.RemoveWhere(s => !filterTags.Any(t => t.Tag == s));

            if (groupIndex < 0 || groupIndex >= groupData.Count)
            {
                // the game opens on Recent when it has anything, else All
                groupIndex = groupData.FindIndex(d => d.group is RecentGroup && d.items.Count > 0);
                if (groupIndex < 0) groupIndex = Math.Max(0, groupData.FindIndex(d => d.group is MissionGroup.AllGroup));
            }
            EnsureGroupButtons();
            dirty = true;
            Plugin.Log.LogInfo("Missions: " + string.Join(", ", groupData.Select(d => $"{d.group.Name} {d.items.Count}")));
        }

        private static Entry Read(MissionKey k, MapLoader ml)
        {
            if (!MissionSaveLoad.QuickLoadOne(k, out MissionQuickLoad q, out string _)) return null;
            try { MissionTag.AddAutoTags(q, ml); }
            catch (Exception e) { Plugin.Log.LogInfo($"Missions: auto tags failed for {k}: {e.Message}"); }
            List<MissionTag> tags = q.missionSettings?.Tags ?? new List<MissionTag>();
            var en = new Entry
            {
                key = k, quick = q, tags = tags,
                listTags = MissionTag.FilterMissionSelectTags(tags).Where(t => !t.Equals(MissionTag.SinglePlayer)).ToList(),
                name = k.Name ?? "", source = k.Group is MissionGroup.WorkshopGroup ? "WORKSHOP" : k.Group is MissionGroup.UserGroup ? "USER" : null,
            };
            en.nameLower = en.name.ToLowerInvariant();
            return en;
        }

        private static List<Entry> Pool => groupIndex >= 0 && groupIndex < groupData.Count ? groupData[groupIndex].items : new List<Entry>();

        private static void Refilter()
        {
            shown.Clear();
            string q = query.Trim().ToLowerInvariant();
            foreach (Entry en in Pool)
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

        private class GroupBtn { public Image bg, bar; public TextMeshProUGUI label, count; public Hit hit; }
        private class Chip { public Image bg; public TextMeshProUGUI label; public Hit hit; public string tag; }
        private class Row { public Image bg, bar; public TextMeshProUGUI name; public Image src; public TextMeshProUGUI srcLabel; public List<Chip> chips = new List<Chip>(); public Hit hit; public Entry entry; }
        private class Fact { public TextMeshProUGUI k, v; }

        private static readonly List<GroupBtn> groupBtns = new List<GroupBtn>();
        private static readonly List<Chip> filterChips = new List<Chip>();
        private static readonly List<Row> rows = new List<Row>();
        private static readonly List<Chip> selChips = new List<Chip>();
        private static readonly List<Fact> facts = new List<Fact>();
        private static Chip spChip;
        private static Transform groupRoot, filterRoot, detail;
        private static RectTransform listContent, listViewport;
        private static ScrollRect listScroll;
        private static TextMeshProUGUI listTitle, listCount, emptyTitle, emptyText, selName, selDesc, imgNote, folderPath, rescanLabel;
        private static RectTransform descContent;
        private static Image preview, previewFallback;
        private static AspectRatioFitter previewFit;
        private static TMP_InputField search;
        private static Image headBack, folderBtn, rescanBtn, backBtn, custBtn, startBtn;
        private static TextMeshProUGUI custLabel, startLabel;
        private static Graphic[] startChevron;
        private static Hit headBackHit, folderHit, rescanHit, backHit, custHit, startHit;
        private static float rescanFlash = -10f;

        private const float ListX = 404, ListY = 140, ListW = 860, ListH = 810, RowH = 46, ViewY = 126;
        private const float DetX = 1288, DetW = 552, ImgH = 310;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.MissionsScreen", 121);
            Transform t = root.transform;
            var shade = Ui.Rect("Shade", t).gameObject.AddComponent<SideShade>();
            Ui.Fill(shade.rectTransform);
            shade.right = 0.55f;
            shade.raycastTarget = true;

            // header
            headBack = MenuKit.Box(t, "HeadBack", 80, 44, 44, 44, MenuKit.Card);
            Chevron(headBack.transform, 22, 22, MenuKit.Text, true);
            headBackHit = MenuKit.Hit(headBack, Close);
            var crumb = MenuKit.Label(t, "Crumb", 12, MenuKit.Sub, 138, 44, 200, 44);
            crumb.text = "<cspace=0.14em>MENU  /</cspace>";
            float cx = 138 + crumb.GetPreferredValues(crumb.text).x + 14;
            var title = MenuKit.Label(t, "Title", 44, MenuKit.Text, cx, 40, 600, 52);
            title.text = "<cspace=0.04em>MISSIONS</cspace>";
            float tx = cx + title.GetPreferredValues(title.text).x + 20;
            Image mode = MenuKit.Box(t, "Mode", tx, 55, 120, 22, MenuKit.A(MenuKit.Amber, 0.16f));
            var modeL = MenuKit.Label(mode.transform, "T", 12, MenuKit.Amber, 0, 0, 120, 22, TextAlignmentOptions.Center);
            modeL.text = "<cspace=0.1em>SINGLE PLAYER</cspace>";
            float mw = modeL.GetPreferredValues(modeL.text).x + 16;
            mode.rectTransform.sizeDelta = new Vector2(mw, 22);
            modeL.rectTransform.sizeDelta = new Vector2(mw, 22);

            groupRoot = MenuKit.TL(t, "Groups", 80, 140, 300, 640);

            // user folder
            Image folder = MenuKit.Box(t, "Folder", 80, 806, 300, 144, MenuKit.Panel);
            MenuKit.Label(folder.transform, "Title", 11, MenuKit.Dim, 16, 12, 268, 18).text = "<cspace=0.1em>USER FOLDER</cspace>";
            folderPath = MenuKit.Para(folder.transform, "Path", 11, MenuKit.Sub, 16, 32, 268, 40);
            folderPath.lineSpacing = 0f;
            folderBtn = MenuKit.Box(folder.transform, "Open", 16, 88, 166, 40, MenuKit.A(MenuKit.Text, 0.08f));
            MenuKit.Label(folderBtn.transform, "L", 17, MenuKit.Text, 0, 0, 166, 40, TextAlignmentOptions.Center).text =
                "<cspace=0.06em>OPEN FOLDER</cspace>" + (Has("↗") ? "  <color=#8D99A3>↗</color>" : "");
            folderHit = MenuKit.Hit(folderBtn, () => { try { MissionGroup.UserGroup.OpenFolder(); } catch (Exception e) { Plugin.Log.LogWarning($"Missions: open folder: {e.Message}"); } });
            rescanBtn = MenuKit.Box(folder.transform, "Rescan", 188, 88, 96, 40, MenuKit.A(MenuKit.Text, 0.08f));
            rescanLabel = MenuKit.Label(rescanBtn.transform, "L", 17, MenuKit.Text, 0, 0, 96, 40, TextAlignmentOptions.Center);
            rescanHit = MenuKit.Hit(rescanBtn, () => { needScan = true; rescanFlash = Time.unscaledTime; });

            BuildList(t);
            BuildDetail(t);

            // footer
            float hx = 80;
            string updown = Has("↑↓") ? "↑ ↓" : "UP DOWN";
            foreach (var (key, what) in new[] { (updown, "SELECT"), ("ENTER", "START"), ("C", "CUSTOMIZE") })
                hx = Hint(t, hx, 997, key, what) + 22;
            backBtn = MenuKit.Box(t, "Back", 1150, 976, 150, 60, MenuKit.Card);
            Image esc = MenuKit.Box(backBtn.transform, "Key", 30, 21, 28, 18, MenuKit.A(MenuKit.Text, 0.1f));
            MenuKit.Label(esc.transform, "T", 11, MenuKit.Text, 0, 0, 28, 18, TextAlignmentOptions.Center).text = "ESC";
            MenuKit.Label(backBtn.transform, "L", 20, MenuKit.Text, 66, 0, 80, 60).text = "<cspace=0.1em>BACK</cspace>";
            backHit = MenuKit.Hit(backBtn, Close);
            custBtn = MenuKit.Box(t, "Customize", 1310, 976, 220, 60, MenuKit.Card);
            custLabel = MenuKit.Label(custBtn.transform, "L", 20, MenuKit.Text, 0, 0, 220, 60, TextAlignmentOptions.Center);
            custLabel.text = "<cspace=0.1em>CUSTOMIZE</cspace>";
            custHit = MenuKit.Hit(custBtn, () => HandOver(false));
            startBtn = MenuKit.Box(t, "Start", 1540, 976, 300, 60, MenuKit.Amber);
            startLabel = MenuKit.Label(startBtn.transform, "L", 26, MenuKit.Ink, 22, 0, 240, 60);
            startLabel.text = "<cspace=0.14em>START MISSION</cspace>";
            startChevron = Chevron(startBtn.transform, 266, 30, MenuKit.Ink, false, 1.5f).GetComponentsInChildren<Graphic>();
            startHit = MenuKit.Hit(startBtn, () => HandOver(true));

            Plugin.Log.LogInfo("Missions screen built.");
        }

        private static void BuildList(Transform t)
        {
            Image panel = MenuKit.Box(t, "List", ListX, ListY, ListW, ListH, MenuKit.Panel);
            Transform p = panel.transform;
            listTitle = MenuKit.Label(p, "Title", 28, MenuKit.Text, 22, 0, 520, 64);
            listCount = MenuKit.Label(p, "Count", 12, MenuKit.Sub, 540, 0, 298, 64, TextAlignmentOptions.MidlineRight);
            MenuKit.Box(p, "Rule", 0, 62, ListW, 2, MenuKit.Amber);
            MenuKit.Box(p, "Rule2", 0, 125, ListW, 1, MenuKit.LineFaint);

            search = MenuKit.Field(p, 22, 76, 190, 36, "Search");
            search.pointSize = 18;
            Ui.Fill((RectTransform)search.textViewport, 12, 4, 12, 4);
            search.onValueChanged.AddListener(s => { query = s ?? ""; dirty = true; });
            MenuKit.Frame(search.transform, MenuKit.A(MenuKit.Text, 0.14f), 1f);

            filterRoot = MenuKit.TL(p, "Filters", 0, 79, ListW, 30);
            spChip = MakeChip(filterRoot, 16);
            spChip.tag = MissionTag.SinglePlayer.Tag;

            Image vp = MenuKit.Box(p, "Viewport", 0, ViewY, ListW, ListH - ViewY, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            listViewport = vp.rectTransform;
            listContent = MenuKit.TL(vp.transform, "Rows", 0, 0, ListW, 0);
            listScroll = vp.gameObject.AddComponent<ScrollRect>();
            listScroll.content = listContent;
            listScroll.viewport = listViewport;
            listScroll.horizontal = false;
            listScroll.movementType = ScrollRect.MovementType.Clamped;
            listScroll.scrollSensitivity = RowH;

            emptyTitle = MenuKit.Label(vp.transform, "EmptyTitle", 26, MenuKit.Body, 60, 64, ListW - 120, 34, TextAlignmentOptions.Center);
            emptyText = MenuKit.Para(vp.transform, "EmptyText", 18, MenuKit.Sub, 170, 108, ListW - 340, 120);
            emptyText.alignment = TextAlignmentOptions.Top;
            emptyText.lineSpacing = 0f;
        }

        private static void BuildDetail(Transform t)
        {
            Image panel = MenuKit.Box(t, "Detail", DetX, ListY, DetW, ListH, MenuKit.Panel);
            detail = panel.transform;

            Image img = MenuKit.Box(detail, "Image", 0, 0, DetW, ImgH, new Color(30 / 255f, 34 / 255f, 38 / 255f, 0.9f));
            img.gameObject.AddComponent<RectMask2D>();
            previewFallback = img;
            imgNote = MenuKit.Label(img.transform, "Map", 64, MenuKit.A(MenuKit.Text, 0.07f), 0, 40, DetW, 140, TextAlignmentOptions.Center);
            imgNote.enableWordWrapping = true;
            preview = Ui.Image(img.transform, "Preview", Color.white);
            preview.raycastTarget = false;
            RectTransform prt = preview.rectTransform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = Vector2.zero;
            previewFit = preview.gameObject.AddComponent<AspectRatioFitter>();
            previewFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            previewFit.aspectRatio = 16f / 9f;
            // bottom fade under the title
            for (int i = 0; i < 6; i++)
                MenuKit.Box(img.transform, "Fade", 0, ImgH - 120 + i * 20, DetW, 20, new Color(8 / 255f, 10 / 255f, 12 / 255f, 0.14f * (i + 1)));
            selName = MenuKit.Label(img.transform, "Name", 36, MenuKit.Text, 22, ImgH - 66, DetW - 44, 56, TextAlignmentOptions.BottomLeft);
            selName.enableWordWrapping = true;
            selName.overflowMode = TextOverflowModes.Ellipsis;
            selName.lineSpacing = -14f;

            for (int i = 0; i < 4; i++)
            {
                var f = new Fact();
                float fx = 22 + (i % 2) * 254, fy = 0;
                f.k = MenuKit.Label(detail, "FactK", 10, MenuKit.Dim, fx + 12, fy, 230, 16);
                f.v = MenuKit.Label(detail, "FactV", 20, MenuKit.Text, fx + 12, fy, 230, 26);
                f.v.overflowMode = TextOverflowModes.Ellipsis;
                f.v.enableWordWrapping = false;
                facts.Add(f);
            }

            Image dvp = MenuKit.Box(detail, "DescViewport", 22, 0, DetW - 38, 200, Color.clear);
            dvp.raycastTarget = true;
            dvp.gameObject.AddComponent<RectMask2D>();
            descContent = MenuKit.TL(dvp.transform, "Content", 0, 0, DetW - 50, 10);
            selDesc = MenuKit.Para(descContent, "Desc", 19, MenuKit.Body, 0, 0, DetW - 50, 10);
            selDesc.lineSpacing = 0f;
            selDesc.richText = true;
            var ds = dvp.gameObject.AddComponent<ScrollRect>();
            ds.content = descContent;
            ds.viewport = dvp.rectTransform;
            ds.horizontal = false;
            ds.movementType = ScrollRect.MovementType.Clamped;
            ds.scrollSensitivity = 30f;
        }

        private static readonly List<Image> factCells = new List<Image>();

        private static Chip MakeChip(Transform parent, float size)
        {
            var c = new Chip();
            c.bg = MenuKit.Box(parent, "Chip", 0, 0, 40, 20, Color.clear);
            c.label = MenuKit.Label(c.bg.transform, "T", size, MenuKit.Text, 0, 0, 40, 20, TextAlignmentOptions.Center);
            c.label.enableWordWrapping = false;
            return c;
        }

        private static void EnsureGroupButtons()
        {
            while (groupBtns.Count < groupData.Count)
            {
                var g = new GroupBtn();
                g.bg = MenuKit.Box(groupRoot, "Group", 0, 0, 300, 52, MenuKit.Card);
                g.bar = MenuKit.Box(g.bg.transform, "Bar", 0, 0, 4, 52, Color.clear);
                g.label = MenuKit.Label(g.bg.transform, "Label", 21, MenuKit.Body, 20, 0, 220, 52);
                g.count = MenuKit.Label(g.bg.transform, "Count", 11, MenuKit.Dim, 230, 0, 54, 52, TextAlignmentOptions.MidlineRight);
                int idx = groupBtns.Count;
                g.hit = MenuKit.Hit(g.bg, () => { if (groupIndex != idx) { groupIndex = idx; needScan = true; listScroll.verticalNormalizedPosition = 1f; } });
                groupBtns.Add(g);
            }
        }

        private static Row MakeRow()
        {
            var r = new Row();
            r.bg = MenuKit.Box(listContent, "Row", 0, 0, ListW, RowH, Color.clear);
            MenuKit.Box(r.bg.transform, "Line", 0, RowH - 1, ListW, 1, MenuKit.A(MenuKit.Text, 0.06f));
            r.bar = MenuKit.Box(r.bg.transform, "Bar", 0, 0, 4, RowH, Color.clear);
            r.name = MenuKit.Label(r.bg.transform, "Name", 21, MenuKit.Body, 22, 0, 500, RowH);
            r.name.overflowMode = TextOverflowModes.Ellipsis;
            r.name.enableWordWrapping = false;
            r.src = MenuKit.Box(r.bg.transform, "Src", 0, 14, 70, 18, MenuKit.A(MenuKit.Blue, 0.14f));
            r.srcLabel = MenuKit.Label(r.src.transform, "T", 10, MenuKit.Blue, 0, 0, 70, 18, TextAlignmentOptions.Center);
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

        // ---------- layout (when the list or filters change) ----------

        private static void Layout()
        {
            dirty = false;
            Refilter();
            GroupData gd = groupIndex >= 0 && groupIndex < groupData.Count ? groupData[groupIndex] : null;
            string gname = gd?.group.Name ?? "";

            // groups, with a gap before the built-in groups and before the player's own
            float y = 0;
            for (int i = 0; i < groupBtns.Count; i++)
            {
                GroupBtn b = groupBtns[i];
                bool use = i < groupData.Count;
                if (b.bg.gameObject.activeSelf != use) b.bg.gameObject.SetActive(use);
                if (!use) continue;
                MissionGroup g = groupData[i].group;
                MissionGroup prev = i > 0 ? groupData[i - 1].group : null;
                bool gap = prev != null && ((g is MissionGroup.ResourceGroup && !(prev is MissionGroup.ResourceGroup))
                                            || (g is MissionGroup.UserGroup && !(prev is MissionGroup.UserGroup)));
                if (gap) y += 14;
                MenuKit.Move(b.bg.rectTransform, 0, y, 300, 52);
                Ui.SetText(b.label, $"<cspace=0.04em>{g.Name}</cspace>");
                Ui.SetText(b.count, groupData[i].items.Count.ToString());
                y += 56;
            }

            Ui.SetText(listTitle, $"<cspace=0.08em>{gname.ToUpperInvariant()}</cspace>");
            int total = Pool.Count;
            Ui.SetText(listCount, shown.Count == total ? $"{total} MISSION{(total == 1 ? "" : "S")}" : $"{shown.Count} OF {total}");

            // filter chips, right-aligned: the required Single Player first
            var chips = new List<(Chip c, string label)> { (spChip, MissionTag.SinglePlayer.Tag) };
            for (int i = 0; i < filterTags.Count; i++)
            {
                if (filterChips.Count <= i) filterChips.Add(MakeChip(filterRoot, 16));
                Chip fc = filterChips[i];
                fc.tag = filterTags[i].Tag;
                if (fc.hit == null) { Chip cc = fc; fc.hit = MenuKit.Hit(fc.bg, () => ToggleTag(cc)); }
                int n = shown.Count(e => e.tags.Any(x => x.Tag == fc.tag));
                bool on = onTags.Contains(fc.tag);
                chips.Add((fc, n > 0 || on ? $"{fc.tag}  <size=11><alpha=#CC>{n}</size>" : fc.tag));
            }
            for (int i = filterTags.Count; i < filterChips.Count; i++) filterChips[i].bg.gameObject.SetActive(false);
            float right = ListW - 22, left = 22 + 190 + 10;
            float[] widths = chips.Select(c => c.c.label.GetPreferredValues(c.label).x + 18).ToArray();
            float sum = widths.Sum() + 6 * (widths.Length - 1);
            float scale = sum > right - left ? (right - left) / sum : 1f; // more maps than fit: squeeze
            float x = right;
            for (int i = chips.Count - 1; i >= 0; i--)
            {
                Chip c = chips[i].c;
                c.bg.gameObject.SetActive(true);
                float w = widths[i] * scale;
                x -= w;
                MenuKit.Move(c.bg.rectTransform, x, 0, w, 30);
                MenuKit.Move(c.label.rectTransform, 0, 0, w, 30);
                c.label.fontSize = 16 * Mathf.Max(scale, 0.75f);
                Ui.SetText(c.label, chips[i].label);
                x -= 6;
            }

            // rows
            while (rows.Count < shown.Count) MakeRow();
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                bool use = i < shown.Count;
                if (r.bg.gameObject.activeSelf != use) r.bg.gameObject.SetActive(use);
                if (!use) { r.entry = null; continue; }
                Entry en = shown[i];
                r.entry = en;
                MenuKit.Move(r.bg.rectTransform, 0, i * RowH, ListW, RowH);
                // tags from the right, then the source badge, then the name takes what's left
                float cx = ListW - 18;
                for (int k = 0; k < Math.Max(r.chips.Count, en.listTags.Count); k++)
                {
                    if (k >= r.chips.Count) r.chips.Add(MakeChip(r.bg.transform, 14));
                    Chip c = r.chips[k];
                    bool cuse = k < en.listTags.Count;
                    if (c.bg.gameObject.activeSelf != cuse) c.bg.gameObject.SetActive(cuse);
                }
                for (int k = en.listTags.Count - 1; k >= 0; k--)
                {
                    Chip c = r.chips[k];
                    MissionTag tg = en.listTags[k];
                    Ui.SetText(c.label, tg.Tag);
                    float w = c.label.GetPreferredValues(tg.Tag).x + 12;
                    cx -= w;
                    MenuKit.Move(c.bg.rectTransform, cx, 13, w, 20);
                    MenuKit.Move(c.label.rectTransform, 0, 0, w, 20);
                    c.bg.color = TagBg(tg.Color, 0.14f);
                    c.label.color = TagText(tg.Color, 0.85f);
                    cx -= 4;
                }
                bool src = en.source != null;
                if (r.src.gameObject.activeSelf != src) r.src.gameObject.SetActive(src);
                if (src)
                {
                    Ui.SetText(r.srcLabel, $"<cspace=0.1em>{en.source}</cspace>");
                    float w = r.srcLabel.GetPreferredValues(r.srcLabel.text).x + 12;
                    cx -= 6 + w;
                    MenuKit.Move(r.src.rectTransform, cx, 14, w, 18);
                    MenuKit.Move(r.srcLabel.rectTransform, 0, 0, w, 18);
                }
                MenuKit.Move(r.name.rectTransform, 22, 0, Mathf.Max(60, cx - 10 - 22), RowH);
                Ui.SetText(r.name, Esc(en.name));
            }
            listContent.sizeDelta = new Vector2(ListW, shown.Count * RowH);

            bool empty = shown.Count == 0;
            emptyTitle.gameObject.SetActive(empty);
            emptyText.gameObject.SetActive(empty);
            if (empty)
            {
                bool userEmpty = gd?.group is MissionGroup.UserGroup && total == 0;
                bool workshopEmpty = gd?.group is MissionGroup.WorkshopGroup && total == 0;
                Ui.SetText(emptyTitle, userEmpty ? "<cspace=0.08em>NO USER MISSIONS YET</cspace>"
                    : workshopEmpty ? "<cspace=0.08em>NO WORKSHOP MISSIONS</cspace>"
                    : total == 0 ? "<cspace=0.08em>NO MISSIONS HERE</cspace>" : "<cspace=0.08em>NO MATCHING MISSIONS</cspace>");
                emptyText.text = userEmpty
                    ? "Missions saved from the Mission Editor, or mission folders you copy into the user folder (Missions/<name>/<name>.json), appear here. Press RESCAN after adding one."
                    : workshopEmpty ? "Subscribe to missions on the Steam Workshop and they appear here. Press RESCAN once Steam has downloaded them."
                    : total == 0 ? "" : "Clear the search or turn a filter off.";
            }

            string dir = MissionGroup.UserGroup.UserMissionDirectory ?? "";
            int ll = dir.IndexOf("LocalLow", StringComparison.OrdinalIgnoreCase);
            Ui.SetText(folderPath, (ll >= 0 ? dir.Substring(ll) : dir).Replace('\\', '/'));
        }

        private static void ToggleTag(Chip c)
        {
            if (c.tag == null) return;
            bool on = onTags.Contains(c.tag);
            if (!on && !shown.Any(e => e.tags.Any(x => x.Tag == c.tag))) return; // nothing to show with it
            if (on) onTags.Remove(c.tag); else onTags.Add(c.tag);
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
            float vh = listViewport.rect.height, top = listContent.anchoredPosition.y;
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
            foreach (Chip c in selChips) c.bg.gameObject.SetActive(false);
            if (en == null)
            {
                Ui.SetText(selName, "No mission selected");
                Ui.SetText(imgNote, "");
                foreach (Fact f in facts) { f.k.gameObject.SetActive(false); f.v.gameObject.SetActive(false); }
                foreach (Image c in factCells) c.gameObject.SetActive(false);
                selDesc.text = "";
                return;
            }
            Ui.SetText(selName, Esc(en.name));
            string map = MapName(en);
            Ui.SetText(imgNote, Esc(map ?? ""));
            previewCancel = new CancellationTokenSource();
            LoadPreview(en.key, ticket, previewCancel.Token).Forget();

            // all tags, as the game's preview shows them, flowing onto new lines
            var tags = en.tags.OrderBy(x => x.SortOrder).ToList();
            float x = 22, y = ImgH + 14;
            for (int i = 0; i < tags.Count; i++)
            {
                if (selChips.Count <= i) selChips.Add(MakeChip(detail, 15));
                Chip c = selChips[i];
                c.bg.gameObject.SetActive(true);
                Ui.SetText(c.label, Esc(tags[i].Tag));
                float w = c.label.GetPreferredValues(c.label.text).x + 14;
                if (x + w > DetW - 22 && x > 22) { x = 22; y += 28; }
                MenuKit.Move(c.bg.rectTransform, x, y, w, 22);
                MenuKit.Move(c.label.rectTransform, 0, 0, w, 22);
                c.bg.color = TagBg(tags[i].Color, 0.24f);
                c.label.color = TagText(tags[i].Color, 0.95f);
                x += w + 6;
            }
            y += tags.Count > 0 ? 22 + 16 : 0;

            // facts: 2 x 2 grid
            float tod = en.quick.environment != null ? en.quick.environment.timeOfDay : 12f;
            string[,] kv =
            {
                { "MAP", map ?? "—" },
                { "START TIME", $"{Clock(tod)}  ·  {TimeName(tod)}" },
                { "MODE", Mode(en) },
                { "SOURCE", en.key.Group is MissionGroup.WorkshopGroup ? "Steam Workshop" : en.key.Group is MissionGroup.UserGroup ? "User folder" : "Built in · " + en.key.Group?.Name },
            };
            while (factCells.Count < 4)
            {
                Image cell = MenuKit.Box(detail, "Cell", 0, 0, 253, 58, new Color(10 / 255f, 13 / 255f, 16 / 255f, 0.96f));
                cell.transform.SetSiblingIndex(detail.Find("Image").GetSiblingIndex() + 1); // behind the fact text
                factCells.Add(cell);
            }
            for (int i = 0; i < 4; i++)
            {
                float fx = 22 + (i % 2) * 255, fy = y + (i / 2) * 59;
                factCells[i].gameObject.SetActive(true);
                MenuKit.Move(factCells[i].rectTransform, fx, fy, 253, 58);
                Fact f = facts[i];
                f.k.gameObject.SetActive(true); f.v.gameObject.SetActive(true);
                MenuKit.Move(f.k.rectTransform, fx + 12, fy + 8, 230, 16);
                MenuKit.Move(f.v.rectTransform, fx + 12, fy + 24, 230, 28);
                Ui.SetText(f.k, $"<cspace=0.12em>{kv[i, 0]}</cspace>");
                Ui.SetText(f.v, Esc(kv[i, 1]));
            }
            y += 2 * 59 + 16;

            RectTransform dvp = (RectTransform)descContent.parent;
            MenuKit.Move(dvp, 22, y, DetW - 38, Mathf.Max(60, ListH - 16 - y));
            ShowDescription();
        }

        private static void ShowDescription()
        {
            Entry en = selected;
            if (en == null) return;
            string err = selectedId != null && loadErrors.TryGetValue(selectedId, out string e) ? e : null;
            string desc = (en.quick.missionSettings?.description ?? "").Replace("\r", "").Replace('\v', '\n'); // the editor's line breaks
            string text = err != null ? Esc(err) : desc.Length > 0 ? desc : "This mission has no description.";
            selDesc.color = err != null ? MenuKit.Orange : desc.Length > 0 ? MenuKit.Body : MenuKit.Dim;
            selDesc.text = text;
            float w = DetW - 50;
            float h = MenuKit.Height(selDesc, text, w) + 8;
            MenuKit.Move(selDesc.rectTransform, 0, 0, w, h);
            descContent.sizeDelta = new Vector2(w, h);
            descContent.anchoredPosition = Vector2.zero;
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
            preview.transform.SetSiblingIndex(1); // over the map name, under the fade and title
        }

        private static string MapName(Entry en)
        {
            try
            {
                MapLoader ml = FindMapLoader();
                if (ml != null && ml.TryResolveKey(en.quick.MapKey, out MapDetails d) && d != null) return d.GetMissionTag().Tag;
            }
            catch { }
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

        private static string TimeName(float t) => t < 5f ? "Night" : t < 8f ? "Dawn" : t < 16.5f ? "Day" : t < 18.5f ? "Dusk" : "Night";

        // ---------- hand over to the game's Missions screen ----------

        private static MissionKey? handKey;
        private static bool handStart;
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
            handKey = selected.key;
            handStart = start;
            handSince = Time.unscaledTime;
            pickerSince = -1f;
            startedHostAt = -1f;
            handStep = 0;
            Plugin.Log.LogInfo($"Missions: {(start ? "starting" : "customizing")} {selected.key}");
            Close();
            MainMenuWorld.Go(start ? MainMenuWorld.Dest.MissionStart : MainMenuWorld.Dest.MissionCustomize);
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
                if (scene != MapLoader.MissionsMenu && scene != MapLoader.MainMenu) { handKey = null; return; }
                if (!net && now - startedHostAt > 4f) { Plugin.Log.LogWarning("Missions: the mission did not start"); handKey = null; }
                return;
            }

            if (scene != MapLoader.MissionsMenu) return;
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

        private static void Keys()
        {
            bool typing = search != null && search.isFocused;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (typing) { EventSystem.current?.SetSelectedGameObject(null); return; }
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
            if (Input.GetKeyDown(KeyCode.C)) HandOver(false);
        }

        // ---------- paint (every frame) ----------

        private static void Paint()
        {
            for (int i = 0; i < groupBtns.Count && i < groupData.Count; i++)
            {
                GroupBtn b = groupBtns[i];
                bool on = i == groupIndex;
                b.bg.color = on ? MenuKit.A(MenuKit.Amber, 0.16f) : b.hit.hover ? MenuKit.CardStrong : MenuKit.Card;
                b.bar.color = on ? MenuKit.Amber : Color.clear;
                b.label.color = on || b.hit.hover ? MenuKit.Text : MenuKit.Body;
            }

            Color sp = MissionTag.SinglePlayer.Color;
            spChip.bg.color = TagBg(sp, 0.3f);
            spChip.label.color = TagText(sp, 0.95f);
            for (int i = 0; i < filterChips.Count && i < filterTags.Count; i++)
            {
                Chip c = filterChips[i];
                bool on = onTags.Contains(c.tag);
                bool any = on || shown.Any(e => e.tags.Any(x => x.Tag == c.tag));
                Color tc = filterTags[i].Color;
                c.bg.color = on ? TagBg(tc, 0.3f) : MenuKit.A(MenuKit.Text, c.hit != null && c.hit.hover && any ? 0.1f : 0.04f);
                c.label.color = on ? TagText(tc, 0.95f) : any ? TagText(tc, 0.85f) : new Color32(0x5E, 0x68, 0x70, 255);
            }

            foreach (Row r in rows)
            {
                if (r.entry == null) continue;
                bool on = r.entry == selected;
                r.bg.color = on ? MenuKit.A(MenuKit.Amber, 0.14f) : r.hit.hover ? MenuKit.A(MenuKit.Text, 0.05f) : Color.clear;
                r.bar.color = on ? MenuKit.Amber : Color.clear;
                r.name.color = on || r.hit.hover ? MenuKit.Text : MenuKit.Body;
            }

            Ui.SetText(rescanLabel, Time.unscaledTime - rescanFlash < 1.2f ? "<cspace=0.06em>DONE</cspace>" : "<cspace=0.06em>RESCAN</cspace>");
            rescanBtn.color = MenuKit.A(MenuKit.Text, rescanHit.hover ? 0.14f : 0.08f);
            folderBtn.color = MenuKit.A(MenuKit.Text, folderHit.hover ? 0.14f : 0.08f);
            headBack.color = headBackHit.hover ? MenuKit.CardStrong : MenuKit.Card;
            backBtn.color = backHit.hover ? MenuKit.CardStrong : MenuKit.Card;

            bool can = selected != null && (!loadChecked || Startable);
            custBtn.color = can && custHit.hover ? MenuKit.CardStrong : MenuKit.Card;
            custLabel.color = can ? MenuKit.Text : new Color32(0x5E, 0x68, 0x70, 255);
            startBtn.color = can ? (startHit.hover ? (Color)new Color32(0xFF, 0xC4, 0x6B, 255) : MenuKit.Amber) : MenuKit.A(MenuKit.Amber, 0.2f);
            Color ink = can ? MenuKit.Ink : MenuKit.A(MenuKit.Ink, 0.6f);
            startLabel.color = ink;
            foreach (Graphic g in startChevron) g.color = ink;
        }

        // ---------- helpers ----------

        /// <summary>The game's tag colours (hue at saturation 0.35, value 0.8) as a tinted fill.</summary>
        private static Color TagBg(Color c, float a) { c.a = a; return c; }

        private static Color TagText(Color c, float v)
        {
            Color.RGBToHSV(c, out float h, out float s, out float _);
            Color o = Color.HSVToRGB(h, Mathf.Min(s, 0.35f), v);
            o.a = 1f;
            return o;
        }

        /// <summary>Names and errors come from files: show them as written, not as rich text.</summary>
        internal static string Esc(string s) => string.IsNullOrEmpty(s) ? s ?? "" : "<noparse>" + s.Replace("</noparse>", "") + "</noparse>";

        internal static float Hint(Transform parent, float x, float y, string key, string what)
        {
            var probe = MenuKit.Label(parent, "Key", 12, MenuKit.Text, 0, 0, 10, 18, TextAlignmentOptions.Center);
            float kw = probe.GetPreferredValues(key).x + 12;
            UnityEngine.Object.Destroy(probe.gameObject);
            Image k = MenuKit.Box(parent, "Key", x, y, kw, 18, MenuKit.A(MenuKit.Text, 0.1f));
            MenuKit.Label(k.transform, "T", 12, MenuKit.Text, 0, 0, kw, 18, TextAlignmentOptions.Center).text = key;
            var l = MenuKit.Label(parent, "What", 12, MenuKit.Dim, x + kw + 8, y, 200, 18);
            l.text = $"<cspace=0.1em>{what}</cspace>";
            return x + kw + 8 + l.GetPreferredValues(l.text).x;
        }

        internal static bool Has(string chars)
        {
            TMP_FontAsset f = Ui.Font;
            if (f == null) return false;
            foreach (char c in chars) if (!f.HasCharacter(c, true)) return false;
            return true;
        }

        /// <summary>A chevron of two bars centred at (cx, cy) in the parent's top-left space.</summary>
        internal static RectTransform Chevron(Transform parent, float cx, float cy, Color c, bool left, float scale = 1f)
        {
            RectTransform box = MenuKit.TL(parent, "Chevron", cx - 8 * scale, cy - 8 * scale, 16 * scale, 16 * scale);
            for (int i = 0; i < 2; i++)
            {
                Image bar = Ui.Image(box, "bar", c);
                bar.raycastTarget = false;
                RectTransform rt = bar.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(8.5f * scale, 2.6f * scale);
                bool top = i == 0;
                rt.anchoredPosition = new Vector2(0, (top ? 3f : -3f) * scale);
                rt.localRotation = Quaternion.Euler(0, 0, (left == top) ? 45f : -45f);
            }
            return box;
        }
    }
}
