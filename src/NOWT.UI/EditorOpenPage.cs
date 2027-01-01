using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.ConvertVersions;
using NuclearOption.SceneLoading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// A mission to open in the editor: the list at the left with the game's three groups, the picked one at the right.
    /// A mission that has autosaves or other saves beside it opens them under its row, as the game's list does.
    /// </summary>
    internal sealed class EditorOpenPage : EditorPage
    {
        private const float W = 1120f, In = W - 2f * Pad, WordsY = Pad + ButtonH + 14f, RowsY = WordsY + ChipH + 14f;
        private const float RowsX = Pad - ListWord.Side, RowW = In + 2f * ListWord.Side, Side = ListWord.Side, SetIn = 36f, EmptyH = 220f;
        private const float DetailW = 800f, DetailIn = DetailW - 2f * Pad, PictureH = 404f, KeyW = 200f;

        private sealed class Group { public string name; public MissionGroup of; public bool newest; public ListWord word; }

        /// <summary>A mission, or one of the other saves beside it.</summary>
        private sealed class Entry
        {
            public MissionFileInfo file;
            public Entry under;
            public List<Entry> saves;
            /// <summary>When the mission's own file was saved; <see cref="latest"/> counts its other saves too.</summary>
            public DateTime? saved, latest;
            public string Id => file.key.Name + "|" + file.key.Key;
            public string Title => under != null ? EditorText.Save(file.key.Key) : file.key.Name;
        }

        private sealed class Row
        {
            public RectTransform rt;
            public Plate plate;
            public TextMeshProUGUI name, more, date;
            public LineMark closed, open;
            public Hit hit, arrow;
            public Entry entry;
        }

        private Group[] groups;
        private int group;
        private string query = "";
        private bool dirty;
        private readonly List<Entry> missions = new List<Entry>(), shown = new List<Entry>();
        private Entry selected;
        private string selectedId, openId; // kept when the list is read again

        private RectTransform box, rowsAt, detail, descriptionAt;
        private ScrollRect scroll, descriptionScroll;
        private TMP_InputField search;
        private ListWord sort;
        private TextMeshProUGUI emptyTitle, emptyText, mapNote, title, saveName, description;
        private Image picture;
        private AspectRatioFitter pictureFit;
        private readonly List<Row> rows = new List<Row>();
        private readonly TextMeshProUGUI[] factKeys = new TextMeshProUGUI[4], facts = new TextMeshProUGUI[4];

        public override string Name => "Open";
        public override string GoText => "OPEN MISSION";
        public override bool CanGo => selected != null && error == null;
        public override bool Folder => true;
        public override TMP_InputField Field => search;

        // ---------- build ----------

        public override void Build(RectTransform t)
        {
            rows.Clear();
            if (groups == null)
            {
                MissionGroup.Init();
                groups = new[]
                {
                    new Group { name = "Your missions", of = MissionGroup.User, newest = true },
                    new Group { name = "Built in", of = MissionGroup.BuiltIn },
                    new Group { name = "Free flight", of = MissionGroup.Default }
                };
            }

            box = Panel(t, "List", Edge, PanelY, W, 200f);
            search = H.SearchField(box, "Search", Pad, Pad, In, ButtonH, "Search missions", Reading, clear: true);
            search.onValueChanged.AddListener(s => { query = s ?? ""; dirty = true; });
            search.text = query;
            float x = RowsX;
            foreach (Group g in groups)
            {
                int n = Array.IndexOf(groups, g);
                g.word = new ListWord(box, "Group", () => PickGroup(n));
                float w = g.word.Say(g.name);
                g.word.Place(x, WordsY, w);
                x += w;
            }
            sort = new ListWord(box, "Sort", () => { groups[group].newest = !groups[group].newest; dirty = true; });
            scroll = Scroller(box, "Rows", RowsX, RowsY, RowW, 100f, out rowsAt);
            emptyTitle = S.Label(box, "EmptyTitle", Fc.Text, Reading, S.Body, Pad, RowsY, In, RowH);
            emptyText = S.Label(box, "EmptyText", Fc.Text, 30f, S.Dim, Pad, RowsY + RowH, In, EmptyH - RowH, 0f, TextAlignmentOptions.TopLeft);
            emptyText.enableWordWrapping = true;

            detail = Panel(t, "Detail", ScreenW - Edge - DetailW, PanelY, DetailW, 200f);
            Image frame = MenuKit.Box(detail, "Frame", Pad, Pad, DetailIn, PictureH, S.Inset);
            frame.gameObject.AddComponent<RectMask2D>();
            mapNote = S.Label(frame.transform, "Map", Fc.TextMedium, 60f, S.Faint, 0, 0, DetailIn, PictureH, 0f, TextAlignmentOptions.Center);
            picture = Ui.Image(frame.transform, "Picture", Color.white);
            picture.raycastTarget = false;
            RectTransform p = picture.rectTransform;
            p.anchorMin = p.anchorMax = p.pivot = new Vector2(0.5f, 0.5f);
            p.anchoredPosition = Vector2.zero;
            pictureFit = picture.gameObject.AddComponent<AspectRatioFitter>();
            pictureFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            title = S.Label(detail, "Name", Fc.TextMedium, 44f, S.White, Pad, 0, DetailIn, 40f, 0f, TextAlignmentOptions.TopLeft);
            saveName = S.Label(detail, "Save", Fc.Text, Reading, S.Dim, Pad, 0, DetailIn, 40f, 0f, TextAlignmentOptions.TopLeft);
            for (int i = 0; i < facts.Length; i++)
            {
                factKeys[i] = S.Label(detail, "FactK", Fc.Text, Reading, S.Dim, Pad, 0, KeyW, FactH);
                facts[i] = H.Cut(detail, "FactV", Fc.TextMedium, Reading, S.White, Pad + KeyW, 0, DetailIn - KeyW, FactH, TextAlignmentOptions.MidlineRight);
                H.ShrinkToFit(facts[i], 22f);
            }
            descriptionScroll = Scroller(detail, "Description", Pad, 0, DetailIn, 100f, out descriptionAt);
            description = S.Label(descriptionAt, "Text", Fc.Text, 30f, S.Body, 0, 0, DetailIn, 10f, 0f, TextAlignmentOptions.TopLeft);
        }

        // ---------- what it lists ----------

        public override void Enter() => Read();

        private void PickGroup(int to)
        {
            if (to == group) return;
            group = to;
            rowsAt.anchoredPosition = Vector2.zero;
            Read();
        }

        private void Read()
        {
            missions.Clear();
            try
            {
                foreach (MissionKey key in groups[group].of.GetMissions().ToList())
                {
                    MissionFileInfo file = MissionSaveLoad.GetFileInfo(key);
                    var e = new Entry { file = file, saved = file.FileLastEdit, latest = file.LastEdit };
                    if (file.HasExtraSaves)
                        e.saves = file.SubItems.Select(s => new Entry { file = s, under = e, saved = s.LastEdit, latest = s.LastEdit })
                            .OrderByDescending(s => s.saved ?? DateTime.MinValue).ToList();
                    missions.Add(e);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Mission editor: could not list '{groups[group].name}': {e.Message}"); }
            selected = null; // read from disk again
            dirty = true;
        }

        private void LayOut()
        {
            dirty = false;
            bool newest = groups[group].newest;
            missions.Sort((a, b) => newest ? EditorText.NewestFirst(a.latest, a.Title, b.latest, b.Title)
                : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
            shown.Clear();
            foreach (Entry m in missions.Where(m => EditorText.Matches(m.Title, query)))
            {
                shown.Add(m);
                if (m.saves != null && m.Id == openId) shown.AddRange(m.saves);
            }

            bool dated = missions.Any(m => m.latest.HasValue);
            if (dated)
            {
                float w = sort.Say(newest ? "Newest first" : "By name");
                sort.Place(RowsX + RowW - w, WordsY, w);
            }
            else sort.Hide();

            while (rows.Count < shown.Count) rows.Add(MakeRow());
            DateTime now = DateTime.Now;
            for (int i = 0; i < rows.Count; i++)
            {
                bool use = i < shown.Count;
                rows[i].rt.gameObject.SetActive(use);
                rows[i].entry = use ? shown[i] : null;
                if (use) Fill(rows[i], i, now);
            }

            float h = shown.Count * RowH, view = PanelFit.Height(h, PanelMost - RowsY - Pad);
            rowsAt.sizeDelta = new Vector2(RowW, h);
            rowsAt.anchoredPosition = new Vector2(0f, Mathf.Clamp(rowsAt.anchoredPosition.y, 0f, h - view));
            MoveScroller(scroll, RowsX, RowsY, RowW, view);
            bool empty = shown.Count == 0;
            box.sizeDelta = new Vector2(W, RowsY + (empty ? EmptyH : view) + Pad);
            emptyTitle.gameObject.SetActive(empty);
            emptyText.gameObject.SetActive(empty);
            Ui.SetText(emptyTitle, missions.Count > 0 ? "No missions match" : "No missions of your own yet");
            Ui.SetText(emptyText, missions.Count > 0 ? "" : "Missions you save in the editor, and mission folders you copy into the missions folder, are listed here.");
            Select(shown.FirstOrDefault(e => e.Id == selectedId) ?? shown.FirstOrDefault());
        }

        private Row MakeRow()
        {
            var r = new Row { plate = SettingsScreen.NBox(rowsAt, "Row", 0, 0, RowW, RowH, Color.clear) };
            r.rt = r.plate.rectTransform;
            r.hit = MenuKit.Hit(r.plate, () => Click(r));
            r.name = H.Cut(r.rt, "Name", Fc.TextMedium, Reading, S.White, 0, 0, 10, RowH);
            r.more = S.Label(r.rt, "More", Fc.Text, Caption, S.Dim, 0, 0, 10, RowH);
            r.date = S.Label(r.rt, "Date", Fc.Text, Caption, S.Dim, 0, 0, 10, RowH, 0f, TextAlignmentOptions.MidlineRight);
            r.closed = LineMark.Chevron(r.rt, 0, 0, S.Dim, false, 1.5f);
            r.open = LineMark.Down(r.rt, 0, 0, S.Dim, 1.5f);
            r.arrow = MenuKit.Hit(MenuKit.Box(r.rt, "Saves", 0, 0, 10, RowH, Color.clear), () => Unfold(r.entry));
            return r;
        }

        /// <summary>The name gets the room that the date and the words about other saves leave.</summary>
        private void Fill(Row r, int at, DateTime now)
        {
            Entry e = r.entry;
            bool open = e.saves != null && e.Id == openId;
            r.rt.anchoredPosition = new Vector2(0f, -at * RowH);
            Ui.SetText(r.name, MissionsScreen.Esc(e.Title));
            Ui.SetText(r.more, EditorText.Saves(e.saves?.Count ?? 0));
            Ui.SetText(r.date, EditorText.Date(open ? e.saved : e.latest, now));
            float dateW = r.date.text.Length > 0 ? Mathf.Ceil(S.Width(r.date)) + 2f : 0f, end = RowW - Side - dateW;
            MenuKit.Move(r.date.rectTransform, end, 0, dateW, RowH);
            float x = Side + (e.under != null ? SetIn : 0f), arrowW = r.closed.rectTransform.sizeDelta.x;
            float moreW = e.saves != null ? Mathf.Ceil(S.Width(r.more)) + 2f : 0f, tail = e.saves != null ? 18f + moreW + 10f + arrowW : 0f;
            float nameW = Mathf.Min(Mathf.Ceil(S.Width(r.name)) + 2f, end - 24f - x - tail), moreX = x + nameW + 18f;
            MenuKit.Move(r.name.rectTransform, x, 0, nameW, RowH);
            MenuKit.Move(r.more.rectTransform, moreX, 0, moreW, RowH);
            r.closed.rectTransform.anchoredPosition = r.open.rectTransform.anchoredPosition = new Vector2(moreX + moreW + 10f, -(RowH - arrowW) / 2f);
            r.closed.gameObject.SetActive(e.saves != null && !open);
            r.open.gameObject.SetActive(open);
            r.arrow.gameObject.SetActive(e.saves != null);
            MenuKit.Move((RectTransform)r.arrow.transform, moreX - 9f, 0, moreW + arrowW + 28f, RowH);
        }

        private void Unfold(Entry e)
        {
            if (e == null) return;
            openId = openId == e.Id ? null : e.Id;
            if (openId == null && selected?.under == e) selectedId = e.Id;
            dirty = true;
        }

        private float lastClick;
        private Entry lastClicked;

        private void Click(Row r)
        {
            bool twice = r.entry == lastClicked && Time.unscaledTime - lastClick < 0.35f;
            lastClick = Time.unscaledTime;
            lastClicked = r.entry;
            Select(r.entry);
            if (twice && CanGo) Go();
        }

        public override void Step(int by)
        {
            if (shown.Count == 0) return;
            int at = (Math.Max(0, shown.IndexOf(selected)) + by + shown.Count) % shown.Count;
            Select(shown[at]);
            float top = at * RowH, room = scroll.viewport.sizeDelta.y;
            rowsAt.anchoredPosition = new Vector2(0f, Mathf.Clamp(Mathf.Clamp(rowsAt.anchoredPosition.y, top + RowH - room, top), 0f, Mathf.Max(0f, shown.Count * RowH - room)));
        }

        // ---------- the picked mission ----------

        private string error; // why it can't be opened
        private CancellationTokenSource pictureCancel;

        private void Select(Entry e)
        {
            if (e == selected && e != null) return;
            selected = e;
            selectedId = e?.Id;
            error = null;
            pictureCancel?.Cancel();
            picture.gameObject.SetActive(false);
            detail.gameObject.SetActive(e != null);
            if (e == null) return;

            bool read = MissionSaveLoad.QuickLoadOne(e.file.key, out MissionQuickLoad m, out string why);
            if (!read) error = string.IsNullOrEmpty(why) ? "This mission could not be read." : why;
            MapDetails map = null;
            bool known = read && GameScenes.Loader != null && GameScenes.Loader.TryResolveKey(m.MapKey, out map) && map != null;
            string mapName = known ? map.MapName : read ? m.MapKey.Path : "";
            Ui.SetText(mapNote, MissionsScreen.Esc(mapName));
            if (known && map.MapImage != null) ShowPicture(map.MapImage);

            float y = Lines(title, MissionsScreen.Esc(e.file.key.Name), Pad, Pad + PictureH + Gap, DetailIn);
            y = Lines(saveName, e.under != null ? MissionsScreen.Esc(e.Title) : "", Pad, y, DetailIn) + 8f;
            string[] keys = { "Map", "Players", "Saved", "Format" };
            string[] values =
            {
                mapName, read ? PlayersOf(m) : "", EditorText.Date(e.saved, DateTime.Now),
                !read ? "" : MissionVersion.GetString(m.JsonVersion) + (m.JsonVersion < MissionVersionUpgrade.LatestVersion ? ", older than the game's" : "")
            };
            for (int i = 0; i < facts.Length; i++)
            {
                bool use = !string.IsNullOrEmpty(values[i]);
                factKeys[i].gameObject.SetActive(use);
                facts[i].gameObject.SetActive(use);
                if (!use) continue;
                Ui.SetText(factKeys[i], keys[i]);
                Ui.SetText(facts[i], MissionsScreen.Esc(values[i]));
                factKeys[i].rectTransform.anchoredPosition = new Vector2(Pad, -y);
                facts[i].rectTransform.anchoredPosition = new Vector2(Pad + KeyW, -y);
                y += FactH;
            }
            descriptionY = y + 14f;
            about = read ? (m.missionSettings?.description ?? "").Replace("\r", "").Replace('\v', '\n').Trim() : "";
            Describe();

            pictureCancel = new CancellationTokenSource();
            LoadPicture(e.file.key, pictureCancel.Token).Forget();
        }

        private static string PlayersOf(MissionQuickLoad m)
        {
            switch (m.missionSettings?.PlayerModeEnum)
            {
                case PlayerMode.Singleplayer: return "Single player";
                case PlayerMode.Multiplayer: return "Multiplayer";
                case PlayerMode.SingleAndMultiplayer: return "Single player, multiplayer";
                default: return "";
            }
        }

        private float descriptionY;
        private string about;

        /// <summary>What the mission is about, or why it can't be opened. The panel is as tall as its text, up to a limit.</summary>
        private void Describe()
        {
            string text = error != null ? MissionsScreen.Esc(error) : about.Length > 0 ? MissionsScreen.Esc(about) : "No description.";
            description.color = error != null ? S.Red : about.Length > 0 ? S.Body : S.Dim;
            float h = Lines(description, text, 0, 0, DetailIn) + 4f, view = PanelFit.Height(h, PanelMost - descriptionY - Pad);
            descriptionAt.sizeDelta = new Vector2(DetailIn, h);
            descriptionAt.anchoredPosition = Vector2.zero;
            MoveScroller(descriptionScroll, Pad, descriptionY, DetailIn, view);
            detail.sizeDelta = new Vector2(DetailW, descriptionY + view + Pad);
        }

        private void ShowPicture(Sprite s)
        {
            picture.sprite = s;
            pictureFit.aspectRatio = s.rect.height > 0f ? s.rect.width / s.rect.height : 16f / 9f;
            picture.gameObject.SetActive(true);
        }

        /// <summary>The mission's own picture over its map's, if it has one.</summary>
        private async UniTaskVoid LoadPicture(MissionKey key, CancellationToken token)
        {
            Sprite s = null;
            try { s = await key.GetPreview(token); }
            catch (Exception) { /* none */ }
            if (s != null && !token.IsCancellationRequested && picture != null) ShowPicture(s);
        }

        public override void Draw()
        {
            if (dirty) LayOut();
            for (int i = 0; i < groups.Length; i++) groups[i].word.Paint(i == group);
            sort.Paint(false);
            foreach (Row r in rows)
            {
                if (r.entry == null) continue;
                r.plate.SetPicked(r.entry == selected);
                r.plate.SetFill(r.hit.hover ? S.Hover : Color.clear);
                r.more.color = r.closed.color = r.open.color = r.arrow.hover ? S.White : S.Dim;
            }
        }

        public override void Go()
        {
            if (selected == null) return;
            if (selected.file.key.TryLoad(out Mission mission, out string why) && mission != null) { EditorScreen.Start(mission); return; }
            error = string.IsNullOrEmpty(why) ? "This mission could not be loaded." : why;
            Plugin.Log.LogWarning($"Mission editor: {selected.file.key} failed to load: {error}");
            Describe();
        }
    }
}
