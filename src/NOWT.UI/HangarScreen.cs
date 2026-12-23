using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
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

        // layout: the 960x540 board at 2x, on a canvas larger than 1920x1080 (so it draws smaller): the Sortie
        // screens' scale, and the hangar at 85% of that
        private const float HScale = S.Scale * 0.85f;
        private const float W = 1920f / HScale, H = 1080f / HScale, Pad = 48f, Gap = 32f, BodyY = 104f, BtnH = 80f;
        private const float FootY = H - 40f - BtnH;     // footer buttons
        private const float BodyH = FootY - 8f - BodyY; // steps 1 and 2

        /// <summary>Right edge of the current step's left column (roster, hardpoints, or fuel and weight), in screen
        /// pixels; 0 when hidden. Ground Control moves its CMD button just past it.</summary>
        internal static float LeftColumnRight
        {
            get
            {
                if (!Visible || frame == null) return 0f;
                float leftW = step == 0 ? S1LeftW : step == 1 ? HpW : S3LeftW;
                frame.GetWorldCorners(corners); // overlay canvas: world units are screen pixels
                float scale = (corners[2].x - corners[0].x) / W;
                return corners[0].x + (Pad + leftW) * scale;
            }
        }
        private static readonly Vector3[] corners = new Vector3[4];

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
                    return;
                }
                if (root == null) Build();
                if (!Visible) step = 0; // every visit starts at the aircraft
                if (!root.activeSelf) root.SetActive(true);
                Visible = true;
                FitAspect();
                HideGameMenu();
                Refresh();
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Hangar screen error, turning it off for this session: {e}");
                try { Hide(); } catch { /* ignore */ }
            }
        }

        private static bool ShouldShow()
        {
            if (!Plugin.Cfg.HangarScreen.Value || !Plugin.Cfg.NewHud.Value) return false;
            if (ModCompat.UiPlus.OwnsHud || !Plugin.AllowedHere()) return false;
            if (menu == null || !menu.isActiveAndEnabled || GameplayUI.GameIsPaused) return false;
            return CameraStateManager.cameraMode == CameraMode.selection;
        }

        private static void Hide()
        {
            Visible = false;
            previewHover = null;
            CloseCargo();
            if (search != null && search.isFocused) search.DeactivateInputField();
            RestoreGameMenu();
            HidePreview();
            if (root != null) root.SetActive(false);
        }

        private static void GoTo(int s)
        {
            s = Mathf.Clamp(s, 0, 2);
            if (s == step) return;
            if (search != null && search.isFocused) search.DeactivateInputField();
            previewHover = null;
            CloseCargo();
            step = s;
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
            // steps 1 and 2 fade the whole hangar view; the check step leaves the aircraft clear (dark only behind the left column and the bottom)
            if (washFull.enabled != (step != 2)) { washFull.enabled = step != 2; washLeft.enabled = washBottom.enabled = step == 2; }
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
        private static readonly List<Canvas> raised = new List<Canvas>();
        private static AircraftSelectionMenu hiddenFor;

        /// <summary>
        /// Fades the game's hangar panels to nothing (and lets clicks through) by putting a CanvasGroup on the
        /// top-level object under the canvas that holds each of the menu's parts. Its pop-ups opt out and get a
        /// canvas of their own sorted above this screen.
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
            foreach (GameObject keep in new[]
            {
                F<GameObject>(menu, "contributePanel"), F<GameObject>(menu, "noHangarsPanel"),
                F<GameObject>(menu, "reserveNotice"), F<GameObject>(inv, "reserveNotice")
            })
            {
                if (keep == null) continue;
                hiddenGroups.Add(Group(keep, 1f, true, true));
                Raise(keep);
            }
        }

        /// <summary>Puts a pop-up above this screen's black background: its own canvas, sorted over ours.</summary>
        private static void Raise(GameObject go)
        {
            if (go.GetComponent<Canvas>() != null) return;
            var c = go.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = 110;
            go.AddComponent<GraphicRaycaster>();
            raised.Add(c);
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
            foreach (Canvas c in raised)
            {
                if (c == null) continue;
                var gr = c.GetComponent<GraphicRaycaster>();
                if (gr != null) UnityEngine.Object.DestroyImmediate(gr); // it requires the canvas: goes first
                UnityEngine.Object.Destroy(c);
            }
            raised.Clear();
            hiddenFor = null;
        }

        // ---------- header: steps · spawn point · funds (and escalation on step 3) ----------

        private static readonly string[] StepNames = { "1 AIRCRAFT", "2 LOADOUT", "3 FUEL & CHECK" };
        private static readonly TextMeshProUGUI[] stepLabels = new TextMeshProUGUI[3];
        private static readonly Hit[] stepHits = new Hit[3];
        private static TextMeshProUGUI spawnName, fundsVal, escState;
        private static SBtn prevBtn, nextBtn;
        private static RectTransform escGroup, escDivider;
        private static readonly Image[] escFill = new Image[3];
        private static Image escMarker;
        private const float EscW = 560f, EscSegW = (EscW - 4f) / 3f, FundsW = 200f;
        private static readonly Color Amber = new Color32(0xE8, 0xA3, 0x3D, 255);

        private static void BuildHeader(Transform t)
        {
            // steps, left: one clickable label each, the font shrunk until the line fits the left third
            var dots = new TextMeshProUGUI[2];
            for (int i = 0; i < 3; i++)
            {
                int s = i;
                stepLabels[i] = S.Label(t, "Step" + i, Fc.Wide, 18, S.Faint, Pad, 38, 10, 28, 0.1f);
                stepLabels[i].text = StepNames[i];
                stepHits[i] = MenuKit.Hit(stepLabels[i], () => GoTo(s));
                if (i < 2) { dots[i] = S.Label(t, "Dot" + i, Fc.Wide, 18, S.Faint, Pad, 38, 10, 28, 0.1f); dots[i].text = "·"; }
            }
            const float leftW = 620f, dotGap = 18f;
            for (float size = 18f; ; size -= 1f)
            {
                float total = 0f;
                foreach (var l in stepLabels) { l.fontSize = size; total += S.Width(l); }
                foreach (var d in dots) { d.fontSize = size; total += S.Width(d) + 2 * dotGap; }
                if (total <= leftW || size <= 11f) break;
            }
            float x = Pad;
            for (int i = 0; i < 3; i++)
            {
                float w = S.Width(stepLabels[i]) + 2f;
                MenuKit.Move(stepLabels[i].rectTransform, x, 38, w, 28);
                x += w;
                if (i < 2)
                {
                    float dw = S.Width(dots[i]) + 2f;
                    MenuKit.Move(dots[i].rectTransform, x + dotGap, 38, dw, 28);
                    x += dw + 2 * dotGap;
                }
            }

            // spawn point, centre: gold ‹ › with "SPAWN AT" over the name
            const float nameW = 360f, arrowS = 60f;
            float nx = (W - nameW) / 2f;
            prevBtn = MakeBtn(t, "PrevSpawn", nx - 16 - arrowS, 22, arrowS, "‹", true, () => menu.GoToPreviousAirbase(), arrowS, 34, 0f);
            nextBtn = MakeBtn(t, "NextSpawn", nx + nameW + 16, 22, arrowS, "›", true, () => menu.GoToNextAirbase(), arrowS, 34, 0f);
            var at = S.Label(t, "SpawnAt", Fc.Wide, 16, S.Dim, nx, 20, nameW, 22, 0.18f, TextAlignmentOptions.Center);
            at.text = "SPAWN AT";
            spawnName = S.Label(t, "SpawnName", Fc.Wide, 20, S.White, nx, 46, nameW, 34, 0.1f, TextAlignmentOptions.Center);
            spawnName.enableAutoSizing = true;
            spawnName.fontSizeMin = 11f;
            spawnName.fontSizeMax = 20f;

            // funds, right
            float fx = W - Pad - FundsW;
            S.Label(t, "FundsL", Fc.Wide, 16, S.Dim, fx, 22, FundsW, 22, 0.18f, TextAlignmentOptions.MidlineRight).text = "FUNDS";
            fundsVal = S.Label(t, "Funds", Fc.TextBold, 36, S.White, fx - 100, 44, FundsW + 100, 44, 0f, TextAlignmentOptions.MidlineRight);

            // escalation (step 3): three zones, the current one filled, a marker where the mission stands
            escDivider = MenuKit.Box(t, "EscDivider", fx - Gap - 2, 24, 2, 56, S.Line).rectTransform;
            float ex = fx - Gap - 2 - Gap - EscW;
            escGroup = MenuKit.TL(t, "Escalation", ex, 22, EscW, 70);
            S.Label(escGroup, "L", Fc.Wide, 16, S.Dim, 0, 0, 200, 22, 0.18f).text = "ESCALATION";
            escState = S.Label(escGroup, "State", Fc.Wide, 16, S.White, 120, 0, EscW - 120, 22, 0.1f, TextAlignmentOptions.MidlineRight);
            Color[] bg = { new Color32(0x3A, 0x3D, 0x42, 255), MenuKit.A(Amber, 0.35f), MenuKit.A(S.Red, 0.35f) };
            Color[] fill = { S.Body, Amber, S.Red };
            string[] zones = { "Non-nuclear", "Tactical", "Strategic" };
            Color[] zc = { new Color32(0x6A, 0x6E, 0x74, 255), Amber, S.Red };
            for (int i = 0; i < 3; i++)
            {
                float sx = i * (EscSegW + 2f);
                MenuKit.Box(escGroup, "Zone" + i, sx, 30, EscSegW, 12, bg[i]);
                escFill[i] = MenuKit.Box(escGroup, "Fill" + i, sx, 30, 0, 12, fill[i]);
                S.Label(escGroup, "ZoneL" + i, Fc.Text, 20, zc[i], sx, 46, EscSegW, 24).text = zones[i];
            }
            escMarker = MenuKit.Box(escGroup, "Marker", 0, 24, 4, 24, S.White);
        }

        private static void DrawHeader()
        {
            for (int i = 0; i < 3; i++)
                stepLabels[i].color = i == step ? S.Gold : stepHits[i].hover ? S.White : i < step ? S.Dim : S.Faint;

            var airbase = F<Airbase>(menu, "airbase");
            string baseName = Txt(menu, "airbaseName");
            if (string.IsNullOrEmpty(baseName) && airbase != null) baseName = airbase.SavedAirbase?.DisplayName ?? airbase.name;
            Ui.SetText(spawnName, (baseName ?? "").ToUpperInvariant());
            Paint(prevBtn, true);
            Paint(nextBtn, true);
            Ui.SetText(fundsVal, Txt(menu, "playerAllocation"));

            bool esc = step == 2;
            if (escGroup.gameObject.activeSelf != esc) { escGroup.gameObject.SetActive(esc); escDivider.gameObject.SetActive(esc); }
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
            else if (e < strat) { pos = 1f + Mathf.InverseLerp(tac, strat, e); state = "TACTICAL"; sc = Amber; }
            else { pos = 2f + Mathf.InverseLerp(strat, 2f * strat, e); state = "STRATEGIC"; sc = S.Red; }
            for (int i = 0; i < 3; i++)
                escFill[i].rectTransform.sizeDelta = new Vector2(EscSegW * Mathf.Clamp01(pos - i), 12f);
            int seg = Mathf.Min(2, (int)pos);
            escMarker.rectTransform.anchoredPosition = new Vector2(seg * (EscSegW + 2f) + EscSegW * Mathf.Clamp01(pos - seg) - 2f, -24f);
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
            float w = 0f, float size = 22f, float spacing = 0.14f, Shape shape = Shape.Box)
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
                default: b.padL = b.padR = 36f; break;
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

        private static readonly Color HoverFill = new Color32(0x22, 0x25, 0x29, 255);
        private static readonly Color NextText = new Color32(0x0A, 0x0A, 0x0A, 255);

        private static readonly Color BtnBack = new Color(18 / 255f, 20 / 255f, 22 / 255f, 0.9f);

        internal static void Paint(SBtn b, bool enabled)
        {
            b.enabled = enabled;
            bool hot = enabled && b.hit.hover;
            if (b.solid && enabled && b.tubeOverride == null)
            {
                b.neon.SetFill(hot ? Color.Lerp(S.Gold, S.White, 0.18f) : S.Gold);
                b.neon.SetTube(Color.clear, Color.clear, 0f);
                b.label.color = NextText;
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
        internal static TextMeshProUGUI Lbl(Transform p, string text, float x, float y, float w = 400f, TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft)
        {
            var l = S.Label(p, "Lbl " + text, Fc.Wide, 16, S.Dim, x, y, w, 24, 0.18f, a);
            l.text = text;
            return l;
        }

        /// <summary>A dark box in a lit green tube ("box" on the boards), its bottom-right corner cut if asked.</summary>
        private static RectTransform SBox(Transform p, string name, float x, float y, float w, float h, float cutX = 0f, float cutY = 0f)
        {
            Image bg = MenuKit.Box(p, name, x, y, w, h, Color.clear); // the pointer target, if any
            Neon n = Neon.Add(bg.transform, behind: true);
            n.SetFill(S.BoxBg);
            n.SetCuts(cutX, cutY);
            return bg.rectTransform;
        }

        private static Neon NeonOf(RectTransform box) => box.Find("Neon")?.GetComponent<Neon>();

        /// <summary>A one-line Saira label that cuts long text with "…" (rect tall enough for Saira's line).</summary>
        private static TextMeshProUGUI Cut(Transform p, string name, Fc face, float size, Color c, float x, float y, float w, float h,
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
        /// the bar elsewhere (the roster's area reaches past its tiles for their glow; its bar sits by the tiles).
        /// </summary>
        internal static ScrollRect Scroller(Transform p, string name, float x, float y, float w, float h, out RectTransform content,
            float barX = float.NaN, float barY = float.NaN, float barH = float.NaN)
        {
            Image vp = MenuKit.Box(p, name, x, y, w, h, Color.clear);
            vp.raycastTarget = true; // the wheel works over gaps too
            vp.gameObject.AddComponent<RectMask2D>();
            content = MenuKit.TL(vp.transform, "Content", 0, 0, w, 0);

            Image track = MenuKit.Box(p, name + "Bar", float.IsNaN(barX) ? x + w - 6 : barX, float.IsNaN(barY) ? y : barY,
                6, float.IsNaN(barH) ? h : barH, S.Line);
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
        private static string Pretty(string text)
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

        /// <summary>Wider than 16:9 keeps the full 1080 height (scale by height); narrower keeps the 1920 width.</summary>
        private static void FitAspect()
        {
            if (scaler == null) return;
            float m = Screen.width >= Screen.height * (16f / 9f) - 1f ? 1f : 0f;
            if (scaler.matchWidthOrHeight != m) scaler.matchWidthOrHeight = m;
        }

        private static Image washFull;
        private static RawImage washLeft, washBottom;

        /// <summary>A full-screen black fade: alpha a up to `hold` of the way across (or up from the bottom), down to 0 at `end`.</summary>
        private static RawImage Ramp(Transform p, string name, bool across, float a, float hold, float end)
        {
            const int N = 256;
            var tex = new Texture2D(across ? N : 1, across ? 1 : N, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            for (int i = 0; i < N; i++)
            {
                float t = (i + 0.5f) / N; // texture rows run bottom-up, as the fade does
                float v = a * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hold, end, t)));
                if (linear) v = 1f - Mathf.Pow(1f - v, 2.2f); // looks as the board does (the game blends in linear space)
                tex.SetPixel(across ? i : 0, across ? 0 : i, new Color(0f, 0f, 0f, v));
            }
            tex.Apply();
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.layer = 5;
            go.transform.SetParent(p, false);
            var img = go.GetComponent<RawImage>();
            img.texture = tex;
            img.raycastTarget = false;
            Ui.Fill(img.rectTransform);
            return img;
        }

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

            // a clear full-screen layer that takes the clicks, over the game's own hangar view; the fades on it; the layout centred on it
            Image black = Ui.Image(root.transform, "Black", Color.clear);
            Ui.Fill(black.rectTransform);
            black.raycastTarget = true;
            washFull = Ui.Image(root.transform, "Wash", new Color(0f, 0f, 0f, SettingsScreen.SettingsWash));
            Ui.Fill(washFull.rectTransform);
            washFull.raycastTarget = false;
            // the check step's fades, as on its board: 60% black over the left 24% of the screen, gone by 38%; 50% at the bottom, gone a third of the way up
            washLeft = Ramp(root.transform, "WashLeft", true, 0.6f, 330f / 1371f, 520f / 1371f);
            washBottom = Ramp(root.transform, "WashBottom", false, 0.5f, 0f, 260f / 771f);
            washLeft.enabled = washBottom.enabled = false;
            frame = Ui.Place(Ui.Rect("Frame", root.transform), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H));

            for (int i = 0; i < 3; i++) pages[i] = MenuKit.TL(frame, "Step" + (i + 1), 0, 0, W, H);
            BuildHeader(frame);
            BuildAircraftStep(pages[0]);
            BuildLoadoutStep(pages[1]);
            BuildCheckStep(pages[2]);
            BuildPreview(displays[1]);
            Plugin.Log.LogInfo("Hangar screen built.");
        }
    }

    [HarmonyPatch(typeof(AircraftSelectionMenu), "OnEnable")]
    internal static class HangarMenuPatch
    {
        private static void Postfix(AircraftSelectionMenu __instance) => HangarScreen.menu = __instance;
    }
}
