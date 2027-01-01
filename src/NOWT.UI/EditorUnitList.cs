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
    /// kind in a list instead of one long dropdown, the side, and whether to place several. The game's window stays under it,
    /// hidden, and does the work: a picked row presses its button for that kind with that unit chosen.
    /// </summary>
    internal sealed class EditorUnitList : MonoBehaviour
    {
        private const float W = ListPanel.PanelW, In = W - 2f * Pad, RowX = Pad - ListWord.Side, RowW = In + 2f * ListWord.Side;
        private const float LabelW = 200f, LineH = ButtonH + 16f, IconW = 76f;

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
            public int unit = -1; // its place in the kind's list
        }

        // the game's window
        private static readonly FieldInfo Providers = AccessTools.Field(typeof(NewUnitPanel), "unitProviders");
        private static readonly AccessTools.FieldRef<NewUnitPanel, TMP_Dropdown> FactionBox = AccessTools.FieldRefAccess<NewUnitPanel, TMP_Dropdown>("factionDropdown");
        private static readonly AccessTools.FieldRef<NewUnitPanel, SliderToggle> SeveralSwitch = AccessTools.FieldRefAccess<NewUnitPanel, SliderToggle>("placeMoreToggle");
        private static readonly AccessTools.FieldRef<NewUnitPanel, UnitDefinition> PlacingUnit = AccessTools.FieldRefAccess<NewUnitPanel, UnitDefinition>("placingDefinition");
        private static readonly AccessTools.FieldRef<NewUnitPanel, GameObject> PlacingObject = AccessTools.FieldRefAccess<NewUnitPanel, GameObject>("placingObject");
        private static readonly AccessTools.FieldRef<NewUnitPanel, Component> PlacingFlag = AccessTools.FieldRefAccess<NewUnitPanel, Component>("placingFlag");

        private NewUnitPanel game;
        private UnitDefinition[] units = Array.Empty<UnitDefinition>();
        private readonly List<int> found = new List<int>();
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
            r.hit = MenuKit.Hit(r.plate, () => Pick(r.unit));
            r.icon = MenuKit.Picture(r.rt, "Icon", ListWord.Side, 4f, IconW, RowH - 8f, S.Body);
            r.name = H.Cut(r.rt, "Name", Fc.TextMedium, Reading, S.White, 0, 0, 10, RowH);
            r.more = H.Cut(r.rt, "More", Fc.Text, 30f, S.Dim, 0, 0, 10, RowH);
            return r;
        }

        // ---------- what it lists ----------

        private static object ProviderOf(int kind) => kind == Airbase ? null : (Providers.GetValue(null) as IDictionary)?[kinds[kind].key];

        private void Turn(int to, bool place = true)
        {
            kind = to;
            object provider = ProviderOf(kind);
            units = provider == null ? Array.Empty<UnitDefinition>() : (UnitDefinition[])AccessTools.Method(provider.GetType(), "GetUnitDefinitions").Invoke(provider, null);
            if (kind == Airbase && place) Press();
            search.gameObject.SetActive(kind != Airbase);
            search.SetTextWithoutNotify("");
            search.onValueChanged.Invoke(""); // for the field's ✕, and lists anew
        }

        private static string NameOf(UnitDefinition d) => string.IsNullOrEmpty(d.unitName) ? d.name : d.unitName.Replace("  ", " ");

        private void Find()
        {
            found.Clear();
            for (int i = 0; i < units.Length; i++)
                if (EditorText.Matches(NameOf(units[i]) + " " + units[i].code, search.text)) found.Add(i);
            scroll.StopMovement();
            content.sizeDelta = new Vector2(RowW, found.Count * RowH);
            content.anchoredPosition = Vector2.zero;
            foreach (Row r in rows) r.unit = -1;
            note.text = kind == Airbase ? "Click the ground to place an airbase" : found.Count == 0 ? "No unit matches" : "";
        }

        /// <summary>The game's window starts to place this unit: its button for the kind takes the one chosen last.</summary>
        private void Pick(int unit)
        {
            object provider = ProviderOf(kind);
            if (provider == null || unit < 0 || unit >= units.Length) return;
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
                bool use = line < found.Count;
                if (r.rt.gameObject.activeSelf != use) r.rt.gameObject.SetActive(use);
                if (!use) { r.unit = -1; continue; }
                r.rt.anchoredPosition = new Vector2(0f, -line * RowH);
                if (r.unit != found[line]) Fill(r, found[line]);
                bool on = units[r.unit] == picked;
                r.plate.SetPicked(on);
                r.plate.SetFill(r.hit.hover ? S.Hover : Color.clear);
            }
        }

        private void Fill(Row r, int unit)
        {
            r.unit = unit;
            UnitDefinition d = units[unit];
            var craft = d as AircraftDefinition;
            r.icon.enabled = craft != null && d.mapIcon != null;
            if (r.icon.enabled) r.icon.sprite = Ui.LineIcon(d.mapIcon, onlyOnBlack: true);
            Ui.SetText(r.name, MissionsScreen.Esc(craft != null ? AircraftSorting.CodeOf(craft) : NameOf(d)));
            Ui.SetText(r.more, MissionsScreen.Esc(craft != null ? AircraftSorting.Nickname(craft, 1) : ""));
            float x = ListWord.Side + (craft != null ? IconW + 20f : 0f), w = Mathf.Min(Mathf.Ceil(S.Width(r.name)) + 2f, RowW - ListWord.Side - x);
            MenuKit.Move(r.name.rectTransform, x, 0, w, RowH);
            MenuKit.Move(r.more.rectTransform, x + w + 16f, 0, Mathf.Max(0f, RowW - ListWord.Side - x - w - 16f), RowH);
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
