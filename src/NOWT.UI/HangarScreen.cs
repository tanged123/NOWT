using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using C = NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Hangar screen, Sortie style, in three steps (hangar canvas, board "Hangar as three steps"):
    /// 1 Aircraft, 2 Loadout, 3 Fuel and check + Fly. The game's AircraftSelectionMenu stays alive but invisible
    /// (CanvasGroup alpha 0, no clicks) and this screen drives it: every button calls the game's own button or
    /// method, so buying, selling, requisition, loadout and Fly keep the game's rules. Texts (value, payload,
    /// weights, P/W, RCS, funds...) are read from the game's own labels. The game's pop-ups (donate panel,
    /// no-hangars notice, reserve notice) are raised above this screen.
    /// This file: the screen itself, the header (steps, spawn point, funds, escalation) and shared parts.
    /// The steps are in HangarAircraftStep, HangarLoadoutStep and HangarCheckStep.
    /// </summary>
    internal static partial class HangarScreen
    {
        internal static AircraftSelectionMenu menu;
        public static bool Visible { get; private set; }

        /// <summary>The canvas and the room between the strips (Compact, the size rule).</summary>
        private const float H = C.ScreenH, PanelMostH = C.PanelMost;
        private static float W => C.ScreenW;
        /// <summary>The way forward stands in the bottom right corner, without a strip behind it.</summary>
        private const float NextH = C.GoH, NextY = C.GoY;

        private static GameObject root;
        private static RectTransform frame;
        private static Canvas canvas;
        private static CanvasScaler scaler;
        private static bool failed;
        private static int step;
        private static readonly RectTransform[] pages = new RectTransform[3];
        private static float nextFlyCheck;
        private static readonly MethodInfo updateReadouts = AccessTools.Method(typeof(AircraftSelectionMenu), "UpdateReadouts");

        // ---------- reflection on the game's menu ----------

        private static readonly Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>();

        private static FieldInfo Field(object o, string name)
        {
            string key = o.GetType().FullName + "." + name;
            if (!fields.TryGetValue(key, out FieldInfo fi))
            {
                fi = AccessTools.Field(o.GetType(), name);
                fields[key] = fi;
                if (fi == null) Plugin.Log.LogWarning($"Hangar screen: no field {key}");
            }
            return fi;
        }

        private static T F<T>(object o, string name) where T : class => o == null ? null : Field(o, name)?.GetValue(o) as T;
        private static float Num(object o, string name) => o != null && Field(o, name)?.GetValue(o) is float f ? f : 0f;
        private static string Txt(object o, string name) => F<TMP_Text>(o, name)?.text ?? "";
        private static bool On(object o, string name) { var b = F<Behaviour>(o, name); return b != null && b.enabled; }

        // ---------- per frame ----------

        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                if (!ShouldShow())
                {
                    if (Visible) Hide();
                    ReleaseView();
                    return;
                }
                if (root == null) Build();
                if (!Visible) // every visit starts at the aircraft, with everything in view
                {
                    step = 0;
                    curtain.Set(false);
                }
                if (!root.activeSelf) root.SetActive(true);
                Visible = true;
                FitAspect();
                HideGameMenu();
                HideModButtons();
                Keys();
                Refresh();
                FrameView();
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Hangar screen error, turning it off for this session: {e}");
                try { Hide(); } catch { /* ignore */ }
                try { ReleaseView(); } catch { /* ignore */ }
            }
        }

        /// <summary>This screen stands in for the game's hangar menu, whether or not it is open now.</summary>
        internal static bool Wanted => !failed && Plugin.Cfg.HangarScreen.Value && Plugin.Cfg.NewHud.Value && !ModCompat.UiPlus.OwnsHud && Plugin.AllowedHere();

        private static bool ShouldShow()
        {
            if (!Wanted || ModCompat.GroundControl.CommanderActive) return false;
            if (menu == null || !menu.isActiveAndEnabled || GameplayUI.GameIsPaused) return false;
            return CameraStateManager.cameraMode == CameraMode.selection;
        }

        private static void Hide()
        {
            Visible = false;
            previewHover = null;
            CloseCargo();
            EndDrag();
            LeaveSearch();
            RestoreGameMenu();
            HidePreview();
            if (root != null) root.SetActive(false);
        }

        private static void LeaveSearch()
        {
            if (list != null && list.search.isFocused) list.search.DeactivateInputField();
            if (weaponSearch != null && weaponSearch.isFocused) weaponSearch.DeactivateInputField();
        }

        internal static bool Owns(Canvas c) => root != null && c != null && c.gameObject == root;

        /// <summary>Puts the screen away at once: an RTS mod's command view is about to open.</summary>
        internal static void StepAside()
        {
            if (Visible) Hide();
        }

        private static void GoTo(int s)
        {
            s = Mathf.Clamp(s, 0, 2);
            if (s == step) return;
            LeaveSearch();
            previewHover = null;
            CloseCargo();
            EndDrag();
            step = s;
        }

        /// <summary>H hides the panels, as in the main menu and the encyclopedia, unless a text field or the chat has the keys.</summary>
        private static void Keys()
        {
            GameObject picked = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            bool typing = picked != null && ((picked.TryGetComponent(out TMP_InputField tmp) && tmp.isFocused)
                || (picked.TryGetComponent(out InputField field) && field.isFocused));
            if (!typing && Input.GetKeyDown(KeyCode.H)) curtain.Toggle();
        }

        private static void Refresh()
        {
            var inv = F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu");
            var loadout = F<LoadoutSelector>(menu, "loadoutSelector");
            var player = F<Player>(menu, "localPlayer");
            if (inv == null || loadout == null || player == null) return;
            var selected = F<AircraftDefinition>(inv, "selectedType");

            for (int i = 0; i < pages.Length; i++)
                if (pages[i].gameObject.activeSelf != (i == step)) pages[i].gameObject.SetActive(i == step);
            DrawHeader();
            if (step != 1) previewHover = null;
            switch (step)
            {
                case 0: DrawAircraft(inv, player, selected); break;
                case 1: DrawLoadout(loadout, selected); break;
                default: DrawCheck(loadout, player, selected); break;
            }
            UpdatePreview(selected);
        }

        // ---------- hiding the game's menu ----------

        private static readonly List<Hidden> hiddenGroups = new List<Hidden>();
        private static AircraftSelectionMenu hiddenFor;

        /// <summary>
        /// Fades the game's hangar panels to nothing (and lets clicks through) by putting a CanvasGroup on the
        /// top-level object under the canvas that holds each of the menu's parts. GameNotices shows its pop-ups.
        /// </summary>
        private static void HideGameMenu()
        {
            if (hiddenFor == menu && hiddenGroups.Count > 0)
            {
                // the game may fade its own groups: keep ours applied
                foreach (Hidden h in hiddenGroups)
                    if (h.g != null) Apply(h.g, h.alpha, h.raycasts, h.ignoreParent);
                return;
            }
            RestoreGameMenu();
            hiddenFor = menu;
            var inv = F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu");
            var loadout = F<LoadoutSelector>(menu, "loadoutSelector");
            var tops = new HashSet<Transform>();
            foreach (Component c in new Component[] { menu, inv, loadout })
            {
                Transform top = TopUnderCanvas(c);
                if (top != null) tops.Add(top);
            }
            foreach (Transform t in tops) hiddenGroups.Add(Group(t.gameObject, 0f, false, false));
            // the game's cargo editor is driven from our cargo panel (HangarCargo): keep it hidden wherever it sits
            var cargoUis = new HashSet<CargoManagerUI>();
            var sels = F<List<WeaponSelector>>(loadout, "weaponSelectors");
            if (sels != null)
                foreach (WeaponSelector s in sels)
                {
                    var c = F<CargoManagerUI>(s, "cargoManagerUI");
                    if (c != null && cargoUis.Add(c)) hiddenGroups.Add(Group(c.gameObject, 0f, false, true));
                }
        }

        /// <summary>One of the game menu's popups while this screen covers it, for GameNotices; null otherwise.</summary>
        internal static GameObject GamePanel(string name)
        {
            if (!Visible || menu == null) return null;
            return name == "inventoryNotice"
                ? F<GameObject>(F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu"), "reserveNotice")
                : F<GameObject>(menu, name);
        }

        private static Transform TopUnderCanvas(Component c)
        {
            if (c == null) return null;
            Canvas cv = c.GetComponentInParent<Canvas>();
            if (cv == null) return c.transform;
            Transform rootT = cv.rootCanvas.transform, t = c.transform;
            if (t == rootT) return null;
            while (t.parent != null && t.parent != rootT) t = t.parent;
            return t;
        }

        /// <summary>A CanvasGroup we set: ours (added) or the game's own (its values kept to put back).</summary>
        private class Hidden
        {
            public CanvasGroup g;
            public bool added;
            public float alpha, oldAlpha;
            public bool raycasts, oldRaycasts, ignoreParent, oldIgnore;
        }

        private static Hidden Group(GameObject go, float alpha, bool raycasts, bool ignoreParent)
        {
            var h = new Hidden { alpha = alpha, raycasts = raycasts, ignoreParent = ignoreParent };
            h.g = go.GetComponent<CanvasGroup>();
            if (h.g == null) { h.g = go.AddComponent<CanvasGroup>(); h.added = true; }
            else { h.oldAlpha = h.g.alpha; h.oldRaycasts = h.g.blocksRaycasts; h.oldIgnore = h.g.ignoreParentGroups; }
            Apply(h.g, alpha, raycasts, ignoreParent);
            return h;
        }

        private static void Apply(CanvasGroup g, float alpha, bool raycasts, bool ignoreParent)
        {
            if (g.alpha != alpha) g.alpha = alpha;
            if (g.blocksRaycasts != raycasts) g.blocksRaycasts = raycasts;
            if (g.ignoreParentGroups != ignoreParent) g.ignoreParentGroups = ignoreParent;
        }

        private static void RestoreGameMenu()
        {
            foreach (Hidden h in hiddenGroups)
            {
                if (h.g == null) continue;
                if (h.added) UnityEngine.Object.Destroy(h.g);
                else Apply(h.g, h.oldAlpha, h.oldRaycasts, h.oldIgnore);
            }
            hiddenGroups.Clear();
            hiddenFor = null;
        }

        // ---------- header: steps · spawn point · funds (and escalation on step 3) ----------

        private static readonly string[] StepNames = { "Aircraft", "Loadout", "Fuel and check" };
        private static readonly EncyclopediaKit.Tab[] stepTabs = new EncyclopediaKit.Tab[3];
        private static TextMeshProUGUI spawnName, fundsVal, escState;
        private static Hit prevSpawn, nextSpawn;
        private static LineMark prevMark, nextMark;
        private static RectTransform escGroup;
        private static readonly Image[] escFill = new Image[3];
        private static Image escMarker;
        private const float EscW = 440f, EscSegW = (EscW - 8f) / 3f, EscBarY = 62f, EscBarH = 8f, FundsW = 260f, ArrowW = 64f;
        /// <summary>The spawn point's room, between the tabs and the escalation, in the middle where there is room for that.</summary>
        private static float spawnMid, spawnMost;

        private static void BuildHeader(Transform t)
        {
            float x = C.Edge;
            for (int i = 0; i < 3; i++)
            {
                int s = i;
                stepTabs[i] = EncyclopediaKit.MakeTab(t, StepNames[i], ref x, 0, C.Strip, () => GoTo(s));
            }

            // funds, right
            float fx = W - C.Edge - FundsW;
            fundsVal = S.Label(t, "Funds", Fc.TextMedium, C.Title, S.White, fx, 0, FundsW, C.Strip, 0f, TextAlignmentOptions.MidlineRight);
            ShrinkToFit(fundsVal, 24f);

            // the spawn point between two arrows
            float left = x + ArrowW, right = fx - EscW - 2f * C.Edge - ArrowW;
            spawnMid = Mathf.Clamp(W / 2f, left, right);
            spawnMost = Mathf.Min(760f, 2f * Mathf.Min(spawnMid - left, right - spawnMid));
            if (spawnMost < 480f)
            {
                spawnMid = (left + right) / 2f;
                spawnMost = right - left;
            }
            prevSpawn = SpawnArrow(t, "PrevSpawn", true, () => menu.GoToPreviousAirbase(), out prevMark);
            nextSpawn = SpawnArrow(t, "NextSpawn", false, () => menu.GoToNextAirbase(), out nextMark);
            spawnName = S.Label(t, "SpawnName", Fc.TextMedium, C.Label, S.White, spawnMid - spawnMost / 2f, 0, spawnMost, C.Strip, 0f, TextAlignmentOptions.Center);
            ShrinkToFit(spawnName, 22f);

            // escalation (step 3): three zones, the current one filled, a marker where the mission stands
            escGroup = MenuKit.TL(t, "Escalation", fx - C.Edge - EscW, 0, EscW, C.Strip);
            Lbl(escGroup, "Escalation", 0, 14, 180);
            escState = S.Label(escGroup, "State", Fc.TextMedium, C.Caption, S.White, 180, 14, EscW - 180, 36, 0f, TextAlignmentOptions.MidlineRight);
            Color[] fill = { S.Body, S.Amber, S.Red };
            for (int i = 0; i < 3; i++)
            {
                float sx = i * (EscSegW + 4f);
                MenuKit.Box(escGroup, "Zone" + i, sx, EscBarY, EscSegW, EscBarH, S.Picked);
                escFill[i] = MenuKit.Box(escGroup, "Fill" + i, sx, EscBarY, 0, EscBarH, fill[i]);
            }
            escMarker = MenuKit.Box(escGroup, "Marker", 0, EscBarY - 5f, 4, EscBarH + 10f, S.White);
        }

        private static Hit SpawnArrow(Transform t, string name, bool left, Action go, out LineMark mark)
        {
            Image box = MenuKit.Box(t, name, 0, 0, ArrowW, C.Strip, Color.clear);
            mark = LineMark.Chevron(box.transform, ArrowW / 2f, C.Strip / 2f, S.Dim, left, 1.3f);
            return MenuKit.Hit(box, () => { AirStart.Clear(); go(); });
        }

        private static void DrawHeader()
        {
            for (int i = 0; i < 3; i++) EncyclopediaKit.PaintTab(stepTabs[i], i == step);

            var airbase = F<Airbase>(menu, "airbase");
            string baseName = AirStart.On ? AirStart.Name : Txt(menu, "airbaseName");
            if (string.IsNullOrEmpty(baseName) && airbase != null) baseName = airbase.SavedAirbase?.DisplayName ?? airbase.name;
            Ui.SetText(spawnName, MissionsScreen.Esc(baseName ?? ""));
            float half = Mathf.Min(spawnMost, S.Width(spawnName)) / 2f; // the arrows stand at the name
            ((RectTransform)prevSpawn.transform).anchoredPosition = new Vector2(spawnMid - half - ArrowW, 0f);
            ((RectTransform)nextSpawn.transform).anchoredPosition = new Vector2(spawnMid + half, 0f);
            prevMark.color = prevSpawn.hover ? S.White : S.Dim;
            nextMark.color = nextSpawn.hover ? S.White : S.Dim;
            Ui.SetText(fundsVal, Txt(menu, "playerAllocation"));

            bool esc = step == 2;
            if (escGroup.gameObject.activeSelf != esc) escGroup.gameObject.SetActive(esc);
            if (esc) DrawEscalation();
        }

        private static void DrawEscalation()
        {
            var mm = NetworkSceneSingleton<MissionManager>.i;
            if (mm == null) return;
            float e = mm.currentEscalation, tac = mm.tacticalThreshold, strat = mm.strategicThreshold;
            float pos; // 0..3 across the three zones
            string state;
            Color sc;
            if (e < tac) { pos = Mathf.InverseLerp(0f, tac, e); state = "Non-nuclear"; sc = S.White; }
            else if (e < strat) { pos = 1f + Mathf.InverseLerp(tac, strat, e); state = "Tactical"; sc = S.Amber; }
            else { pos = 2f + Mathf.InverseLerp(strat, 2f * strat, e); state = "Strategic"; sc = S.Red; }
            for (int i = 0; i < 3; i++)
                escFill[i].rectTransform.sizeDelta = new Vector2(EscSegW * Mathf.Clamp01(pos - i), EscBarH);
            int seg = Mathf.Min(2, (int)pos);
            escMarker.rectTransform.anchoredPosition = new Vector2(seg * (EscSegW + 4f) + EscSegW * Mathf.Clamp01(pos - seg) - 2f, 5f - EscBarY);
            Ui.SetText(escState, state);
            escState.color = sc;
        }

        // ---------- shared parts ----------

        /// <summary>
        /// A button: a flat plate with a word on it. Gold is for the one that leads on, and there is one of those on a
        /// page at most. Width 0 = fit the text.
        /// </summary>
        internal class SBtn
        {
            public RectTransform rt;
            public Plate plate;   // the pointer target too
            public TextMeshProUGUI label;
            public Hit hit;
            public bool enabled = true, gold;
            public bool picked;   // one of a few to choose from, and this is it
            public bool loose;    // stands on the world, not on a panel: as dark as a panel is
            public float pad;
            public bool alarm;    // red while a delete waits for its confirm
        }

        internal static SBtn MakeBtn(Transform p, string name, float x, float y, float h, string text, bool gold, Action click,
            float w = 0f, float size = C.Label, float padding = 32f, bool loose = false)
        {
            var b = new SBtn { gold = gold, loose = loose, pad = padding, rt = MenuKit.TL(p, name, x, y, 10, h) };
            b.plate = b.rt.gameObject.AddComponent<Plate>();
            b.label = S.Label(b.rt, "Label", Fc.TextMedium, size, gold ? S.Ink : S.White, 0, 0, 10, h, 0f, TextAlignmentOptions.Center);
            b.label.text = text;
            if (w <= 0f) w = S.Width(b.label) + 2f * padding;
            b.rt.sizeDelta = b.label.rectTransform.sizeDelta = new Vector2(w, h);
            b.hit = MenuKit.Hit(b.plate, () => { if (b.enabled) click(); });
            Paint(b, true);
            return b;
        }

        /// <summary>New text for a button that fits its text; returns its new width.</summary>
        internal static float Relabel(SBtn b, string text)
        {
            if (b.label.text != text)
            {
                b.label.text = text;
                b.rt.sizeDelta = b.label.rectTransform.sizeDelta = new Vector2(S.Width(b.label) + 2f * b.pad, b.rt.sizeDelta.y);
            }
            return b.rt.sizeDelta.x;
        }

        /// <summary>A caption in one of the hangar's panels.</summary>
        private static TextMeshProUGUI Caption(Transform p, string text, float x, float y, float w = 400f, TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft) =>
            Lbl(p, text, x, y, w, a);

        /// <summary>A button in one of the hangar's panels, for a line of <see cref="C.ButtonH"/>.</summary>
        private static SBtn PanelBtn(Transform p, string name, float x, float y, string text, bool gold, Action click, float w = 0f, float h = C.ButtonH) =>
            MakeBtn(p, name, x, y, h, text, gold, click, w);

        /// <summary>The way forward, gold, in the bottom right corner.</summary>
        private static SBtn CornerBtn(Transform p, string name, string text, float h, Action click)
        {
            SBtn b = MakeBtn(p, name, 0, H - C.Edge - h, h, text, true, click, padding: 56f, loose: true);
            b.rt.anchoredPosition = new Vector2(W - C.Edge - b.rt.sizeDelta.x, -(H - C.Edge - h));
            return b;
        }

        /// <summary>One line on a dark box, left of a button and only while there is something to say: why it can't be pressed.</summary>
        private sealed class Reason
        {
            private readonly RectTransform box;
            private readonly TextMeshProUGUI text;
            private readonly float right, y;

            public Reason(Transform p, SBtn button)
            {
                right = button.rt.anchoredPosition.x - C.Gap;
                y = -button.rt.anchoredPosition.y + (button.rt.sizeDelta.y - C.ButtonH) / 2f;
                box = MenuKit.Box(p, "Reason", 0, y, 10, C.ButtonH, S.Panel).rectTransform;
                text = S.Label(box, "Text", Fc.Text, C.Reading, S.Red, C.Pad, 0, 10, C.ButtonH);
                box.gameObject.SetActive(false);
            }

            public void Set(string reason)
            {
                bool any = reason.Length > 0;
                if (box.gameObject.activeSelf != any) box.gameObject.SetActive(any);
                if (!any || text.text == reason) return;
                text.text = reason;
                float w = S.Width(text) + 4f;
                text.rectTransform.sizeDelta = new Vector2(w, C.ButtonH);
                MenuKit.Move(box, right - w - 2f * C.Pad, y, w + 2f * C.Pad, C.ButtonH);
            }
        }

        internal static void Paint(SBtn b, bool enabled)
        {
            b.enabled = enabled;
            bool hot = enabled && b.hit != null && b.hit.hover, gold = b.gold && enabled && !b.alarm;
            Color back = b.loose ? S.Panel : S.Button;
            b.plate.SetFill(gold ? (hot ? Color.Lerp(S.Gold, S.White, 0.18f) : S.Gold) : b.picked ? S.ButtonOn : hot ? S.ButtonHot : back);
            b.label.color = b.alarm ? S.Red : gold ? S.Ink : enabled ? S.White : S.Faint;
        }

        /// <summary>A small quiet label over a value.</summary>
        internal static TextMeshProUGUI Lbl(Transform p, string text, float x, float y, float w = 400f, TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft,
            float size = C.Caption)
        {
            var l = S.Label(p, "Lbl " + text, Fc.Text, size, S.Dim, x, y, w, size + 8f, 0f, a);
            l.text = text;
            return l;
        }

        /// <summary>A flat dark box, a menu's panel.</summary>
        internal static RectTransform SBox(Transform p, string name, float x, float y, float w, float h) =>
            SettingsScreen.NBox(p, name, x, y, w, h).rectTransform;

        /// <summary>A one-line Saira label that cuts long text with "…" (rect tall enough for Saira's line).</summary>
        internal static TextMeshProUGUI Cut(Transform p, string name, Fc face, float size, Color c, float x, float y, float w, float h,
            TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft)
        {
            var t = S.Label(p, name, face, size, c, x, y, w, h, 0f, a);
            t.overflowMode = TextOverflowModes.Ellipsis;
            // Saira's line is 1.57 em tall, more than many of these boxes; with Ellipsis a first line that
            // doesn't fit vertically draws nothing. Equal negative top/bottom margins give it headroom
            // without moving the midline, and it still ellipsizes horizontally.
            t.margin = new Vector4(0f, -size, 0f, -size);
            return t;
        }

        /// <summary>
        /// A vertical scroll area with a thin bar at its right edge. Content is placed top-left. barX/barY/barH place
        /// the bar elsewhere, for an area that reaches past its content.
        /// </summary>
        internal static ScrollRect Scroller(Transform p, string name, float x, float y, float w, float h, out RectTransform content,
            float barX = float.NaN, float barY = float.NaN, float barH = float.NaN)
        {
            Image vp = MenuKit.Box(p, name, x, y, w, h, Color.clear);
            vp.raycastTarget = true; // the wheel works over gaps too
            vp.gameObject.AddComponent<RectMask2D>();
            content = MenuKit.TL(vp.transform, "Content", 0, 0, w, 0);

            Scrollbar bar = MakeScrollbar(p, name + "Bar", float.IsNaN(barX) ? x + w - 6 : barX, float.IsNaN(barY) ? y : barY,
                float.IsNaN(barH) ? h : barH);

            var sr = vp.gameObject.AddComponent<ScrollRect>();
            sr.content = content;
            sr.viewport = vp.rectTransform;
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 40f;
            sr.verticalScrollbar = bar;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return sr;
        }

        /// <summary>Moves a scroll area built with <see cref="Scroller"/>, its bar along with it at the area's right edge.</summary>
        internal static void MoveScroller(ScrollRect sr, float x, float y, float w, float h)
        {
            MenuKit.Move(sr.viewport, x, y, w, h);
            MenuKit.Move((RectTransform)sr.verticalScrollbar.transform, x + w - 6, y, 6, h);
        }

        /// <summary>The thin vertical bar of a scroll area, 6 wide.</summary>
        private static Scrollbar MakeScrollbar(Transform p, string name, float x, float y, float h)
        {
            Image track = MenuKit.Box(p, name, x, y, 6, h, S.Line);
            track.raycastTarget = true;
            Image handle = Ui.Image(track.rectTransform, "Handle", S.Edge);
            handle.raycastTarget = true;
            Ui.Fill(handle.rectTransform);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            var cb = bar.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.4f, 1.4f, 1.4f, 1f);
            cb.pressedColor = Color.white;
            cb.selectedColor = Color.white;
            bar.colors = cb;
            bar.navigation = new Navigation { mode = Navigation.Mode.None };
            return bar;
        }

        /// <summary>A slider: a 4-unit track, white up to the value, with a thumb. Drag or click anywhere on it.</summary>
        private class Track
        {
            public RectTransform rt;
            public Image fill, thumb;
            public void Set(float f)
            {
                float w = rt.rect.width * Mathf.Clamp01(f);
                fill.rectTransform.sizeDelta = new Vector2(w, 4f);
                thumb.rectTransform.anchoredPosition = new Vector2(w, 0f);
            }
        }

        private static Track MakeSlider(Transform p, string name, float x, float y, float w, Action<float> set)
        {
            Image hitArea = MenuKit.Box(p, name, x, y, w, 36, Color.clear);
            var tr = new Track { rt = MenuKit.Box(hitArea.transform, "Track", 0, 16, w, 4, S.Line).rectTransform };
            tr.fill = MenuKit.Box(tr.rt, "Fill", 0, 0, 0, 4, S.White);
            tr.thumb = Ui.Image(tr.rt, "Thumb", S.White);
            tr.thumb.raycastTarget = false;
            Ui.Place(tr.thumb.rectTransform, new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16, 36));
            MenuKit.Hit(hitArea, null).drag = e =>
            {
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(tr.rt, e.position, e.pressEventCamera, out Vector2 pt)) return;
                Rect r = tr.rt.rect;
                set(Mathf.Clamp01((pt.x - r.xMin) / r.width));
            };
            return tr;
        }

        /// <summary>"AGM-48 x2" → "AGM-48 ×2"; "12.7mm Machine Gun (500 rounds)" → "12.7mm Machine Gun, 500 rds".</summary>
        internal static string Pretty(string text)
        {
            if (string.IsNullOrEmpty(text)) return "-";
            Split(text, true, out string name, out string qty);
            if (qty == "" || qty == "1") return name;
            return Rounds.IsMatch(text) ? $"{name}, {qty} rds" : $"{name} ×{qty}";
        }

        internal static void Press(Button b)
        {
            if (b != null && b.interactable) b.onClick.Invoke();
        }

        // ---------- building ----------

        /// <summary>As MenuKit.AspectFit: scales by height, or by width on a screen narrower than the layout.</summary>
        private static void FitAspect()
        {
            if (scaler == null) return;
            float m = MenuKit.MatchFor(scaler.referenceResolution);
            if (scaler.matchWidthOrHeight != m) scaler.matchWidthOrHeight = m;
        }

        /// <summary>Everything on the screen but the hangar itself.</summary>
        private static C.Curtain curtain;

        private static void Build()
        {
            root = new GameObject("NOWT.HangarScreen");
            UnityEngine.Object.DontDestroyOnLoad(root);
            root.layer = 5;
            canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(W, H);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            FitAspect();
            root.AddComponent<GraphicRaycaster>();
            root.AddComponent<MenuMark>();

            MenuKit.Clicks(root.transform); // the game's own hangar view stays clear behind the boxes
            curtain = new C.Curtain(root.transform);
            frame = Ui.Place(Ui.Rect("Frame", curtain.panels), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H));
            MenuKit.HeadStrip(frame, C.Strip);

            for (int i = 0; i < 3; i++) pages[i] = MenuKit.TL(frame, "Step" + (i + 1), 0, 0, W, H);
            BuildHeader(frame);
            BuildAircraftStep(pages[0]);
            BuildLoadoutStep(pages[1]);
            BuildCheckStep(pages[2]);
            Plugin.Log.LogInfo("Hangar screen built.");
        }
    }

    [HarmonyPatch(typeof(AircraftSelectionMenu), "OnEnable")]
    internal static class HangarMenuPatch
    {
        private static void Postfix(AircraftSelectionMenu __instance) => HangarScreen.menu = __instance;
    }
}
