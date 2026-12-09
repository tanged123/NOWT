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

namespace NOWT.UI
{
    /// <summary>
    /// Style C Steam Workshop browser over the menu world (design canvas "NOWT Main Menu", artboard Workshop).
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
            if (selected == null || !items.Contains(selected)) Select(items.FirstOrDefault());
            Relayout();
            gridContent.anchoredPosition = Vector2.zero;
        }

        // ---------- build ----------

        private class Btn { public Image bg; public TextMeshProUGUI label; public Hit hit; }
        private class Card { public Image bg, img, badge; public TextMeshProUGUI caps, title, owner; public GameObject frame; public Hit hit; public SteamWorkshopItem item; public int ticket; }

        private static readonly List<Btn> kindBtns = new List<Btn>(), orderBtns = new List<Btn>();
        private static readonly List<Card> cards = new List<Card>();
        private static readonly List<Image> tagChips = new List<Image>();
        private static Btn refreshBtn, updateAllBtn, uploadBtn, openPageBtn, prevBtn, nextBtn, steamPageBtn, localBtn, updateBtn, subBtn, backBtn;
        private static TMP_InputField search;
        private static TextMeshProUGUI gridTitle, gridNote, statusText, selTitle, selOwner, selDesc, subNote, progressText, notice;
        private static RectTransform gridContent, gridViewport, descContent, progressFill, detail;
        private static GameObject progressRow;
        private static Image selImg, headBack;
        private static AspectRatioFitter selFit;
        private static Hit headBackHit;
        private static float noticeUntil;

        private const float GX = 404, GY = 140, GW = 860, GH = 810, CardW = 196, CardH = 184, Gap = 12, ImgH = 110;
        private const float DX = 1288, DW = 552, DImgH = 310;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.WorkshopScreen", 121);
            Transform t = root.transform;
            var shade = Ui.Rect("Shade", t).gameObject.AddComponent<SideShade>();
            Ui.Fill(shade.rectTransform);
            shade.raycastTarget = true;

            headBack = MenuKit.Box(t, "HeadBack", 80, 44, 44, 44, MenuKit.Card);
            MissionsScreen.Chevron(headBack.transform, 22, 22, MenuKit.Text, true);
            headBackHit = MenuKit.Hit(headBack, Close);
            var crumb = MenuKit.Label(t, "Crumb", 12, MenuKit.Sub, 138, 44, 200, 44);
            crumb.text = "<cspace=0.14em>MENU  /</cspace>";
            float cx = 138 + crumb.GetPreferredValues(crumb.text).x + 14;
            var title = MenuKit.Label(t, "Title", 44, MenuKit.Text, cx, 40, 600, 52);
            title.text = "<cspace=0.04em>WORKSHOP</cspace>";
            float tx = cx + title.GetPreferredValues(title.text).x + 20;
            Image chip = MenuKit.Box(t, "Steam", tx, 55, 70, 22, MenuKit.A(MenuKit.Blue, 0.14f));
            var chipL = MenuKit.Label(chip.transform, "T", 12, MenuKit.Blue, 0, 0, 70, 22, TextAlignmentOptions.Center);
            chipL.text = "<cspace=0.1em>STEAM</cspace>";
            float cw = chipL.GetPreferredValues(chipL.text).x + 16;
            chip.rectTransform.sizeDelta = chipL.rectTransform.sizeDelta = new Vector2(cw, 22);

            // left: content kind (the game's tabs, ModTypes order)
            string[] kinds = { "MISSIONS", "AIRCRAFT LIVERIES" };
            for (int i = 0; i < kinds.Length; i++)
            {
                int idx = i;
                Btn b = NavBtn(t, 80, 140 + i * 56, kinds[i]);
                b.hit.click = () => { if (kind != idx) { kind = idx; page = 1; selected = null; needQuery = true; } };
                kindBtns.Add(b);
            }

            Image find = MenuKit.Box(t, "Find", 80, 268, 300, 216, MenuKit.Panel);
            MenuKit.Label(find.transform, "L", 11, MenuKit.Dim, 16, 12, 268, 18).text = "<cspace=0.1em>SEARCH</cspace>";
            search = MenuKit.Field(find.transform, 16, 34, 268, 40, "Title or tag");
            Ui.Fill((RectTransform)search.textViewport, 12, 4, 12, 4);
            MenuKit.Frame(search.transform, MenuKit.A(MenuKit.Text, 0.14f), 1f);
            search.onValueChanged.AddListener(s => { query = s ?? ""; searchAt = Time.unscaledTime + 1f; }); // the game's 1 s search delay
            search.onSubmit.AddListener(s => { query = s ?? ""; searchAt = -1f; page = 1; needQuery = true; });
            MenuKit.Label(find.transform, "L", 11, MenuKit.Dim, 16, 88, 268, 18).text = "<cspace=0.1em>ORDER</cspace>";
            string[] orders = { "TRENDING", "TOP", "NEW" };
            for (int i = 0; i < orders.Length; i++)
            {
                int idx = i;
                Btn b = SmallBtn(find.transform, 16 + i * 90, 110, 88, 38, orders[i]);
                b.hit.click = () => { if ((int)order != idx) { order = (OrderBy)idx; page = 1; needQuery = true; } };
                orderBtns.Add(b);
            }
            refreshBtn = SmallBtn(find.transform, 16, 160, 268, 40, "REFRESH");
            refreshBtn.hit.click = () => { needQuery = true; };

            Image mine = MenuKit.Box(t, "Mine", 80, 760, 300, 190, MenuKit.Panel);
            MenuKit.Label(mine.transform, "L", 11, MenuKit.Dim, 16, 12, 268, 18).text = "<cspace=0.1em>YOUR ITEMS</cspace>";
            updateAllBtn = SmallBtn(mine.transform, 16, 36, 268, 40, "UPDATE ALL", TextAlignmentOptions.MidlineLeft);
            updateAllBtn.hit.click = UpdateAll;
            uploadBtn = SmallBtn(mine.transform, 16, 82, 268, 40, "UPLOAD", TextAlignmentOptions.MidlineLeft);
            uploadBtn.hit.click = () => OpenGamePopup(null);
            openPageBtn = SmallBtn(mine.transform, 16, 128, 268, 40, "OPEN WORKSHOP", TextAlignmentOptions.MidlineLeft);
            openPageBtn.hit.click = () => { if (SteamReady()) SteamWorkshop.OpenWorkshopPage(); };
            string web = MissionsScreen.Has("↗") ? "↗" : "›";
            MenuKit.Label(uploadBtn.bg.transform, "M", 12, MenuKit.Dim, 200, 0, 54, 40, TextAlignmentOptions.MidlineRight).text = "›";
            MenuKit.Label(openPageBtn.bg.transform, "M", 12, MenuKit.Dim, 200, 0, 54, 40, TextAlignmentOptions.MidlineRight).text = web;

            BuildGrid(t);
            BuildDetail(t);

            notice = MenuKit.Label(t, "Notice", 12, MenuKit.Amber, 80, 976, 1000, 60);
            MenuKit.Label(t, "Foot", 11, MenuKit.Dim, 80, 1000, 1000, 18).text = "<cspace=0.1em>SUBSCRIBED MISSIONS APPEAR IN MISSIONS › WORKSHOP</cspace>";
            backBtn = new Btn { bg = MenuKit.Box(t, "Back", 1690, 976, 150, 60, MenuKit.Card) };
            Image esc = MenuKit.Box(backBtn.bg.transform, "Key", 30, 21, 28, 18, MenuKit.A(MenuKit.Text, 0.1f));
            MenuKit.Label(esc.transform, "T", 11, MenuKit.Text, 0, 0, 28, 18, TextAlignmentOptions.Center).text = "ESC";
            backBtn.label = MenuKit.Label(backBtn.bg.transform, "L", 20, MenuKit.Text, 66, 0, 80, 60);
            backBtn.label.text = "<cspace=0.1em>BACK</cspace>";
            backBtn.hit = MenuKit.Hit(backBtn.bg, Close);

            Plugin.Log.LogInfo("Workshop screen built.");
        }

        private static Btn NavBtn(Transform t, float x, float y, string label)
        {
            var b = new Btn();
            b.bg = MenuKit.Box(t, "Nav", x, y, 300, 52, MenuKit.Card);
            MenuKit.Box(b.bg.transform, "Bar", 0, 0, 4, 52, Color.clear);
            b.label = MenuKit.Label(b.bg.transform, "L", 21, MenuKit.Body, 20, 0, 270, 52);
            b.label.text = $"<cspace=0.04em>{label}</cspace>";
            b.hit = MenuKit.Hit(b.bg, null);
            return b;
        }

        private static Btn SmallBtn(Transform t, float x, float y, float w, float h, string label, TextAlignmentOptions a = TextAlignmentOptions.Center)
        {
            var b = new Btn();
            b.bg = MenuKit.Box(t, "Btn", x, y, w, h, MenuKit.A(MenuKit.Text, 0.08f));
            b.label = MenuKit.Label(b.bg.transform, "L", 17, MenuKit.Text, a == TextAlignmentOptions.Center ? 0 : 14, 0, a == TextAlignmentOptions.Center ? w : w - 28, h, a);
            b.label.text = $"<cspace=0.06em>{label}</cspace>";
            b.hit = MenuKit.Hit(b.bg, null);
            return b;
        }

        private static void BuildGrid(Transform t)
        {
            Image panel = MenuKit.Box(t, "Grid", GX, GY, GW, GH, MenuKit.Panel);
            Transform p = panel.transform;
            gridTitle = MenuKit.Label(p, "Title", 28, MenuKit.Text, 22, 0, 500, 64);
            gridNote = MenuKit.Label(p, "Note", 12, MenuKit.Sub, 400, 0, 438, 64, TextAlignmentOptions.MidlineRight);
            MenuKit.Box(p, "Rule", 0, 62, GW, 2, MenuKit.Amber);
            Image vp = MenuKit.Box(p, "Viewport", 0, 64, GW, GH - 64, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            gridViewport = vp.rectTransform;
            gridContent = MenuKit.TL(vp.transform, "Cards", 0, 0, GW, 0);
            var sr = vp.gameObject.AddComponent<ScrollRect>();
            sr.content = gridContent;
            sr.viewport = gridViewport;
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 60f;
            statusText = MenuKit.Label(vp.transform, "Status", 20, MenuKit.Sub, 40, 80, GW - 80, 40, TextAlignmentOptions.Center);
            prevBtn = SmallBtn(gridContent, 22, 0, 404, 44, "‹  PREVIOUS PAGE");
            prevBtn.hit.click = () => { if (page > 1 && !querying) { page--; needQuery = true; } };
            nextBtn = SmallBtn(gridContent, 434, 0, 404, 44, "NEXT PAGE  ›");
            nextBtn.hit.click = () => { if (morePages && !querying) { page++; needQuery = true; } };
        }

        private static Card MakeCard()
        {
            var c = new Card();
            c.bg = MenuKit.Box(gridContent, "Card", 0, 0, CardW, CardH, MenuKit.A(MenuKit.Text, 0.05f));
            Image imgBox = MenuKit.Box(c.bg.transform, "ImgBox", 0, 0, CardW, ImgH, new Color(30 / 255f, 34 / 255f, 38 / 255f, 1f));
            imgBox.gameObject.AddComponent<RectMask2D>();
            c.caps = MenuKit.Label(imgBox.transform, "Caps", 13, MenuKit.A(MenuKit.Text, 0.3f), 8, ImgH - 24, CardW - 16, 20);
            c.caps.overflowMode = TextOverflowModes.Ellipsis;
            c.caps.enableWordWrapping = false;
            c.img = Ui.Image(imgBox.transform, "Img", Color.white);
            c.img.raycastTarget = false;
            RectTransform rt = c.img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            var fit = c.img.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = 16f / 9f;
            c.badge = MenuKit.Box(imgBox.transform, "Sub", 6, 6, 80, 16, MenuKit.Amber);
            var bl = MenuKit.Label(c.badge.transform, "T", 9, MenuKit.Ink, 0, 0, 80, 16, TextAlignmentOptions.Center);
            bl.text = "<cspace=0.1em>SUBSCRIBED</cspace>";
            float bw = bl.GetPreferredValues(bl.text).x + 10;
            c.badge.rectTransform.sizeDelta = bl.rectTransform.sizeDelta = new Vector2(bw, 16);
            c.title = MenuKit.Para(c.bg.transform, "Title", 18, MenuKit.Body, 10, ImgH + 7, CardW - 20, 42);
            c.title.fontStyle = FontStyles.Bold;
            c.title.lineSpacing = -14f;
            c.title.overflowMode = TextOverflowModes.Ellipsis;
            c.title.maxVisibleLines = 2;
            c.owner = MenuKit.Label(c.bg.transform, "Owner", 11, MenuKit.Dim, 10, CardH - 24, CardW - 20, 16);
            c.owner.overflowMode = TextOverflowModes.Ellipsis;
            c.owner.enableWordWrapping = false;
            c.frame = MenuKit.Frame(c.bg.transform, MenuKit.Amber);
            Card cc = c;
            c.hit = MenuKit.Hit(c.bg, () => Select(cc.item));
            cards.Add(c);
            return c;
        }

        private static void BuildDetail(Transform t)
        {
            Image panel = MenuKit.Box(t, "Detail", DX, GY, DW, GH, MenuKit.Panel);
            detail = panel.rectTransform;
            Transform p = panel.transform;
            Image imgBox = MenuKit.Box(p, "Image", 0, 0, DW, DImgH, new Color(30 / 255f, 34 / 255f, 38 / 255f, 0.9f));
            imgBox.gameObject.AddComponent<RectMask2D>();
            selImg = Ui.Image(imgBox.transform, "Preview", Color.white);
            selImg.raycastTarget = false;
            RectTransform rt = selImg.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            selFit = selImg.gameObject.AddComponent<AspectRatioFitter>();
            selFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            selFit.aspectRatio = 16f / 9f;
            for (int i = 0; i < 6; i++)
                MenuKit.Box(imgBox.transform, "Fade", 0, DImgH - 120 + i * 20, DW, 20, new Color(8 / 255f, 10 / 255f, 12 / 255f, 0.14f * (i + 1)));
            selTitle = MenuKit.Label(imgBox.transform, "Title", 34, MenuKit.Text, 22, DImgH - 86, DW - 44, 76, TextAlignmentOptions.BottomLeft);
            selTitle.enableWordWrapping = true;
            selTitle.overflowMode = TextOverflowModes.Ellipsis;
            selTitle.lineSpacing = -14f;

            MenuKit.Label(p, "By", 11, MenuKit.Dim, 22, DImgH + 12, 30, 26).text = "<cspace=0.1em>BY</cspace>";
            selOwner = MenuKit.Label(p, "Owner", 20, MenuKit.Text, 50, DImgH + 12, 260, 26);
            selOwner.overflowMode = TextOverflowModes.Ellipsis;
            selOwner.enableWordWrapping = false;

            Image dvp = MenuKit.Box(p, "DescViewport", 22, DImgH + 54, DW - 38, 250, Color.clear);
            dvp.raycastTarget = true;
            dvp.gameObject.AddComponent<RectMask2D>();
            descContent = MenuKit.TL(dvp.transform, "Content", 0, 0, DW - 50, 10);
            selDesc = MenuKit.Para(descContent, "Desc", 19, MenuKit.Body, 0, 0, DW - 50, 10);
            selDesc.lineSpacing = 0f;
            var ds = dvp.gameObject.AddComponent<ScrollRect>();
            ds.content = descContent;
            ds.viewport = dvp.rectTransform;
            ds.horizontal = false;
            ds.movementType = ScrollRect.MovementType.Clamped;
            ds.scrollSensitivity = 30f;

            progressRow = MenuKit.TL(p, "Progress", 22, GH - 22 - 60 - 8 - 44 - 8 - 34, DW - 44, 34).gameObject;
            MenuKit.Box(progressRow.transform, "Track", 0, 14, 300, 6, MenuKit.A(MenuKit.Text, 0.16f));
            progressFill = MenuKit.Box(progressRow.transform, "Fill", 0, 14, 0, 6, MenuKit.Blue).rectTransform;
            progressText = MenuKit.Label(progressRow.transform, "T", 12, MenuKit.Sub, 312, 0, DW - 44 - 312, 34, TextAlignmentOptions.MidlineRight);

            float by = GH - 22 - 60 - 8 - 44;
            string web = MissionsScreen.Has("↗") ? "  <color=#8D99A3>↗</color>" : "";
            steamPageBtn = SmallBtn(p, 22, by, 164, 44, "STEAM PAGE" + web);
            steamPageBtn.hit.click = () => { if (selected != null && SteamReady()) selected.OpenSteamPage(); };
            localBtn = SmallBtn(p, 194, by, 164, 44, "LOCAL FILES");
            localBtn.hit.click = () => { if (selected != null && !string.IsNullOrEmpty(selected.ContentPath)) selected.OpenLocalContent(); };
            updateBtn = SmallBtn(p, 366, by, 164, 44, "UPDATE");
            updateBtn.hit.click = () => { if (selected != null) OpenGamePopup(selected); };

            subBtn = new Btn { bg = MenuKit.Box(p, "Subscribe", 22, GH - 22 - 60, DW - 44, 60, MenuKit.Amber) };
            subBtn.label = MenuKit.Label(subBtn.bg.transform, "L", 24, MenuKit.Ink, 22, 0, 260, 60);
            subNote = MenuKit.Label(subBtn.bg.transform, "N", 11, MenuKit.Ink, 260, 0, DW - 44 - 282, 60, TextAlignmentOptions.MidlineRight);
            subBtn.hit = MenuKit.Hit(subBtn.bg, ToggleSubscribe);
        }

        // ---------- layout ----------

        private static void Relayout()
        {
            if (root == null) return;
            Ui.SetText(gridTitle, kind == 0 ? "<cspace=0.08em>MISSIONS</cspace>" : "<cspace=0.08em>AIRCRAFT LIVERIES</cspace>");
            string ord = order == OrderBy.Trend30Days ? "TRENDING · 30 DAYS" : order == OrderBy.TopAllTime ? "TOP · ALL TIME" : "NEWEST FIRST";
            Ui.SetText(gridNote, querying ? "LOADING…" : $"{ord}  ·  PAGE {page}");

            while (cards.Count < items.Count) MakeCard();
            for (int i = 0; i < cards.Count; i++)
            {
                Card c = cards[i];
                bool use = i < items.Count;
                if (c.bg.gameObject.activeSelf != use) c.bg.gameObject.SetActive(use);
                if (!use) { c.item = null; continue; }
                SteamWorkshopItem it = items[i];
                MenuKit.Move(c.bg.rectTransform, 22 + (i % 4) * (CardW + Gap), 14 + (i / 4) * (CardH + Gap), CardW, CardH);
                if (c.item != it)
                {
                    c.item = it;
                    Ui.SetText(c.caps, MissionsScreen.Esc((it.Name ?? "").ToUpperInvariant()));
                    Ui.SetText(c.title, MissionsScreen.Esc(it.Name ?? ""));
                    c.img.gameObject.SetActive(false);
                    LoadImage(c, it).Forget();
                }
            }
            int rows = (items.Count + 3) / 4;
            float y = 14 + rows * (CardH + Gap);
            bool pager = items.Count > 0 && (page > 1 || morePages);
            prevBtn.bg.gameObject.SetActive(pager);
            nextBtn.bg.gameObject.SetActive(pager);
            MenuKit.Move(prevBtn.bg.rectTransform, 22, y, 404, 44);
            MenuKit.Move(nextBtn.bg.rectTransform, 434, y, 404, 44);
            gridContent.sizeDelta = new Vector2(GW, y + (pager ? 44 + 18 : 4));

            statusText.gameObject.SetActive(status != null && items.Count == 0);
            if (status != null) Ui.SetText(statusText, $"<cspace=0.08em>{status}</cspace>");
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
            c.img.transform.SetSiblingIndex(1); // over the caption, under the badge
        }

        private static CancellationTokenSource selCancel;
        private static readonly Regex BbCode = new Regex(@"\[/?[a-zA-Z0-9*]+(=[^\]]*)?\]", RegexOptions.Compiled);

        private static void Select(SteamWorkshopItem it)
        {
            selected = it;
            selCancel?.Cancel();
            selImg.gameObject.SetActive(false);
            foreach (Image c in tagChips) c.gameObject.SetActive(false);
            if (it == null)
            {
                Ui.SetText(selTitle, "");
                Ui.SetText(selOwner, "");
                selDesc.text = "";
                return;
            }
            Ui.SetText(selTitle, MissionsScreen.Esc(it.Name ?? ""));
            string desc = BbCode.Replace(it.Description ?? "", "").Replace("\r", "").Trim();
            selDesc.color = desc.Length > 0 ? MenuKit.Body : MenuKit.Dim;
            selDesc.text = desc.Length > 0 ? MissionsScreen.Esc(desc) : "No description.";
            float w = DW - 50, h = MenuKit.Height(selDesc, selDesc.text, w) + 8;
            MenuKit.Move(selDesc.rectTransform, 0, 0, w, h);
            descContent.sizeDelta = new Vector2(w, h);
            descContent.anchoredPosition = Vector2.zero;

            // the item's own Workshop tags, right of the owner
            var tags = (it.Tags ?? Array.Empty<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Take(4).ToList();
            float x = DW - 22;
            for (int i = tags.Count - 1; i >= 0; i--)
            {
                int k = tags.Count - 1 - i;
                if (tagChips.Count <= k)
                {
                    Image ni = MenuKit.Box(detail, "Tag", 0, 0, 40, 22, MenuKit.A(MenuKit.Text, 0.08f));
                    MenuKit.Label(ni.transform, "T", 15, MenuKit.Body, 0, 0, 40, 22, TextAlignmentOptions.Center);
                    tagChips.Add(ni);
                }
                Image chip = tagChips[k];
                var l = chip.GetComponentInChildren<TextMeshProUGUI>();
                Ui.SetText(l, MissionsScreen.Esc(tags[i]));
                float cw = l.GetPreferredValues(l.text).x + 14;
                x -= cw;
                if (x < 300) { chip.gameObject.SetActive(false); continue; }
                chip.gameObject.SetActive(true);
                MenuKit.Move(chip.rectTransform, x, DImgH + 14, cw, 22);
                MenuKit.Move(l.rectTransform, 0, 0, cw, 22);
                x -= 6;
            }

            if (!string.IsNullOrEmpty(it.PreviewURL))
            {
                selCancel = new CancellationTokenSource();
                LoadSelImage(it, selCancel.Token).Forget();
            }
        }

        private static async UniTaskVoid LoadSelImage(SteamWorkshopItem it, CancellationToken token)
        {
            Sprite s = null;
            try { s = await it.GetPreview(token); } catch { }
            if (token.IsCancellationRequested || selected != it || s == null) return;
            selImg.sprite = s;
            selFit.aspectRatio = s.rect.height > 0 ? s.rect.width / s.rect.height : 16f / 9f;
            selImg.gameObject.SetActive(true);
            selImg.transform.SetSiblingIndex(0);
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
                finally { busy = false; downloading = null; downloadingItem = null; }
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
            Ui.SetText(notice, $"<cspace=0.1em>{MissionsScreen.Esc(s.ToUpperInvariant())}</cspace>");
            noticeUntil = Time.unscaledTime + 4f;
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

        private static void Paint()
        {
            for (int i = 0; i < kindBtns.Count; i++) PaintNav(kindBtns[i], i == kind);
            for (int i = 0; i < orderBtns.Count; i++)
            {
                Btn b = orderBtns[i];
                bool on = (int)order == i;
                b.bg.color = on ? MenuKit.A(MenuKit.Amber, 0.16f) : MenuKit.A(MenuKit.Text, b.hit.hover ? 0.12f : 0.06f);
                b.label.color = on || b.hit.hover ? MenuKit.Text : MenuKit.Body;
            }
            PaintSmall(refreshBtn, !querying);
            PaintSmall(updateAllBtn, updateAllNeeded && !updatingAll);
            Ui.SetText(updateAllBtn.label, updatingAll ? "<cspace=0.06em>UPDATING…</cspace>" : updateAllNeeded ? "<cspace=0.06em>UPDATE ALL</cspace>" : "<cspace=0.06em>ALL UP TO DATE</cspace>");
            PaintSmall(uploadBtn, gamePopup == null);
            PaintSmall(openPageBtn, true);
            PaintSmall(prevBtn, page > 1 && !querying);
            PaintSmall(nextBtn, morePages && !querying);

            foreach (Card c in cards)
            {
                if (c.item == null) continue;
                bool on = c.item == selected;
                c.bg.color = on ? MenuKit.A(MenuKit.Amber, 0.12f) : MenuKit.A(MenuKit.Text, c.hit.hover ? 0.09f : 0.05f);
                if (c.frame.activeSelf != on) c.frame.SetActive(on);
                c.title.color = on || c.hit.hover ? MenuKit.Text : MenuKit.Body;
                if (c.badge.gameObject.activeSelf != c.item.Subscribed) c.badge.gameObject.SetActive(c.item.Subscribed);
                Ui.SetText(c.owner, MissionsScreen.Esc(c.item.OwnerName ?? ""));
            }

            bool has = selected != null;
            detail.gameObject.SetActive(has);
            if (has)
            {
                Ui.SetText(selOwner, MissionsScreen.Esc(selected.OwnerName ?? ""));
                bool sub = selected.Subscribed;
                bool dl = downloading != null && downloadingItem == selected;
                progressRow.SetActive(dl);
                if (dl)
                {
                    float v = Mathf.Clamp01(float.IsNaN(downloading.value) ? 0f : downloading.value);
                    progressFill.sizeDelta = new Vector2(300 * v, 6);
                    Ui.SetText(progressText, $"DOWNLOADING {Mathf.RoundToInt(v * 100)}%");
                }
                localBtn.bg.gameObject.SetActive(sub && !string.IsNullOrEmpty(selected.ContentPath));
                bool owner = false;
                try { owner = SteamReady() && selected.IsOwner(); } catch { }
                updateBtn.bg.gameObject.SetActive(owner);
                PaintSmall(steamPageBtn, true);
                PaintSmall(localBtn, true);
                PaintSmall(updateBtn, gamePopup == null);
                Ui.SetText(subBtn.label, busy && selected == downloadingItem ? "<cspace=0.12em>DOWNLOADING</cspace>"
                    : sub ? "<cspace=0.12em>UNSUBSCRIBE</cspace>" : "<cspace=0.12em>SUBSCRIBE</cspace>");
                Ui.SetText(subNote, sub ? "<cspace=0.1em>REMOVES IT FROM YOUR GAME</cspace>" : "<cspace=0.1em>DOWNLOADS THROUGH STEAM</cspace>");
                Color ink = sub ? MenuKit.Orange : MenuKit.Ink;
                subBtn.bg.color = sub ? MenuKit.A(MenuKit.Orange, subBtn.hit.hover ? 0.22f : 0.14f)
                    : busy ? MenuKit.A(MenuKit.Amber, 0.4f) : subBtn.hit.hover ? (Color)new Color32(0xFF, 0xC4, 0x6B, 255) : MenuKit.Amber;
                subBtn.label.color = ink;
                subNote.color = MenuKit.A(ink, 0.7f);
            }

            if (querying != lastQuerying) { lastQuerying = querying; Relayout(); }
            headBack.color = headBackHit.hover ? MenuKit.CardStrong : MenuKit.Card;
            backBtn.bg.color = backBtn.hit.hover ? MenuKit.CardStrong : MenuKit.Card;
            if (notice.gameObject.activeSelf != Time.unscaledTime < noticeUntil) notice.gameObject.SetActive(Time.unscaledTime < noticeUntil);
        }

        private static bool lastQuerying;

        private static void PaintNav(Btn b, bool on)
        {
            b.bg.color = on ? MenuKit.A(MenuKit.Amber, 0.16f) : b.hit.hover ? MenuKit.CardStrong : MenuKit.Card;
            b.bg.transform.GetChild(0).GetComponent<Image>().color = on ? MenuKit.Amber : Color.clear;
            b.label.color = on || b.hit.hover ? MenuKit.Text : MenuKit.Body;
        }

        private static void PaintSmall(Btn b, bool enabled)
        {
            b.bg.color = MenuKit.A(MenuKit.Text, enabled && b.hit.hover ? 0.14f : 0.08f);
            b.label.color = enabled ? MenuKit.Text : new Color32(0x5E, 0x68, 0x70, 255);
        }
    }
}
