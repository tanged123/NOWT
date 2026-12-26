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
using F = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// Single-player mission select over the menu world, in the neon Sortie look (design canvas "NOWT Screens",
    /// artboard Missions). Nothing is a fixed list: it reads what the game's own picker reads (MissionGroup.MissionSelectGroups:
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
            EnsureGroupButtons();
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

        // ---------- build (NOWT Screens canvas, artboard Missions; board px x 1.4 on this 1920x1080 canvas) ----------

        private class GroupBtn { public Image bg; public Neon neon; public TextMeshProUGUI label, count; public Hit hit; }
        private class Chip { public Image bg; public Neon neon; public TextMeshProUGUI label, count; public Hit hit; public string tag; }
        private class Row { public Image bg, line; public Neon neon; public TextMeshProUGUI name, tags, src; public Hit hit; public Entry entry; }
        private class Fact { public TextMeshProUGUI k, v; public Image line; }

        private static readonly List<GroupBtn> groupBtns = new List<GroupBtn>();
        private static readonly List<Chip> filterChips = new List<Chip>();
        private static readonly List<Row> rows = new List<Row>();
        private static readonly List<Fact> facts = new List<Fact>();
        private static Transform groupRoot, filterRoot, detail;
        private static RectTransform groupFrame, listContent, listViewport;
        private static ScrollRect listScroll;
        private static TextMeshProUGUI status, listTitle, listCount, emptyTitle, emptyText, selName, selTags, selDesc, imgNote, folderPath;
        private static RectTransform descContent;
        private static Image preview;
        private static AspectRatioFitter previewFit;
        private static TMP_InputField search;
        private static HangarScreen.SBtn folderB, rescanB, backB, custB, startB;
        private static float rescanFlash = -10f;

        private const float X0 = 80, Top = 112, Bot = 952, ListH = Bot - Top, GW = 300;
        private const float ListX = 414, VpX = 16, RowH = 56, Pad = 30;
        // a wider screen gives a quarter of its extra width to the details, the rest to the list
        private static float DetW => 560 + Mathf.Min(240f, MenuKit.Extra * 0.25f);
        private static float DetX => MenuKit.Right - DetW;
        private static float ImgH => Mathf.Round((DetW - 44) * 274f / 516f);
        private static float ListW => DetX - 34 - ListX;
        private static float VpW => ListW - 32;
        private static float RowW => VpW - 12;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.MissionsScreen", 121);
            Transform t = root.transform;
            backdrop = ServersScreen.Backdrop(t);
            backdrop.SetActive(false);
            MenuKit.Clicks(t); // the world stays clear behind the boxes
            MenuKit.Strips(t, 86, 966);

            // header: MENU / MISSIONS, the counts on the right, the lit rule
            crumb = SS.W(t, "Crumb", 13, S.Dim, X0, 22, 400, 50);
            crumb.text = "MENU /";
            title = SS.W(t, "Title", 13, S.Gold, X0 + S.Width(crumb) + 16, 22, 600, 50);
            title.text = "MISSIONS";
            status = SS.W(t, "Status", 12, S.Dim, MenuKit.Right - 800, 22, 800, 50, TextAlignmentOptions.MidlineRight, 0.18f);
            NeonRule.Add(t, X0, 84, MenuKit.Right - X0);

            // groups
            groupFrame = SS.NBox(t, "Groups", X0, Top, GW, 200, out _, SS.Cut).rectTransform;
            groupRoot = groupFrame;
            SS.W(groupFrame, "Lbl", 11, S.Dim, 32, 12, 240, 32, TextAlignmentOptions.MidlineLeft, 0.18f).text = "GROUPS";

            // user folder
            Transform fb = SS.NBox(t, "Folder", X0, Bot - 162, GW, 162, out _).transform;
            SS.W(fb, "Lbl", 11, S.Dim, 20, 12, 260, 28, TextAlignmentOptions.MidlineLeft, 0.18f).text = "USER FOLDER";
            folderPath = SS.P(fb, "Path", 16, S.Body, 20, 42, 260, 54);
            folderPath.lineSpacing = -20f;
            folderB = SmallBtn(fb, "Open", 20, "OPEN FOLDER", () => { try { MissionGroup.UserGroup.OpenFolder(); } catch (Exception e) { Plugin.Log.LogWarning($"Missions: open folder: {e.Message}"); } });
            rescanB = SmallBtn(fb, "Rescan", 20 + folderB.rt.sizeDelta.x + 8, "RESCAN", () => { needScan = true; rescanFlash = Time.unscaledTime; });

            BuildList(t);
            BuildDetail(t);

            // footer: ‹ MAIN MENU, the key hints between, CUSTOMIZE and START MISSION ›
            backB = HangarScreen.MakeBtn(t, "Back", X0, 980, 56, "‹ MAIN MENU", false, Close, size: 15f, shape: HangarScreen.Shape.Back);
            startB = HangarScreen.MakeBtn(t, "Start", 0, 980, 56, "START MISSION ›", true, () => HandOver(true), size: 15f, shape: HangarScreen.Shape.Next);
            float sw = startB.rt.sizeDelta.x;
            MenuKit.Move(startB.rt, MenuKit.Right - sw, 980, sw, 56);
            custB = HangarScreen.MakeBtn(t, "Customize", 0, 980, 56, "CUSTOMIZE", false, Customize, size: 15f);
            float cw = custB.rt.sizeDelta.x;
            MenuKit.Move(custB.rt, MenuKit.Right - sw - 16 - cw, 980, cw, 56);
            RectTransform hints = MenuKit.TL(t, "Hints", 0, 980, 10, 56);
            float hx = 0;
            string updown = S.Has(F.Wide, "↑↓") ? "↑ ↓" : "UP DOWN";
            foreach (var (key, what) in new[] { (updown, "SELECT"), ("ENTER", "START"), ("C", "CUSTOMIZE"), ("ESC", "BACK") })
                hx = KeyHint(hints, hx, key, what) + 30;
            hx -= 30;
            float left = X0 + backB.rt.sizeDelta.x, right = MenuKit.Right - sw - 16 - cw;
            MenuKit.Move(hints, (left + right - hx) / 2f, 980, hx, 56);

            Plugin.Log.LogInfo("Missions screen built.");
        }

        private static GameObject backdrop;
        private static TextMeshProUGUI crumb, title;
        private static bool labelledFor; // the page is built for single player

        /// <summary>The same page picks the mission for a single player game and for hosting one.</summary>
        private static void Relabel()
        {
            labelledFor = Hosting;
            backdrop.SetActive(Hosting);
            crumb.text = Hosting ? "MULTIPLAYER /" : "MENU /";
            title.text = Hosting ? "HOST A GAME" : "MISSIONS";
            title.rectTransform.anchoredPosition = new Vector2(X0 + S.Width(crumb) + 16, -22);
            HangarScreen.Relabel(backB, Hosting ? "‹ SERVERS" : "‹ MAIN MENU");
            float sw = HangarScreen.Relabel(startB, StartText), cw = custB.rt.sizeDelta.x;
            MenuKit.Move(startB.rt, MenuKit.Right - sw, 980, sw, 56);
            MenuKit.Move(custB.rt, MenuKit.Right - sw - 16 - cw, 980, cw, 56);
        }

        /// <summary>A small outline button that fits its text with tight padding (the user folder's).</summary>
        internal static HangarScreen.SBtn SmallBtn(Transform p, string name, float x, string text, Action click)
        {
            HangarScreen.SBtn b = HangarScreen.MakeBtn(p, name, x, 100, 40, text, false, click, size: 11f);
            b.padL = b.padR = 14f;
            HangarScreen.Relabel(b, text + " ");
            HangarScreen.Relabel(b, text);
            return b;
        }

        /// <summary>A key cap in a dim tube with its action after it; returns the right edge.</summary>
        internal static float KeyHint(Transform p, float x, string key, string what)
        {
            Image cap = SS.NBtn(p, "Cap", x, 13, 40, 30, out Neon n);
            n.SetTube(S.Edge, S.Edge, 0f);
            var k = SS.W(cap.transform, "Key", 11, S.White, 0, 0, 40, 30, TextAlignmentOptions.Center, 0.08f);
            k.text = key;
            float kw = Mathf.Max(40f, S.Width(k) + 22f);
            cap.rectTransform.sizeDelta = new Vector2(kw, 30);
            k.rectTransform.sizeDelta = new Vector2(kw, 30);
            var l = SS.W(p, "What", 12, S.Dim, x + kw + 10, 0, 300, 56, TextAlignmentOptions.MidlineLeft, 0.18f);
            l.text = what;
            return x + kw + 10 + S.Width(l);
        }

        private static void BuildList(Transform t)
        {
            Transform p = SS.NBox(t, "List", ListX, Top, ListW, ListH, out _, SS.Cut).transform;
            listTitle = SS.W(p, "Title", 17, S.White, Pad, 16, 500, 44);
            listCount = SS.W(p, "Count", 11, S.Dim, ListW - Pad - 300, 16, 300, 44, TextAlignmentOptions.MidlineRight, 0.18f);

            search = MenuKit.Field(p, Pad, 74, 280, 38, "Search");
            search.pointSize = 19;
            Ui.Fill((RectTransform)search.textViewport, 14, 4, 14, 4);
            SS.NeonField(search);
            search.onValueChanged.AddListener(s => { query = s ?? ""; dirty = true; });

            filterRoot = MenuKit.TL(p, "Filters", 0, 0, ListW, 10);

            Image vp = MenuKit.Box(p, "Viewport", VpX, 140, VpW, ListH - 140 - 48, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            listViewport = vp.rectTransform;
            listContent = MenuKit.TL(vp.transform, "Rows", 0, 0, VpW, 0);
            listScroll = vp.gameObject.AddComponent<ScrollRect>();
            listScroll.content = listContent;
            listScroll.viewport = listViewport;
            listScroll.horizontal = false;
            listScroll.movementType = ScrollRect.MovementType.Clamped;
            listScroll.scrollSensitivity = RowH;

            emptyTitle = SS.W(vp.transform, "EmptyTitle", 14, S.Body, 40, 60, VpW - 80, 40, TextAlignmentOptions.Center);
            emptyText = SS.P(vp.transform, "EmptyText", 18, S.Dim, 120, 108, VpW - 240, 140);
            emptyText.alignment = TextAlignmentOptions.Top;
        }

        private static void BuildDetail(Transform t)
        {
            detail = SS.NBox(t, "Detail", DetX, Top, DetW, ListH, out _, SS.Cut).transform;

            // the mission picture on a display: green tube, scanlines and the sweep over it
            Image img = SS.NBox(detail, "Picture", 22, 22, DetW - 44, ImgH, out _, fill: new Color32(0x10, 0x12, 0x14, 255));
            RectTransform pic = MenuKit.TL(img.transform, "Clip", 0, 0, DetW - 44, ImgH);
            pic.gameObject.AddComponent<RectMask2D>();
            imgNote = SS.W(pic, "Map", 30, MenuKit.A(S.White, 0.08f), 0, 0, DetW - 44, ImgH, TextAlignmentOptions.Center);
            imgNote.enableWordWrapping = true;
            preview = Ui.Image(pic, "Preview", Color.white);
            preview.raycastTarget = false;
            RectTransform prt = preview.rectTransform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = Vector2.zero;
            previewFit = preview.gameObject.AddComponent<AspectRatioFitter>();
            previewFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            previewFit.aspectRatio = 16f / 9f;

            selName = SS.W(detail, "Name", 18, S.Gold, 22, 0, DetW - 44, 30);
            selName.enableWordWrapping = true;
            selName.lineSpacing = 10f;
            selTags = SS.W(detail, "Tags", 11, S.Dim, 22, 0, DetW - 44, 20, TextAlignmentOptions.TopLeft, 0.12f);
            selTags.enableWordWrapping = true;
            selTags.lineSpacing = 20f;

            for (int i = 0; i < 4; i++)
            {
                var f = new Fact();
                f.k = SS.W(detail, "FactK", 11, S.Dim, 0, 0, 230, 20, TextAlignmentOptions.MidlineLeft, 0.18f);
                f.v = SS.L(detail, "FactV", 22, S.White, 0, 0, 230, 34);
                f.v.overflowMode = TextOverflowModes.Ellipsis;
                f.v.enableWordWrapping = false;
                f.line = MenuKit.Box(detail, "FactLine", 0, 0, 230, 1, SS.RowLine);
                facts.Add(f);
            }

            Image dvp = MenuKit.Box(detail, "DescViewport", 22, 0, DetW - 44, 200, Color.clear);
            dvp.raycastTarget = true;
            dvp.gameObject.AddComponent<RectMask2D>();
            descContent = MenuKit.TL(dvp.transform, "Content", 0, 0, DetW - 60, 10);
            selDesc = SS.P(descContent, "Desc", 19, S.Body, 0, 0, DetW - 60, 10);
            selDesc.richText = true;
            var ds = dvp.gameObject.AddComponent<ScrollRect>();
            ds.content = descContent;
            ds.viewport = dvp.rectTransform;
            ds.horizontal = false;
            ds.movementType = ScrollRect.MovementType.Clamped;
            ds.scrollSensitivity = 30f;
        }

        private static Chip MakeChip()
        {
            var c = new Chip();
            c.bg = SS.NBtn(filterRoot, "Chip", 0, 0, 40, 32, out c.neon);
            c.label = SS.L(c.bg.transform, "T", 17, S.Body, 12, 0, 40, 32);
            c.label.enableWordWrapping = false;
            c.count = SS.L(c.bg.transform, "N", 14, S.Dim, 0, 0, 30, 32);
            c.count.enableWordWrapping = false;
            Chip cc = c;
            c.hit = MenuKit.Hit(c.bg, () => ToggleTag(cc));
            return c;
        }

        private static void EnsureGroupButtons()
        {
            while (groupBtns.Count < groupData.Count)
            {
                var g = new GroupBtn();
                g.bg = MenuKit.Box(groupRoot, "Group", 16, 0, GW - 32, 44, Color.clear);
                g.neon = Neon.Add(g.bg.transform, true, behind: true); // gold tube round the picked group
                g.neon.enabled = false;
                g.label = SS.L(g.bg.transform, "Label", 21, S.Body, 16, 0, 190, 44);
                g.label.overflowMode = TextOverflowModes.Ellipsis;
                g.label.enableWordWrapping = false;
                g.count = SS.L(g.bg.transform, "Count", 16, S.Dim, GW - 32 - 16 - 60, 0, 60, 44, TextAlignmentOptions.MidlineRight);
                int idx = groupBtns.Count;
                g.hit = MenuKit.Hit(g.bg, () => { if (groupIndex != idx) { groupIndex = idx; needScan = true; listScroll.verticalNormalizedPosition = 1f; } });
                groupBtns.Add(g);
            }
        }

        private static Row MakeRow()
        {
            var r = new Row();
            r.bg = MenuKit.Box(listContent, "Row", 6, 0, RowW, RowH, Color.clear);
            r.neon = Neon.Add(r.bg.transform, true, behind: true); // gold tube round the picked mission
            r.neon.enabled = false;
            r.line = MenuKit.Box(r.bg.transform, "Line", 0, RowH - 1, RowW, 1, SS.RowLine);
            r.name = SS.L(r.bg.transform, "Name", 22, S.Body, 18, 0, 400, RowH);
            r.name.overflowMode = TextOverflowModes.Ellipsis;
            r.name.enableWordWrapping = false;
            r.tags = SS.W(r.bg.transform, "Tags", 11, S.Dim, 0, 0, 300, RowH, TextAlignmentOptions.MidlineRight, 0.12f);
            r.tags.enableWordWrapping = false;
            r.src = SS.W(r.bg.transform, "Src", 11, S.Body, 0, 0, 120, RowH, TextAlignmentOptions.MidlineLeft, 0.12f);
            r.src.enableWordWrapping = false;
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

        private static string TagLine(IEnumerable<MissionTag> tags) => Esc(string.Join("  ·  ", tags.Select(x => (x.Tag ?? "").ToUpperInvariant())));

        // ---------- layout (when the list or filters change) ----------

        private static void Layout()
        {
            dirty = false;
            Refilter();
            GroupData gd = groupIndex >= 0 && groupIndex < groupData.Count ? groupData[groupIndex] : null;
            string gname = gd?.group.Name ?? "";

            int all = groupData.FirstOrDefault(d => d.group is MissionGroup.AllGroup)?.items.Count ?? 0;
            int ws = groupData.FirstOrDefault(d => d.group is MissionGroup.WorkshopGroup)?.items.Count ?? 0;
            Ui.SetText(status, $"{all} MISSION{(all == 1 ? "" : "S")}" + (ws > 0 ? $"  ·  {ws} FROM THE WORKSHOP" : ""));

            // groups, with a gap before the built-in groups and before the player's own
            float y = 50;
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
                MenuKit.Move(b.bg.rectTransform, 16, y, GW - 32, 44);
                Ui.SetText(b.label, Esc(g.Name));
                Ui.SetText(b.count, groupData[i].items.Count.ToString());
                y += 50;
            }
            MenuKit.Move(groupFrame, X0, Top, GW, Mathf.Min(y + 8 + SS.Cut, ListH - 162 - 20));

            Ui.SetText(listTitle, Esc(gname.ToUpperInvariant()));
            int total = Pool.Count;
            Ui.SetText(listCount, shown.Count == total ? $"{total} MISSION{(total == 1 ? "" : "S")}" : $"{shown.Count} OF {total}");

            // filter chips after the search field, wrapping under it
            float cx = Pad + 280 + 10, cy = 77, cr = ListW - Pad;
            for (int i = 0; i < filterTags.Count; i++)
            {
                if (filterChips.Count <= i) filterChips.Add(MakeChip());
                Chip c = filterChips[i];
                c.tag = filterTags[i].Tag;
                if (!c.bg.gameObject.activeSelf) c.bg.gameObject.SetActive(true);
                int n = shown.Count(e => e.tags.Any(x => x.Tag == c.tag));
                Ui.SetText(c.label, Esc(c.tag));
                Ui.SetText(c.count, n > 0 || onTags.Contains(c.tag) ? n.ToString() : "");
                float lw = S.Width(c.label), nw = c.count.text.Length > 0 ? S.Width(c.count) + 7 : 0f;
                float w = 12 + lw + nw + 12;
                if (cx + w > cr && cx > Pad) { cx = Pad; cy += 42; }
                MenuKit.Move(c.bg.rectTransform, cx, cy, w, 32);
                MenuKit.Move(c.label.rectTransform, 12, 0, lw + 4, 32);
                MenuKit.Move(c.count.rectTransform, 12 + lw + 7, 0, nw + 4, 32);
                cx += w + 8;
            }
            for (int i = filterTags.Count; i < filterChips.Count; i++) filterChips[i].bg.gameObject.SetActive(false);
            float vy = Mathf.Max(cy, 77) + 32 + 18;
            MenuKit.Move(listViewport, VpX, vy, VpW, ListH - vy - 48);

            // rows: tags from the right, then the source, then the name takes what's left
            while (rows.Count < shown.Count) MakeRow();
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                bool use = i < shown.Count;
                if (r.bg.gameObject.activeSelf != use) r.bg.gameObject.SetActive(use);
                if (!use) { r.entry = null; continue; }
                Entry en = shown[i];
                r.entry = en;
                MenuKit.Move(r.bg.rectTransform, 6, i * RowH, RowW, RowH);
                Ui.SetText(r.tags, TagLine(en.listTags));
                float tw = S.Width(r.tags);
                float x = RowW - 18 - tw;
                MenuKit.Move(r.tags.rectTransform, x, 0, tw + 4, RowH);
                bool src = en.source != null;
                if (r.src.gameObject.activeSelf != src) r.src.gameObject.SetActive(src);
                if (src)
                {
                    Ui.SetText(r.src, en.source);
                    float w = S.Width(r.src);
                    x -= 16 + w;
                    MenuKit.Move(r.src.rectTransform, x, 0, w + 4, RowH);
                }
                MenuKit.Move(r.name.rectTransform, 18, 0, Mathf.Max(60, x - 16 - 18), RowH);
                Ui.SetText(r.name, Esc(en.name));
            }
            listContent.sizeDelta = new Vector2(VpW, shown.Count * RowH);

            bool empty = shown.Count == 0;
            emptyTitle.gameObject.SetActive(empty);
            emptyText.gameObject.SetActive(empty);
            if (empty)
            {
                bool userEmpty = gd?.group is MissionGroup.UserGroup && total == 0;
                bool workshopEmpty = gd?.group is MissionGroup.WorkshopGroup && total == 0;
                Ui.SetText(emptyTitle, userEmpty ? "NO USER MISSIONS YET" : workshopEmpty ? "NO WORKSHOP MISSIONS"
                    : total == 0 ? "NO MISSIONS HERE" : "NO MATCHING MISSIONS");
                emptyText.text = userEmpty
                    ? "Missions saved from the Mission Editor, or mission folders you copy into the user folder (Missions/<name>/<name>.json), appear here. Press RESCAN after adding one."
                    : workshopEmpty ? "Subscribe to missions on the Steam Workshop and they appear here. Press RESCAN once Steam has downloaded them."
                    : total == 0 ? "" : "Clear the search or turn a filter off.";
            }

            string dir = MissionGroup.UserGroup.UserMissionDirectory ?? "";
            int ll = dir.IndexOf("LocalLow", StringComparison.OrdinalIgnoreCase);
            Ui.SetText(folderPath, Esc((ll >= 0 ? dir.Substring(ll) : dir).Replace('\\', '/').Replace("/", "/​")));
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
            float w = DetW - 44;
            float y = 22 + ImgH + 20;
            if (en == null)
            {
                Ui.SetText(selName, "NO MISSION PICKED");
                MenuKit.Move(selName.rectTransform, 22, y, w, 30);
                Ui.SetText(selTags, "");
                Ui.SetText(imgNote, "");
                foreach (Fact f in facts) { f.k.gameObject.SetActive(false); f.v.gameObject.SetActive(false); f.line.gameObject.SetActive(false); }
                selDesc.text = "";
                return;
            }
            string name = Esc(en.name.ToUpperInvariant());
            Ui.SetText(selName, name);
            float nh = Mathf.Max(30f, MenuKit.Height(selName, name, w));
            MenuKit.Move(selName.rectTransform, 22, y, w, nh);
            y += nh + 6;
            string map = MapName(en);
            Ui.SetText(imgNote, Esc((map ?? "").ToUpperInvariant()));
            previewCancel = new CancellationTokenSource();
            LoadPreview(en.key, ticket, previewCancel.Token).Forget();

            // all tags, as the game's preview shows them, in one wrapping line
            string tags = TagLine(en.tags.OrderBy(x => x.SortOrder));
            Ui.SetText(selTags, tags);
            float th = tags.Length > 0 ? MenuKit.Height(selTags, tags, w) : 0f;
            MenuKit.Move(selTags.rectTransform, 22, y, w, th + 4);
            y += th + 14;

            // facts: 2 x 2, a label over the value and a faint line under each
            float tod = en.quick.environment != null ? en.quick.environment.timeOfDay : 12f;
            string[,] kv =
            {
                { "MAP", map ?? "—" },
                { "START TIME", $"{Clock(tod)}  ·  {TimeName(tod)}" },
                { "MODE", Mode(en) },
                { "SOURCE", en.key.Group is MissionGroup.WorkshopGroup ? "Steam Workshop" : en.key.Group is MissionGroup.UserGroup ? "User folder" : "Built in · " + en.key.Group?.Name },
            };
            float colW = (w - 28) / 2f;
            for (int i = 0; i < 4; i++)
            {
                float fx = 22 + (i % 2) * (colW + 28), fy = y + (i / 2) * 76;
                Fact f = facts[i];
                f.k.gameObject.SetActive(true); f.v.gameObject.SetActive(true); f.line.gameObject.SetActive(true);
                MenuKit.Move(f.k.rectTransform, fx, fy + 8, colW, 20);
                MenuKit.Move(f.v.rectTransform, fx, fy + 30, colW, 34);
                MenuKit.Move(f.line.rectTransform, fx, fy + 74, colW, 1);
                Ui.SetText(f.k, kv[i, 0]);
                Ui.SetText(f.v, Esc(kv[i, 1]));
            }
            y += 2 * 76 + 16;

            RectTransform dvp = (RectTransform)descContent.parent;
            MenuKit.Move(dvp, 22, y, w, Mathf.Max(60, ListH - 40 - y));
            ShowDescription();
        }

        private static void ShowDescription()
        {
            Entry en = selected;
            if (en == null) return;
            string err = selectedId != null && loadErrors.TryGetValue(selectedId, out string e) ? e : null;
            string desc = (en.quick.missionSettings?.description ?? "").Replace("\r", "").Replace('\v', '\n'); // the editor's line breaks
            string text = err != null ? Esc(err) : desc.Length > 0 ? desc : "This mission has no description.";
            selDesc.color = err != null ? S.Red : desc.Length > 0 ? S.Body : S.Dim;
            selDesc.text = text;
            float w = DetW - 60;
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
            for (int i = 0; i < groupBtns.Count && i < groupData.Count; i++)
            {
                GroupBtn b = groupBtns[i];
                bool on = i == groupIndex;
                if (b.neon.enabled != on) b.neon.enabled = on;
                b.bg.color = !on && b.hit.hover ? MenuKit.A(S.White, 0.05f) : Color.clear;
                b.label.color = on ? S.Gold : b.hit.hover ? S.White : S.Body;
            }

            for (int i = 0; i < filterChips.Count && i < filterTags.Count; i++)
            {
                Chip c = filterChips[i];
                bool on = onTags.Contains(c.tag);
                bool any = on || shown.Any(e => e.tags.Any(x => x.Tag == c.tag));
                bool hot = any && c.hit.hover;
                if (on) c.neon.SetGold(true);
                else c.neon.SetTube(S.Edge, S.Edge, 0f);
                c.neon.SetFill(hot ? MenuKit.A(on ? S.Gold : S.White, on ? 0.14f : 0.07f) : Color.clear);
                c.label.color = on ? S.Gold : !any ? S.Faint : hot ? S.White : S.Body;
            }

            foreach (Row r in rows)
            {
                if (r.entry == null) continue;
                bool on = r.entry == selected;
                if (r.neon.enabled != on) r.neon.enabled = on;
                r.bg.color = !on && r.hit.hover ? MenuKit.A(S.White, 0.04f) : Color.clear;
                r.line.color = on ? Color.clear : SS.RowLine;
                r.name.color = on ? S.Gold : r.hit.hover ? S.White : S.Body;
            }

            HangarScreen.Relabel(rescanB, Time.unscaledTime - rescanFlash < 1.2f ? "DONE" : "RESCAN");
            HangarScreen.Paint(folderB, true);
            HangarScreen.Paint(rescanB, true);
            HangarScreen.Paint(backB, true);
            bool can = selected != null && (!loadChecked || Startable);
            custB.gold = SelectedIsCustom; // gold: starts with the changes made there
            HangarScreen.Paint(custB, can);
            HangarScreen.Paint(startB, can);
        }

        // ---------- helpers ----------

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
