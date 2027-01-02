using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.MissionEditorScripts.Buttons;
using NuclearOption.UI;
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
    /// The mission editor's window for placing units, in place of the game's: kinds as words, a search, every unit of the
    /// kind in a list instead of one long dropdown, the side, and whether to place several. The versions of one vehicle share a
    /// row, which a click opens and closes; a search opens all it finds. The game's window stays under it,
    /// hidden, and does the work: a picked row presses its button for that kind with that unit chosen.
    /// </summary>
    internal sealed class EditorUnitList : MonoBehaviour
    {
        private const float W = ListPanel.PanelW, In = W - 2f * Pad, RowX = Pad - ListWord.Side, RowW = In + 2f * ListWord.Side;
        private const float LabelW = 200f, LineH = ButtonH + 16f, IconW = 76f, SetIn = 28f, ArrowW = 34f;

        /// <summary>The kinds: the word, and the game's name for it. The last one has no list.</summary>
        private static readonly (string word, string key)[] kinds =
        {
            ("Aircraft", "aircraft"), ("Vehicles", "vehicles"), ("Ships", "ships"), ("Buildings", "buildings"), ("Scenery", "scenery"),
            ("Missiles", "missiles"), ("Other", "otherUnits"), ("Airbase", "airbase")
        };
        private const int Airbase = 7;
        private static int kind; // stays for the next time the window opens

        private sealed class Row
        {
            public RectTransform rt;
            public Plate plate;
            public Hit hit;
            public Image icon;
            public TextMeshProUGUI name, more;
            public LineMark closed, open; // a family's arrow: to the right, or down
            public ListLine line;
            public bool filled; // it shows this line
        }

        private sealed class Entry : ListEntry
        {
            public UnitDefinition def;
            public int index; // its place in the kind's list
        }

        // the game's window
        private static readonly FieldInfo Providers = AccessTools.Field(typeof(NewUnitPanel), "unitProviders");
        private static readonly AccessTools.FieldRef<NewUnitPanel, TMP_Dropdown> FactionBox = AccessTools.FieldRefAccess<NewUnitPanel, TMP_Dropdown>("factionDropdown");
        private static readonly AccessTools.FieldRef<NewUnitPanel, SliderToggle> SeveralSwitch = AccessTools.FieldRefAccess<NewUnitPanel, SliderToggle>("placeMoreToggle");
        private static readonly AccessTools.FieldRef<NewUnitPanel, UnitDefinition> PlacingUnit = AccessTools.FieldRefAccess<NewUnitPanel, UnitDefinition>("placingDefinition");
        private static readonly AccessTools.FieldRef<NewUnitPanel, GameObject> PlacingObject = AccessTools.FieldRefAccess<NewUnitPanel, GameObject>("placingObject");
        private static readonly AccessTools.FieldRef<NewUnitPanel, Component> PlacingFlag = AccessTools.FieldRefAccess<NewUnitPanel, Component>("placingFlag");

        private NewUnitPanel game;
        private readonly List<Entry> units = new List<Entry>();
        private List<Entry> found = new List<Entry>();
        private List<ListLine> lines = new List<ListLine>(); // what is found, each family's under its row if it is open
        private Entry opened; // any version of the open family
        private ListWord[] words;
        private TMP_InputField search;
        private ScrollRect scroll;
        private RectTransform content;
        private TextMeshProUGUI note, position;
        private readonly List<Row> rows = new List<Row>();
        private H.SBtn[] sides;
        private H.SBtn one, several;

        private static void Put(NewUnitPanel game)
        {
            foreach (Transform child in game.transform) child.gameObject.SetActive(false);
            Transform t = game.transform;
            if (t.TryGetComponent(out LayoutGroup group)) group.padding = new RectOffset();
            float h = Room(t);
            RectTransform host = Ui.Rect("NOWT.Units", t);
            host.sizeDelta = new Vector2(W * Scale, h);
            LayoutElement size = host.gameObject.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = W * Scale;
            size.minHeight = size.preferredHeight = h;
            RectTransform page = MenuKit.TL(host, "Page", 0, 0, W, h / Scale); // laid out like every other compact page
            page.pivot = new Vector2(0f, 1f);
            page.localScale = new Vector3(Scale, Scale, 1f);
            EditorUnitList list = host.gameObject.AddComponent<EditorUnitList>();
            list.game = game;
            list.Build(page, h / Scale);
        }

        /// <summary>How high the window can be: down to the screen's lower edge, or what the game lets a window have.</summary>
        private static float Room(Transform t)
        {
            float room = WideLayout.BaseHeight - EditorLayout.Strip - 2f * EditorLayout.Edge;
            ScrollViewMaxHeight limit = t.GetComponentInParent<ScrollViewMaxHeight>();
            if (limit != null && AccessTools.Field(typeof(ScrollViewMaxHeight), "maxHeight")?.GetValue(limit) is float most && most > 300f) room = Mathf.Min(room, most);
            return room;
        }

        private void Build(RectTransform t, float h)
        {
            words = new ListWord[kinds.Length];
            var widths = new List<float>();
            for (int i = 0; i < kinds.Length; i++)
            {
                int n = i;
                words[i] = new ListWord(t, "Kind", () => Turn(n));
                widths.Add(words[i].Say(kinds[i].word));
            }
            float y = Pad - 12f;
            int at = 0;
            foreach (int n in PanelFit.Lines(widths, 0f, RowW))
            {
                float x = RowX;
                for (int k = 0; k < n; k++, at++)
                {
                    words[at].Place(x, y, widths[at]);
                    x += widths[at];
                }
                y += ChipH;
            }
            y += 12f;
            search = H.SearchField(t, "Search", Pad, y, In, ButtonH, "Search name", Reading, clear: true);
            search.onValueChanged.AddListener(_ => Find());
            y += ButtonH + 16f;

            float foot = h - Pad - 3f * LineH + 16f;
            scroll = Scroller(t, "Rows", RowX, y, RowW, foot - Gap - y, out content);
            note = S.Label(t, "Note", Fc.Text, Reading, S.Dim, Pad, y, In, RowH);
            int shown = Mathf.CeilToInt((foot - Gap - y) / RowH) + 1; // a row that leaves at one end comes back at the other
            for (int i = 0; i < shown; i++) rows.Add(MakeRow());

            TMP_Dropdown factions = FactionBox(game);
            Caption(t, "Side", foot);
            int count = factions.options.Count;
            float each = (In - LabelW - (count - 1) * TileGap) / count;
            sides = new H.SBtn[count];
            for (int i = 0; i < count; i++)
            {
                int n = i;
                string name = factions.options[i].text;
                sides[i] = FixedButton(t, "Side", Pad + LabelW + i * (each + TileGap), each, string.IsNullOrEmpty(name) ? "Neutral" : name, () => factions.value = n);
                Down(sides[i], foot);
            }
            foot += LineH;
            Caption(t, "Position", foot);
            position = S.Label(t, "At", Fc.Text, Reading, S.White, Pad + LabelW, foot, In - LabelW, ButtonH);
            foot += LineH;
            Caption(t, "Place several", foot);
            one = FixedButton(t, "Off", Pad + LabelW, 110f, "Off", () => SeveralSwitch(game).isOn = false);
            several = FixedButton(t, "On", Pad + LabelW + 110f + TileGap, 110f, "On", () => SeveralSwitch(game).isOn = true);
            Down(one, foot);
            Down(several, foot);
            S.Label(t, "Shift", Fc.Text, Compact.Caption, S.Dim, Pad + LabelW + 220f + 3f * TileGap, foot, 300f, ButtonH).text = "or hold Shift";
            Turn(kind, place: false);
        }

        private static void Caption(Transform t, string text, float y) => S.Label(t, "Lbl", Fc.Text, Reading, S.Dim, Pad, y, LabelW, ButtonH).text = text;

        private static void Down(H.SBtn b, float y) => b.rt.anchoredPosition = new Vector2(b.rt.anchoredPosition.x, -y);

        private Row MakeRow()
        {
            var r = new Row { rt = MenuKit.TL(content, "Row", 0, 0, RowW, RowH) };
            r.plate = r.rt.gameObject.AddComponent<Plate>();
            r.hit = MenuKit.Hit(r.plate, () => Click(r.line));
            r.icon = MenuKit.Picture(r.rt, "Icon", ListWord.Side, 4f, IconW, RowH - 8f, S.Body);
            r.name = H.Cut(r.rt, "Name", Fc.TextMedium, Reading, S.White, 0, 0, 10, RowH);
            r.more = H.Cut(r.rt, "More", Fc.Text, 30f, S.Dim, 0, 0, 10, RowH);
            r.closed = LineMark.Chevron(r.rt, 0, 0, S.Dim, false, 1.5f);
            r.open = LineMark.Down(r.rt, 0, 0, S.Dim, 1.5f);
            return r;
        }

        // ---------- what it lists ----------

        private static object ProviderOf(int kind) => kind == Airbase ? null : (Providers.GetValue(null) as IDictionary)?[kinds[kind].key];

        private void Turn(int to, bool place = true)
        {
            kind = to;
            object provider = ProviderOf(kind);
            ReadUnits(provider == null ? Array.Empty<UnitDefinition>() : (UnitDefinition[])AccessTools.Method(provider.GetType(), "GetUnitDefinitions").Invoke(provider, null));
            if (kind == Airbase && place) Press();
            search.gameObject.SetActive(kind != Airbase);
            search.SetTextWithoutNotify("");
            search.onValueChanged.Invoke(""); // for the field's ✕, and lists anew
        }

        private static string NameOf(UnitDefinition d) => string.IsNullOrEmpty(d.unitName) ? d.name : d.unitName.Replace("  ", " ");

        /// <summary>The kind's units in families. Aircraft stay in the game's order, by price; the rest is by name, a family by its own.</summary>
        private void ReadUnits(UnitDefinition[] of)
        {
            units.Clear();
            opened = null;
            for (int i = 0; i < of.Length; i++) units.Add(new Entry { def = of[i], index = i, name = NameOf(of[i]) });
            if (units.Count > 0 && units.TrueForAll(e => e.def is AircraftDefinition))
            {
                AircraftSorting.SetFamilies(units, e => (AircraftDefinition)e.def);
                return;
            }
            UnitFamilies.Arrange(units, e => ModCompat.ModpackBalance.FamilyOf(e.def.jsonKey));
            List<Entry> sorted = ListPlan.Listed(units, new ListFilter(), ListOrder.Name);
            units.Clear();
            units.AddRange(sorted);
        }

        private void Find()
        {
            found = units.FindAll(e => EditorText.Matches($"{e.name} {e.def.code} {e.title}", search.text));
            scroll.StopMovement();
            content.anchoredPosition = Vector2.zero;
            LayOut();
            note.text = kind == Airbase ? "Click the ground to place an airbase" : found.Count == 0 ? "No unit matches" : "";
        }

        private bool Searching => !string.IsNullOrWhiteSpace(search.text);

        private void LayOut()
        {
            lines = ListPlan.Rows(found, opened, Searching);
            content.sizeDelta = new Vector2(RowW, lines.Count * RowH);
            foreach (Row r in rows) r.filled = false;
        }

        private void Click(ListLine line)
        {
            if (line.entry == null) return;
            if (line.count == 1) { Pick(((Entry)line.entry).index); return; }
            if (Searching) return; // everything found stands open
            int before = LineOf(line.entry);
            opened = line.open ? null : (Entry)line.entry;
            LayOut();
            // the clicked row stays under the mouse, although a family over it may have closed
            float moved = (LineOf(line.entry) - before) * RowH, most = Mathf.Max(0f, content.sizeDelta.y - scroll.viewport.sizeDelta.y);
            scroll.StopMovement();
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(content.anchoredPosition.y + moved, 0f, most));
        }

        private int LineOf(ListEntry family) => lines.FindIndex(l => l.count > 1 && l.entry == family);

        /// <summary>The game's window starts to place this unit: its button for the kind takes the one chosen last.</summary>
        private void Pick(int unit)
        {
            object provider = ProviderOf(kind);
            if (provider == null) return;
            AccessTools.Field(provider.GetType(), "StickyOption").SetValue(provider, unit);
            Press();
        }

        private void Press()
        {
            string field = kinds[kind].key;
            (AccessTools.Field(typeof(NewUnitPanel), field)?.GetValue(game) as Button)?.onClick.Invoke();
        }

        // ---------- drawing ----------

        private void LateUpdate()
        {
            for (int i = 0; i < words.Length; i++) words[i].Paint(i == kind);
            bool flag = PlacingFlag(game) != null, placing = PlacingObject(game) != null;
            DrawRows(placing && !flag ? PlacingUnit(game) : null);

            int side = FactionBox(game).value;
            for (int i = 0; i < sides.Length; i++) PaintFilter(sides[i], i == side);
            bool more = SeveralSwitch(game).isOn;
            PaintFilter(one, !more);
            PaintFilter(several, more);
            string where = "Not placing";
            if (placing)
            {
                GlobalPosition p = PlacingObject(game).transform.GlobalPosition();
                where = $"{p.x:0}, {p.y:0}, {p.z:0}";
            }
            Ui.SetText(position, where);
            position.color = placing ? S.White : S.Dim;
        }

        private void DrawRows(UnitDefinition picked)
        {
            int first = Mathf.Max(0, Mathf.FloorToInt(content.anchoredPosition.y / RowH));
            for (int i = 0; i < rows.Count; i++)
            {
                // line first + k is drawn by row (first + k) mod count, so scrolling refills only the row that came around
                int line = first + (i - first % rows.Count + rows.Count) % rows.Count;
                Row r = rows[i];
                bool use = line < lines.Count;
                if (r.rt.gameObject.activeSelf != use) r.rt.gameObject.SetActive(use);
                if (!use) { r.filled = false; continue; }
                r.rt.anchoredPosition = new Vector2(0f, -line * RowH);
                if (!r.filled || r.line.entry != lines[line].entry || r.line.version != lines[line].version) Fill(r, lines[line]);
                // an open family has its lit row among the versions
                bool on = picked != null && (r.line.count > 1 ? !r.line.open && found.Exists(e => e.def == picked && ListPlan.Same(e, r.line.entry)) : ((Entry)r.line.entry).def == picked);
                r.plate.SetPicked(on);
                r.plate.SetFill(r.hit.hover ? S.Hover : Color.clear);
            }
        }

        private void Fill(Row r, ListLine line)
        {
            r.line = line;
            r.filled = true;
            var e = (Entry)line.entry;
            var craft = e.def as AircraftDefinition;
            string name, more;
            if (craft == null)
            {
                name = line.count > 1 ? e.title : line.version ? e.version : e.name;
                more = line.count > 1 ? UnitFamilies.Count(line.count) : "";
            }
            else if (line.version) (name, more) = (AircraftSorting.CodeOf(craft), AircraftSorting.VersionNote(e, craft));
            else AircraftSorting.NameRow(e, craft, line.count, out name, out more);
            r.icon.enabled = craft != null && !line.version && craft.mapIcon != null;
            if (r.icon.enabled) r.icon.sprite = Ui.LineIcon(craft.mapIcon, onlyOnBlack: true);
            Ui.SetText(r.name, MissionsScreen.Esc(name));
            Ui.SetText(r.more, MissionsScreen.Esc(more));
            r.closed.gameObject.SetActive(line.count > 1 && !line.open);
            r.open.gameObject.SetActive(line.open);
            float x = ListWord.Side + (craft != null ? IconW + 20f : 0f) + (line.version ? SetIn : 0f), end = RowW - ListWord.Side - (line.count > 1 ? ArrowW : 0f);
            float w = Mathf.Min(Mathf.Ceil(S.Width(r.name)) + 2f, end - x), moreX = x + w + 16f, moreW = Mathf.Max(0f, end - moreX);
            MenuKit.Move(r.name.rectTransform, x, 0, w, RowH);
            MenuKit.Move(r.more.rectTransform, moreX, 0, moreW, RowH);
            float size = r.closed.rectTransform.sizeDelta.x;
            r.closed.rectTransform.anchoredPosition = r.open.rectTransform.anchoredPosition =
                new Vector2(moreX + Mathf.Min(Mathf.Ceil(S.Width(r.more)), moreW) + 10f, -(RowH - size) / 2f);
        }

        [HarmonyPatch(typeof(NewUnitPanel), "Awake")]
        private static class NewUnitPanelPatch
        {
            private static void Postfix(NewUnitPanel __instance)
            {
                if (!EditorLook.On) return;
                try { Put(__instance); }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"Mission editor unit list error, using the game's window: {e}");
                    foreach (Transform child in __instance.transform) child.gameObject.SetActive(child.name != "NOWT.Units");
                }
            }
        }
    }
}
