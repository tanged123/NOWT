using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking.Lobbies;
using NuclearOption.SavedMission;
using NuclearOption.Workshop;
using Steamworks;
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
    /// The server browser, over the game's own Multiplayer scene. The game's LobbyList stays in charge of finding
    /// servers, and joining goes through its SteamLobby; this page reads that list, filters and sorts it itself, and
    /// hides the canvases the scene came with. "Host a game" picks the mission on the Missions screen and then opens
    /// <see cref="HostDialog"/>. If anything here fails, the game's own browser is shown again.
    /// </summary>
    internal static class ServersScreen
    {
        private static GameObject root;
        private static bool failed;
        private static LobbyList list;          // the game's, in the scene this page is over
        private static readonly List<Canvas> hidden = new List<Canvas>();

        private static readonly AccessTools.FieldRef<LobbyList, Dictionary<LobbyInstance, LobbyListItem>> AllLobbies =
            AccessTools.FieldRefAccess<LobbyList, Dictionary<LobbyInstance, LobbyListItem>>("allLobbies");
        private static readonly AccessTools.FieldRef<LobbyList, bool> Searching = AccessTools.FieldRefAccess<LobbyList, bool>("refreshPending");
        private static readonly AccessTools.FieldRef<LobbyList, Button> RefreshButton = AccessTools.FieldRefAccess<LobbyList, Button>("refreshButton");
        private static readonly AccessTools.FieldRef<LobbyList, Button> MenuButton = AccessTools.FieldRefAccess<LobbyList, Button>("mainMenuButton");
        private static readonly FieldInfo Loading = AccessTools.Field(typeof(LoadingScreen), "i");
        private static readonly MethodInfo GetSprite = AccessTools.Method(typeof(LobbyDetailsModal), "GetSprite");

        /// <summary>The game's browser is up and this page stands in for it (also while a mission to host is being picked).</summary>
        internal static bool Active => !failed && list != null;

        private static bool IsOpen => root != null && root.activeSelf;

        /// <summary>The game is loading a mission: its loading screen is what should be seen.</summary>
        internal static bool GameLoading => Loading?.GetValue(null) is LoadingScreen s && s != null && s.gameObject.activeInHierarchy;

        public static void LateUpdate()
        {
            if (failed) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Server browser error, using the game's own from now on: {e}");
                Leave();
            }
        }

        private static void Tick()
        {
            string scene = GameScenes.MultiplayerMenu;
            if (scene == null || SceneManager.GetActiveScene().path != scene)
            {
                if (!(list is null)) Leave();
                return;
            }
            if (list == null)
            {
                list = UnityEngine.Object.FindObjectOfType<LobbyList>();
                if (list == null) return;
                Enter();
            }
            NowtCore.EscOwnedFrame = Time.frameCount; // also for the pages opened from here
            bool show = !MissionsScreen.IsOpen && !GameLoading;
            if (!show)
            {
                if (IsOpen) root.SetActive(false);
                shownFrame = Time.frameCount; // a key pressed on the page above isn't for this one
                return;
            }
            if (!root.activeSelf) root.SetActive(true);
            if (Time.unscaledTime >= nextRead) ReadServers();
            if (dirty) Refilter();
            if (Time.frameCount != shownFrame && !GameNotices.Showing) Keys();
            if (list == null) return; // left
            CheckServer();
            Paint();
        }

        private static void Enter()
        {
            // only what the scene came with: the game puts its password prompt in this scene later
            hidden.Clear();
            foreach (GameObject g in list.gameObject.scene.GetRootGameObjects())
                foreach (Canvas c in g.GetComponentsInChildren<Canvas>(true))
                    if (c.isRootCanvas && c.enabled) { c.enabled = false; hidden.Add(c); }
            if (root == null) Build();
            servers.Clear();
            Pick(null);
            nextRead = 0f;
            joining = false;
            dirty = true;
            shownFrame = Time.frameCount;
        }

        private static void Leave()
        {
            foreach (Canvas c in hidden) if (c != null) c.enabled = true;
            hidden.Clear();
            list = null;
            stop?.Cancel();
            stop = null;
            servers.Clear();
            shown.Clear();
            picked = null;
            if (root != null) root.SetActive(false);
            HostDialog.Close();
            MissionsScreen.StopHosting();
        }

        private static int shownFrame;

        // ---------- the game's list ----------

        private sealed class Server
        {
            public LobbyInstance lobby;
            public ServerEntry entry = new ServerEntry();
        }

        private static readonly Dictionary<LobbyInstance, Server> servers = new Dictionary<LobbyInstance, Server>();
        private static readonly List<Server> shown = new List<Server>();
        private static readonly ServerFilter filter = new ServerFilter(); // kept until the game is closed, like the sorting
        private static ServerSort sort = ServerSort.Players;
        private static bool ascending;
        private static Server picked;
        private static float nextRead;
        private static bool dirty;
        private static int playing;

        /// <summary>Once a second: what the game knows of each server by now.</summary>
        private static void ReadServers()
        {
            nextRead = Time.unscaledTime + 1f;
            Dictionary<LobbyInstance, LobbyListItem> all = AllLobbies(list);
            foreach (LobbyInstance gone in servers.Keys.Where(k => !all.ContainsKey(k)).ToList()) servers.Remove(gone);
            foreach (KeyValuePair<LobbyInstance, LobbyListItem> p in all)
            {
                if (!servers.TryGetValue(p.Key, out Server s)) servers[p.Key] = s = new Server { lobby = p.Key };
                Read(s, p.Value);
            }
            if (picked != null && !servers.ContainsKey(picked.lobby)) Pick(null);
            playing = servers.Values.Sum(s => s.entry.Players);
            dirty = true;
        }

        private static void Read(Server s, LobbyListItem item)
        {
            ServerEntry e = s.entry;
            e.Name = item.LobbyName ?? "";
            e.Mission = item.MissionName ?? "";
            e.Map = item.MapName ?? "";
            if (!s.lobby.GetPlayerCounts(out e.Players, out e.Max)) e.Players = e.Max = 0;
            e.Ping = s.lobby.CalculatePing();
            e.Started = s.lobby.StartTime;
            e.Locked = item.IsPasswordProtected;
            e.Modded = s.lobby.ModdedServer;
            e.Dedicated = item.IsServer;
            e.Mode = (ServerMode)(int)s.lobby.MissionPvpType;
        }

        private static void Refilter()
        {
            dirty = false;
            shown.Clear();
            shown.AddRange(servers.Values.Where(s => ServerListMath.Shows(filter, s.entry)));
            ServerListMath.Sort(shown, s => s.entry, sort, ascending);
            content.sizeDelta = new Vector2(VpW, shown.Count * RowH);
            float most = Mathf.Max(0f, shown.Count * RowH - viewport.rect.height);
            if (content.anchoredPosition.y > most) content.anchoredPosition = new Vector2(0, most);
        }

        private static void Refresh()
        {
            Button b = RefreshButton(list);
            if (b != null && b.interactable) b.onClick.Invoke(); // the game waits a few seconds between searches
        }

        // ---------- build ----------

        private class Row { public Image bg, line; public Neon neon; public TextMeshProUGUI name, tags, mission, map, players, time, ping; public Hit hit; public Server server; }
        private class Head { public ServerSort by; public TextMeshProUGUI label; public Hit hit; public string text; }
        private class Chip { public Image bg; public Neon neon; public TextMeshProUGUI label; public Hit hit; public Func<bool> on; }
        private class Fact { public TextMeshProUGUI value; }

        private const float X0 = 80, Top = 112, Bot = 952, BoxH = Bot - Top, Pad = 30, VpX = 16, RowH = 48, ColGap = 20;
        private const float MapW = 170, PlayersW = 90, TimeW = 80, PingW = 80;
        private static float DetW => 480 + Mathf.Min(240f, MenuKit.Extra * 0.25f);
        private static float DetX => MenuKit.Right - DetW;
        private static float ListW => DetX - 24 - X0;
        private static float VpW => ListW - 2 * VpX;
        private static float RowW => VpW - 12;
        private static float ImgH => Mathf.Round((DetW - 44) * 9f / 16f);

        // columns inside a row, from the right; name and mission share what is left
        private static float PingX => RowW - 18 - PingW;
        private static float TimeX => PingX - ColGap - TimeW;
        private static float PlayersX => TimeX - ColGap - PlayersW;
        private static float MapX => PlayersX - ColGap - MapW;
        private static float MissionW => Mathf.Round((MapX - 18 - 2 * ColGap) * 0.38f);
        private static float MissionX => MapX - ColGap - MissionW;
        private static float NameW => MissionX - ColGap - 18;

        private static readonly List<Row> rows = new List<Row>();
        private static readonly List<Head> heads = new List<Head>();
        private static readonly List<Chip> chips = new List<Chip>();
        private static readonly Dictionary<string, Fact> facts = new Dictionary<string, Fact>();
        private static RectTransform content, viewport, descContent, descView;
        private static TextMeshProUGUI status, count, emptyTitle, emptyText, selName, selTags, selMission, selDesc, lockNote, imgNote;
        private static TMP_InputField search, password;
        private static Image preview;
        private static AspectRatioFitter previewFit;
        private static GameObject lockBox;
        private static HangarScreen.SBtn backB, hostB, joinB, refreshB, clearB, workshopB;
        private static string up, down;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.Servers", 121);
            Transform t = root.transform;
            Backdrop(t);
            MenuKit.Clicks(t);
            MenuKit.Strips(t, 86, 966);
            bool arrows = S.Has(F.Wide, "↑↓");
            up = arrows ? " ↑" : " +";
            down = arrows ? " ↓" : " -";

            var crumb = SS.W(t, "Crumb", 13, S.Dim, X0, 22, 400, 50);
            crumb.text = "MENU /";
            SS.W(t, "Title", 13, S.Gold, X0 + S.Width(crumb) + 16, 22, 600, 50).text = "MULTIPLAYER";
            status = SS.W(t, "Status", 12, S.Dim, MenuKit.Right - 800, 22, 800, 50, TextAlignmentOptions.MidlineRight, 0.18f);
            NeonRule.Add(t, X0, 84, MenuKit.Right - X0);

            BuildList(t);
            BuildDetail(t);

            backB = HangarScreen.MakeBtn(t, "Back", X0, 980, 56, "‹ MAIN MENU", false, ToMenu, size: 15f, shape: HangarScreen.Shape.Back);
            joinB = HangarScreen.MakeBtn(t, "Join", 0, 980, 56, "JOIN ›", true, Join, size: 15f, shape: HangarScreen.Shape.Next);
            float jw = joinB.rt.sizeDelta.x;
            MenuKit.Move(joinB.rt, MenuKit.Right - jw, 980, jw, 56);
            hostB = HangarScreen.MakeBtn(t, "Host", 0, 980, 56, "HOST A GAME", false, Host, size: 15f);
            float hw = hostB.rt.sizeDelta.x;
            MenuKit.Move(hostB.rt, MenuKit.Right - jw - 16 - hw, 980, hw, 56);
            RectTransform hints = MenuKit.TL(t, "Hints", 0, 980, 10, 56);
            float hx = 0;
            foreach (var (key, what) in new[] { (arrows ? "↑ ↓" : "UP DOWN", "SELECT"), ("ENTER", "JOIN"), ("R", "REFRESH"), ("H", "HOST"), ("ESC", "BACK") })
                hx = MissionsScreen.KeyHint(hints, hx, key, what) + 26;
            hx -= 26;
            float left = X0 + backB.rt.sizeDelta.x, right = MenuKit.Right - jw - 16 - hw;
            MenuKit.Move(hints, (left + right - hx) / 2f, 980, hx, 56);
            Plugin.Log.LogInfo("Server browser built.");
        }

        /// <summary>This scene has no world to show, only the game's menu, which is hidden: a plain dark ground.</summary>
        internal static GameObject Backdrop(Transform t)
        {
            Image dark = Ui.Image(t, "Backdrop", S.Inset);
            Ui.Fill(dark.rectTransform, -4000, -4000, -4000, -4000);
            dark.raycastTarget = true;
            return dark.gameObject;
        }

        private static void BuildList(Transform t)
        {
            Transform p = SS.NBox(t, "List", X0, Top, ListW, BoxH, out _, SS.Cut).transform;
            SS.W(p, "Title", 17, S.White, Pad, 16, 300, 44).text = "SERVERS";
            refreshB = HangarScreen.MakeBtn(p, "Refresh", 0, 18, 40, "REFRESH", false, Refresh, size: 11f);
            float rw = refreshB.rt.sizeDelta.x;
            MenuKit.Move(refreshB.rt, ListW - Pad - rw, 18, rw, 40);
            count = SS.W(p, "Count", 11, S.Dim, ListW - Pad - rw - 20 - 400, 16, 400, 44, TextAlignmentOptions.MidlineRight, 0.18f);

            search = MenuKit.Field(p, Pad, 74, 220, 36, "Search");
            search.pointSize = 19;
            Ui.Fill((RectTransform)search.textViewport, 40, 4, 14, 4);
            LineMark.Lens(search.transform, 21f, 18f, 18f, S.Dim);
            SS.NeonField(search);
            search.onValueChanged.AddListener(s => { filter.Search = s ?? ""; dirty = true; });

            float x = Pad + 220 + 16, y = 76;
            void Add(string text, Func<bool> on, Action click)
            {
                var c = new Chip { on = on };
                c.bg = SS.NBtn(p, "Chip", 0, 0, 40, 32, out c.neon);
                c.label = SS.L(c.bg.transform, "T", 17, S.Body, 12, 0, 40, 32);
                c.label.enableWordWrapping = false;
                c.label.text = text;
                float w = S.Width(c.label) + 24;
                if (x + w > ListW - Pad) { x = Pad; y += 42; }
                MenuKit.Move(c.bg.rectTransform, x, y, w, 32);
                MenuKit.Move(c.label.rectTransform, 12, 0, w - 20, 32);
                c.hit = MenuKit.Hit(c.bg, () => { click(); dirty = true; });
                chips.Add(c);
                x += w + 8;
            }
            void Mode(string text, ServerMode m) => Add(text, () => filter.Mode == m, () => filter.Mode = filter.Mode == m ? ServerMode.Any : m);
            void By(string text, ServerHost h) => Add(text, () => filter.Host == h, () => filter.Host = filter.Host == h ? ServerHost.Any : h);
            void Ping(string text, int ms) => Add(text, () => filter.MaxPing == ms, () => filter.MaxPing = filter.MaxPing == ms ? 0 : ms);
            Add("Hide full", () => filter.HideFull, () => filter.HideFull = !filter.HideFull);
            Add("Hide empty", () => filter.HideEmpty, () => filter.HideEmpty = !filter.HideEmpty);
            Add("No password", () => filter.HideLocked, () => filter.HideLocked = !filter.HideLocked);
            x += 12;
            Mode("PvP", ServerMode.Pvp);
            Mode("PvE", ServerMode.Pve);
            x += 12;
            By("Dedicated", ServerHost.Dedicated);
            By("Player hosted", ServerHost.Player);
            x += 12;
            Ping("Under 90 ms", 90); // the game's own two distances
            Ping("Under 160 ms", 160);

            float hy = y + 44, rowX = VpX + 6;
            void Column(ServerSort by, string text, float cx, float w, bool right)
            {
                var h = new Head { by = by, text = text };
                Image hit = MenuKit.Box(p, "Head", rowX + cx, hy, w, 34, Color.clear);
                h.label = SS.W(hit.transform, "T", 10, S.Dim, 0, 0, w, 34, right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft, 0.1f);
                h.hit = MenuKit.Hit(hit, () =>
                {
                    ascending = sort == by ? !ascending : ServerListMath.StartsAscending(by);
                    sort = by;
                    dirty = true;
                });
                heads.Add(h);
            }
            Column(ServerSort.Name, "NAME", 18, NameW, false);
            Column(ServerSort.Mission, "MISSION", MissionX, MissionW, false);
            Column(ServerSort.Map, "MAP", MapX, MapW, false);
            Column(ServerSort.Players, "PLAYERS", PlayersX - 20, PlayersW + 20, true);
            Column(ServerSort.Time, "TIME", TimeX, TimeW, true);
            Column(ServerSort.Ping, "PING", PingX, PingW, true);
            MenuKit.Box(p, "HeadLine", rowX, hy + 35, RowW, 1, SS.RowLine);

            float vy = hy + 38;
            Image vp = MenuKit.Box(p, "Viewport", VpX, vy, VpW, BoxH - vy - 24, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            viewport = vp.rectTransform;
            content = MenuKit.TL(vp.transform, "Rows", 0, 0, VpW, 0);
            var scroll = vp.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = RowH;

            emptyTitle = SS.W(vp.transform, "EmptyTitle", 14, S.Body, 40, 80, VpW - 80, 40, TextAlignmentOptions.Center);
            emptyText = SS.P(vp.transform, "EmptyText", 18, S.Dim, 120, 128, VpW - 240, 60);
            emptyText.alignment = TextAlignmentOptions.Top;
            clearB = HangarScreen.MakeBtn(vp.transform, "Clear", 0, 200, 40, "CLEAR FILTERS", false, ClearFilters, size: 11f);
            float cw = clearB.rt.sizeDelta.x;
            MenuKit.Move(clearB.rt, (VpW - cw) / 2f, 200, cw, 40);
        }

        private static Row MakeRow()
        {
            var r = new Row();
            r.bg = MenuKit.Box(content, "Row", 6, 0, RowW, RowH, Color.clear);
            r.neon = Neon.Add(r.bg.transform, true, behind: true);
            r.neon.enabled = false;
            r.line = MenuKit.Box(r.bg.transform, "Line", 0, RowH - 1, RowW, 1, SS.RowLine);
            TextMeshProUGUI Cell(string name, float size, float x, float w, bool right = false)
            {
                var c = SS.L(r.bg.transform, name, size, S.Body, x, 0, w, RowH, right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
                c.enableWordWrapping = false;
                c.overflowMode = TextOverflowModes.Ellipsis;
                return c;
            }
            r.name = Cell("Name", 21, 18, NameW);
            r.tags = SS.W(r.bg.transform, "Tags", 9, S.Dim, 18, 0, NameW, RowH, TextAlignmentOptions.MidlineRight, 0.08f);
            r.mission = Cell("Mission", 19, MissionX, MissionW);
            r.map = Cell("Map", 19, MapX, MapW);
            r.players = Cell("Players", 19, PlayersX, PlayersW, true);
            r.time = Cell("Time", 19, TimeX, TimeW, true);
            r.ping = Cell("Ping", 19, PingX, PingW, true);
            r.hit = MenuKit.Hit(r.bg, () => ClickRow(r));
            rows.Add(r);
            return r;
        }

        private static void BuildDetail(Transform t)
        {
            Transform d = SS.NBox(t, "Detail", DetX, Top, DetW, BoxH, out _, SS.Cut).transform;
            float w = DetW - 44;
            Image img = SS.NBox(d, "Picture", 22, 22, w, ImgH, out _, fill: S.Inset);
            RectTransform pic = MenuKit.TL(img.transform, "Clip", 0, 0, w, ImgH);
            pic.gameObject.AddComponent<RectMask2D>();
            imgNote = SS.W(pic, "Map", 26, MenuKit.A(S.White, 0.08f), 0, 0, w, ImgH, TextAlignmentOptions.Center);
            imgNote.enableWordWrapping = true;
            preview = Ui.Image(pic, "Preview", Color.white);
            preview.raycastTarget = false;
            RectTransform prt = preview.rectTransform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = Vector2.zero;
            previewFit = preview.gameObject.AddComponent<AspectRatioFitter>();
            previewFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;

            float y = 22 + ImgH + 14;
            selName = SS.L(d, "Name", 25, S.Gold, 22, y, w, 34);
            selName.enableWordWrapping = false;
            selName.overflowMode = TextOverflowModes.Ellipsis;
            selTags = SS.W(d, "Tags", 10, S.Dim, 22, y + 34, w, 24, TextAlignmentOptions.MidlineLeft, 0.12f);
            y += 66;
            string[] names = { "MAP", "PLAYERS", "PING", "RUNNING FOR" };
            float colW = (w - 28) / 2f;
            for (int i = 0; i < names.Length; i++)
            {
                float fx = 22 + (i % 2) * (colW + 28), fy = y + (i / 2) * 62;
                SS.W(d, "FactK", 10, S.Dim, fx, fy + 4, colW, 20, TextAlignmentOptions.MidlineLeft, 0.18f).text = names[i];
                var v = SS.L(d, "FactV", 21, S.White, fx, fy + 24, colW, 32);
                v.enableWordWrapping = false;
                v.overflowMode = TextOverflowModes.Ellipsis;
                MenuKit.Box(d, "FactLine", fx, fy + 60, colW, 1, SS.RowLine);
                facts[names[i]] = new Fact { value = v };
            }
            y += 2 * 62 + 12;
            workshopB = HangarScreen.MakeBtn(d, "Workshop", 0, y, 36, "WORKSHOP PAGE", false, OpenWorkshop, size: 10f);
            float ww = workshopB.rt.sizeDelta.x;
            MenuKit.Move(workshopB.rt, DetW - 22 - ww, y, ww, 36);
            selMission = SS.W(d, "Mission", 13, S.White, 22, y, w - ww - 12, 36);
            selMission.overflowMode = TextOverflowModes.Ellipsis;
            y += 44;

            Image dvp = MenuKit.Box(d, "DescViewport", 22, y, w, BoxH - y - 30, Color.clear);
            dvp.raycastTarget = true;
            dvp.gameObject.AddComponent<RectMask2D>();
            descView = dvp.rectTransform;
            descContent = MenuKit.TL(dvp.transform, "Content", 0, 0, w - 16, 10);
            selDesc = SS.P(descContent, "Desc", 18, S.Body, 0, 0, w - 16, 10);
            var ds = dvp.gameObject.AddComponent<ScrollRect>();
            ds.content = descContent;
            ds.viewport = descView;
            ds.horizontal = false;
            ds.movementType = ScrollRect.MovementType.Clamped;
            ds.scrollSensitivity = 30f;

            RectTransform lb = MenuKit.TL(d, "Lock", 22, BoxH - LockH - 22, w, LockH);
            lockBox = lb.gameObject;
            lockNote = SS.W(lb, "Note", 10, S.Dim, 0, 0, w, 26, TextAlignmentOptions.MidlineLeft, 0.12f);
            lockNote.text = "THIS SERVER NEEDS A PASSWORD";
            password = MenuKit.Field(lb, 0, 30, w - SS.Cut, 38, "Password");
            password.pointSize = 19;
            Ui.Fill((RectTransform)password.textViewport, 14, 4, 14, 4);
            SS.NeonField(password);
            password.contentType = TMP_InputField.ContentType.Password;
            password.onSubmit.AddListener(_ => Join());
        }

        private const float LockH = 72;

        // ---------- the picked server ----------

        private static CancellationTokenSource stop;
        private static int ticket;
        private static float nextPing;
        private static string pictureOf, description, describedAs;
        private static float nextCheck;

        private static void Pick(Server s)
        {
            if (s == picked && s != null) return;
            picked = s;
            stop?.Cancel();
            stop = null;
            ticket++;
            pictureOf = describedAs = null;
            nextCheck = 0f;
            preview.gameObject.SetActive(false);
            password.text = "";
            nextPing = 0f;
            description = null;
            if (s == null) return;
            stop = new CancellationTokenSource();
        }

        /// <summary>What has arrived about the picked server since the last frame; its ping every ten seconds.</summary>
        private static void CheckServer()
        {
            if (picked == null) return;
            LobbyInstance lobby = picked.lobby;
            if (Time.unscaledTime >= nextPing)
            {
                nextPing = Time.unscaledTime + 10f;
                if (lobby is ServerLobbyInstance server) SteamLobby.instance.QueryServerPing(server, stop.Token);
            }
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.5f;
            // a dedicated server tells its description, mission and version only when asked, and again after a refresh
            if (lobby is ServerLobbyInstance silent && !silent.RulesLoaded && !silent.RulesLoading && !silent.RulesFailed)
                SteamLobby.instance.QueryServerRules(silent, stop.Token);
            description = (lobby.MissionDescriptionSanitized ?? "").Replace("\r", "").Replace('\v', '\n');
            if (description.Length == 0) description = lobby is ServerLobbyInstance asked && asked.RulesLoading ? "Asking the server…" : "No description.";
            string picture = lobby.MissionWorkshopId + "|" + lobby.MissionNameRaw;
            if (picture != pictureOf)
            {
                pictureOf = picture;
                LoadPicture(lobby, ++ticket, stop.Token).Forget();
            }
        }

        private static async UniTaskVoid LoadPicture(LobbyInstance lobby, int forTicket, CancellationToken token)
        {
            Sprite s = null;
            try
            {
                if (GetSprite?.Invoke(null, new object[] { lobby.MissionWorkshopId, lobby.MissionNameRaw, token }) is UniTask<Sprite> task) s = await task;
            }
            catch (Exception) { /* no picture: the map's name stays */ }
            if (forTicket != ticket || token.IsCancellationRequested || preview == null) return;
            preview.gameObject.SetActive(s != null);
            if (s == null) return;
            preview.sprite = s;
            previewFit.aspectRatio = s.rect.height > 0 ? s.rect.width / s.rect.height : 16f / 9f;
        }

        private static void OpenWorkshop()
        {
            if (picked != null && picked.lobby.MissionWorkshopId != PublishedFileId_t.Invalid) SteamWorkshopItem.OpenSteamPage(picked.lobby.MissionWorkshopId);
        }

        // ---------- actions ----------

        private static bool joining;

        private static bool CanJoin => picked != null && !joining && picked.entry.Max > 0 && !picked.entry.Full;

        private static void Join()
        {
            if (!CanJoin) return;
            if (picked.entry.Locked && string.IsNullOrEmpty(password.text)) { password.ActivateInputField(); return; }
            JoinServer(picked, string.IsNullOrEmpty(password.text) ? null : password.text, stop.Token).Forget();
        }

        /// <summary>As the game's own Join button: a dedicated server's rules first (they hold its version), then SteamLobby.</summary>
        private static async UniTaskVoid JoinServer(Server s, string pass, CancellationToken token)
        {
            joining = true;
            try
            {
                if (s.lobby is ServerLobbyInstance server && !server.RulesLoaded)
                {
                    SteamLobby.instance.QueryServerRules(server, token);
                    if (!await server.WaitForRulesAsync(token) && s.entry.Locked)
                    {
                        JoinLobbyOverlay.Open(JoinProgress.Fail("Server did not respond to query"));
                        return;
                    }
                }
                if (picked == s) SteamLobby.instance.TryJoinLobby(s.lobby, pass, promptIfPasswordNeeded: true);
            }
            catch (OperationCanceledException) { /* another server was picked */ }
            catch (Exception e) { Plugin.Log.LogError($"Server browser: joining failed: {e}"); }
            finally { joining = false; }
        }

        private static void Host() => MissionsScreen.OpenToHost(mission => HostDialog.Open(list, mission));

        private static void ToMenu()
        {
            Button b = MenuButton(list);
            if (b != null && b.interactable) b.onClick.Invoke();
        }

        private static void ClearFilters()
        {
            filter.HideFull = filter.HideEmpty = filter.HideLocked = false;
            filter.Mode = ServerMode.Any;
            filter.Host = ServerHost.Any;
            filter.MaxPing = 0;
            search.text = ""; // its listener clears the search
            dirty = true;
        }

        // ---------- input ----------

        private static float lastClick;
        private static Server lastClicked;

        private static void ClickRow(Row r)
        {
            if (r.server == null) return;
            bool twice = lastClicked == r.server && Time.unscaledTime - lastClick < 0.35f;
            lastClick = Time.unscaledTime;
            lastClicked = r.server;
            Pick(r.server);
            if (twice) Join();
        }

        private static bool typed;

        private static void Keys()
        {
            // Esc and Enter have already taken a field's focus by now, so last frame's counts too
            bool now = search.isFocused || password.isFocused, typing = now || typed;
            typed = now;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (typing) EventSystem.current?.SetSelectedGameObject(null);
                else ToMenu();
                return;
            }
            int step = Input.GetKeyDown(KeyCode.DownArrow) ? 1 : Input.GetKeyDown(KeyCode.UpArrow) ? -1 : 0;
            if (step != 0 && shown.Count > 0)
            {
                if (typing) EventSystem.current?.SetSelectedGameObject(null);
                int i = shown.IndexOf(picked);
                i = i < 0 ? 0 : Mathf.Clamp(i + step, 0, shown.Count - 1);
                Pick(shown[i]);
                float view = viewport.rect.height, top = content.anchoredPosition.y;
                if (i * RowH < top) top = i * RowH;
                else if ((i + 1) * RowH > top + view) top = (i + 1) * RowH - view;
                content.anchoredPosition = new Vector2(0, top);
                return;
            }
            if (typing) return; // Enter in the password field joins by itself
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Join();
            else if (Input.GetKeyDown(KeyCode.R)) Refresh();
            else if (Input.GetKeyDown(KeyCode.H)) Host();
        }

        // ---------- paint (every frame) ----------

        private static void Paint()
        {
            bool searching = Searching(list);
            Ui.SetText(status, searching ? "LOOKING FOR SERVERS" : $"{servers.Count} SERVER{(servers.Count == 1 ? "" : "S")}  ·  {playing} PLAYING");
            Ui.SetText(count, filter.Active ? $"{shown.Count} OF {servers.Count}" : "");

            foreach (Chip c in chips)
            {
                bool on = c.on();
                if (on) c.neon.SetGold(true);
                else c.neon.SetTube(S.Edge, S.Edge, 0f);
                c.neon.SetFill(c.hit.hover ? MenuKit.A(on ? S.Gold : S.White, on ? 0.14f : 0.07f) : Color.clear);
                c.label.color = on ? S.Gold : c.hit.hover ? S.White : S.Body;
            }
            foreach (Head h in heads)
            {
                bool on = h.by == sort;
                Ui.SetText(h.label, on ? h.text + (ascending ? up : down) : h.text);
                h.label.color = on ? S.Gold : h.hit.hover ? S.White : S.Dim;
            }

            PaintRows();

            bool empty = shown.Count == 0;
            emptyTitle.gameObject.SetActive(empty);
            emptyText.gameObject.SetActive(empty);
            bool filtered = empty && servers.Count > 0;
            clearB.bg.gameObject.SetActive(filtered);
            if (empty)
            {
                Ui.SetText(emptyTitle, filtered ? "NO MATCHING SERVERS" : searching ? "LOOKING FOR SERVERS" : "NO SERVERS FOUND");
                Ui.SetText(emptyText, filtered ? $"{servers.Count} server{(servers.Count == 1 ? " is" : "s are")} hidden by the search or the filters." : searching ? "" : "Press REFRESH to look again, or host a game yourself.");
            }

            PaintDetail();
            Button refresh = RefreshButton(list);
            HangarScreen.Paint(refreshB, refresh != null && refresh.interactable);
            HangarScreen.Paint(clearB, true);
            HangarScreen.Paint(backB, MenuButton(list) != null && MenuButton(list).interactable);
            HangarScreen.Paint(hostB, true);
            HangarScreen.Paint(joinB, CanJoin);
        }

        /// <summary>Only the rows that can be seen exist: a busy evening has hundreds of servers.</summary>
        private static void PaintRows()
        {
            (int first, int end) = ServerListMath.RowsInView(content.anchoredPosition.y, viewport.rect.height, RowH, shown.Count);
            while (rows.Count < end - first) MakeRow();
            DateTime now = DateTime.UtcNow;
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                bool use = first + i < end;
                if (r.bg.gameObject.activeSelf != use) r.bg.gameObject.SetActive(use);
                r.server = use ? shown[first + i] : null;
                if (!use) continue;
                ServerEntry e = r.server.entry;
                r.bg.rectTransform.anchoredPosition = new Vector2(6, -(first + i) * RowH);
                string tags = Tags(e, false);
                if (r.tags.text != tags)
                {
                    r.tags.text = tags;
                    r.name.rectTransform.sizeDelta = new Vector2(NameW - (tags.Length > 0 ? S.Width(r.tags) + 14 : 0f), RowH);
                }
                Ui.SetText(r.name, e.Name);
                Ui.SetText(r.mission, e.Mission);
                Ui.SetText(r.map, e.Map);
                Ui.SetText(r.players, ServerListMath.PlayersText(e));
                Ui.SetText(r.time, ServerListMath.RunningFor(e.Started, now));
                Ui.SetText(r.ping, ServerListMath.PingText(e.Ping));
                bool on = r.server == picked;
                if (r.neon.enabled != on) r.neon.enabled = on;
                r.bg.color = !on && r.hit.hover ? MenuKit.A(S.White, 0.04f) : Color.clear;
                r.line.color = on ? Color.clear : SS.RowLine;
                r.name.color = on ? S.Gold : r.hit.hover ? S.White : S.Body;
                r.players.color = e.Full ? S.Red : e.Players > 0 ? S.White : S.Dim;
                r.ping.color = PingColor(e.Ping);
            }
        }

        private static Color PingColor(int? ping) => ping < 60 ? S.White : ping >= 120 ? S.Red : S.Body; // the game's own steps

        private static string Tags(ServerEntry e, bool all)
        {
            var t = new List<string>();
            if (all) t.Add(e.Dedicated ? "DEDICATED SERVER" : "PLAYER HOSTED");
            if (all && e.Mode != ServerMode.Any) t.Add(e.Mode == ServerMode.Pvp ? "PVP" : "PVE");
            if (e.Modded) t.Add("MODDED");
            if (e.Locked) t.Add("PASSWORD");
            return string.Join("  ·  ", t);
        }

        private static void PaintDetail()
        {
            ServerEntry e = picked?.entry;
            Ui.SetText(selName, e == null ? "No server picked" : e.Name);
            selName.color = e == null ? S.Dim : S.Gold;
            Ui.SetText(selTags, e == null ? "" : Tags(e, true));
            Ui.SetText(imgNote, e == null ? "" : e.Map.ToUpperInvariant());
            Ui.SetText(facts["MAP"].value, e == null || e.Map.Length == 0 ? "—" : e.Map);
            Ui.SetText(facts["PLAYERS"].value, e == null ? "—" : ServerListMath.PlayersText(e) + (e.Full ? "  full" : ""));
            facts["PLAYERS"].value.color = e != null && e.Full ? S.Red : S.White;
            Ui.SetText(facts["PING"].value, e?.Ping == null ? "—" : ServerListMath.PingText(e.Ping));
            string running = e == null ? "" : ServerListMath.RunningFor(e.Started, DateTime.UtcNow);
            Ui.SetText(facts["RUNNING FOR"].value, running.Length == 0 ? "—" : running);
            Ui.SetText(selMission, e == null ? "" : e.Mission.ToUpperInvariant());

            bool workshop = picked != null && picked.lobby.MissionWorkshopId != PublishedFileId_t.Invalid;
            if (workshopB.bg.gameObject.activeSelf != workshop) workshopB.bg.gameObject.SetActive(workshop);
            HangarScreen.Paint(workshopB, true);

            bool locked = e != null && e.Locked;
            if (lockBox.activeSelf != locked) lockBox.SetActive(locked);
            float y = -descView.anchoredPosition.y;
            descView.sizeDelta = new Vector2(descView.sizeDelta.x, BoxH - y - 30 - (locked ? LockH : 0f));

            string desc = picked == null ? "Pick a server to see its mission." : description ?? "";
            if (desc == describedAs) return;
            describedAs = desc;
            selDesc.text = desc;
            float w = selDesc.rectTransform.sizeDelta.x, h = MenuKit.Height(selDesc, desc, w) + 8;
            selDesc.rectTransform.sizeDelta = new Vector2(w, h);
            descContent.sizeDelta = new Vector2(w, h);
            descContent.anchoredPosition = Vector2.zero;
        }
    }
}
