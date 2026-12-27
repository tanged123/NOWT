using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The weapon picker's layout. It shows what LoadoutPicker has put in words (cards, stations, entries, info, totals)
    /// and calls it back when something is clicked; it knows nothing of the game.
    /// </summary>
    internal static partial class LoadoutPicker
    {
        private const float Pad = 26f, Gap = 26f, Top = 74f, FootH = 130f, LblH = 30f;
        private const float CardH = 80f, CardGap = 8f, StationH = 64f, StationGap = 7f, RowH = 52f, SearchH = 54f, HeadH = 38f;

        private sealed class Card { public string Name, Summary, Price; public bool Warn, On, Mine, Sure; }
        private sealed class Station { public string Name, Weapon; public bool Bare, On, Pair; }
        private sealed class Entry { public string Name, Qty, Price, Why; public bool On, None; }

        private static readonly List<Card> cards = new List<Card>();
        private static readonly List<Station> stations = new List<Station>();
        private static readonly List<Entry> entries = new List<Entry>();
        private static readonly List<(string label, string value)> info = new List<(string label, string value)>();
        private static readonly string[] totals = new string[4];
        private static string pushLabel = "", infoName = "", note = "";
        private static bool noteBad, blockedStation;
        private static int weaponCount;
        private static int hovered = -1; // the entry under the pointer

        private sealed class CardView { public RectTransform Root; public Neon Neon; public TextMeshProUGUI Name, Summary, Price; public H.SBtn Delete; public Hit Hit; }
        private sealed class StationView { public RectTransform Root; public Neon Neon; public TextMeshProUGUI Name, Weapon; public H.SBtn Split; public Hit Hit; }
        private sealed class EntryView { public RectTransform Root; public Image Back, Bar; public TextMeshProUGUI Name, Why, Qty, Price; public Hit Hit; public int At; }
        private sealed class DotView { public RectTransform Root; public Image Disc; public int Station; }

        private static GameObject root;
        private static RectTransform panel, cardContent, stationContent, entryContent, outlineBox, pictureBox;
        private static ScrollRect entryScroll;
        private static RawImage outlineView, picture;
        private static Image pictureIcon;
        private static TMP_InputField search, saveName;
        private static TextMeshProUGUI noteLabel, infoTitle, pushTitle, entriesNote, cardsNote;
        private static readonly TextMeshProUGUI[] totalValues = new TextMeshProUGUI[4], infoLabels = new TextMeshProUGUI[5], infoValues = new TextMeshProUGUI[5];
        private static H.SBtn save, done, close;
        private static float leftW, rightW, outlineSide, qtyX, priceX, priceW;
        private static readonly List<CardView> cardViews = new List<CardView>();
        private static readonly List<StationView> stationViews = new List<StationView>();
        private static readonly List<EntryView> entryViews = new List<EntryView>();
        private static readonly List<DotView> dots = new List<DotView>();

        private static void Build(Vector2 size)
        {
            if (panel != null) Object.Destroy(panel.gameObject);
            cardViews.Clear(); stationViews.Clear(); entryViews.Clear(); dots.Clear();
            builtSize = size;
            float w = size.x, h = size.y, foot = h - FootH, tall = foot - Top - 18f;
            leftW = Mathf.Min(428f, w * 0.3f);
            rightW = w - 2f * Pad - Gap - leftW;
            priceW = Mathf.Min(200f, rightW * 0.2f);
            priceX = rightW - 16f - priceW;
            qtyX = priceX - Mathf.Min(114f, rightW * 0.14f);
            panel = H.SBox(root.transform, "Panel", 0, 0, w, h, 26f, 26f);
            panel.GetComponent<Image>().raycastTarget = true;

            var title = S.Label(panel, "Title", Fc.Wide, 23, S.White, Pad, 18, 200, 34, 0.05f);
            title.text = "LOADOUT";
            float after = Pad + S.Width(title) + 24f, half = (w - after - 100f) * 0.5f;
            H.Cut(panel, "Aircraft", Fc.Text, 25, S.Body, after, 18, half, 34).text = AircraftName();
            noteLabel = H.Cut(panel, "Note", Fc.Text, 23, S.Gold, after + half + 10f, 18, half - 10f, 34, TextAlignmentOptions.MidlineRight);
            close = H.MakeBtn(panel, "Close", w - Pad - 42f, 14, 42, "×", false, CloseByPlayer, 42f, 20f, 0f);

            // left: whole loadouts, the aircraft with its stations, the stations by name
            float y = Top, cardsH = Mathf.Min(4f * (CardH + CardGap) - CardGap, tall * 0.31f), outlineH = Mathf.Min(356f, tall * 0.3f);
            H.ShrinkToFit(H.Lbl(panel, "READY-MADE AND SAVED", Pad, y, leftW), 12f);
            y += LblH;
            H.Scroller(panel, "Cards", Pad, y, leftW, cardsH, out cardContent, Pad + leftW + 6f);
            cardsNote = S.Label(panel, "NoCards", Fc.Text, 23, S.Body, Pad, y, leftW, 40);
            y += cardsH + 16f;
            H.Lbl(panel, "ON THE AIRCRAFT", Pad, y, leftW);
            y += LblH;
            outlineBox = MenuKit.Box(panel, "Outline", Pad, y, leftW, outlineH, S.Inset).rectTransform;
            S.Outline(outlineBox, S.Line);
            outlineSide = Mathf.Min(leftW, outlineH) - 20f;
            outlineView = MenuKit.TL(outlineBox, "View", (leftW - outlineSide) / 2f, (outlineH - outlineSide) / 2f, outlineSide, outlineSide).gameObject.AddComponent<RawImage>();
            outlineView.raycastTarget = false;
            ShowOutline(outline);
            y += outlineH + 14f;
            H.Scroller(panel, "Stations", Pad, y, leftW, foot - 14f - y, out stationContent, Pad + leftW + 6f);

            // right: the weapons for the selected station, and the one under the pointer
            float x = Pad + leftW + Gap, infoH = Mathf.Min(376f, tall * 0.34f);
            y = Top;
            search = H.SearchField(panel, "Search", x, y, rightW, SearchH, "Search weapons", 23f);
            search.SetTextWithoutNotify(query);
            search.onValueChanged.AddListener(Search);
            y += SearchH + 6f;
            H.Lbl(panel, "WEAPON", x + 16f, y + 7f);
            H.Lbl(panel, "QTY", x + qtyX, y + 7f, 100f, TextAlignmentOptions.Center);
            H.Lbl(panel, "VALUE", x + priceX, y + 7f, priceW, TextAlignmentOptions.MidlineRight);
            y += HeadH;
            float listH = foot - 14f - infoH - 14f - y;
            entryScroll = H.Scroller(panel, "Entries", x, y, rightW, listH, out entryContent, x + rightW + 6f);
            entriesNote = S.Label(panel, "NoEntries", Fc.Text, 24, S.Body, x + 16f, y, rightW - 32f, RowH);
            for (int i = 0; i < Mathf.CeilToInt(listH / RowH) + 1; i++) entryViews.Add(MakeEntry(i));
            BuildInfo(x, foot - 14f - infoH, infoH);

            NeonRule.Add(panel, Pad, foot, w - 2f * Pad);
            BuildFoot(w, foot);
        }

        private static void BuildInfo(float x, float y, float h)
        {
            RectTransform box = MenuKit.Box(panel, "Info", x, y, rightW, h, WeaponTurntable.Backdrop).rectTransform;
            box.gameObject.AddComponent<RectMask2D>();
            const float textW = 240f;
            pictureBox = MenuKit.TL(box, "Picture", textW, 2f, rightW - textW - 2f, h - 4f);
            picture = pictureBox.gameObject.AddComponent<RawImage>();
            picture.enabled = false;
            MenuKit.Hit(picture, null).drag = e => WeaponTurntable.Turn(e.delta.x);
            pictureIcon = MenuKit.Box(pictureBox, "Icon", (rightW - textW) * 0.25f, h * 0.25f, (rightW - textW) * 0.5f, h * 0.5f, MenuKit.A(S.White, 0.75f));
            pictureIcon.preserveAspect = true;
            pictureIcon.enabled = false;
            infoTitle = H.Cut(box, "Name", Fc.TextMedium, 28, S.White, 20, 14, rightW - 40f, 40);
            float pitch = Mathf.Min(58f, (h - 66f) / infoLabels.Length);
            for (int i = 0; i < infoLabels.Length; i++)
            {
                bool low = pitch < 50f; // little room: label and value on one line
                infoLabels[i] = S.Label(box, "L" + i, Fc.Wide, 14, S.Dim, 20, 62f + i * pitch, textW, low ? pitch : 22f, 0.08f);
                infoValues[i] = H.Cut(box, "V" + i, Fc.TextMedium, low ? 21 : 25, S.White, low ? 150f : 20f, 62f + i * pitch + (low ? 0f : 22f), low ? 110f : textW - 30f, low ? pitch : 34f);
            }
            S.Outline(box, S.Line);
            DrawInfo();
        }

        private static void BuildFoot(float w, float foot)
        {
            const float bh = 58f;
            float by = foot + 36f, doneW = Mathf.Min(166f, w * 0.12f), saveW = Mathf.Min(128f, w * 0.1f);
            float doneX = w - Pad - doneW, saveX = doneX - 14f - saveW, nameW = Mathf.Min(460f, w * 0.26f), nameX = saveX - 14f - nameW;
            done = H.MakeBtn(panel, "Done", doneX, by, bh, "DONE", true, CloseByPlayer, doneW, 16f, 0.06f);
            save = H.MakeBtn(panel, "Save", saveX, by, bh, "SAVE", false, () => Save(saveName.text), saveW, 16f, 0.06f);
            saveName = H.SearchField(panel, "SaveName", nameX, by, nameW, bh, "Name this loadout", 23f, magnifier: false);
            saveName.characterLimit = 40;
            saveName.onSubmit.AddListener(Save);
            string[] labels = { "WEAPONS", "LOAD", "T/W", "RADAR SIGNATURE" };
            float[] shares = { 0.21f, 0.22f, 0.27f, 0.3f };
            float x = Pad, room = nameX - 16f - Pad;
            for (int i = 0; i < labels.Length; i++)
            {
                float cw = room * shares[i];
                TextMeshProUGUI l = S.Label(panel, "TL" + i, Fc.Wide, 14, S.Dim, x, foot + 30f, cw - 12f, 24, 0.06f);
                H.ShrinkToFit(l, 9f);
                l.text = labels[i];
                if (i == 2) pushTitle = l;
                totalValues[i] = H.Cut(panel, "TV" + i, Fc.TextMedium, 28, S.White, x, foot + 58f, cw - 12f, 38);
                H.ShrinkToFit(totalValues[i], 18f);
                x += cw;
            }
        }

        private static CardView MakeCard(int i)
        {
            var c = new CardView { Root = H.SBox(cardContent, "Card" + i, 1, i * (CardH + CardGap), leftW - 2f, CardH) };
            c.Neon = H.NeonOf(c.Root);
            c.Hit = MenuKit.Hit(c.Root.GetComponent<Image>(), () => PickCard(i));
            c.Name = H.Cut(c.Root, "Name", Fc.TextMedium, 25, S.White, 16, 6, leftW - 150f, 38);
            H.ShrinkToFit(c.Name, 18f);
            c.Price = S.Label(c.Root, "Price", Fc.Text, 23, S.Body, leftW - 134f, 6, 116, 38, 0f, TextAlignmentOptions.MidlineRight);
            c.Summary = H.Cut(c.Root, "Summary", Fc.Text, 20, S.Dim, 16, 42, leftW - 34f, 30);
            c.Delete = H.MakeBtn(c.Root, "Delete", leftW - 118f, 8, 34, "DELETE", false, () => DeleteCard(i), 104f, 12f, 0.06f);
            return c;
        }

        private static StationView MakeStation(int i)
        {
            var s = new StationView { Root = H.SBox(stationContent, "Station" + i, 1, i * (StationH + StationGap), leftW - 2f, StationH) };
            s.Neon = H.NeonOf(s.Root);
            s.Hit = MenuKit.Hit(s.Root.GetComponent<Image>(), () => PickStation(i));
            s.Name = S.Label(s.Root, "Name", Fc.Wide, 13, S.Dim, 14, 3, leftW - 30f, 24, 0.06f);
            s.Name.overflowMode = TextOverflowModes.Ellipsis;
            s.Weapon = H.Cut(s.Root, "Weapon", Fc.TextMedium, 24, S.White, 14, 26, leftW - 30f, 34);
            H.ShrinkToFit(s.Weapon, 17f);
            s.Split = H.MakeBtn(s.Root, "Split", leftW - 88f, 6, 26, "SPLIT", false, () => SplitStation(i), 76f, 11f, 0.06f);
            return s;
        }

        private static EntryView MakeEntry(int i)
        {
            var r = new EntryView { Back = MenuKit.Box(entryContent, "Entry" + i, 0, 0, rightW, RowH, Color.clear) };
            r.Root = r.Back.rectTransform;
            MenuKit.Box(r.Root, "Line", 0, RowH - 1f, rightW, 1, S.Hover);
            r.Bar = MenuKit.Box(r.Root, "Bar", 0, 0, 4, RowH, S.Gold);
            r.Name = H.Cut(r.Root, "Name", Fc.TextMedium, 25, S.White, 16, 0, 10, RowH);
            r.Why = H.Cut(r.Root, "Why", Fc.Text, 21, S.Red, 16, 0, 10, RowH);
            r.Qty = S.Label(r.Root, "Qty", Fc.TextMedium, 24, S.White, qtyX, 0, 100, RowH, 0f, TextAlignmentOptions.Center);
            r.Price = S.Label(r.Root, "Price", Fc.TextMedium, 24, S.White, priceX, 0, priceW, RowH, 0f, TextAlignmentOptions.MidlineRight);
            r.Hit = MenuKit.Hit(r.Back, () => PickEntry(r.At));
            return r;
        }

        private static DotView MakeDot()
        {
            const float reach = 28f; // easier to hit than to see
            Image area = MenuKit.Box(outlineView.transform, "Dot", 0, 0, reach, reach, Color.clear);
            var d = new DotView { Root = area.rectTransform, Disc = MenuKit.Box(area.transform, "Disc", 0, 0, 10, 10, S.White) };
            d.Disc.sprite = Ui.Disc;
            MenuKit.Hit(area, () => PickStation(d.Station));
            return d;
        }

        // ---------- drawing ----------

        private static void Draw()
        {
            Ui.SetText(noteLabel, note);
            noteLabel.color = noteBad ? S.Red : S.Gold;
            DrawCards();
            DrawStations();
            DrawEntries();
            for (int i = 0; i < totals.Length; i++) Ui.SetText(totalValues[i], totals[i]);
            Ui.SetText(pushTitle, pushLabel);
            H.Paint(save, !string.IsNullOrWhiteSpace(saveName.text));
            H.Paint(done, true);
            H.Paint(close, true);
        }

        private static void Show(Component c, bool on)
        {
            if (c.gameObject.activeSelf != on) c.gameObject.SetActive(on);
        }

        private static void DrawCards()
        {
            Ui.SetText(cardsNote, cards.Count == 0 ? "None yet. Name one below to save it." : "");
            cardContent.sizeDelta = new Vector2(leftW, cards.Count * (CardH + CardGap) - CardGap);
            while (cardViews.Count < cards.Count) cardViews.Add(MakeCard(cardViews.Count));
            for (int i = 0; i < cardViews.Count; i++)
            {
                CardView v = cardViews[i];
                Show(v.Root, i < cards.Count);
                if (i >= cards.Count) continue;
                Card c = cards[i];
                bool hover = v.Hit.hover || v.Delete.hit.hover, delete = c.Mine && (hover || c.Sure);
                Ui.SetText(v.Name, c.Name);
                Ui.SetText(v.Price, c.Price);
                Ui.SetText(v.Summary, c.Summary);
                v.Name.color = c.On ? S.Gold : S.White;
                v.Summary.color = c.Warn ? S.Red : S.Dim;
                v.Neon.SetGold(c.On);
                v.Neon.SetFill(c.On ? S.Picked : hover ? S.Hover : S.BoxBg);
                Show(v.Price, !delete);
                Show(v.Delete.rt, delete);
                if (!delete) continue;
                Ui.SetText(v.Delete.label, c.Sure ? "SURE?" : "DELETE");
                v.Delete.tubeOverride = c.Sure ? S.Red : (Color?)null;
                H.Paint(v.Delete, true);
            }
        }

        private static void DrawStations()
        {
            stationContent.sizeDelta = new Vector2(leftW, stations.Count * (StationH + StationGap) - StationGap);
            while (stationViews.Count < stations.Count) stationViews.Add(MakeStation(stationViews.Count));
            int used = 0;
            for (int i = 0; i < stationViews.Count; i++)
            {
                StationView v = stationViews[i];
                Show(v.Root, i < stations.Count);
                if (i >= stations.Count) continue;
                Station s = stations[i];
                bool hover = v.Hit.hover || v.Split.hit.hover, canSplit = s.Pair && (hover || s.On);
                Ui.SetText(v.Name, s.Name);
                Ui.SetText(v.Weapon, s.Weapon);
                v.Name.color = s.On ? S.Gold : S.Dim;
                v.Weapon.color = s.Bare ? S.Dim : S.White;
                v.Neon.SetGold(s.On);
                v.Neon.SetFill(s.On ? S.Picked : hover ? S.Hover : S.BoxBg);
                v.Name.rectTransform.sizeDelta = new Vector2(leftW - (canSplit ? 114f : 30f), 24f);
                Show(v.Split.rt, canSplit);
                if (canSplit) H.Paint(v.Split, true);
                foreach (Vector2 at in Points(i))
                {
                    if (used == dots.Count) dots.Add(MakeDot());
                    DotView d = dots[used++];
                    d.Station = i;
                    Show(d.Root, true);
                    float r = d.Root.sizeDelta.x, size = s.On ? 15f : hover ? 13f : 10f;
                    MenuKit.Move(d.Root, at.x * outlineSide - r / 2f, at.y * outlineSide - r / 2f, r, r);
                    MenuKit.Move(d.Disc.rectTransform, (r - size) / 2f, (r - size) / 2f, size, size);
                    d.Disc.color = s.On ? S.Gold : S.White;
                }
            }
            for (int i = used; i < dots.Count; i++) Show(dots[i].Root, false);
        }

        private static void DrawEntries()
        {
            ((TextMeshProUGUI)search.placeholder).text = weaponCount == 1 ? "Search 1 weapon" : $"Search {weaponCount} weapons";
            Ui.SetText(entriesNote, entries.Count > 0 ? "" : blockedStation ? "Empty the station that blocks this one to use it." : "No weapon has that in its name.");
            entryContent.sizeDelta = new Vector2(rightW, entries.Count * RowH);
            int first = Mathf.Max(0, Mathf.FloorToInt(entryContent.anchoredPosition.y / RowH));
            hovered = -1;
            for (int i = 0; i < entryViews.Count; i++)
            {
                EntryView v = entryViews[i];
                v.At = first + i;
                Show(v.Root, v.At < entries.Count);
                if (v.At >= entries.Count) continue;
                Entry e = entries[v.At];
                v.Root.anchoredPosition = new Vector2(0f, -v.At * RowH);
                bool can = e.Why.Length == 0;
                if (v.Hit.hover) hovered = v.At;
                Ui.SetText(v.Name, e.Name);
                Ui.SetText(v.Qty, e.Qty);
                Ui.SetText(v.Price, e.Price);
                Ui.SetText(v.Why, e.Why);
                float most = qtyX - 16f, nameW = can ? most : Mathf.Min(S.Width(v.Name) + 4f, most * 0.6f);
                v.Name.rectTransform.sizeDelta = new Vector2(nameW, RowH);
                MenuKit.Move(v.Why.rectTransform, 16f + nameW + 16f, 0, most - nameW - 16f, RowH);
                v.Name.color = v.Qty.color = v.Price.color = e.On ? S.Gold : can && !e.None ? S.White : S.Dim;
                v.Bar.enabled = e.On;
                v.Back.color = e.On ? MenuKit.A(S.Gold, 0.14f) : v.Hit.hover ? S.Hover : Color.clear;
            }
        }

        private static void DrawInfo()
        {
            Ui.SetText(infoTitle, infoName);
            for (int i = 0; i < infoLabels.Length; i++)
            {
                Ui.SetText(infoLabels[i], i < info.Count ? info[i].label : "");
                Ui.SetText(infoValues[i], i < info.Count ? info[i].value : "");
            }
        }

        private static void ShowPicture(Texture film, Sprite icon)
        {
            picture.texture = film;
            picture.enabled = film != null;
            pictureIcon.sprite = icon;
            pictureIcon.enabled = icon != null;
        }

        private static void ShowOutline(Texture drawing)
        {
            if (outlineView == null) return;
            outlineView.texture = drawing;
            outlineView.enabled = drawing != null;
        }

        /// <summary>Starts the list at the weapon the station carries.</summary>
        private static void ScrollToFitted()
        {
            entryScroll.StopMovement();
            float most = Mathf.Max(0f, entries.Count * RowH - entryScroll.viewport.sizeDelta.y);
            entryContent.sizeDelta = new Vector2(rightW, entries.Count * RowH);
            entryContent.anchoredPosition = new Vector2(0f, Mathf.Clamp((entries.FindIndex(e => e.On) - 3) * RowH, 0f, most));
        }

        private static void ClearSearch() => search.SetTextWithoutNotify("");

        private static void ClearName() => saveName.text = "";
    }
}
