using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C encyclopedia (design canvas "NOWT Main Menu", artboard Encyclopedia) over the game's own encyclopedia
    /// scene. The game's EncyclopediaBrowser still spawns and frames the unit and fills its own texts; this screen hides
    /// the game's panels, mirrors their texts and drives the browser through its own methods (Select*, NextUnit, BackToMenu).
    /// Aircraft (EncyclopediaAircraft) and the other categories (EncyclopediaUnits) have pages of their own; this file's
    /// plain page takes over if one of them fails.
    /// </summary>
    internal static class EncyclopediaScreen
    {
        private static GameObject root;
        private static bool failed;
        private static EncyclopediaBrowser bound;
        private static CanvasGroup hiddenGame;

        public static void LateUpdate()
        {
            if (failed) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Encyclopedia screen error, using the game's encyclopedia from now on: {e}");
                if (root != null) root.SetActive(false);
                HidePages();
                if (hiddenGame != null) { hiddenGame.alpha = 1f; hiddenGame.interactable = hiddenGame.blocksRaycasts = true; }
            }
        }

        // ---------- the game's browser ----------

        private static Traverse tr;
        private static List<UnitDefinition> browseList;
        private static readonly List<int> shown = new List<int>(); // browseList indexes the game lets you browse to
        private static int lastMode = -1, lastIndex = -1, lastCount = -1;

        // the game's tabs, in the board's order
        internal static readonly string[] CatNames = { "AIRCRAFT", "VEHICLES", "SHIPS", "BUILDINGS", "MISSILES" };
        private static readonly EncyclopediaBrowser.EncyclopediaMode[] CatModes =
        {
            EncyclopediaBrowser.EncyclopediaMode.Aircraft, EncyclopediaBrowser.EncyclopediaMode.Vehicle, EncyclopediaBrowser.EncyclopediaMode.Ship,
            EncyclopediaBrowser.EncyclopediaMode.Building, EncyclopediaBrowser.EncyclopediaMode.Missile
        };

        private class Stat { public string name; public TMP_Text text; public GameObject panel; }
        private static Stat[] statsAircraft, statsMissile, statsOther;
        private static TMP_Text unitName, unitDesc;
        private class Weapon { public GameObject panel; public TMP_Text name, ammo; }
        private static readonly List<Weapon> weapons = new List<Weapon>();

        private static void Tick()
        {
            EncyclopediaBrowser b = SceneSingleton<EncyclopediaBrowser>.i;
            bool on = b != null && GameManager.gameState == GameState.Encyclopedia;
            if (!on)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                HidePages();
                bound = null;
                return;
            }
            if (bound != b) Bind(b);
            if (browseList == null || browseList.Count == 0) { if (root != null && root.activeSelf) root.SetActive(false); return; } // the game hasn't spawned its first unit yet
            HideGame();
            if (ShowPage(CatIndex(b)))
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }
            if (root == null) Build();
            if (!root.activeSelf) root.SetActive(true);
            Keys(b);
            Sync(b);
            Paint();
        }

        /// <summary>Shows the category's own page and hides the other one. False when that page has failed.</summary>
        private static bool ShowPage(int category)
        {
            if (category == 0)
            {
                EncyclopediaUnits.Hide();
                return EncyclopediaAircraft.Show();
            }
            EncyclopediaAircraft.Hide();
            return EncyclopediaUnits.Show(category);
        }

        private static void HidePages()
        {
            EncyclopediaAircraft.Hide();
            EncyclopediaUnits.Hide();
        }

        private static void Bind(EncyclopediaBrowser b)
        {
            bound = b;
            tr = Traverse.Create(b);
            browseList = tr.Field("browseList").GetValue<List<UnitDefinition>>();
            TMP_Text T(string f) => tr.Field(f).GetValue<TMP_Text>();
            GameObject P(string f) => tr.Field(f).GetValue<GameObject>();
            Stat S(string name, string text, string panel = null) => new Stat { name = name, text = T(text), panel = panel == null ? null : P(panel) };
            unitName = T("unitName");
            unitDesc = T("unitDescription");
            // the rows the game shows per kind (EncyclopediaBrowser.DisplayUnitInfo), in the board's order
            statsAircraft = new[]
            {
                S("Length", "length"), S("Width", "width"), S("Height", "height"), S("Cost", "cost"), S("RCS", "rcs", "rcsPanel"),
                S("Empty Weight", "emptyWeight", "emptyWeightPanel"), S("Top Speed", "topSpeed", "topSpeedPanel"),
                S("Stall Speed", "stallSpeed", "stallSpeedPanel"), S("Maneuverability", "maneuverability", "maneuverabilityPanel"),
            };
            statsMissile = new[]
            {
                S("Length", "length"), S("Width", "width"), S("Height", "height"), S("Cost", "cost"), S("Mass", "mass", "massPanel"),
                S("Range", "range", "rangePanel"), S("Burn Time", "burnTime", "burnTimePanel"), S("Delta-V", "deltaV", "deltaVPanel"),
                S("Top Speed", "topSpeed", "topSpeedPanel"), S("Guidance", "guidance", "guidancePanel"), S("Yield", "yield", "yieldPanel"),
                S("RCS", "rcs", "rcsPanel"),
            };
            statsOther = new[]
            {
                S("Length", "length"), S("Width", "width"), S("Height", "height"), S("Cost", "cost"),
                S("Mass", "mass", "massPanel"), S("Top Speed", "topSpeed", "topSpeedPanel"),
            };
            weapons.Clear();
            if (tr.Field("weaponStationDisplays").GetValue() is Array arr)
                foreach (object d in arr)
                {
                    var dt = Traverse.Create(d);
                    weapons.Add(new Weapon { panel = dt.Field("panel").GetValue<GameObject>(), name = dt.Field("nameText").GetValue<TMP_Text>(), ammo = dt.Field("ammoText").GetValue<TMP_Text>() });
                }
            hiddenGame = null;
            lastMode = lastIndex = lastCount = -1;
        }

        /// <summary>Hides the game's encyclopedia panels (tabs, texts, arrows, back) without switching anything off.</summary>
        private static void HideGame()
        {
            if (hiddenGame != null) return;
            Transform a = unitName != null ? unitName.transform : null;
            Transform[] others = { tr.Field("aircraftTab").GetValue<Button>()?.transform, tr.Field("length").GetValue<TMP_Text>()?.transform, tr.Field("weaponPanel").GetValue<GameObject>()?.transform };
            foreach (Transform o in others)
                if (a != null && o != null)
                    while (a != null && !o.IsChildOf(a)) a = a.parent;
            if (a == null) a = unitName?.canvas?.rootCanvas?.transform;
            if (a == null) return;
            hiddenGame = a.GetComponent<CanvasGroup>() ?? a.gameObject.AddComponent<CanvasGroup>();
            hiddenGame.alpha = 0f;
            hiddenGame.interactable = false;
            hiddenGame.blocksRaycasts = false;
            Plugin.Log.LogInfo($"Encyclopedia screen: hid the game's panels ({a.name}).");
        }

        // ---------- build ----------

        private class Row { public Image bg, bar; public TextMeshProUGUI label, value; public Hit hit; }
        private static readonly List<Row> cats = new List<Row>(), units = new List<Row>(), stats = new List<Row>(), weaponRows = new List<Row>();
        private static TextMeshProUGUI catTitle, nameText, posText, descText;
        private static RectTransform unitContent, unitViewport, unitCard, descRt, specCard, weaponCard;
        private static ScrollRect unitScroll;
        private static Image headBack, prevBtn, nextBtn, backBtn;
        private static Hit headBackHit, prevHit, nextHit, backHit;

        // solid: the scene behind can be bright
        private static readonly Color BoxFill = SortieKit.BoxBg;
        private static readonly Color HoverFill = new Color32(0x22, 0x25, 0x29, 255);
        private static readonly Color PickedFill = new Color32(0x3A, 0x31, 0x21, 255);

        private const float CardW = 880, SpecW = 360;
        private static float CardX => (MenuKit.Wide - CardW) / 2f;
        private static float SpecX => MenuKit.Right - SpecW;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.EncyclopediaScreen", 121);
            Transform t = root.transform;
            MenuKit.Strips(t, 108, 962); // the scene stays clear between them, and the game's camera still reads the mouse

            headBack = MenuKit.Box(t, "HeadBack", 80, 44, 44, 44, MenuKit.Card);
            MissionsScreen.Chevron(headBack.transform, 22, 22, MenuKit.Text, true);
            headBackHit = MenuKit.Hit(headBack, Back);
            var crumb = MenuKit.Label(t, "Crumb", 12, MenuKit.Body, 138, 44, 200, 44);
            crumb.text = "<cspace=0.14em>MENU  /</cspace>";
            float cx = 138 + crumb.GetPreferredValues(crumb.text).x + 14;
            MenuKit.Label(t, "Title", 44, MenuKit.Text, cx, 40, 600, 52).text = "<cspace=0.04em>ENCYCLOPEDIA</cspace>";

            for (int i = 0; i < CatNames.Length; i++)
            {
                int idx = i;
                var r = new Row { bg = MenuKit.Box(t, "Cat", 80, 140 + i * 56, 300, 52, BoxFill) };
                r.bar = MenuKit.Box(r.bg.transform, "Bar", 0, 0, 4, 52, Color.clear);
                r.label = MenuKit.Label(r.bg.transform, "L", 21, MenuKit.Body, 20, 0, 270, 52);
                r.label.text = $"<cspace=0.04em>{CatNames[i]}</cspace>";
                r.hit = MenuKit.Hit(r.bg, () => SelectCat(idx));
                cats.Add(r);
            }

            Image list = MenuKit.Box(t, "Units", 80, 444, 300, 506, BoxFill);
            catTitle = MenuKit.Label(list.transform, "Title", 11, MenuKit.Sub, 16, 0, 268, 42);
            MenuKit.Box(list.transform, "Rule", 0, 42, 300, 2, MenuKit.Amber);
            Image vp = MenuKit.Box(list.transform, "Viewport", 0, 44, 300, 462, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            unitViewport = vp.rectTransform;
            unitContent = MenuKit.TL(vp.transform, "Rows", 0, 0, 300, 0);
            unitScroll = vp.gameObject.AddComponent<ScrollRect>();
            unitScroll.content = unitContent;
            unitScroll.viewport = unitViewport;
            unitScroll.horizontal = false;
            unitScroll.movementType = ScrollRect.MovementType.Clamped;
            unitScroll.scrollSensitivity = 42f;

            Image card = MenuKit.Box(t, "Unit", CardX, 790, CardW, 160, BoxFill);
            unitCard = card.rectTransform;
            prevBtn = MenuKit.Box(card.transform, "Prev", 0, 0, 64, 62, MenuKit.A(MenuKit.Text, 0.06f));
            MissionsScreen.Chevron(prevBtn.transform, 32, 31, MenuKit.Amber, true, 1.25f);
            prevHit = MenuKit.Hit(prevBtn, () => Step(true));
            nextBtn = MenuKit.Box(card.transform, "Next", CardW - 64, 0, 64, 62, MenuKit.A(MenuKit.Text, 0.06f));
            MissionsScreen.Chevron(nextBtn.transform, 32, 31, MenuKit.Amber, false, 1.25f);
            nextHit = MenuKit.Hit(nextBtn, () => Step(false));
            MenuKit.Box(card.transform, "Rule", 0, 62, CardW, 2, MenuKit.Amber);
            nameText = MenuKit.Label(card.transform, "Name", 34, MenuKit.Text, 64, 0, CardW - 128, 62, TextAlignmentOptions.Center);
            nameText.overflowMode = TextOverflowModes.Ellipsis;
            nameText.enableWordWrapping = false;
            posText = MenuKit.Label(card.transform, "Pos", 11, MenuKit.Dim, 0, 0, 120, 62);
            descText = MenuKit.Para(card.transform, "Desc", 19, MenuKit.Body, 24, 78, CardW - 48, 60);
            descText.lineSpacing = 0f;
            descRt = descText.rectTransform;

            Image spec = MenuKit.Box(t, "Specs", SpecX, 140, SpecW, 44, BoxFill);
            specCard = spec.rectTransform;
            MenuKit.Box(spec.transform, "Bar", 0, 0, 4, 42, MenuKit.Blue);
            MenuKit.Label(spec.transform, "Title", 18, MenuKit.Text, 14, 0, 300, 42).text = "<cspace=0.1em>SPECIFICATIONS</cspace>";
            MenuKit.Box(spec.transform, "Rule", 0, 42, SpecW, 2, MenuKit.Blue);

            Image wc = MenuKit.Box(t, "Weapons", SpecX, 600, SpecW, 44, BoxFill);
            weaponCard = wc.rectTransform;
            MenuKit.Box(wc.transform, "Bar", 0, 0, 4, 42, MenuKit.Blue);
            MenuKit.Label(wc.transform, "Title", 18, MenuKit.Text, 14, 0, 300, 42).text = "<cspace=0.1em>WEAPONS</cspace>";
            MenuKit.Box(wc.transform, "Rule", 0, 42, SpecW, 2, MenuKit.Blue);

            string lr = MissionsScreen.Has("←→") ? "← →" : "LEFT RIGHT", ud = MissionsScreen.Has("↑↓") ? "↑ ↓" : "UP DOWN";
            float hx = MissionsScreen.Hint(t, 80, 997, lr, "PREVIOUS / NEXT");
            MissionsScreen.Hint(t, hx + 22, 997, ud, "CATEGORY");
            backBtn = MenuKit.Box(t, "Back", MenuKit.Right - 150, 976, 150, 60, MenuKit.Card);
            Image esc = MenuKit.Box(backBtn.transform, "Key", 30, 21, 28, 18, MenuKit.A(MenuKit.Text, 0.1f));
            MenuKit.Label(esc.transform, "T", 11, MenuKit.Text, 0, 0, 28, 18, TextAlignmentOptions.Center).text = "ESC";
            MenuKit.Label(backBtn.transform, "L", 20, MenuKit.Text, 66, 0, 80, 60).text = "<cspace=0.1em>BACK</cspace>";
            backHit = MenuKit.Hit(backBtn, Back);

            Plugin.Log.LogInfo("Encyclopedia screen built.");
        }

        private static Row SpecRow(RectTransform card, List<Row> pool, int i)
        {
            while (pool.Count <= i)
            {
                var r = new Row { bg = MenuKit.Box(card, "Row", 0, 0, SpecW, 42, Color.clear) };
                MenuKit.Box(r.bg.transform, "Line", 0, 41, SpecW, 1, MenuKit.A(MenuKit.Text, 0.08f));
                r.label = MenuKit.Label(r.bg.transform, "K", 18, MenuKit.Sub, 16, 0, 200, 42);
                r.value = MenuKit.Label(r.bg.transform, "V", 15, MenuKit.Text, 150, 0, SpecW - 166, 42, TextAlignmentOptions.MidlineRight);
                r.value.overflowMode = TextOverflowModes.Ellipsis;
                r.value.enableWordWrapping = false;
                pool.Add(r);
            }
            return pool[i];
        }

        // ---------- actions ----------

        private static int CatIndex(EncyclopediaBrowser b) => Array.IndexOf(CatModes, b.mode);

        internal static void SelectCat(int i)
        {
            EncyclopediaBrowser b = bound;
            if (b == null || i == CatIndex(b)) return;
            switch (CatModes[i])
            {
                case EncyclopediaBrowser.EncyclopediaMode.Aircraft: b.SelectAircraft(); break;
                case EncyclopediaBrowser.EncyclopediaMode.Vehicle: b.SelectVehicles(); break;
                case EncyclopediaBrowser.EncyclopediaMode.Ship: b.SelectShips(); break;
                case EncyclopediaBrowser.EncyclopediaMode.Building: b.SelectBuildings(); break;
                case EncyclopediaBrowser.EncyclopediaMode.Missile: b.SelectMissiles(); break;
            }
        }

        private static void Step(bool backwards) { if (bound != null && browseList.Count > 1) bound.NextUnit(backwards); }

        /// <summary>The game's list of the open category. Its Browsable entries can be jumped to by their place in it.</summary>
        internal static IReadOnlyList<UnitDefinition> BrowseList => browseList;
        internal static bool Browsable(UnitDefinition d) => d != null && !d.NotAllowed(includeEventContent: false);
        /// <summary>The place in BrowseList of the unit that is shown.</summary>
        internal static int Index => tr.Field("index").GetValue<int>();
        internal static Unit ShownUnit => bound != null ? bound.GetSpawnedUnit() : null;

        /// <summary>One of the texts the game's own page fills for the unit that is shown ("emptyWeight").</summary>
        internal static string GameText(string field) => tr.Field(field).GetValue<TMP_Text>()?.text ?? "";

        /// <summary>Jumps to browseList[target] through the game's own NextUnit (one step forward from just before it).</summary>
        internal static void Jump(int target)
        {
            if (bound == null || browseList.Count < 2) return;
            int cur = tr.Field("index").GetValue<int>();
            if (cur == target) return;
            tr.Field("index").SetValue((target - 1 + browseList.Count) % browseList.Count);
            bound.NextUnit(false);
        }

        internal static void Back()
        {
            if (bound == null) return;
            if (root != null) root.SetActive(false);
            bound.BackToMenu();
        }

        private static void Keys(EncyclopediaBrowser b)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) { Back(); return; }
            if (Input.GetKeyDown(KeyCode.LeftArrow)) Step(true);
            if (Input.GetKeyDown(KeyCode.RightArrow)) Step(false);
            int c = CatIndex(b);
            if (Input.GetKeyDown(KeyCode.UpArrow) && c > 0) SelectCat(c - 1);
            if (Input.GetKeyDown(KeyCode.DownArrow) && c < CatNames.Length - 1) SelectCat(c + 1);
        }

        // ---------- sync and paint ----------

        private static void Sync(EncyclopediaBrowser b)
        {
            int mode = CatIndex(b), index = tr.Field("index").GetValue<int>();
            if (mode == lastMode && index == lastIndex && browseList.Count == lastCount) return;
            bool listChanged = mode != lastMode || browseList.Count != lastCount;
            lastMode = mode; lastIndex = index; lastCount = browseList.Count;

            if (listChanged)
            {
                Ui.SetText(catTitle, $"<cspace=0.1em>{CatNames[Mathf.Max(0, mode)]}</cspace>");
                shown.Clear();
                for (int i = 0; i < browseList.Count; i++)
                    if (Browsable(browseList[i])) shown.Add(i);
                for (int i = 0; i < Math.Max(shown.Count, units.Count); i++)
                {
                    if (i >= units.Count)
                    {
                        var r = new Row { bg = MenuKit.Box(unitContent, "Unit", 0, i * 42, 300, 42, Color.clear) };
                        r.bar = MenuKit.Box(r.bg.transform, "Bar", 0, 0, 4, 42, Color.clear);
                        MenuKit.Box(r.bg.transform, "Line", 0, 41, 300, 1, MenuKit.A(MenuKit.Text, 0.06f));
                        r.label = MenuKit.Label(r.bg.transform, "L", 19, MenuKit.Body, 20, 0, 264, 42);
                        r.label.overflowMode = TextOverflowModes.Ellipsis;
                        r.label.enableWordWrapping = false;
                        int k = i;
                        r.hit = MenuKit.Hit(r.bg, () => { if (k < shown.Count) Jump(shown[k]); });
                        units.Add(r);
                    }
                    bool use = i < shown.Count;
                    units[i].bg.gameObject.SetActive(use);
                    if (use) Ui.SetText(units[i].label, MissionsScreen.Esc(browseList[shown[i]].unitName ?? ""));
                }
                unitContent.sizeDelta = new Vector2(300, shown.Count * 42);
                unitContent.anchoredPosition = Vector2.zero;
            }

            // keep the selected row in view
            int pos = shown.IndexOf(index);
            if (pos >= 0)
            {
                float top = pos * 42, y = unitContent.anchoredPosition.y, view = unitViewport.rect.height;
                if (top < y) y = top;
                else if (top + 42 > y + view) y = top + 42 - view;
                unitContent.anchoredPosition = new Vector2(0, y);
            }
            Ui.SetText(posText, pos >= 0 ? $"{pos + 1} / {shown.Count}" : "");
        }

        private static void Paint()
        {
            int mode = CatIndex(bound), index = tr.Field("index").GetValue<int>();
            for (int i = 0; i < cats.Count; i++)
            {
                Row r = cats[i];
                bool on = i == mode;
                r.bg.color = on ? PickedFill : r.hit.hover ? HoverFill : BoxFill;
                r.bar.color = on ? MenuKit.Amber : Color.clear;
                r.label.color = on || r.hit.hover ? MenuKit.Text : MenuKit.Body;
            }
            for (int i = 0; i < shown.Count && i < units.Count; i++)
            {
                Row r = units[i];
                bool on = shown[i] == index;
                r.bg.color = on ? MenuKit.A(MenuKit.Amber, 0.14f) : r.hit.hover ? MenuKit.A(MenuKit.Text, 0.06f) : Color.clear;
                r.bar.color = on ? MenuKit.Amber : Color.clear;
                r.label.color = on || r.hit.hover ? MenuKit.Text : MenuKit.Body;
            }

            // name, position and description, the game's own texts
            string name = unitName != null ? unitName.text : "";
            Ui.SetText(nameText, $"<cspace=0.04em>{MissionsScreen.Esc(name)}</cspace>");
            float nw = Mathf.Min(nameText.GetPreferredValues(nameText.text).x, CardW - 128 - 140);
            MenuKit.Move(posText.rectTransform, CardW / 2 + nw / 2 + 14, 0, 120, 62);
            string desc = unitDesc != null ? (unitDesc.text ?? "").Trim() : "";
            if (descText.text != desc)
            {
                descText.text = MissionsScreen.Esc(desc);
                float h = Mathf.Ceil(MenuKit.Height(descText, descText.text, CardW - 48));
                MenuKit.Move(descRt, 24, 78, CardW - 48, h);
                float ch = 64 + 14 + h + 18;
                MenuKit.Move(unitCard, CardX, 950 - ch, CardW, ch); // grows upward, bottom at the list's bottom
            }

            // specifications: the rows the game has switched on
            Stat[] set = mode == 0 ? statsAircraft : mode == 4 ? statsMissile : statsOther;
            int n = 0;
            foreach (Stat s in set)
            {
                if (s.text == null || (s.panel != null && !PanelOn(s.panel))) continue;
                Row r = SpecRow(specCard, stats, n);
                r.bg.gameObject.SetActive(true);
                MenuKit.Move(r.bg.rectTransform, 0, 44 + n * 42, SpecW, 42);
                Ui.SetText(r.label, s.name);
                Ui.SetText(r.value, MissionsScreen.Esc(s.text.text ?? ""));
                n++;
            }
            for (int i = n; i < stats.Count; i++) stats[i].bg.gameObject.SetActive(false);
            specCard.sizeDelta = new Vector2(SpecW, 44 + n * 42);

            // weapons the unit carries, as the game lists them
            int w = 0;
            foreach (Weapon wp in weapons)
            {
                if (wp.panel == null || !PanelOn(wp.panel) || wp.name == null) continue;
                Row r = SpecRow(weaponCard, weaponRows, w);
                r.bg.gameObject.SetActive(true);
                MenuKit.Move(r.bg.rectTransform, 0, 44 + w * 42, SpecW, 42);
                Ui.SetText(r.label, MissionsScreen.Esc(wp.name.text ?? ""));
                Ui.SetText(r.value, MissionsScreen.Esc(wp.ammo != null ? wp.ammo.text ?? "" : ""));
                w++;
            }
            for (int i = w; i < weaponRows.Count; i++) weaponRows[i].bg.gameObject.SetActive(false);
            weaponCard.gameObject.SetActive(w > 0);
            MenuKit.Move(weaponCard, SpecX, 140 + specCard.sizeDelta.y + 16, SpecW, 44 + w * 42);

            headBack.color = headBackHit.hover ? MenuKit.CardStrong : MenuKit.Card;
            backBtn.color = backHit.hover ? MenuKit.CardStrong : MenuKit.Card;
            prevBtn.color = MenuKit.A(MenuKit.Text, prevHit.hover ? 0.14f : 0.06f);
            nextBtn.color = MenuKit.A(MenuKit.Text, nextHit.hover ? 0.14f : 0.06f);
        }

        /// <summary>The game's own switch for a row: its panel's activeSelf (the panels sit under the hidden game UI).</summary>
        private static bool PanelOn(GameObject panel) => panel.activeSelf;
    }
}
