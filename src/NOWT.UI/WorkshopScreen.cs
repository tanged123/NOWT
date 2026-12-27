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
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Steam Workshop browser over the menu world: the list at the left with what it shows and its order beside it, the
    /// picked item at the right (sizes: Compact).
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
                status = "Steam isn't running, and the Workshop needs it.";
                Relayout();
                return;
            }
            // the game's limit: 5 queries in 30 seconds
            float now = Time.unscaledTime;
            recentQueries.RemoveAll(t => now - t > 30f);
            if (recentQueries.Count >= 5) { status = "Too many searches. One moment."; return; }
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
            if (err != null) { status = "Couldn't reach the Workshop. Press REFRESH."; Plugin.Log.LogWarning($"Workshop: query failed: {err}"); }
            else if (items.Count == 0) status = text.Length > 0 ? "Nothing found for that search." : "Nothing here yet.";
            CountSubscribed(false); // the query refreshed the game's subscribed list
            if (selected == null || !items.Contains(selected)) Select(items.FirstOrDefault());
            Relayout();
            gridContent.anchoredPosition = Vector2.zero;
        }

        // ---------- build ----------

        private class Row { public Image bg, bar, line, img; public TextMeshProUGUI title, owner, sub; public Hit hit; public SteamWorkshopItem item; public int ticket; }

        private const float PanelW = 1120f, RailW = 316f, RailIn = RailW - 2f * Pad, ListX = RailW + Pad, ListW = PanelW - ListX - Pad;
        private const float TopY = Pad + ButtonH + Gap, HeadH = 44f, RowsY = TopY + HeadH + Gap, EmptyH = 200f;
        private const float PicW = 142f, PicH = 80f, RowPad = 8f, TextX = 18f + PicW + 16f, TextW = ListW - TextX - 12f, OwnerH = 36f, SubW = 140f;
        private const float DetailW = 800f, DetailIn = DetailW - 2f * Pad, ImgH = 404f, ProgressH = 44f;

        private static readonly List<RailRow> kindRows = new List<RailRow>(), orderRows = new List<RailRow>();
        private static readonly List<Row> rows = new List<Row>();
        private static H.SBtn refreshB, updateAllB, openPageB, prevB, nextB, steamPageB, localB, updateB, uploadB, subB, unsubB;
        private static TMP_InputField search;
        private static TextMeshProUGUI head, listNote, statusText, selTitle, selBy, selTags, selDesc, progressLbl, progressPct;
        private static RectTransform listBox, rule, gridContent, descContent, progressRow, progressFill, detail;
        private static Image selImg, descLine;
        private static ScrollRect listScroll, descScroll;
        private static AspectRatioFitter selFit;
        private static KeyStrip keys;
        private static float railBottom, noticeUntil;
        private static string headText = "", notice = "";

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.WorkshopScreen", 121, Scale);
            Transform t = root.transform;
            MenuKit.Clicks(t); // the world stays clear behind the boxes
            head = Head(t, "MENU /", "WORKSHOP");
            BuildList(t);
            BuildDetail(t);
            keys = new KeyStrip(t, "‹ MAIN MENU", Close);
            subB = GoButton(t, "Subscribe", "SUBSCRIBE ›", true, ToggleSubscribe);
            unsubB = GoButton(t, "Unsubscribe", "UNSUBSCRIBE", false, ToggleSubscribe);
            uploadB = GoButton(t, "Upload", "UPLOAD", false, () => OpenGamePopup(null));
            Plugin.Log.LogInfo("Workshop screen built.");
        }

        /// <summary>A button's text with the arrow that says it opens a page elsewhere, if the font has one.</summary>
        private static string Web(string text) => S.Has(Fc.Wide, "↗") ? text + " ↗" : text;

        private static void BuildList(Transform t)
        {
            listBox = Panel(t, "List", Edge, PanelY, PanelW, 200f);
            refreshB = H.MakeBtn(listBox, "Refresh", 0, Pad, ButtonH, "REFRESH", false, () => { needQuery = true; }, size: Compact.Caption, spacing: 0.04f);
            float rw = refreshB.rt.sizeDelta.x;
            MenuKit.Move(refreshB.rt, PanelW - Pad - rw, Pad, rw, ButtonH);
            search = H.SearchField(listBox, "Search", Pad, Pad, PanelW - 2f * Pad - rw - Gap, ButtonH, "Search the Workshop", 28f, clear: true);
            search.onValueChanged.AddListener(s => { query = s ?? ""; searchAt = Time.unscaledTime + 1f; }); // the game's 1 s search delay
            search.onSubmit.AddListener(s => { query = s ?? ""; searchAt = -1f; page = 1; needQuery = true; });
            rule = MenuKit.Box(listBox, "Rule", RailW, TopY, 2f, 10f, S.Line).rectTransform;

            float y = TopY;
            void Column(string caption, List<RailRow> into, string[] names, Action<int> pick)
            {
                Caps(listBox, caption, Pad, y, RailIn);
                y += HeadingH;
                for (int i = 0; i < names.Length; i++, y += RailRow.Height)
                {
                    int idx = i;
                    var row = new RailRow(listBox, "Nav", RailW, () => pick(idx));
                    row.rt.anchoredPosition = new Vector2(row.rt.anchoredPosition.x, -y);
                    row.name.text = names[i];
                    into.Add(row);
                }
                y += Gap;
            }
            Column("SHOW", kindRows, new[] { "Missions", "Aircraft liveries" }, i => { if (kind != i) { kind = i; page = 1; selected = null; needQuery = true; } });
            Column("ORDER", orderRows, new[] { "Trending, 30 days", "Top, all time", "New" }, i => { if ((int)order != i) { order = (OrderBy)i; page = 1; needQuery = true; } });
            Caps(listBox, "YOUR ITEMS", Pad, y, RailIn);
            y += HeadingH;
            updateAllB = FixedButton(listBox, "UpdateAll", Pad, RailIn, "UPDATE ALL", UpdateAll);
            updateAllB.rt.anchoredPosition = new Vector2(Pad, -y);
            y += ButtonH + TileGap;
            openPageB = FixedButton(listBox, "OpenWorkshop", Pad, RailIn, Web("OPEN WORKSHOP"), () => { if (SteamReady()) SteamWorkshop.OpenWorkshopPage(); });
            openPageB.rt.anchoredPosition = new Vector2(Pad, -y);
            railBottom = y + ButtonH;

            listNote = S.Label(listBox, "Note", Fc.Text, 28f, S.Body, ListX, TopY, ListW, HeadH);
            listScroll = Scroller(listBox, "Rows", ListX, RowsY, ListW, 100f, out gridContent);
            statusText = S.Label(listBox, "Status", Fc.Text, Reading, S.Body, ListX, RowsY, ListW, 10f, 0f, TextAlignmentOptions.TopLeft);
            prevB = H.MakeBtn(gridContent, "Prev", 0, 0, ButtonH, "‹ PREVIOUS PAGE", false, () => { if (page > 1 && !querying) { page--; needQuery = true; } }, size: Compact.Caption, spacing: 0.04f);
            nextB = H.MakeBtn(gridContent, "Next", 0, 0, ButtonH, "NEXT PAGE ›", false, () => { if (morePages && !querying) { page++; needQuery = true; } }, size: Compact.Caption, spacing: 0.04f);
        }

        private static Image Picture(Transform p, float x, float y, float w, float h, out RectTransform clip)
        {
            Image back = MenuKit.Box(p, "Picture", x, y, w, h, S.Inset);
            back.gameObject.AddComponent<RectMask2D>();
            clip = back.rectTransform;
            Image img = Ui.Image(clip, "Preview", Color.white);
            img.raycastTarget = false;
            RectTransform rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            var fit = img.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = 16f / 9f;
            return img;
        }

        private static void MakeRow()
        {
            var r = new Row();
            r.bg = MenuKit.Box(gridContent, "Row", 0, 0, ListW, 10f, Color.clear);
            Transform t = r.bg.transform;
            r.bar = MenuKit.Box(t, "Bar", 0, 0, 6f, 10f, S.Gold); // beside the picked item
            r.line = MenuKit.Box(t, "Line", 0, 0, ListW, 2f, S.Line);
            r.img = Picture(t, 18f, RowPad, PicW, PicH, out _);
            r.title = S.Label(t, "Title", Fc.Text, 28f, S.White, TextX, RowPad, TextW, 10f, 0f, TextAlignmentOptions.TopLeft);
            r.owner = H.Cut(t, "Owner", Fc.Text, 26f, S.Dim, TextX, 0, TextW - SubW - Gap, OwnerH);
            H.ShrinkToFit(r.owner, 18f);
            r.sub = S.Label(t, "Subscribed", Fc.Text, 24f, S.Gold, ListW - 12f - SubW, 0, SubW, OwnerH, 0f, TextAlignmentOptions.MidlineRight);
            r.sub.text = "Subscribed";
            r.hit = MenuKit.Hit(r.bg, () => Select(r.item));
            rows.Add(r);
        }

        private static void BuildDetail(Transform t)
        {
            detail = Panel(t, "Detail", ScreenW - Edge - DetailW, PanelY, DetailW, 200f);
            selImg = Picture(detail, Pad, Pad, DetailIn, ImgH, out RectTransform clip);
            selFit = selImg.GetComponent<AspectRatioFitter>();
            TextMeshProUGUI none = S.Label(clip, "Note", Fc.Wide, 28f, MenuKit.A(S.White, 0.12f), 0, 0, DetailIn, ImgH, 0.04f, TextAlignmentOptions.Center);
            none.text = "NO PREVIEW";
            none.transform.SetAsFirstSibling();

            selTitle = S.Label(detail, "Name", Fc.Wide, 26f, S.Gold, Pad, 0, DetailIn, 40f, 0.04f, TextAlignmentOptions.TopLeft);
            selBy = H.Cut(detail, "By", Fc.Text, 28f, S.White, Pad, 0, DetailIn, FactH);
            H.ShrinkToFit(selBy, 20f);
            selTags = S.Label(detail, "Tags", Fc.Text, 26f, S.Dim, Pad, 0, DetailIn, 40f, 0f, TextAlignmentOptions.TopLeft);
            descLine = MenuKit.Box(detail, "Line", Pad, 0, DetailIn, 2f, S.Line);
            descScroll = Scroller(detail, "Description", Pad, 0, DetailIn, 200f, out descContent);
            selDesc = S.Label(descContent, "Desc", Fc.Text, 28f, S.Body, 0, 0, DetailIn, 10f, 0f, TextAlignmentOptions.TopLeft);

            progressRow = MenuKit.TL(detail, "Progress", Pad, 0, DetailIn, ProgressH);
            progressLbl = S.Label(progressRow, "L", Fc.Wide, Compact.Caption, S.Gold, 0, 0, 400f, 34f, 0.04f);
            progressLbl.text = "DOWNLOADING";
            progressPct = S.Label(progressRow, "P", Fc.Text, 28f, S.White, DetailIn - 140f, 0, 140f, 34f, 0f, TextAlignmentOptions.MidlineRight);
            MenuKit.Box(progressRow, "Track", 0, 38f, DetailIn, 6f, S.Line);
            progressFill = MenuKit.Box(progressRow, "Fill", 0, 38f, 0, 6f, S.Gold).rectTransform;

            H.SBtn Small(string name, string text, Action click) => H.MakeBtn(detail, name, Pad, 0, ButtonH, text, false, click, size: Compact.Caption, spacing: 0.04f);
            steamPageB = Small("SteamPage", Web("STEAM PAGE"), () => { if (selected != null && SteamReady()) selected.OpenSteamPage(); });
            localB = Small("Local", "LOCAL FILES", () => { if (selected != null && !string.IsNullOrEmpty(selected.ContentPath)) selected.OpenLocalContent(); });
            updateB = Small("Update", "UPDATE", () => { if (selected != null) OpenGamePopup(selected); });
        }

        // ---------- layout ----------

        private static void Relayout()
        {
            if (root == null) return;
            string ord = order == OrderBy.Trend30Days ? "Trending" : order == OrderBy.TopAllTime ? "Top of all time" : "Newest first";
            Ui.SetText(listNote, querying ? "Loading…" : $"{ord} · page {page}");
            headText = !SteamReady() ? "Steam isn't running" : subscribedCount >= 0 ? $"Steam Workshop · {subscribedCount} subscribed" : "Steam Workshop";

            while (rows.Count < items.Count) MakeRow();
            float y = 0f;
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                bool use = i < items.Count;
                if (r.bg.gameObject.activeSelf != use) r.bg.gameObject.SetActive(use);
                if (!use) { r.item = null; continue; }
                SteamWorkshopItem it = items[i];
                float owner = Lines(r.title, MissionsScreen.Esc(it.Name ?? ""), TextX, RowPad, TextW);
                r.owner.rectTransform.anchoredPosition = new Vector2(TextX, -owner);
                r.sub.rectTransform.anchoredPosition = new Vector2(ListW - 12f - SubW, -owner);
                float h = Mathf.Max(PicH, owner + OwnerH - RowPad) + 2f * RowPad;
                MenuKit.Move(r.bg.rectTransform, 0, y, ListW, h);
                r.bar.rectTransform.sizeDelta = new Vector2(6f, h);
                r.line.rectTransform.anchoredPosition = new Vector2(0, -(h - 2f));
                y += h;
                if (r.item == it) continue;
                r.item = it;
                r.img.gameObject.SetActive(false);
                LoadImage(r, it).Forget();
            }
            bool pager = items.Count > 0 && (page > 1 || morePages);
            prevB.rt.gameObject.SetActive(pager);
            nextB.rt.gameObject.SetActive(pager);
            if (pager)
            {
                float nw = nextB.rt.sizeDelta.x;
                MenuKit.Move(prevB.rt, 0, y + Gap, prevB.rt.sizeDelta.x, ButtonH);
                MenuKit.Move(nextB.rt, ListW - nw, y + Gap, nw, ButtonH);
                y += Gap + ButtonH;
            }
            gridContent.sizeDelta = new Vector2(ListW, y);

            // as tall as the longer of the two, down to the strip at most: then the list scrolls
            bool say = status != null && items.Count == 0;
            statusText.gameObject.SetActive(say);
            if (say) Lines(statusText, status, ListX, RowsY + 8f, ListW);
            float view = PanelFit.Height(y, Mathf.Min(PanelMost, FootY - Edge - PanelY) - RowsY - Pad);
            MoveScroller(listScroll, ListX, RowsY, ListW, view);
            float bottom = Mathf.Max(railBottom, RowsY + (say ? EmptyH : view));
            listBox.sizeDelta = new Vector2(PanelW, bottom + Pad);
            rule.sizeDelta = new Vector2(2f, bottom - TopY);
        }

        private static async UniTaskVoid LoadImage(Row c, SteamWorkshopItem it)
        {
            int ticket = ++c.ticket;
            if (string.IsNullOrEmpty(it.PreviewURL)) return;
            Sprite s = null;
            try { s = await it.GetPreview(); } catch { }
            if (ticket != c.ticket || c.item != it || s == null || c.img == null) return;
            c.img.sprite = s;
            c.img.GetComponent<AspectRatioFitter>().aspectRatio = s.rect.height > 0 ? s.rect.width / s.rect.height : 16f / 9f;
            c.img.gameObject.SetActive(true);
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
                selDesc.text = "";
                return;
            }
            var tags = (it.Tags ?? Array.Empty<string>()).Where(s => !string.IsNullOrWhiteSpace(s));
            float y = Lines(selTitle, MissionsScreen.Esc((it.Name ?? "").ToUpperInvariant()), Pad, Pad + ImgH + Gap, DetailIn);
            selBy.rectTransform.anchoredPosition = new Vector2(Pad, -y);
            y = Lines(selTags, MissionsScreen.Esc(string.Join(" · ", tags)), Pad, y + FactH, DetailIn) + Gap;
            descLine.rectTransform.anchoredPosition = new Vector2(Pad, -y);
            descTop = y + 2f + Gap;

            string desc = BbCode.Replace(it.Description ?? "", "").Replace("\r", "").Trim();
            selDesc.color = desc.Length > 0 ? S.Body : S.Dim;
            descContent.sizeDelta = new Vector2(DetailIn, Lines(selDesc, desc.Length > 0 ? MissionsScreen.Esc(desc) : "No description.", 0, 0, DetailIn));
            descContent.anchoredPosition = Vector2.zero;
            placed = false;

            if (!string.IsNullOrEmpty(it.PreviewURL))
            {
                selCancel = new CancellationTokenSource();
                LoadSelImage(it, selCancel.Token).Forget();
            }
        }

        private static float descTop;           // where the description starts
        private static bool placed, placedForDl; // the panel's lower part, with or without a download

        /// <summary>The description, the download under it and the buttons: the panel is as tall as they need, then the description scrolls.</summary>
        private static void PlaceDetail(bool downloads)
        {
            if (placed && placedForDl == downloads) return;
            placed = true;
            placedForDl = downloads;
            float under = Gap + (downloads ? ProgressH + Gap : 0f) + ButtonH + Pad;
            float view = PanelFit.Height(descContent.sizeDelta.y, Mathf.Min(PanelMost, GoY - Edge - PanelY) - descTop - under);
            MoveScroller(descScroll, Pad, descTop, DetailIn, view);
            float y = descTop + view + Gap;
            progressRow.gameObject.SetActive(downloads);
            progressRow.anchoredPosition = new Vector2(Pad, -y);
            if (downloads) y += ProgressH + Gap;
            foreach (H.SBtn b in new[] { steamPageB, localB, updateB }) b.rt.anchoredPosition = new Vector2(b.rt.anchoredPosition.x, -y);
            detail.sizeDelta = new Vector2(DetailW, y + ButtonH + Pad);
        }

        private static async UniTaskVoid LoadSelImage(SteamWorkshopItem it, CancellationToken token)
        {
            Sprite s = null;
            try { s = await it.GetPreview(token); } catch { }
            if (token.IsCancellationRequested || selected != it || s == null) return;
            selImg.sprite = s;
            selFit.aspectRatio = s.rect.height > 0 ? s.rect.width / s.rect.height : 16f / 9f;
            selImg.gameObject.SetActive(true);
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
                        Say("Unsubscribed: " + it.Name);
                    }
                    else
                    {
                        downloading = new Progress();
                        downloadingItem = it;
                        await Steam().DownloadItem(it, downloading);
                        Say("Subscribed: " + it.Name + (kind == 0 ? ". It is in Missions, under Workshop." : ""));
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Workshop: {(it.Subscribed ? "unsubscribe" : "subscribe")} failed: {e.Message}");
                    Say("Steam didn't accept that. Try again.");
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
                    Say("Subscribed items updated.");
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Workshop: update all failed: {e.Message}"); }
                finally { updatingAll = false; }
            });
        }

        private static void Say(string s)
        {
            notice = s;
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
            if (prefab == null || !SteamReady()) { Say("The game's upload window isn't available."); return; }
            if (updateItem != null)
            {
                string error = null;
                if (!updateItem.TryGetModType(out ModType mt) || !mt.TryGetLocalItem(updateItem, out var _, out error))
                {
                    Say("Can't update: " + (error ?? "unknown type"));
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

        private static bool lastQuerying;

        private static void Paint()
        {
            for (int i = 0; i < kindRows.Count; i++) kindRows[i].Paint(i == kind);
            for (int i = 0; i < orderRows.Count; i++) orderRows[i].Paint((int)order == i);
            bool say = Time.unscaledTime < noticeUntil;
            Ui.SetText(head, say ? MissionsScreen.Esc(notice) : headText);
            head.color = say ? S.Gold : S.Dim;

            H.Paint(refreshB, !querying);
            Ui.SetText(updateAllB.label, updatingAll ? "UPDATING…" : updateAllNeeded ? "UPDATE ALL" : "ALL UP TO DATE");
            H.Paint(updateAllB, updateAllNeeded && !updatingAll);
            H.Paint(openPageB, true);
            H.Paint(prevB, page > 1 && !querying);
            H.Paint(nextB, morePages && !querying);

            foreach (Row r in rows)
            {
                if (r.item == null) continue;
                bool on = r.item == selected;
                r.bg.color = on ? S.Picked : r.hit.hover ? S.Hover : Color.clear;
                r.bar.enabled = on;
                r.title.color = on ? S.Gold : S.White;
                r.sub.enabled = r.item.Subscribed;
                Ui.SetText(r.owner, MissionsScreen.Esc(r.item.OwnerName ?? "")); // Steam tells it later
            }

            bool has = selected != null;
            if (detail.gameObject.activeSelf != has) detail.gameObject.SetActive(has);
            bool sub = has && selected.Subscribed;
            if (has) PaintDetail(sub);

            // SUBSCRIBE › (gold) or UNSUBSCRIBE, UPLOAD left of it
            bool downloads = busy && downloadingItem == selected, showSub = !has || !sub || downloads;
            if (subB.rt.gameObject.activeSelf != showSub) subB.rt.gameObject.SetActive(showSub);
            if (unsubB.rt.gameObject.activeSelf == showSub) unsubB.rt.gameObject.SetActive(!showSub);
            H.Relabel(subB, downloads ? "DOWNLOADING…" : "SUBSCRIBE ›");
            H.Paint(subB, has && !busy && SteamReady());
            H.Paint(unsubB, has && !busy);
            H.Paint(uploadB, gamePopup == null && SteamReady());
            PlaceGo(subB, unsubB, uploadB);
            keys.Paint();

            if (querying != lastQuerying) { lastQuerying = querying; Relayout(); }
        }

        private static void PaintDetail(bool subscribed)
        {
            Ui.SetText(selBy, string.IsNullOrEmpty(selected.OwnerName) ? "" : "By " + MissionsScreen.Esc(selected.OwnerName));
            bool downloads = downloading != null && downloadingItem == selected;
            PlaceDetail(downloads);
            if (downloads)
            {
                float v = Mathf.Clamp01(float.IsNaN(downloading.value) ? 0f : downloading.value);
                progressFill.sizeDelta = new Vector2(DetailIn * v, 6f);
                Ui.SetText(progressPct, $"{Mathf.RoundToInt(v * 100)}%");
            }

            bool local = subscribed && !string.IsNullOrEmpty(selected.ContentPath), owner = false;
            try { owner = SteamReady() && selected.IsOwner(); } catch { }
            if (localB.rt.gameObject.activeSelf != local) localB.rt.gameObject.SetActive(local);
            if (updateB.rt.gameObject.activeSelf != owner) updateB.rt.gameObject.SetActive(owner);
            float x = Pad;
            foreach (H.SBtn b in new[] { steamPageB, localB, updateB })
            {
                if (!b.rt.gameObject.activeSelf) continue;
                b.rt.anchoredPosition = new Vector2(x, b.rt.anchoredPosition.y);
                x += b.rt.sizeDelta.x + Gap;
            }
            H.Paint(steamPageB, true);
            H.Paint(localB, true);
            H.Paint(updateB, gamePopup == null);
        }
    }
}
