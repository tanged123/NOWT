using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Cysharp.Threading.Tasks;
using NuclearOption.ModScripts;
using NuclearOption.Workshop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using F = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// Steam Workshop browser over the menu world, in the neon Sortie look (design canvas "NOWT Screens", artboard Workshop).
    /// Every Steam call is the game's own SteamWorkshop: the same query (tag, Trending 30 days / Top / New, search,
    /// 50 per page), subscribe + download, unsubscribe, Update All, Steam page, local files. Upload (and Update on the
    /// player's own items) opens the game's own Workshop window over the world with its upload panel.
    /// </summary>
    internal static class WorkshopScreen
    {
        private static GameObject root;
        private static bool open, failed;
        private static int openedFrame = -1;

        public static bool IsOpen => open && !failed;

        public static void Open()
        {
            if (failed) { MainMenuWorld.Go(MainMenuWorld.Dest.Workshop); return; }
            open = true;
            openedFrame = Time.frameCount;
            needQuery = true;
            page = 1;
            updateAllKnown = false;
        }

        public static void Close()
        {
            open = false;
            if (root != null) root.SetActive(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        public static void LateUpdate()
        {
            if (failed) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                open = false;
                Plugin.Log.LogError($"Workshop screen error, using the game's Workshop from now on: {e}");
                if (root != null) root.SetActive(false);
            }
        }

        private static void Tick()
        {
            bool show = open && MainMenuWorld.WorldShown;
            if (!show)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                if (!open && gamePopup != null) CloseGamePopup();
                return;
            }
            if (root == null) Build();
            if (!root.activeSelf) root.SetActive(true);
            TickGamePopup();
            if (gamePopup == null && Time.frameCount != openedFrame) Keys();
            TickQuery();
            Paint();
        }

        // ---------- Steam: the game's SteamWorkshop ----------

        private static SteamWorkshop steam;
        private static readonly List<SteamWorkshopItem> items = new List<SteamWorkshopItem>();
        private static int kind; // 0 missions, 1 liveries (ModTypes order, as the game's tabs)
        private static OrderBy order = OrderBy.Trend30Days;
        private static string query = "";
        private static int page = 1;
        private static bool needQuery, querying, morePages;
        private static string status; // shown instead of the grid (no Steam, failed, nothing found)
        private static float searchAt = -1f;
        private static readonly List<float> recentQueries = new List<float>();
        private static SteamWorkshopItem selected;
        private static bool updateAllKnown, updateAllNeeded, updatingAll;
        private static int subscribedCount = -1;

        private static string Tag => kind == 0 ? ModTypes.Missions.Name : ModTypes.AircraftLivery.Name;

        private static bool SteamReady()
        {
            try { return SteamManager.ClientInitialized; } catch { return false; }
        }

        private static SteamWorkshop Steam()
        {
            if (steam != null) return steam;
            var go = new GameObject("NOWT.SteamWorkshop");
            UnityEngine.Object.DontDestroyOnLoad(go);
            steam = go.AddComponent<SteamWorkshop>(); // its Awake sets up owner-name updates, as in the game's Workshop
            return steam;
        }

        private static void CountSubscribed(bool refresh)
        {
            try { subscribedCount = SteamReady() ? SteamWorkshop.GetSubscribedItems(refresh, null).Count : -1; }
            catch { subscribedCount = -1; }
        }

        private static void TickQuery()
        {
            if (searchAt > 0f && Time.unscaledTime >= searchAt) { searchAt = -1f; page = 1; needQuery = true; }
            if (!needQuery || querying) return;
            if (!SteamReady())
            {
                needQuery = false;
                items.Clear();
                status = "STEAM ISN'T RUNNING · THE WORKSHOP NEEDS STEAM";
                Relayout();
                return;
            }
            // the game's limit: 5 queries in 30 seconds
            float now = Time.unscaledTime;
            recentQueries.RemoveAll(t => now - t > 30f);
            if (recentQueries.Count >= 5) { status = "TOO MANY SEARCHES · ONE MOMENT"; return; }
            recentQueries.Add(now);
            needQuery = false;
            if (!updateAllKnown)
            {
                updateAllKnown = true;
                try { updateAllNeeded = SteamWorkshop.AnyNeedUpdates(); } catch { updateAllNeeded = false; }
            }
            RunQuery(Tag, order, page, query.Trim()).Forget();
        }

        private static int queryTicket;

        private static async UniTaskVoid RunQuery(string tag, OrderBy ord, int pg, string text)
        {
            int ticket = ++queryTicket;
            querying = true;
            status = null;
            var results = new List<SteamWorkshopItem>();
            bool more = false;
            string err = null;
            try { more = await Steam().RefreshItems(ord, tag, results, (uint)pg, text); }
            catch (Exception e) { err = e.Message; }
            querying = false;
            if (ticket != queryTicket || root == null) return;
            items.Clear();
            items.AddRange(results);
            morePages = more;
            if (err != null) { status = "COULDN'T REACH THE WORKSHOP · PRESS REFRESH"; Plugin.Log.LogWarning($"Workshop: query failed: {err}"); }
            else if (items.Count == 0) status = text.Length > 0 ? "NOTHING FOUND FOR THAT SEARCH" : "NOTHING HERE YET";
            CountSubscribed(false); // the query refreshed the game's subscribed list
            if (selected == null || !items.Contains(selected)) Select(items.FirstOrDefault());
            Relayout();
            gridContent.anchoredPosition = Vector2.zero;
        }

        // ---------- build (NOWT Screens canvas, artboard Workshop; board px x 1.4 on this 1920x1080 canvas) ----------

        private class NavBtn { public Image bg; public Neon neon; public TextMeshProUGUI label, note; public Hit hit; }
        private class Card { public Image bg, img, badge; public Neon neon; public TextMeshProUGUI caps, title, owner; public Hit hit; public SteamWorkshopItem item; public int ticket; }

        private static readonly List<NavBtn> kindBtns = new List<NavBtn>(), orderBtns = new List<NavBtn>();
        private static readonly List<Card> cards = new List<Card>();
        private static HangarScreen.SBtn refreshB, updateAllB, openPageB, prevB, nextB, steamPageB, localB, updateB, backB, uploadB, subB, unsubB;
        private static TMP_InputField search;
        private static TextMeshProUGUI status1, gridTitle, gridNote, statusText, selTitle, selBy, selOwner, selTags, selDesc, progressLbl, progressPct, notice, imgNote;
        private static RectTransform gridContent, gridViewport, descContent, progressRow, progressFill, detail, hints, noticeRt;
        private static Image selImg, descLine;
        private static AspectRatioFitter selFit;
        private static float noticeUntil, hintW;

        private const float X0 = 80, Top = 112, Bot = 952, ListH = Bot - Top, GW = 300;
        private const float GridX = 414, Pad = 30, VpX = 16, CardGap = 14, PicH = 104, CardH = 2 + PicH + 10 + 46 + 4 + 22 + 10;
        private const float BtnY = ListH - 42 - 40;
        // a wider screen gives a quarter of its extra width to the details, the rest to more cards in a row
        private static float DetW => 560 + Mathf.Min(240f, MenuKit.Extra * 0.25f);
        private static float DetX => MenuKit.Right - DetW;
        private static float ImgH => Mathf.Round((DetW - 44) * 274f / 516f);
        private static float GridW => DetX - 34 - GridX;
        private static float VpW => GridW - 32;
        private static int Cols => WideLayout.Columns(VpW - 18, 185f, CardGap, 4);
        private static float CardW => (VpW - 18 - (Cols - 1) * CardGap) / Cols;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.WorkshopScreen", 121);
            Transform t = root.transform;
            MenuKit.Clicks(t); // the world stays clear behind the boxes
            MenuKit.Strips(t, 86, 966);

            // header: MENU / WORKSHOP, the Steam line on the right, the lit rule
            var crumb = SS.W(t, "Crumb", 13, S.Dim, X0, 22, 400, 50);
            crumb.text = "MENU /";
            SS.W(t, "Title", 13, S.Gold, X0 + S.Width(crumb) + 16, 22, 600, 50).text = "WORKSHOP";
            status1 = SS.W(t, "Status", 12, S.Dim, MenuKit.Right - 800, 22, 800, 50, TextAlignmentOptions.MidlineRight, 0.18f);
            NeonRule.Add(t, X0, 84, MenuKit.Right - X0);

            BuildNav(t);

            // your items
            Transform mine = SS.NBox(t, "Mine", X0, Bot - 162, GW, 162, out _).transform;
            SS.W(mine, "Lbl", 11, S.Dim, 20, 12, 260, 28, TextAlignmentOptions.MidlineLeft, 0.18f).text = "YOUR ITEMS";
            string web = S.Has(F.Wide, "↗") ? " ↗" : "";
            updateAllB = HangarScreen.MakeBtn(mine, "UpdateAll", 20, 50, 40, "UPDATE ALL", false, UpdateAll, w: GW - 40, size: 11f);
            openPageB = HangarScreen.MakeBtn(mine, "OpenWorkshop", 20, 102, 40, "OPEN WORKSHOP" + web, false,
                () => { if (SteamReady()) SteamWorkshop.OpenWorkshopPage(); }, w: GW - 40, size: 11f);

            BuildGrid(t);
            BuildDetail(t);

            // footer: ‹ MAIN MENU, the notice and ESC BACK in the middle, UPLOAD and SUBSCRIBE › on the right
            backB = HangarScreen.MakeBtn(t, "Back", X0, 980, 56, "‹ MAIN MENU", false, Close, size: 15f, shape: HangarScreen.Shape.Back);
            subB = HangarScreen.MakeBtn(t, "Subscribe", 0, 980, 56, "SUBSCRIBE ›", true, ToggleSubscribe, size: 15f, shape: HangarScreen.Shape.Next);
            unsubB = HangarScreen.MakeBtn(t, "Unsubscribe", 0, 980, 56, "UNSUBSCRIBE", false, ToggleSubscribe, size: 15f);
            uploadB = HangarScreen.MakeBtn(t, "Upload", 0, 980, 56, "UPLOAD", false, () => OpenGamePopup(null), size: 15f);
            hints = MenuKit.TL(t, "Hints", 0, 980, 10, 56);
            hintW = MissionsScreen.KeyHint(hints, 0, "ESC", "BACK");
            notice = SS.W(t, "Notice", 12, S.Gold, 0, 980, 10, 56, TextAlignmentOptions.MidlineRight, 0.12f);
            noticeRt = notice.rectTransform;
            PlaceHints();

            Plugin.Log.LogInfo("Workshop screen built.");
        }

        /// <summary>The notice and ESC BACK as one group, centred on the screen.</summary>
        private static void PlaceHints()
        {
            bool say = notice.gameObject.activeSelf && !string.IsNullOrEmpty(notice.text); // null until first set
            float nw = say ? S.Width(notice) : 0f;
            float total = nw + (say ? 26f : 0f) + hintW;
            float x = 960f - total / 2f;
            MenuKit.Move(noticeRt, x, 980, nw + 4, 56);
            MenuKit.Move(hints, x + total - hintW, 980, hintW, 56);
        }

        private static void BuildNav(Transform t)
        {
            float y = 50, h = 50 + 2 * 50 + 14 + 36 + 3 * 50 + 8 + SS.Cut;
            Transform box = SS.NBox(t, "Show", X0, Top, GW, h, out _, SS.Cut).transform;
            SS.W(box, "Lbl", 11, S.Dim, 32, 12, 240, 32, TextAlignmentOptions.MidlineLeft, 0.18f).text = "SHOW";
            string[] kinds = { "Missions", "Aircraft liveries" };
            for (int i = 0; i < kinds.Length; i++, y += 50)
            {
                int idx = i;
                kindBtns.Add(MakeNav(box, y, kinds[i], "", () => { if (kind != idx) { kind = idx; page = 1; selected = null; needQuery = true; } }));
            }
            y += 14;
            SS.W(box, "Lbl", 11, S.Dim, 32, y, 240, 32, TextAlignmentOptions.MidlineLeft, 0.18f).text = "ORDER";
            y += 36;
            string[,] orders = { { "Trending", "30 DAYS" }, { "Top", "ALL TIME" }, { "New", "" } };
            for (int i = 0; i < 3; i++, y += 50)
            {
                int idx = i;
                orderBtns.Add(MakeNav(box, y, orders[i, 0], orders[i, 1], () => { if ((int)order != idx) { order = (OrderBy)idx; page = 1; needQuery = true; } }));
            }
        }

        private static NavBtn MakeNav(Transform box, float y, string text, string note, Action click)
        {
            var b = new NavBtn();
            b.bg = MenuKit.Box(box, "Nav", 16, y, GW - 32, 44, Color.clear);
            b.neon = Neon.Add(b.bg.transform, true, behind: true); // gold tube round the picked one
            b.neon.enabled = false;
            b.label = SS.L(b.bg.transform, "Label", 21, S.Body, 16, 0, 190, 44);
            b.label.text = text;
            b.note = SS.W(b.bg.transform, "Note", 10, S.Dim, GW - 32 - 16 - 120, 0, 120, 44, TextAlignmentOptions.MidlineRight, 0.12f);
            b.note.text = note;
            b.hit = MenuKit.Hit(b.bg, click);
            return b;
        }

        private static void BuildGrid(Transform t)
        {
            Transform p = SS.NBox(t, "Grid", GridX, Top, GridW, ListH, out _, SS.Cut).transform;
            gridTitle = SS.W(p, "Title", 17, S.White, Pad, 16, 400, 44);
            gridNote = SS.W(p, "Note", 11, S.Dim, GridW - Pad - 400, 16, 400, 44, TextAlignmentOptions.MidlineRight, 0.18f);

            refreshB = HangarScreen.MakeBtn(p, "Refresh", 0, 74, 38, "REFRESH", false, () => { needQuery = true; }, size: 11f);
            refreshB.padL = refreshB.padR = 14f;
            HangarScreen.Relabel(refreshB, "REFRESH ");
            float rw = HangarScreen.Relabel(refreshB, "REFRESH");
            MenuKit.Move(refreshB.rt, GridW - Pad - rw, 74, rw, 38);

            search = MenuKit.Field(p, Pad, 74, GridW - 2 * Pad - rw - 12, 38, "Search the Workshop");
            search.pointSize = 19;
            Ui.Fill((RectTransform)search.textViewport, 14, 4, 14, 4);
            SS.NeonField(search);
            search.onValueChanged.AddListener(s => { query = s ?? ""; searchAt = Time.unscaledTime + 1f; }); // the game's 1 s search delay
            search.onSubmit.AddListener(s => { query = s ?? ""; searchAt = -1f; page = 1; needQuery = true; });

            Image vp = MenuKit.Box(p, "Viewport", VpX, 130, VpW, ListH - 130 - 48, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            gridViewport = vp.rectTransform;
            gridContent = MenuKit.TL(vp.transform, "Cards", 0, 0, VpW, 0);
            var sr = vp.gameObject.AddComponent<ScrollRect>();
            sr.content = gridContent;
            sr.viewport = gridViewport;
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 60f;
            statusText = SS.W(vp.transform, "Status", 13, S.Dim, 20, 80, VpW - 40, 40, TextAlignmentOptions.Center, 0.12f);
            prevB = HangarScreen.MakeBtn(gridContent, "Prev", 6, 0, 40, "‹ PREVIOUS PAGE", false, () => { if (page > 1 && !querying) { page--; needQuery = true; } }, size: 11f);
            nextB = HangarScreen.MakeBtn(gridContent, "Next", 0, 0, 40, "NEXT PAGE ›", false, () => { if (morePages && !querying) { page++; needQuery = true; } }, size: 11f);
        }

        private static readonly Color CardFill = new Color32(0x10, 0x12, 0x14, 255);
        private static readonly Color PicFill = new Color32(0x1E, 0x22, 0x26, 255);

        private static Card MakeCard()
        {
            var c = new Card();
            c.bg = MenuKit.Box(gridContent, "Card", 0, 0, CardW, CardH, Color.clear);
            c.neon = Neon.Add(c.bg.transform, false, behind: true);
            c.neon.SetFill(CardFill);
            Image pic = MenuKit.Box(c.bg.transform, "Pic", 2, 2, CardW - 4, PicH, PicFill);
            pic.gameObject.AddComponent<RectMask2D>();
            c.caps = SS.W(pic.transform, "Caps", 9, MenuKit.A(S.White, 0.25f), 8, PicH - 24, CardW - 20, 20, TextAlignmentOptions.MidlineLeft, 0.1f);
            c.caps.overflowMode = TextOverflowModes.Ellipsis;
            c.img = Ui.Image(pic.transform, "Img", Color.white);
            c.img.raycastTarget = false;
            RectTransform rt = c.img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            var fit = c.img.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = 16f / 9f;
            c.badge = MenuKit.Box(pic.transform, "Sub", 7, 7, 80, 18, S.Gold);
            var bl = SS.W(c.badge.transform, "T", 8, S.Black, 0, 0, 80, 18, TextAlignmentOptions.Center, 0.12f);
            bl.text = "SUBSCRIBED";
            float bw = S.Width(bl) + 12;
            c.badge.rectTransform.sizeDelta = bl.rectTransform.sizeDelta = new Vector2(bw, 18);
            c.title = SS.P(c.bg.transform, "Title", 19, S.Body, 12, 2 + PicH + 10, CardW - 24, 46);
            c.title.lineSpacing = -20f;
            c.title.overflowMode = TextOverflowModes.Ellipsis;
            c.title.maxVisibleLines = 2;
            c.owner = SS.L(c.bg.transform, "Owner", 16, S.Dim, 12, 2 + PicH + 10 + 46 + 4, CardW - 24, 22);
            c.owner.overflowMode = TextOverflowModes.Ellipsis;
            c.owner.enableWordWrapping = false;
            Card cc = c;
            c.hit = MenuKit.Hit(c.bg, () => Select(cc.item));
            cards.Add(c);
            return c;
        }

        private static void BuildDetail(Transform t)
        {
            detail = (RectTransform)SS.NBox(t, "Detail", DetX, Top, DetW, ListH, out _, SS.Cut).transform;

            // the preview picture on a display: green tube, scanlines and the sweep over it
            Image img = SS.NBox(detail, "Picture", 22, 22, DetW - 44, ImgH, out _, fill: CardFill);
            RectTransform pic = MenuKit.TL(img.transform, "Clip", 0, 0, DetW - 44, ImgH);
            pic.gameObject.AddComponent<RectMask2D>();
            imgNote = SS.W(pic, "Note", 14, MenuKit.A(S.White, 0.12f), 0, 0, DetW - 44, ImgH, TextAlignmentOptions.Center, 0.16f);
            imgNote.text = "NO PREVIEW";
            selImg = Ui.Image(pic, "Preview", Color.white);
            selImg.raycastTarget = false;
            RectTransform prt = selImg.rectTransform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = Vector2.zero;
            selFit = selImg.gameObject.AddComponent<AspectRatioFitter>();
            selFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            selFit.aspectRatio = 16f / 9f;

            selTitle = SS.W(detail, "Name", 18, S.Gold, 22, 0, DetW - 44, 30);
            selTitle.enableWordWrapping = true;
            selTitle.lineSpacing = 10f;
            selBy = SS.W(detail, "By", 11, S.Dim, 22, 0, 40, 30, TextAlignmentOptions.MidlineLeft, 0.18f);
            selBy.text = "BY";
            selOwner = SS.L(detail, "Owner", 21, S.White, 22, 0, 260, 30);
            selOwner.overflowMode = TextOverflowModes.Ellipsis;
            selOwner.enableWordWrapping = false;
            selTags = SS.W(detail, "Tags", 11, S.Dim, 22, 0, DetW - 44, 30, TextAlignmentOptions.MidlineRight, 0.12f);
            selTags.overflowMode = TextOverflowModes.Ellipsis;
            descLine = MenuKit.Box(detail, "Line", 22, 0, DetW - 44, 1, SS.RowLine);

            Image dvp = MenuKit.Box(detail, "DescViewport", 22, 0, DetW - 44, 200, Color.clear);
            dvp.raycastTarget = true;
            dvp.gameObject.AddComponent<RectMask2D>();
            descContent = MenuKit.TL(dvp.transform, "Content", 0, 0, DetW - 78, 10);
            selDesc = SS.P(descContent, "Desc", 19, S.Body, 0, 0, DetW - 78, 10);
            var ds = dvp.gameObject.AddComponent<ScrollRect>();
            ds.content = descContent;
            ds.viewport = dvp.rectTransform;
            ds.horizontal = false;
            ds.movementType = ScrollRect.MovementType.Clamped;
            ds.scrollSensitivity = 30f;

            // download progress: gold caps, the percent on the right, a thin bar
            progressRow = MenuKit.TL(detail, "Progress", 22, BtnY - 20 - 34, DetW - 44, 34);
            progressLbl = SS.W(progressRow, "L", 11, S.Gold, 0, 0, 300, 24, TextAlignmentOptions.MidlineLeft, 0.18f);
            progressLbl.text = "DOWNLOADING";
            progressPct = SS.L(progressRow, "P", 18, S.White, DetW - 44 - 120, 0, 120, 24, TextAlignmentOptions.MidlineRight);
            MenuKit.Box(progressRow, "Track", 0, 31, DetW - 44, 3, S.Line);
            progressFill = MenuKit.Box(progressRow, "Fill", 0, 31, 0, 3, S.Gold).rectTransform;

            string web = S.Has(F.Wide, "↗") ? " ↗" : "";
            steamPageB = HangarScreen.MakeBtn(detail, "SteamPage", 22, BtnY, 40, "STEAM PAGE" + web, false,
                () => { if (selected != null && SteamReady()) selected.OpenSteamPage(); }, size: 11f);
            localB = HangarScreen.MakeBtn(detail, "Local", 0, BtnY, 40, "LOCAL FILES", false,
                () => { if (selected != null && !string.IsNullOrEmpty(selected.ContentPath)) selected.OpenLocalContent(); }, size: 11f);
            updateB = HangarScreen.MakeBtn(detail, "Update", 0, BtnY, 40, "UPDATE", false, () => { if (selected != null) OpenGamePopup(selected); }, size: 11f);
            foreach (var b in new[] { steamPageB, localB, updateB })
            {
                b.padL = b.padR = 16f;
                string s = b.label.text;
                HangarScreen.Relabel(b, s + " ");
                HangarScreen.Relabel(b, s);
            }
        }

        // ---------- layout ----------

        private static void Relayout()
        {
            if (root == null) return;
            Ui.SetText(gridTitle, kind == 0 ? "MISSIONS" : "AIRCRAFT LIVERIES");
            string ord = order == OrderBy.Trend30Days ? "TRENDING · 30 DAYS" : order == OrderBy.TopAllTime ? "TOP · ALL TIME" : "NEWEST FIRST";
            Ui.SetText(gridNote, querying ? "LOADING…" : $"{ord}  ·  PAGE {page}");
            Ui.SetText(status1, !SteamReady() ? "STEAM WORKSHOP  ·  STEAM ISN'T RUNNING"
                : subscribedCount >= 0 ? $"STEAM WORKSHOP  ·  {subscribedCount} SUBSCRIBED" : "STEAM WORKSHOP");

            while (cards.Count < items.Count) MakeCard();
            int cols = Cols;
            for (int i = 0; i < cards.Count; i++)
            {
                Card c = cards[i];
                bool use = i < items.Count;
                if (c.bg.gameObject.activeSelf != use) c.bg.gameObject.SetActive(use);
                if (!use) { c.item = null; continue; }
                SteamWorkshopItem it = items[i];
                MenuKit.Move(c.bg.rectTransform, 6 + (i % cols) * (CardW + CardGap), 6 + (i / cols) * (CardH + CardGap), CardW, CardH);
                if (c.item != it)
                {
                    c.item = it;
                    Ui.SetText(c.caps, MissionsScreen.Esc((it.Name ?? "").ToUpperInvariant()));
                    Ui.SetText(c.title, MissionsScreen.Esc(it.Name ?? ""));
                    c.img.gameObject.SetActive(false);
                    LoadImage(c, it).Forget();
                }
            }
            int rows = (items.Count + Cols - 1) / Cols;
            float y = 6 + rows * (CardH + CardGap) + 6;
            bool pager = items.Count > 0 && (page > 1 || morePages);
            prevB.rt.gameObject.SetActive(pager);
            nextB.rt.gameObject.SetActive(pager);
            MenuKit.Move(prevB.rt, 6, y, prevB.rt.sizeDelta.x, 40);
            float nw = nextB.rt.sizeDelta.x;
            MenuKit.Move(nextB.rt, VpW - 12 - nw, y, nw, 40);
            gridContent.sizeDelta = new Vector2(VpW, y + (pager ? 40 + 12 : 0));

            statusText.gameObject.SetActive(status != null && items.Count == 0);
            if (status != null) Ui.SetText(statusText, status);
        }

        private static async UniTaskVoid LoadImage(Card c, SteamWorkshopItem it)
        {
            int ticket = ++c.ticket;
            if (string.IsNullOrEmpty(it.PreviewURL)) return;
            Sprite s = null;
            try { s = await it.GetPreview(); } catch { }
            if (ticket != c.ticket || c.item != it || s == null || c.img == null) return;
            c.img.sprite = s;
            c.img.GetComponent<AspectRatioFitter>().aspectRatio = s.rect.height > 0 ? s.rect.width / s.rect.height : 16f / 9f;
            c.img.gameObject.SetActive(true);
            c.img.transform.SetSiblingIndex(1); // over the caption, under the scanlines and the badge
        }

        private static CancellationTokenSource selCancel;
        private static readonly Regex BbCode = new Regex(@"\[/?[a-zA-Z0-9*]+(=[^\]]*)?\]", RegexOptions.Compiled);

        private static void Select(SteamWorkshopItem it)
        {
            selected = it;
            selCancel?.Cancel();
            selImg.gameObject.SetActive(false);
            if (it == null)
            {
                Ui.SetText(selTitle, "");
                Ui.SetText(selOwner, "");
                Ui.SetText(selTags, "");
                selDesc.text = "";
                return;
            }
            float w = DetW - 44;
            float y = 22 + ImgH + 20;
            string name = MissionsScreen.Esc((it.Name ?? "").ToUpperInvariant());
            Ui.SetText(selTitle, name);
            float nh = Mathf.Max(30f, MenuKit.Height(selTitle, name, w));
            MenuKit.Move(selTitle.rectTransform, 22, y, w, nh);
            y += nh + 8;

            // BY owner on the left, the item's own Workshop tags on the right
            MenuKit.Move(selBy.rectTransform, 22, y, 40, 30);
            float bw = S.Width(selBy) + 10;
            MenuKit.Move(selOwner.rectTransform, 22 + bw, y, 240, 30);
            var tags = (it.Tags ?? Array.Empty<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Take(4).Select(s => s.ToUpperInvariant());
            Ui.SetText(selTags, MissionsScreen.Esc(string.Join("  ·  ", tags)));
            MenuKit.Move(selTags.rectTransform, 22 + bw + 250, y, w - bw - 250, 30);
            y += 30 + 14;
            MenuKit.Move(descLine.rectTransform, 22, y, w, 1);
            y += 14;
            descTop = y;

            string desc = BbCode.Replace(it.Description ?? "", "").Replace("\r", "").Trim();
            selDesc.color = desc.Length > 0 ? S.Body : S.Dim;
            selDesc.text = desc.Length > 0 ? MissionsScreen.Esc(desc) : "No description.";
            float dw = DetW - 78, h = MenuKit.Height(selDesc, selDesc.text, dw) + 8;
            MenuKit.Move(selDesc.rectTransform, 0, 0, dw, h);
            descContent.sizeDelta = new Vector2(dw, h);
            descContent.anchoredPosition = Vector2.zero;
            descForDl = !descForDl; // force the viewport to be placed again

            if (!string.IsNullOrEmpty(it.PreviewURL))
            {
                selCancel = new CancellationTokenSource();
                LoadSelImage(it, selCancel.Token).Forget();
            }
        }

        private static float descTop = 400f;
        private static bool descForDl;

        private static async UniTaskVoid LoadSelImage(SteamWorkshopItem it, CancellationToken token)
        {
            Sprite s = null;
            try { s = await it.GetPreview(token); } catch { }
            if (token.IsCancellationRequested || selected != it || s == null) return;
            selImg.sprite = s;
            selFit.aspectRatio = s.rect.height > 0 ? s.rect.width / s.rect.height : 16f / 9f;
            selImg.gameObject.SetActive(true);
            selImg.transform.SetSiblingIndex(1); // over the note, under the scanlines
        }

        // ---------- actions ----------

        private sealed class Progress : IProgress<float> { public float value; public void Report(float v) => value = v; }
        private static Progress downloading;
        private static SteamWorkshopItem downloadingItem;
        private static bool busy;

        private static void ToggleSubscribe()
        {
            SteamWorkshopItem it = selected;
            if (it == null || busy || !SteamReady()) return;
            UniTask.Void(async () =>
            {
                busy = true;
                try
                {
                    if (it.Subscribed)
                    {
                        await Steam().Unsubscribe(it);
                        Say("UNSUBSCRIBED · " + it.Name);
                    }
                    else
                    {
                        downloading = new Progress();
                        downloadingItem = it;
                        await Steam().DownloadItem(it, downloading);
                        Say("SUBSCRIBED · " + it.Name + (kind == 0 ? " · IN MISSIONS › WORKSHOP" : ""));
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Workshop: {(it.Subscribed ? "unsubscribe" : "subscribe")} failed: {e.Message}");
                    Say("STEAM DIDN'T ACCEPT THAT · TRY AGAIN");
                }
                finally
                {
                    busy = false; downloading = null; downloadingItem = null;
                    CountSubscribed(true);
                    Relayout();
                }
            });
        }

        private static void UpdateAll()
        {
            if (updatingAll || !updateAllNeeded || !SteamReady()) return;
            UniTask.Void(async () =>
            {
                updatingAll = true;
                try
                {
                    await SteamWorkshop.UpdateAllSubscribedItems();
                    await UniTask.Delay(500);
                    updateAllNeeded = SteamWorkshop.AnyNeedUpdates();
                    Say("SUBSCRIBED ITEMS UPDATED");
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Workshop: update all failed: {e.Message}"); }
                finally { updatingAll = false; }
            });
        }

        private static void Say(string s)
        {
            if (notice == null) return;
            Ui.SetText(notice, MissionsScreen.Esc(s.ToUpperInvariant()));
            noticeUntil = Time.unscaledTime + 4f;
            notice.gameObject.SetActive(true);
            PlaceHints();
        }

        // ---------- the game's own Workshop window, for Upload and Update ----------

        private static GameObject popupCanvas, gamePopup;
        private static SteamWorkshopItem popupItem;
        private static bool popupWithItem;
        private static int popupFrame;

        private static void OpenGamePopup(SteamWorkshopItem updateItem)
        {
            GameObject prefab = MainMenuScreen.WorkshopPrefab;
            if (prefab == null || !SteamReady()) { Say("THE GAME'S UPLOAD WINDOW ISN'T AVAILABLE"); return; }
            if (updateItem != null)
            {
                string error = null;
                if (!updateItem.TryGetModType(out ModType mt) || !mt.TryGetLocalItem(updateItem, out var _, out error))
                {
                    Say("CAN'T UPDATE · " + (error ?? "UNKNOWN TYPE"));
                    return;
                }
            }
            if (popupCanvas == null) popupCanvas = MenuKit.Canvas("NOWT.WorkshopUpload", 151);
            popupCanvas.SetActive(true);
            gamePopup = UnityEngine.Object.Instantiate(prefab, popupCanvas.transform);
            popupItem = updateItem;
            popupWithItem = true;
            popupFrame = Time.frameCount;
        }

        private static void TickGamePopup()
        {
            if (gamePopup == null)
            {
                if (popupCanvas != null && popupCanvas.activeSelf) popupCanvas.SetActive(false);
                return;
            }
            if (popupWithItem && Time.frameCount > popupFrame + 1) // after WorkshopMenu.Start has opened its list
            {
                popupWithItem = false;
                var menu = gamePopup.GetComponentInChildren<WorkshopMenu>(true);
                if (menu == null) return;
                if (popupItem == null) menu.OpenUploadPanel();
                else if (popupItem.TryGetModType(out ModType mt) && mt.TryGetLocalItem(popupItem, out var upload, out string _))
                    menu.OpenUploadPanel(upload, popupItem);
            }
        }

        private static void CloseGamePopup()
        {
            if (gamePopup != null) UnityEngine.Object.Destroy(gamePopup);
            gamePopup = null;
            if (popupCanvas != null) popupCanvas.SetActive(false);
        }

        // ---------- input and paint ----------

        private static void Keys()
        {
            bool typing = search != null && search.isFocused;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (typing) { EventSystem.current?.SetSelectedGameObject(null); return; }
                Close();
            }
        }

        private static bool lastQuerying, lastDl, placedForDl;

        private static void Paint()
        {
            for (int i = 0; i < kindBtns.Count; i++) PaintNav(kindBtns[i], i == kind);
            for (int i = 0; i < orderBtns.Count; i++) PaintNav(orderBtns[i], (int)order == i);

            HangarScreen.Paint(refreshB, !querying);
            HangarScreen.Relabel(updateAllB, updatingAll ? "UPDATING…" : updateAllNeeded ? "UPDATE ALL" : "ALL UP TO DATE");
            updateAllB.rt.sizeDelta = new Vector2(GW - 40, 40);
            updateAllB.label.rectTransform.sizeDelta = new Vector2(GW - 40, 40);
            HangarScreen.Paint(updateAllB, updateAllNeeded && !updatingAll);
            HangarScreen.Paint(openPageB, true);
            HangarScreen.Paint(prevB, page > 1 && !querying);
            HangarScreen.Paint(nextB, morePages && !querying);

            foreach (Card c in cards)
            {
                if (c.item == null) continue;
                bool on = c.item == selected;
                if (on) c.neon.SetGold(true);
                else
                {
                    Color tube = MenuKit.A(Neon.Green, c.hit.hover ? 0.55f : 0.22f);
                    c.neon.SetTube(tube, tube, 0f);
                }
                c.title.color = on ? S.Gold : c.hit.hover ? S.White : S.Body;
                if (c.badge.gameObject.activeSelf != c.item.Subscribed) c.badge.gameObject.SetActive(c.item.Subscribed);
                Ui.SetText(c.owner, MissionsScreen.Esc(c.item.OwnerName ?? ""));
            }

            bool has = selected != null;
            if (detail.gameObject.activeSelf != has) detail.gameObject.SetActive(has);
            bool sub = has && selected.Subscribed;
            bool dl = has && downloading != null && downloadingItem == selected;
            if (has)
            {
                Ui.SetText(selOwner, MissionsScreen.Esc(selected.OwnerName ?? ""));
                if (progressRow.gameObject.activeSelf != dl) progressRow.gameObject.SetActive(dl);
                if (dl)
                {
                    float v = Mathf.Clamp01(float.IsNaN(downloading.value) ? 0f : downloading.value);
                    progressFill.sizeDelta = new Vector2((DetW - 44) * v, 3);
                    Ui.SetText(progressPct, $"{Mathf.RoundToInt(v * 100)}%");
                }
                // the description runs down to the progress row while downloading, else to the buttons
                if (dl != lastDl || placedForDl != descForDl)
                {
                    lastDl = dl;
                    placedForDl = descForDl;
                    float bottom = dl ? BtnY - 20 - 34 - 14 : BtnY - 18;
                    MenuKit.Move((RectTransform)descContent.parent, 22, descTop, DetW - 44, Mathf.Max(40f, bottom - descTop));
                }

                bool local = sub && !string.IsNullOrEmpty(selected.ContentPath);
                bool owner = false;
                try { owner = SteamReady() && selected.IsOwner(); } catch { }
                if (localB.rt.gameObject.activeSelf != local) localB.rt.gameObject.SetActive(local);
                if (updateB.rt.gameObject.activeSelf != owner) updateB.rt.gameObject.SetActive(owner);
                float bx = 22 + steamPageB.rt.sizeDelta.x + 12;
                if (local) { MenuKit.Move(localB.rt, bx, BtnY, localB.rt.sizeDelta.x, 40); bx += localB.rt.sizeDelta.x + 12; }
                if (owner) MenuKit.Move(updateB.rt, bx, BtnY, updateB.rt.sizeDelta.x, 40);
                HangarScreen.Paint(steamPageB, true);
                HangarScreen.Paint(localB, true);
                HangarScreen.Paint(updateB, gamePopup == null);
            }

            // footer right: SUBSCRIBE › (gold) or UNSUBSCRIBE, UPLOAD left of it
            bool showSub = !has || !sub || (busy && downloadingItem == selected);
            if (subB.rt.gameObject.activeSelf != showSub) subB.rt.gameObject.SetActive(showSub);
            if (unsubB.rt.gameObject.activeSelf == showSub) unsubB.rt.gameObject.SetActive(!showSub);
            HangarScreen.SBtn right = showSub ? subB : unsubB;
            HangarScreen.Relabel(subB, busy && downloadingItem == selected ? "DOWNLOADING…" : "SUBSCRIBE ›");
            HangarScreen.Paint(subB, has && !busy && SteamReady());
            HangarScreen.Paint(unsubB, has && !busy);
            float rw = right.rt.sizeDelta.x;
            MenuKit.Move(right.rt, MenuKit.Right - rw, 980, rw, 56);
            float uw = uploadB.rt.sizeDelta.x;
            MenuKit.Move(uploadB.rt, MenuKit.Right - rw - 16 - uw, 980, uw, 56);
            HangarScreen.Paint(uploadB, gamePopup == null && SteamReady());
            HangarScreen.Paint(backB, true);

            if (querying != lastQuerying) { lastQuerying = querying; Relayout(); }
            bool say = Time.unscaledTime < noticeUntil;
            if (notice.gameObject.activeSelf != say) { notice.gameObject.SetActive(say); PlaceHints(); }
        }

        private static void PaintNav(NavBtn b, bool on)
        {
            if (b.neon.enabled != on) b.neon.enabled = on;
            b.bg.color = !on && b.hit.hover ? MenuKit.A(S.White, 0.05f) : Color.clear;
            b.label.color = on ? S.Gold : b.hit.hover ? S.White : S.Body;
        }
    }
}
