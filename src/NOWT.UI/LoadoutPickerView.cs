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
        private const float Pad = 20f, Gap = 20f, Top = PickerShape.Top, FootH = PickerShape.FootH, LblH = PickerShape.LabelH, Between = PickerShape.Between;
        private const float CardGap = PickerShape.CardGap, CardH = PickerShape.CardPitch - CardGap, StationGap = PickerShape.StationGap, StationH = PickerShape.StationPitch - StationGap;
        private const float RowH = PickerShape.RowH, SearchH = 42f, InfoH = PickerShape.InfoH, HeadH = PickerShape.HeadH;

        private sealed class Card { public string Name, Summary, Price; public bool Warn, On, Mine, Sure; }
        private sealed class Station { public string Name, Weapon; public bool Bare, On, Pair; }
        private sealed class Entry { public string Name, Qty, Price, Why; public bool On, None; }

        private static readonly List<Card> cards = new List<Card>();
        private static readonly List<Station> stations = new List<Station>();
        private static readonly List<Entry> entries = new List<Entry>();
        private static readonly List<(string label, string value)> info = new List<(string label, string value)>();
        private static readonly string[] totals = new string[4];
        private const string Fitted = "FITTED"; // said of the weapon in the info box when it isn't one that is only pointed at
        private static string pushLabel = "", infoName = "", infoTag = "", infoWords = "", note = "";
        private static bool noteBad, blockedStation, infoWarns;
        private static int weaponCount;
        private static int hovered = -1, hoveredCard = -1; // the entry and the loadout under the pointer

        private sealed class CardView { public RectTransform Root; public Neon Neon; public TextMeshProUGUI Name, Price; public H.SBtn Delete; public Hit Hit; }
        private sealed class StationView { public RectTransform Root; public Neon Neon; public TextMeshProUGUI Name, Weapon; public H.SBtn Split; public Hit Hit; }
        private sealed class EntryView { public RectTransform Root; public Image Back, Bar; public TextMeshProUGUI Name, Why, Qty, Price; public Hit Hit; public int At; }
        private sealed class DotView { public RectTransform Root; public Image Disc; public int Station; }

        private static GameObject root;
        private static RectTransform panel, list, cardContent, stationContent, entryContent, outlineBox, pictureBox;
        private static ScrollRect entryScroll;
        private static RawImage outlineView, picture;
        private static Image pictureIcon;
        private static TMP_InputField search, saveName;
        private static TextMeshProUGUI noteLabel, infoTitle, infoWhich, infoText, pushTitle, entriesNote, cardsNote;
        private static readonly TextMeshProUGUI[] totalValues = new TextMeshProUGUI[4], infoLabels = new TextMeshProUGUI[6], infoValues = new TextMeshProUGUI[6];
        private static H.SBtn save, done, close;
        private static float leftW, rightW, outlineSide, qtyX, priceX, priceW;
        private static readonly List<CardView> cardViews = new List<CardView>();
        private static readonly List<StationView> stationViews = new List<StationView>();
        private static readonly List<EntryView> entryViews = new List<EntryView>();
        private static readonly List<DotView> dots = new List<DotView>();

        private static void Build(PickerShape size)
        {
            if (panel != null) Object.Destroy(panel.gameObject);
            cardViews.Clear(); stationViews.Clear(); entryViews.Clear(); dots.Clear();
            layout = size;
            float w = size.W, h = size.H, foot = h - FootH;
            leftW = Mathf.Floor(w * 0.35f);
            rightW = w - 2f * Pad - Gap - leftW;
            priceW = 92f;
            priceX = rightW - 12f - priceW;
            qtyX = priceX - 72f;
            panel = H.SBox(root.transform, "Panel", 0, 0, w, h, 20f, 20f);
            panel.GetComponent<Image>().raycastTarget = true;

            var title = S.Label(panel, "Title", Fc.Wide, 19, S.White, Pad, 14, 200, 32, 0.05f);
            title.text = "LOADOUT";
            float after = Pad + S.Width(title) + 18f, half = (w - after - 80f) * 0.5f;
            H.Cut(panel, "Aircraft", Fc.Text, 23, S.Body, after, 14, half, 32).text = AircraftName();
            noteLabel = H.Cut(panel, "Note", Fc.Text, 21, S.Gold, after + half + 10f, 14, half - 10f, 32, TextAlignmentOptions.MidlineRight);
            close = H.MakeBtn(panel, "Close", w - Pad - 34f, 13, 34, "×", false, CloseByPlayer, 34f, 17f, 0f);

            // left: whole loadouts, the aircraft with its stations, the stations by name
            float y = Top;
            H.ShrinkToFit(H.Lbl(panel, "READY-MADE AND SAVED", Pad, y, leftW), 11f);
            y += LblH;
            H.Scroller(panel, "Cards", Pad, y, leftW, size.CardsH, out cardContent, Pad + leftW + 5f);
            cardsNote = S.Label(panel, "NoCards", Fc.Text, 21, S.Body, Pad, y, leftW, 34);
            y += size.CardsH + Between;
            H.ShrinkToFit(H.Lbl(panel, "ON THE AIRCRAFT", Pad, y, leftW), 11f);
            y += LblH;
            outlineBox = MenuKit.Box(panel, "Outline", Pad, y, leftW, size.OutlineH, S.Inset).rectTransform;
            S.Outline(outlineBox, S.Line);
            outlineSide = Mathf.Min(leftW, size.OutlineH) - 12f;
            outlineView = MenuKit.TL(outlineBox, "View", (leftW - outlineSide) / 2f, (size.OutlineH - outlineSide) / 2f, outlineSide, outlineSide).gameObject.AddComponent<RawImage>();
            outlineView.raycastTarget = false;
            ShowOutline(outline);
            y += size.OutlineH + Between;
            H.Scroller(panel, "Stations", Pad, y, leftW, foot - Between - y, out stationContent, Pad + leftW + 5f);

            // right: the weapons for the selected station, and the one under the pointer
            float x = Pad + leftW + Gap;
            y = Top;
            search = H.SearchField(panel, "Search", x, y, rightW, SearchH, "Search weapons", 21f);
            search.SetTextWithoutNotify(query);
            search.onValueChanged.AddListener(Search);
            if (size.Search) y += PickerShape.SearchRow;
            list = MenuKit.TL(panel, "List", 0, 0, w, h);
            H.ShrinkToFit(H.Lbl(list, "WEAPON", x + 12f, y, 200f), 11f);
            H.ShrinkToFit(H.Lbl(list, "QTY", x + qtyX, y, 70f, TextAlignmentOptions.Center), 11f);
            H.ShrinkToFit(H.Lbl(list, "VALUE", x + priceX, y, priceW, TextAlignmentOptions.MidlineRight), 11f);
            y += HeadH;
            float listH = foot - Between - InfoH - Between - y;
            entryScroll = H.Scroller(list, "Entries", x, y, rightW, listH, out entryContent, x + rightW + 5f);
            entriesNote = S.Label(list, "NoEntries", Fc.Text, 21, S.Body, x + 12f, y, rightW - 24f, RowH);
            for (int i = 0; i < Mathf.CeilToInt(listH / RowH) + 1; i++) entryViews.Add(MakeEntry(i));
            BuildInfo(x, foot - Between - InfoH);

            NeonRule.Add(panel, Pad, foot, w - 2f * Pad);
            BuildFoot(w, foot);
        }

        private static void BuildInfo(float x, float y)
        {
            RectTransform box = MenuKit.Box(panel, "Info", x, y, rightW, InfoH, WeaponTurntable.Backdrop).rectTransform;
            box.gameObject.AddComponent<RectMask2D>();
            const float textW = 250f, column = 122f, headH = 42f;
            pictureBox = MenuKit.TL(box, "Picture", textW, headH, rightW - textW - 2f, InfoH - headH - 2f);
            picture = pictureBox.gameObject.AddComponent<RawImage>();
            picture.enabled = false;
            MenuKit.Hit(picture, null).drag = e => WeaponTurntable.Turn(e.delta.x);
            pictureIcon = MenuKit.Box(pictureBox, "Icon", 0, 6f, rightW - textW - 14f, InfoH - headH - 18f, MenuKit.A(S.White, 0.75f));
            pictureIcon.preserveAspect = true;
            pictureIcon.enabled = false;
            infoTitle = H.Cut(box, "Name", Fc.TextMedium, 24, S.White, 14, 6, rightW - 200f, 34);
            infoWhich = S.Label(box, "Which", Fc.Wide, 11, S.Dim, rightW - 196f, 6, 182f, 34, 0.06f, TextAlignmentOptions.MidlineRight);
            for (int i = 0; i < infoLabels.Length; i++)
            {
                float at = 14f + i % 2 * column, top = headH + 4f + i / 2 * 50f;
                infoLabels[i] = S.Label(box, "L" + i, Fc.Wide, 11, S.Dim, at, top, column - 8f, 18f, 0.04f);
                H.ShrinkToFit(infoLabels[i], 9f);
                infoValues[i] = H.Cut(box, "V" + i, Fc.TextMedium, 21, S.White, at, top + 17f, column - 8f, 28f);
                H.ShrinkToFit(infoValues[i], 15f);
            }
            infoText = S.Label(box, "Text", Fc.Text, 21, S.Body, 14, headH + 4f, rightW - 28f, InfoH - headH - 12f, 0f, TextAlignmentOptions.TopLeft);
            infoText.enableWordWrapping = true;
            S.Outline(box, S.Line);
            DrawInfo();
        }

        private static void BuildFoot(float w, float foot)
        {
            const float bh = 42f, doneW = 110f, saveW = 96f;
            string[] labels = { "WEAPONS", "LOAD", "T/W", "RADAR SIGNATURE" };
            float cw = (w - 2f * Pad) / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                TextMeshProUGUI l = S.Label(panel, "TL" + i, Fc.Wide, 11, S.Dim, Pad + i * cw, foot + 8f, cw - 12f, 18, 0.06f);
                H.ShrinkToFit(l, 9f);
                l.text = labels[i];
                if (i == 2) pushTitle = l;
                totalValues[i] = H.Cut(panel, "TV" + i, Fc.TextMedium, 24, S.White, Pad + i * cw, foot + 25f, cw - 12f, 32);
                H.ShrinkToFit(totalValues[i], 17f);
            }
            float by = foot + 65f, doneX = w - Pad - doneW, saveX = doneX - 10f - saveW;
            done = H.MakeBtn(panel, "Done", doneX, by, bh, "DONE", true, CloseByPlayer, doneW, 13f, 0.06f);
            save = H.MakeBtn(panel, "Save", saveX, by, bh, "SAVE", false, () => Save(saveName.text), saveW, 13f, 0.06f);
            saveName = H.SearchField(panel, "SaveName", Pad, by, saveX - 10f - Pad, bh, "Name this loadout to save it", 21f, magnifier: false);
            saveName.characterLimit = 40;
            saveName.onSubmit.AddListener(Save);
        }

        private static CardView MakeCard(int i)
        {
            var c = new CardView { Root = H.SBox(cardContent, "Card" + i, 1, i * (CardH + CardGap), leftW - 2f, CardH) };
            c.Neon = H.NeonOf(c.Root);
            c.Hit = MenuKit.Hit(c.Root.GetComponent<Image>(), () => PickCard(i));
            c.Name = H.Cut(c.Root, "Name", Fc.TextMedium, 21, S.White, 12, 0, leftW - 116f, CardH);
            H.ShrinkToFit(c.Name, 17f);
            c.Price = S.Label(c.Root, "Price", Fc.Text, 20, S.Body, leftW - 104f, 0, 92, CardH, 0f, TextAlignmentOptions.MidlineRight);
            c.Delete = H.MakeBtn(c.Root, "Delete", leftW - 98f, 4, CardH - 8f, "DELETE", false, () => DeleteCard(i), 90f, 11f, 0.06f);
            return c;
        }

        private static StationView MakeStation(int i)
        {
            var s = new StationView { Root = H.SBox(stationContent, "Station" + i, 1, i * (StationH + StationGap), leftW - 2f, StationH) };
            s.Neon = H.NeonOf(s.Root);
            s.Hit = MenuKit.Hit(s.Root.GetComponent<Image>(), () => PickStation(i));
            s.Name = S.Label(s.Root, "Name", Fc.Wide, 11, S.Dim, 12, 3, leftW - 26f, 18, 0.06f);
            s.Name.overflowMode = TextOverflowModes.Ellipsis;
            s.Weapon = H.Cut(s.Root, "Weapon", Fc.TextMedium, 20, S.White, 12, 19, leftW - 26f, 27);
            H.ShrinkToFit(s.Weapon, 16f);
            s.Split = H.MakeBtn(s.Root, "Split", leftW - 78f, 5, 22, "SPLIT", false, () => SplitStation(i), 68f, 10f, 0.06f);
            return s;
        }

        private static EntryView MakeEntry(int i)
        {
            var r = new EntryView { Back = MenuKit.Box(entryContent, "Entry" + i, 0, 0, rightW, RowH, Color.clear) };
            r.Root = r.Back.rectTransform;
            MenuKit.Box(r.Root, "Line", 0, RowH - 1f, rightW, 1, S.Hover);
            r.Bar = MenuKit.Box(r.Root, "Bar", 0, 0, 4, RowH, S.Gold);
            r.Name = H.Cut(r.Root, "Name", Fc.TextMedium, 21, S.White, 12, 0, 10, RowH);
            r.Why = H.Cut(r.Root, "Why", Fc.Text, 18, S.Red, 12, 0, 10, RowH);
            H.ShrinkToFit(r.Why, 14f);
            r.Qty = S.Label(r.Root, "Qty", Fc.TextMedium, 20, S.White, qtyX, 0, 70, RowH, 0f, TextAlignmentOptions.Center);
            r.Price = S.Label(r.Root, "Price", Fc.TextMedium, 20, S.White, priceX, 0, priceW, RowH, 0f, TextAlignmentOptions.MidlineRight);
            r.Hit = MenuKit.Hit(r.Back, () => PickEntry(r.At));
            return r;
        }

        private static DotView MakeDot()
        {
            const float reach = 20f; // easier to hit than to see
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
            hoveredCard = -1;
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
                if (hover) hoveredCard = i;
                v.Name.color = c.On ? S.Gold : c.Warn ? S.Red : S.White;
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
                v.Name.rectTransform.sizeDelta = new Vector2(leftW - (canSplit ? 96f : 26f), 18f);
                Show(v.Split.rt, canSplit);
                if (canSplit) H.Paint(v.Split, true);
                foreach (Vector2 at in Points(i))
                {
                    if (used == dots.Count) dots.Add(MakeDot());
                    DotView d = dots[used++];
                    d.Station = i;
                    Show(d.Root, true);
                    float r = d.Root.sizeDelta.x, size = s.On ? 12f : hover ? 11f : 8f;
                    MenuKit.Move(d.Root, at.x * outlineSide - r / 2f, at.y * outlineSide - r / 2f, r, r);
                    MenuKit.Move(d.Disc.rectTransform, (r - size) / 2f, (r - size) / 2f, size, size);
                    d.Disc.color = s.On ? S.Gold : S.White;
                }
            }
            for (int i = used; i < dots.Count; i++) Show(dots[i].Root, false);
        }

        private static void DrawEntries()
        {
            // a station with few weapons needs no search: its list starts higher, and the panel keeps its size
            bool searched = PickerShape.WorthSearching(weaponCount);
            Show(search, searched);
            list.anchoredPosition = new Vector2(0f, layout.Search && !searched ? PickerShape.SearchRow : 0f);
            ((TextMeshProUGUI)search.placeholder).text = $"Search {weaponCount} weapons";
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
                float most = qtyX - 12f, nameW = can ? most : Mathf.Min(S.Width(v.Name) + 4f, most * 0.6f);
                v.Name.rectTransform.sizeDelta = new Vector2(nameW, RowH);
                MenuKit.Move(v.Why.rectTransform, 12f + nameW + 12f, 0, most - nameW - 12f, RowH);
                v.Name.color = v.Qty.color = v.Price.color = e.On ? S.Gold : can && !e.None ? S.White : S.Dim;
                v.Bar.enabled = e.On;
                v.Back.color = e.On ? MenuKit.A(S.Gold, 0.14f) : v.Hit.hover ? S.Hover : Color.clear;
            }
        }

        private static void DrawInfo()
        {
            Ui.SetText(infoTitle, infoName);
            Ui.SetText(infoWhich, infoTag);
            infoWhich.color = infoTag == Fitted ? S.Gold : S.Dim;
            Ui.SetText(infoText, infoWords);
            infoText.color = infoWarns ? S.Red : S.Body;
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
