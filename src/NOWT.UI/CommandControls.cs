using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// What the unit bar has more in the RTS mod's command view: the row of orders with the altitude slider, the Fire
    /// buttons, a card per type when several units are selected, a building's stocks and upgrades, and the panel over the
    /// bar with the rarer orders. <see cref="SpectatorPanel"/> draws the unit itself and places everything.
    /// The mouse is read here directly: the HUD's canvas takes no clicks, so that it is never in the way of others.
    /// </summary>
    internal sealed class CommandControls
    {
        public const float LineH = 38f;
        private const float Gap = CommandShape.ButtonGap, ButtonH = 34f, SlotW = CommandShape.SlotW, MinButton = 100f, StockW = 210f, StockBar = 90f;
        public const int Cards = 8;
        private const float MoreMin = 165f; // the least width of a rarer order's button
        private const float CardH = CommandShape.CardH, FireW = 52f, FireH = 23f, TipH = 34f;

        public static float TipHeight => TipH;

        private sealed class Button
        {
            public RectTransform Root;
            public Plate Frame;
            public TextMeshProUGUI Label;
            public CommandRow Row;
            public bool Fires;
        }

        private sealed class Card
        {
            public Button Button;
            public TextMeshProUGUI Name, Count;
            public Image Condition, Ammo;
            public RectTransform AmmoTrack;
        }

        private sealed class Stock
        {
            public RectTransform Root;
            public TextMeshProUGUI Caption, Value;
            public Image Fill;
        }

        /// <summary>The buttons of one box, made as they are needed and kept.</summary>
        private sealed class Pool
        {
            public RectTransform Parent;
            public readonly List<Button> All = new List<Button>();
            public int Used;

            public Button Next()
            {
                if (Used == All.Count) All.Add(Make(Parent));
                Button b = All[Used++];
                if (!b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(true);
                return b;
            }

            public void End()
            {
                for (int i = Used; i < All.Count; i++)
                    if (All[i].Root.gameObject.activeSelf) All[i].Root.gameObject.SetActive(false);
            }
        }

        private readonly Pool foot = new Pool(), main = new Pool(), side = new Pool(), more = new Pool();
        private readonly Pool[] pools;
        private readonly RectTransform mainRoot, moreBox, slot, track, tipBox;
        private readonly Image now, thumb;
        private readonly TextMeshProUGUI slotCaption, slotValue, slotText, tipText, moreCards;
        private readonly List<Card> cards = new List<Card>();
        private readonly List<Stock> stocks = new List<Stock>();
        private readonly List<TextMeshProUGUI> lines = new List<TextMeshProUGUI>();
        private readonly List<CommandRow> middle = new List<CommandRow>();
        private readonly List<float> widths = new List<float>();
        private readonly List<CommandLayout.Spot> spots = new List<CommandLayout.Spot>();

        private float ordersRight;
        private CommandRow slider;
        private Button hovered, down;
        private bool dragging;
        private int cardColumns = CommandShape.CardColumns;
        private float cardW = 200f;
        private float hoveredSince, tipRoom = 1000f, tipY;

        /// <summary>The height of the panel with the rarer orders, 0 while it is closed.</summary>
        public float MoreHeight { get; private set; }

        /// <summary>Something was clicked: what the bar shows may have changed.</summary>
        public bool Changed { get; set; }

        public RectTransform MoreBox => moreBox;

        /// <summary>band: what the panel with the rarer orders goes on. footRoot: the bar's lowest row. <see cref="Lay"/> gives the widths.</summary>
        public CommandControls(RectTransform band, RectTransform panel, RectTransform footRoot)
        {
            pools = new[] { foot, main, side, more };
            foot.Parent = Whole("Orders", footRoot);
            mainRoot = main.Parent = Whole("Main", panel);
            side.Parent = Whole("Fire", panel);
            moreBox = SS.NBox(band, "More", 0, 0, 100, 100, BarLook.Back).rectTransform;
            more.Parent = Whole("Buttons", moreBox);
            slot = MenuKit.TL(footRoot, "Slot", CommandShape.X0, 0, SlotW, 56);
            slotCaption = SS.L(slot, "Caption", BarLook.Caption, S.Dim, 0, 8, 84, 20);
            slotValue = HangarScreen.Cut(slot, "Value", Fc.TextMedium, BarLook.Text, S.White, 84, 5, SlotW - 84, 26, TextAlignmentOptions.MidlineRight);
            slotText = HangarScreen.Cut(slot, "Text", Fc.TextMedium, BarLook.Text, S.Body, 0, 11, SlotW, 34);
            track = MenuKit.Box(slot, "Track", 0, 39, SlotW, 3, S.Edge).rectTransform;
            now = MenuKit.Box(track, "Now", 0, -6, 3, 15, Ui.HudInk);
            thumb = MenuKit.Box(track, "Thumb", 0, -8, 10, 19, S.White);

            moreCards = HangarScreen.Cut(mainRoot, "MoreTypes", Fc.TextMedium, BarLook.Text, S.Dim, 0, 0, 200, CardH);
            tipBox = SS.NBox(band, "Tip", 0, 0, 400, TipH, BarLook.Back).rectTransform;
            tipText = HangarScreen.Cut(tipBox, "Text", Fc.Text, BarLook.Text, S.Body, 14, 0, 372, TipH);
            Hide();
        }

        /// <summary>Fits it to a bar of another shape: how far right the orders reach, and how wide the panel over the bar is.</summary>
        public void Lay(CommandShape shape)
        {
            ordersRight = shape.Right;
            cardColumns = shape.Columns;
            cardW = shape.CardW;
            moreBox.sizeDelta = new Vector2(shape.W, moreBox.sizeDelta.y);
        }

        private static RectTransform Whole(string name, RectTransform parent)
        {
            RectTransform rt = Ui.Rect(name, parent);
            Ui.Fill(rt);
            return rt;
        }

        private static Button Make(RectTransform parent)
        {
            var b = new Button { Root = MenuKit.TL(parent, "Button", 0, 0, 0, 0) };
            b.Frame = Plate.Add(b.Root, S.Button);
            b.Label = S.Label(b.Root, "Label", Fc.TextMedium, BarLook.Text, S.White, 0, 0, 100, ButtonH, 0f, TextAlignmentOptions.Center);
            b.Label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            return b;
        }

        // ---------- contents ----------

        /// <summary>
        /// Shows the rows. mainX and mainY: where the middle rows start on the panel; mainW: how wide they may be. Returns
        /// how many lines they took.
        /// </summary>
        public int Show(List<CommandRow> rows, float mainX, float mainY, float mainW, float gunRight, float gunTop, float gunRow, int gunRows)
        {
            foreach (Pool p in pools) p.Used = 0;
            ShowOrders(rows);
            ShowSlot(rows);
            ShowFire(rows, gunRight, gunTop, gunRow, gunRows);
            ShowMore(rows);
            bool several = ShowCards(rows, mainX, mainY);
            int taken = ShowMiddle(rows, mainX, mainY, mainW);
            foreach (Pool p in pools) p.End();
            return several ? 0 : taken;
        }

        /// <summary>
        /// Makes as many buttons, cards and stocks as a unit usually needs, so that the first selected unit doesn't have to
        /// wait for them. What they say is never seen: <see cref="Hide"/> follows before the bar shows.
        /// </summary>
        public void Warm(float gunRow, int gunRows)
        {
            var rows = new List<CommandRow>();
            void Add(CommandKind kind, CommandPlace place, int times)
            {
                for (int i = 0; i < times; i++)
                    rows.Add(new CommandRow { Kind = kind, Place = place, Key = kind.ToString(), Label = "Hold fire", Text = "120 / 200 m", Tip = "", Enabled = true, Value = 1f, Max = 2f });
            }
            Add(CommandKind.Button, CommandPlace.Order, 6);
            Add(CommandKind.Slider, CommandPlace.Slot, 1);
            Add(CommandKind.Text, CommandPlace.Slot, 1);
            Add(CommandKind.Weapon, CommandPlace.Side, gunRows);
            Add(CommandKind.Button, CommandPlace.More, 12);
            Add(CommandKind.Card, CommandPlace.Main, Cards);
            Add(CommandKind.Stock, CommandPlace.Main, 2);
            Add(CommandKind.Text, CommandPlace.Main, 1);
            Add(CommandKind.Button, CommandPlace.Main, 6);
            Lay(CommandShape.Several(Cards, 0f));
            Show(rows, 0f, 0f, 700f, 700f, 0f, gunRow, gunRows);
        }

        private void ShowOrders(List<CommandRow> rows)
        {
            int n = 0;
            foreach (CommandRow r in rows) if (r.Kind == CommandKind.Button && r.Place == CommandPlace.Order) n++;
            if (n == 0) return;
            int places = Mathf.Max(6, n); // the usual six keep their places when a unit has fewer
            float all = CommandShape.Foot(6, 0f), w = (all - (places - 1) * Gap) / places;
            int i = places - n;
            foreach (CommandRow r in rows)
                if (r.Kind == CommandKind.Button && r.Place == CommandPlace.Order)
                    Put(foot.Next(), r, ordersRight - all + i++ * (w + Gap), 11, w, ButtonH);
        }

        private void ShowSlot(List<CommandRow> rows)
        {
            slider = null;
            CommandRow text = null;
            foreach (CommandRow r in rows)
            {
                if (r.Place != CommandPlace.Slot) continue;
                if (r.Kind == CommandKind.Slider && slider == null) slider = r;
                else if (r.Kind == CommandKind.Text && text == null) text = r;
            }
            bool slides = slider != null, says = !slides && text != null;
            Active(slotCaption, slides);
            Active(slotValue, slides);
            Active(track, slides);
            Active(slotText, says);
            if (says) Ui.SetText(slotText, text.Text);
            if (!slides) { dragging = false; return; }
            Ui.SetText(slotCaption, slider.Label);
            Ui.SetText(slotValue, slider.Text);
            if (dragging) return; // the thumb is under the mouse
            slotValue.color = slider.Enabled ? S.White : S.Dim;
            thumb.color = slider.Enabled ? S.White : S.Dim;
            thumb.rectTransform.anchoredPosition = new Vector2(slider.Share * (SlotW - 10f), 8f);
            bool flies = !float.IsNaN(slider.Now) && slider.Max > slider.Min;
            Active(now, flies);
            if (flies) now.rectTransform.anchoredPosition = new Vector2(Mathf.InverseLerp(slider.Min, slider.Max, slider.Now) * (SlotW - 3f), 6f);
        }

        private void ShowFire(List<CommandRow> rows, float right, float top, float rowH, int gunRows)
        {
            int i = 0, weapons = 0;
            foreach (CommandRow r in rows) if (r.Kind == CommandKind.Weapon) weapons++;
            int shown = CommandLayout.Shown(weapons, gunRows);
            foreach (CommandRow r in rows)
            {
                if (r.Kind != CommandKind.Weapon) continue;
                if (i >= shown) return;
                float y = top + i++ * rowH + (rowH - FireH) / 2f;
                if (!r.Enabled || r.Key.Length == 0) continue;
                Button b = side.Next();
                Put(b, r, right - FireW, y, FireW, FireH, "Fire");
                b.Fires = true;
            }
        }

        /// <summary>Room a weapon's row must leave for its Fire button.</summary>
        public static float FireRoom => FireW + 8f;

        private void ShowMore(List<CommandRow> rows)
        {
            float width = moreBox.sizeDelta.x, inner = width - 2 * 14f;
            int n = 0, columns = Mathf.Max(1, (int)((inner + Gap) / (MoreMin + Gap)));
            float w = (inner - (columns - 1) * Gap) / columns;
            foreach (CommandRow r in rows)
            {
                if (r.Place != CommandPlace.More || r.Kind != CommandKind.Button) continue;
                Put(more.Next(), r, 14f + n % columns * (w + Gap), 12f + n / columns * (ButtonH + Gap), w, ButtonH);
                n++;
            }
            int filled = (n + columns - 1) / columns;
            MoreHeight = n > 0 ? filled * (ButtonH + Gap) - Gap + 24f : 0f;
            Active(moreBox, n > 0);
            if (n > 0 && moreBox.sizeDelta.y != MoreHeight) moreBox.sizeDelta = new Vector2(width, MoreHeight);
        }

        private bool ShowCards(List<CommandRow> rows, float x0, float y0)
        {
            int n = 0, i = 0;
            foreach (CommandRow r in rows) if (r.Kind == CommandKind.Card) n++;
            int shown = CommandLayout.Shown(n, Cards);
            float w = cardW;
            foreach (CommandRow r in rows)
            {
                if (r.Kind != CommandKind.Card || i >= shown) continue;
                if (i == cards.Count) cards.Add(MakeCard());
                Card c = cards[i];
                Active(c.Button.Root, true);
                float x = x0 + i % cardColumns * (w + Gap), y = y0 + i / cardColumns * (CardH + CommandShape.CardGap);
                Put(c.Button, r, x, y, w, CardH, "");
                Ui.SetText(c.Name, r.Label);
                Ui.SetText(c.Count, Mathf.RoundToInt(r.Value).ToString());
                float bar = (w - 34f) / 2f;
                c.Name.rectTransform.sizeDelta = new Vector2(w - 80f, 30);
                c.Count.rectTransform.anchoredPosition = new Vector2(w - 62f, -4f);
                c.Condition.rectTransform.sizeDelta = new Vector2(bar * Mathf.Clamp01(r.Min), 4);
                c.Condition.color = r.Min < 0.35f ? S.Red : r.Min < 0.7f ? S.Amber : Ui.HudInk;
                Active(c.AmmoTrack, r.Max >= 0f);
                c.AmmoTrack.anchoredPosition = new Vector2(22f + bar, -39f);
                c.AmmoTrack.sizeDelta = new Vector2(bar, 4);
                ((RectTransform)c.Condition.transform.parent).sizeDelta = new Vector2(bar, 4);
                c.Ammo.rectTransform.sizeDelta = new Vector2(bar * Mathf.Clamp01(r.Max), 4);
                c.Ammo.color = r.Max < 0.25f ? S.Red : S.White;
                i++;
            }
            for (int j = i; j < cards.Count; j++) Active(cards[j].Button.Root, false);
            Active(moreCards, shown < n);
            if (shown < n)
            {
                Ui.SetText(moreCards, $"and {n - shown} more types");
                moreCards.rectTransform.anchoredPosition = new Vector2(x0 + shown % cardColumns * (w + Gap) + 12f, -(y0 + shown / cardColumns * (CardH + CommandShape.CardGap)));
            }
            return n > 0;
        }

        private Card MakeCard()
        {
            Button b = Make(mainRoot);
            var c = new Card { Button = b };
            c.Name = HangarScreen.Cut(b.Root, "Name", Fc.TextMedium, 18, S.White, 12, 5, 100, 30);
            c.Count = S.Label(b.Root, "Count", Fc.TextMedium, 21, S.White, 0, 4, 50, 30, 0f, TextAlignmentOptions.MidlineRight);
            c.Condition = MenuKit.Box(MenuKit.Box(b.Root, "Condition", 12, 39, 10, 4, S.Line).transform, "Fill", 0, 0, 10, 4, Ui.HudInk);
            c.AmmoTrack = MenuKit.Box(b.Root, "Ammunition", 12, 39, 10, 4, S.Line).rectTransform;
            c.Ammo = MenuKit.Box(c.AmmoTrack, "Fill", 0, 0, 10, 4, S.White);
            return c;
        }

        /// <summary>Stocks with their buttons, a line of text, and what else this unit can do.</summary>
        private int ShowMiddle(List<CommandRow> rows, float x0, float y0, float width)
        {
            middle.Clear();
            widths.Clear();
            foreach (CommandRow r in rows)
            {
                if (r.Place != CommandPlace.Main || r.Kind == CommandKind.Card || IsHead(r)) continue;
                middle.Add(r);
                widths.Add(r.Kind == CommandKind.Stock ? StockW
                    : r.Kind == CommandKind.Text ? S.Width(Line(CountOf(CommandKind.Text) - 1), r.Text) + 14f
                    : Mathf.Max(MinButton, S.Width(slotText, r.Label) + 30f));
            }
            int taken = CommandLayout.Flow(middle, widths, width, Gap, spots);
            int s = 0, t = 0;
            for (int i = 0; i < middle.Count; i++)
            {
                CommandRow r = middle[i];
                float x = x0 + spots[i].X, y = y0 + spots[i].Line * LineH;
                if (r.Kind == CommandKind.Stock)
                {
                    if (s == stocks.Count) stocks.Add(MakeStock());
                    Stock k = stocks[s++];
                    Active(k.Root, true);
                    k.Root.anchoredPosition = new Vector2(x, -y);
                    Ui.SetText(k.Caption, r.Label);
                    Ui.SetText(k.Value, r.Text);
                    float share = r.Share;
                    k.Fill.rectTransform.sizeDelta = new Vector2(StockBar * share, 4);
                    k.Fill.color = share < 0.25f ? S.Red : S.White;
                }
                else if (r.Kind == CommandKind.Text)
                {
                    TextMeshProUGUI line = Line(t++);
                    Active(line, true);
                    MenuKit.Move(line.rectTransform, x, y, spots[i].Width, ButtonH);
                    Ui.SetText(line, r.Text);
                }
                else if (r.Kind == CommandKind.Button) Put(main.Next(), r, x, y, spots[i].Width, ButtonH);
            }
            for (int i = s; i < stocks.Count; i++) Active(stocks[i].Root, false);
            for (int i = t; i < lines.Count; i++) Active(lines[i], false);
            return taken;
        }

        /// <summary>Texts that go beside the unit's name instead of into the middle.</summary>
        public static bool IsHead(CommandRow r) => r.Kind == CommandKind.Text && (r.Key == "status" || r.Key == "note");

        /// <summary>How wide the words beside the orders are.</summary>
        public float SlotTextWidth(string text) => Mathf.Min(SlotW, S.Width(slotText, text) + 2f);

        private int CountOf(CommandKind kind)
        {
            int n = 0;
            foreach (CommandRow r in middle) if (r.Kind == kind) n++;
            return n;
        }

        private TextMeshProUGUI Line(int i)
        {
            while (lines.Count <= i) lines.Add(HangarScreen.Cut(mainRoot, "Text", Fc.TextMedium, BarLook.Text, S.Body, 0, 0, 100, ButtonH));
            return lines[i];
        }

        private Stock MakeStock()
        {
            var k = new Stock { Root = MenuKit.TL(mainRoot, "Stock", 0, 0, StockW, ButtonH) };
            k.Caption = SS.L(k.Root, "Caption", BarLook.Caption, S.Dim, 0, -4, StockW - StockBar - 6f, 18);
            k.Value = HangarScreen.Cut(k.Root, "Value", Fc.TextMedium, 18, S.White, 0, 11, StockW, 26);
            k.Fill = MenuKit.Box(MenuKit.Box(k.Root, "Bar", StockW - StockBar, 4, StockBar, 4, S.Line).transform, "Fill", 0, 0, 0, 4, S.White);
            return k;
        }

        private void Put(Button b, CommandRow r, float x, float y, float w, float h, string label = null)
        {
            b.Row = r;
            b.Fires = false;
            var at = new Vector2(x, -y);
            var size = new Vector2(w, h);
            if (b.Root.anchoredPosition != at) b.Root.anchoredPosition = at;
            bool resized = b.Root.sizeDelta != size;
            if (resized)
            {
                b.Root.sizeDelta = size;
                b.Label.rectTransform.sizeDelta = size;
                b.Label.rectTransform.anchoredPosition = new Vector2(w / 2f, -h / 2f);
            }
            label = label ?? r.Label;
            if (resized || b.Label.text != label)
            {
                Ui.SetText(b.Label, label);
                float fit = label.Length > 0 ? Mathf.Min(1f, (w - 10f) / Mathf.Max(1f, S.Width(b.Label))) : 1f; // a long one is written smaller
                b.Label.rectTransform.localScale = new Vector3(fit, fit, 1f);
            }
            Paint(b);
        }

        private void Paint(Button b)
        {
            bool hot = b == hovered && b.Row.Enabled, danger = b.Row.Key == "scrap";
            b.Frame.SetPicked(b.Row.Enabled && b.Row.On);
            b.Frame.SetFill(!b.Row.Enabled ? Color.clear : hot ? S.ButtonHot : S.Button);
            Color ink = !b.Row.Enabled ? S.Faint : danger ? S.Red : S.White;
            if (b.Label.color != ink) b.Label.color = ink;
        }

        // ---------- the mouse ----------

        /// <summary>Every frame while the bar is up in the command view.</summary>
        public void Update()
        {
            Vector2 mouse = Input.mousePosition;
            bool reads = Cursor.visible;
            Button over = reads ? At(mouse) : null;
            if (over != hovered)
            {
                Button before = hovered;
                hovered = over;
                hoveredSince = Time.unscaledTime;
                if (before?.Row != null) Paint(before);
                if (over != null) Paint(over);
            }

            if (reads && Input.GetMouseButtonDown(0))
            {
                down = over != null && over.Row.Enabled ? over : null;
                dragging = slider != null && slider.Enabled && track.gameObject.activeInHierarchy && OnTrack(mouse);
            }
            if (down != null && down.Fires)
            {
                // held down it keeps firing, as long as the mouse stays on it
                if (Input.GetMouseButton(0) && over == down) CommandBridge.Hold(down.Row.Key);
            }
            if (dragging) Drag(mouse);
            if (!Input.GetMouseButton(0))
            {
                if (down != null && down == over && !down.Fires)
                    CommandBridge.Press(down.Row.Key, Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
                if (down != null || dragging) Changed = true;
                down = null;
                dragging = false;
            }
            Tip(mouse);
        }

        private Button At(Vector2 mouse)
        {
            foreach (Pool p in pools)
                for (int i = 0; i < p.Used; i++)
                    if (Inside(p.All[i].Root, mouse)) return p.All[i];
            foreach (Card c in cards)
                if (Inside(c.Button.Root, mouse)) return c.Button;
            return null;
        }

        private static bool Inside(RectTransform rt, Vector2 mouse) =>
            rt.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rt, mouse, null);

        private bool OnTrack(Vector2 mouse) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(slot, mouse, null, out Vector2 at)
            && at.x >= -6f && at.x <= SlotW + 6f && at.y <= -26f && at.y >= -54f;

        private void Drag(Vector2 mouse)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(slot, mouse, null, out Vector2 at)) return;
            float share = Mathf.Clamp01((at.x - 5f) / (SlotW - 10f)), value = Mathf.Lerp(slider.Min, slider.Max, share);
            var to = new Vector2(share * (SlotW - 10f), 8f);
            if (thumb.rectTransform.anchoredPosition == to) return;
            thumb.rectTransform.anchoredPosition = to;
            CommandBridge.Set(slider.Key, value);
            Changed = true;
        }

        /// <summary>What a button does, over the bar, once the mouse has rested on it.</summary>
        private void Tip(Vector2 mouse)
        {
            string tip = "";
            if (Time.unscaledTime - hoveredSince > 0.35f && Cursor.visible)
                tip = hovered != null ? hovered.Row.Tip : slider != null && track.gameObject.activeInHierarchy && OnTrack(mouse) ? slider.Tip : "";
            Active(tipBox, tip.Length > 0);
            if (tip.Length == 0) return;
            if (tipText.text != tip)
            {
                Ui.SetText(tipText, tip);
                float w = Mathf.Min(tipRoom, S.Width(tipText) + 30f);
                tipBox.sizeDelta = new Vector2(w, TipH);
                tipText.rectTransform.sizeDelta = new Vector2(w - 28f, TipH);
            }
            tipBox.anchoredPosition = new Vector2((tipRoom - tipBox.sizeDelta.x) / 2f, tipY);
        }

        /// <summary>Where the panel with the rarer orders and the explanations go, from the band's top left corner, y up.</summary>
        public void Place(float moreX, float moreY, float width, float tip)
        {
            var at = new Vector2(moreX, moreY);
            if (moreBox.anchoredPosition != at) moreBox.anchoredPosition = at;
            tipRoom = width;
            tipY = tip;
        }

        public void Hide()
        {
            foreach (Pool p in pools) { p.Used = 0; p.End(); }
            foreach (Card c in cards) Active(c.Button.Root, false);
            foreach (Stock k in stocks) Active(k.Root, false);
            foreach (TextMeshProUGUI l in lines) Active(l, false);
            Active(moreCards, false);
            Active(moreBox, false);
            Active(tipBox, false);
            Active(slotCaption, false);
            Active(slotValue, false);
            Active(slotText, false);
            Active(track, false);
            MoreHeight = 0f;
            slider = null;
            hovered = down = null;
            dragging = false;
        }

        private static void Active(Component c, bool on)
        {
            if (c.gameObject.activeSelf != on) c.gameObject.SetActive(on);
        }
    }
}
