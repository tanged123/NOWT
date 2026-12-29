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
        private const float H = C.ScreenH, PanelMostH = C.FootY - C.Edge - C.PanelY;
        private static float W => C.ScreenW;
        /// <summary>The way forward stands in the bottom right corner, without a strip behind it.</summary>
        private const float NextH = 64f, NextY = H - C.Edge - NextH;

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

        private static readonly string[] StepNames = { "1 AIRCRAFT", "2 LOADOUT", "3 FUEL & CHECK" };
        private static readonly EncyclopediaKit.Tab[] stepTabs = new EncyclopediaKit.Tab[3];
        private static TextMeshProUGUI spawnName, fundsVal, escState;
        private static SBtn prevBtn, nextBtn;
        private static RectTransform escGroup;
        private static readonly Image[] escFill = new Image[3];
        private static Image escMarker;
        private const float EscW = 720f, EscSegW = (EscW - 4f) / 3f, EscBarY = 32f, EscBarH = 8f, FundsW = 340f;

        private static void BuildHeader(Transform t)
        {
            float x = C.Edge;
            for (int i = 0; i < 3; i++)
            {
                int s = i;
                float w = i == 2 ? 300f : 236f;
                stepTabs[i] = EncyclopediaKit.MakeTab(t, StepNames[i], x, 0, w, C.Strip - 2f, () => GoTo(s));
                x += w;
            }

            // spawn point, centre, between gold ‹ ›
            const float nameW = 640f, arrowS = C.ButtonH, arrowY = (C.Strip - arrowS) / 2f;
            float nx = (W - nameW) / 2f;
            prevBtn = MakeBtn(t, "PrevSpawn", nx - C.Gap - arrowS, arrowY, arrowS, "‹", true, () => { AirStart.Clear(); menu.GoToPreviousAirbase(); }, arrowS, 30, 0f);
            nextBtn = MakeBtn(t, "NextSpawn", nx + nameW + C.Gap, arrowY, arrowS, "›", true, () => { AirStart.Clear(); menu.GoToNextAirbase(); }, arrowS, 30, 0f);
            spawnName = S.Label(t, "SpawnName", Fc.Wide, 23, S.White, nx, 0, nameW, C.Strip, 0.05f, TextAlignmentOptions.Center);
            ShrinkToFit(spawnName, 13f);

            // funds, right
            float fx = W - C.Edge - FundsW;
            S.Label(t, "FundsL", Fc.Wide, C.Caption, S.Dim, fx, 0, 110, C.Strip, 0.05f).text = "FUNDS";
            fundsVal = S.Label(t, "Funds", Fc.TextBold, 38, S.White, fx + 110, 0, FundsW - 110, C.Strip, 0f, TextAlignmentOptions.MidlineRight);
            ShrinkToFit(fundsVal, 24f);

            // escalation (step 3): three zones, the current one filled, a marker where the mission stands
            escGroup = MenuKit.TL(t, "Escalation", fx - 48f - EscW, 0, EscW, C.Strip);
            S.Label(escGroup, "L", Fc.Wide, C.Caption, S.Dim, 0, 4, 240, 24, 0.05f).text = "ESCALATION";
            escState = S.Label(escGroup, "State", Fc.Wide, C.Caption, S.White, 240, 4, EscW - 240, 24, 0.05f, TextAlignmentOptions.MidlineRight);
            Color[] bg = { S.Line, MenuKit.A(S.Amber, 0.35f), MenuKit.A(S.Red, 0.35f) };
            Color[] fill = { S.Body, S.Amber, S.Red };
            string[] zones = { "Non-nuclear", "Tactical", "Strategic" };
            Color[] zc = { S.Dim, S.Amber, S.Red };
            for (int i = 0; i < 3; i++)
            {
                float sx = i * (EscSegW + 2f);
                MenuKit.Box(escGroup, "Zone" + i, sx, EscBarY, EscSegW, EscBarH, bg[i]);
                escFill[i] = MenuKit.Box(escGroup, "Fill" + i, sx, EscBarY, 0, EscBarH, fill[i]);
                S.Label(escGroup, "ZoneL" + i, Fc.Text, 20, zc[i], sx, 42, EscSegW, 24).text = zones[i];
            }
            escMarker = MenuKit.Box(escGroup, "Marker", 0, EscBarY - 5f, 4, EscBarH + 10f, S.White);
        }

        private static void DrawHeader()
        {
            for (int i = 0; i < 3; i++) EncyclopediaKit.PaintTab(stepTabs[i], i == step);

            var airbase = F<Airbase>(menu, "airbase");
            string baseName = AirStart.On ? AirStart.Name : Txt(menu, "airbaseName");
            if (string.IsNullOrEmpty(baseName) && airbase != null) baseName = airbase.SavedAirbase?.DisplayName ?? airbase.name;
            Ui.SetText(spawnName, "<size=78%><color=#8C9096>SPAWN AT</color></size>   " + MissionsScreen.Esc(baseName ?? "").ToUpperInvariant());
            Paint(prevBtn, true);
            Paint(nextBtn, true);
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
            if (e < tac) { pos = Mathf.InverseLerp(0f, tac, e); state = "NON-NUCLEAR"; sc = S.White; }
            else if (e < strat) { pos = 1f + Mathf.InverseLerp(tac, strat, e); state = "TACTICAL"; sc = S.Amber; }
            else { pos = 2f + Mathf.InverseLerp(strat, 2f * strat, e); state = "STRATEGIC"; sc = S.Red; }
            for (int i = 0; i < 3; i++)
                escFill[i].rectTransform.sizeDelta = new Vector2(EscSegW * Mathf.Clamp01(pos - i), EscBarH);
            int seg = Mathf.Min(2, (int)pos);
            escMarker.rectTransform.anchoredPosition = new Vector2(seg * (EscSegW + 2f) + EscSegW * Mathf.Clamp01(pos - seg) - 2f, 5f - EscBarY);
            Ui.SetText(escState, state);
            escState.color = sc;
        }

        // ---------- shared parts ----------

        /// <summary>Button outlines: a plain box; NEXT (straight top, right side cut at 45° down to the bottom); back (the mirror).</summary>
        internal enum Shape { Box, Next, Back }

        /// <summary>A Sortie button: a lit neon outline (green, gold for the way forward) round a label. Width 0 = fit the text.</summary>
        internal class SBtn
        {
            public RectTransform rt;
            public Image bg;      // clear: the pointer target
            public Neon neon;
            public TextMeshProUGUI label;
            public Hit hit;
            public bool enabled = true, gold;
            public bool solid;    // a gold NEXT-shaped button: solid gold with dark text (the boards' .nexti)
            public float fill;    // resting gold tint (Fly)
            public float padL, padR;
            public Color? tubeOverride; // red while a delete waits for its confirm
        }

        internal static SBtn MakeBtn(Transform p, string name, float x, float y, float h, string text, bool gold, Action click,
            float w = 0f, float size = 22f, float spacing = 0.14f, Shape shape = Shape.Box, float padding = 36f)
        {
            var b = new SBtn { gold = gold, solid = gold && shape == Shape.Next };
            b.bg = MenuKit.Box(p, name, x, y, 10, h, Color.clear);
            b.rt = b.bg.rectTransform;
            b.neon = Neon.Add(b.rt, gold, behind: true);
            switch (shape)
            {
                // the cut starts halfway down the end: straight for the top half, then 45° in to the bottom
                case Shape.Next: b.neon.SetCuts(h * 0.5f, h * 0.5f); b.padL = 40f; b.padR = 68f; break;
                case Shape.Back: b.neon.SetCuts(0f, 0f, h * 0.5f, h * 0.5f); b.padL = 64f; b.padR = 40f; break;
                default: b.padL = b.padR = padding; break;
            }
            b.label = S.Label(b.rt, "Label", Fc.Wide, size, gold ? S.Gold : S.White, shape == Shape.Box ? 0f : b.padL, 0, 10, h, spacing, TextAlignmentOptions.Center);
            b.label.text = text;
            if (w <= 0f) w = S.Width(b.label) + b.padL + b.padR;
            b.rt.sizeDelta = new Vector2(w, h);
            b.label.rectTransform.sizeDelta = new Vector2(LabelW(b, w), h);
            b.hit = MenuKit.Hit(b.bg, () => { if (b.enabled) click(); });
            return b;
        }

        /// <summary>New text for a button that fits its text; returns its new width.</summary>
        internal static float Relabel(SBtn b, string text)
        {
            if (b.label.text != text)
            {
                b.label.text = text;
                float w = S.Width(b.label) + b.padL + b.padR;
                b.rt.sizeDelta = new Vector2(w, b.rt.sizeDelta.y);
                b.label.rectTransform.sizeDelta = new Vector2(LabelW(b, w), b.rt.sizeDelta.y);
            }
            return b.rt.sizeDelta.x;
        }

        /// <summary>A box button's label spans it (centred); a shaped one sits between its paddings.</summary>
        private static float LabelW(SBtn b, float w) => b.padL == b.padR ? w : Mathf.Max(10f, w - b.padL - b.padR);


        /// <summary>A caption in one of the hangar's panels.</summary>
        private static TextMeshProUGUI Caption(Transform p, string text, float x, float y, float w = 400f, TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft) =>
            Lbl(p, text, x, y, w, a, C.Caption, 0.04f);

        /// <summary>A button in one of the hangar's panels, for a line of <see cref="C.ButtonH"/>.</summary>
        private static SBtn PanelBtn(Transform p, string name, float x, float y, string text, bool gold, Action click, float w = 0f, float h = C.ButtonH) =>
            MakeBtn(p, name, x, y, h, text, gold, click, w, C.Label, 0.04f, padding: 24f);

        /// <summary>The way forward, gold, in the bottom right corner.</summary>
        private static SBtn CornerBtn(Transform p, string name, string text, float h, Action click, Shape shape = Shape.Next)
        {
            SBtn b = MakeBtn(p, name, 0, H - C.Edge - h, h, text, true, click, size: 23f, spacing: 0.06f, shape: shape);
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
                box = MenuKit.Box(p, "Reason", 0, y, 10, C.ButtonH, S.BoxBg).rectTransform;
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

        private static readonly Color BtnBack = new Color(18 / 255f, 20 / 255f, 22 / 255f, 0.9f);

        internal static void Paint(SBtn b, bool enabled)
        {
            b.enabled = enabled;
            bool hot = enabled && b.hit.hover;
            if (b.solid && enabled && b.tubeOverride == null)
            {
                b.neon.SetFill(hot ? Color.Lerp(S.Gold, S.White, 0.18f) : S.Gold);
                b.neon.SetTube(Color.clear, Color.clear, 0f);
                b.label.color = S.Ink;
                return;
            }
            // outline buttons sit on a dark panel so they read over the game's hangar view
            b.neon.SetFill(!enabled ? BtnBack
                : b.gold ? Color.Lerp(BtnBack, S.Gold, hot ? 0.2f : b.fill)
                : hot ? Color.Lerp(BtnBack, S.White, 0.08f) : BtnBack);
            b.label.color = !enabled ? S.Faint : b.tubeOverride ?? (b.gold ? S.Gold : S.White);
            if (b.tubeOverride is Color t) b.neon.SetTube(t, Color.Lerp(t, Color.white, 0.7f));
            else if (!enabled) b.neon.SetTube(Neon.Line, Neon.Line, 0f);
            else b.neon.SetGold(b.gold);
        }

        /// <summary>The small wide-spaced label over a value or a box ("lbl" on the boards).</summary>
        internal static TextMeshProUGUI Lbl(Transform p, string text, float x, float y, float w = 400f, TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft,
            float size = 16f, float spacing = 0.18f)
        {
            var l = S.Label(p, "Lbl " + text, Fc.Wide, size, S.Dim, x, y, w, 24, spacing, a);
            l.text = text;
            return l;
        }

        /// <summary>A dark box in a lit green tube ("box" on the boards), its bottom-right corner cut if asked.</summary>
        internal static RectTransform SBox(Transform p, string name, float x, float y, float w, float h, float cutX = 0f, float cutY = 0f)
        {
            Image bg = MenuKit.Box(p, name, x, y, w, h, Color.clear); // the pointer target, if any
            Neon n = Neon.Add(bg.transform, behind: true);
            n.SetFill(S.BoxBg);
            n.SetCuts(cutX, cutY);
            return bg.rectTransform;
        }

        internal static Neon NeonOf(RectTransform box) => box.Find("Neon")?.GetComponent<Neon>();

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
            cb.pressedColor = S.Gold;
            cb.selectedColor = Color.white;
            bar.colors = cb;
            bar.navigation = new Navigation { mode = Navigation.Mode.None };
            return bar;
        }

        /// <summary>A slider: a 4-unit track, gold up to the value, a white thumb. Drag or click anywhere on it.</summary>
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
            tr.fill = MenuKit.Box(tr.rt, "Fill", 0, 0, 0, 4, S.Gold);
            tr.thumb = Ui.Image(tr.rt, "Thumb", S.White);
            tr.thumb.raycastTarget = false;
            Ui.Place(tr.thumb.rectTransform, new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16, 32));
            MenuKit.Hit(hitArea, null).drag = e =>
            {
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(tr.rt, e.position, e.pressEventCamera, out Vector2 pt)) return;
                Rect r = tr.rt.rect;
                set(Mathf.Clamp01((pt.x - r.xMin) / r.width));
            };
            return tr;
        }

        /// <summary>"AGM-48 x2" → "AGM-48 ×2"; "12.7mm Machine Gun (500 rounds)" → "12.7mm Machine Gun · 500 rds".</summary>
        internal static string Pretty(string text)
        {
            if (string.IsNullOrEmpty(text)) return "-";
            Split(text, true, out string name, out string qty);
            if (qty == "" || qty == "1") return name;
            return Rounds.IsMatch(text) ? $"{name} · {qty} rds" : $"{name} ×{qty}";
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
