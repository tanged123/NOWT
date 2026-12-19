using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.Social;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C hangar / loadout screen (design "Hangar + loadout screen"). The game's AircraftSelectionMenu
    /// stays alive but invisible (CanvasGroup alpha 0, no clicks) and this overlay drives it: every button
    /// calls the game's own button or method, so buying, selling, requisition, loadout and Fly keep the game's
    /// rules. Texts (value, payload, weights, P/W, RCS, funds...) are read from the game's own labels.
    /// The game's pop-ups (donate panel, no-hangars notice, reserve notice) stay visible.
    /// </summary>
    internal static partial class HangarScreen
    {
        internal static AircraftSelectionMenu menu;
        private static float nextFlyCheck;
        private static readonly MethodInfo updateReadouts = AccessTools.Method(typeof(AircraftSelectionMenu), "UpdateReadouts");
        public static bool Visible { get; private set; }

        /// <summary>Right edge of the left column (aircraft list and description), in screen pixels; 0 when hidden.</summary>
        internal static float LeftColumnRight
        {
            get
            {
                if (!Visible || rosterCard == null || aboutBox == null) return 0f;
                rosterCard.GetWorldCorners(corners);
                float r = corners[2].x;
                aboutBox.GetWorldCorners(corners);
                return Mathf.Max(r, corners[2].x); // overlay canvas: world units are screen pixels
            }
        }
        private static readonly Vector3[] corners = new Vector3[4];

        /// <summary>True while the hangar shows its livery or weapon list. The list is modal: a full-screen blocker
        /// sits behind it, and it can open anywhere along the loadout row, the left column included.</summary>
        internal static bool ListOpen => Visible && listRoot != null && listRoot.gameObject.activeInHierarchy;

        private static readonly Color Blue = new Color32(0x6C, 0xB8, 0xFF, 255);
        private static readonly Color Dim = new Color32(0x8D, 0x99, 0xA3, 255);
        private static readonly Color Body = new Color32(0xDC, 0xE2, 0xE7, 255);
        private static readonly Color Panel = new Color(8 / 255f, 10 / 255f, 12 / 255f, 0.72f);
        private static readonly Color Card = new Color(12 / 255f, 16 / 255f, 20 / 255f, 0.72f);
        private static readonly Color Line = new Color(242 / 255f, 245 / 255f, 247 / 255f, 0.16f);

        private const float TileS = 68f, TileGap = 6f, ColX = 24f, ColW = 380f, RightX = 1516f;
        private const float SlotsX = 24f, SlotsY = 976f, SlotsW = 1468f, SlotH = 80f, SlotGap = 9f;
        private const float ListW = 428f, OptH = 30f, ListHeadH = 26f, QtyW = 56f, StatusW = 88f, PriceW = 88f, NameX = PriceW + 14f;
        private const int MaxOptRows = 16;

        private static GameObject root;
        private static bool failed;
        private static readonly List<Hidden> hiddenGroups = new List<Hidden>();
        private static AircraftSelectionMenu hiddenFor;

        // ---------- reflection on the game's menu ----------

        private static readonly Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>();

        private static T F<T>(object o, string name) where T : class
        {
            if (o == null) return null;
            string key = o.GetType().FullName + "." + name;
            if (!fields.TryGetValue(key, out FieldInfo fi))
            {
                fi = AccessTools.Field(o.GetType(), name);
                fields[key] = fi;
                if (fi == null) Plugin.Log.LogWarning($"Hangar screen: no field {key}");
            }
            return fi?.GetValue(o) as T;
        }

        private static string Txt(object o, string name) => F<TMP_Text>(o, name)?.text ?? "";
        private static bool On(object o, string name) { var b = F<Behaviour>(o, name); return b != null && b.enabled; }

        // ---------- built UI ----------

        private static TextMeshProUGUI callsign, rankChipText, funds, spawnName, title, about, factionName, escState;
        private static Image rankChip, escFill, escMarker, escChip;
        private static RectTransform rosterContent;
        private static ScrollRect rosterScroll;
        private static TMP_InputField rosterSearch;
        private static TextMeshProUGUI rosterEmpty;
        private static string rosterQuery = "";
        private const float RosterY = 208f; // below the search field (164 + 36 + 8)
        private const int MaxRosterRows = 7; // card height stops here (room left for About above the loadout row); the rest scrolls
        private static RectTransform rosterCard, aboutBox, statsCard, escBar, statsLower, acquireCard;
        private static float statsLowerY, statsBaseH;
        private static readonly TextMeshProUGUI[] factionVals = new TextMeshProUGUI[3];
        private static TextMeshProUGUI valueVal, payloadVal, fuelPct, fuelKg, totalVal, pwLabel, pwVal, rcsVal;
        private static Image fuelFill, fuelThumb;
        private static RectTransform fuelTrack;
        private static TextMeshProUGUI ownedText, flyReason;
        private static Btn requestBtn, buyBtn, sellBtn, flyBtn, donateBtn, backBtn, prevBtn, nextBtn;
        private static readonly List<Tile> tiles = new List<Tile>();
        private static readonly List<Slot> slots = new List<Slot>();
        private static RectTransform slotsRoot;

        // option list (the open hardpoint)
        private static RectTransform listRoot, listRows;
        private static Image listBlocker;
        private static TextMeshProUGUI listHeadName, listHeadQty, listHeadPrice;
        private static readonly List<OptRow> optRows = new List<OptRow>();
        private static int openSlot = -1, listScroll;
        private static readonly List<string> optNames = new List<string>();

        private class Btn
        {
            public RectTransform rt;
            public Image bg;
            public TextMeshProUGUI label, right;
            public Hit hit;
            public Color normal, hover, disabled;
            public bool enabled = true;
        }

        private class Tile
        {
            public RectTransform rt;
            public Image bg, icon, supplyChip, ownedChip;
            public TextMeshProUGUI name, supply, owned;
            public GameObject lockIcon;
            public Hit hit;
            public AircraftDefinition def;
        }

        private class Slot
        {
            public RectTransform rt;
            public Image bg, head;
            public TextMeshProUGUI title, value;
            public Hit hit;
            public WeaponSelector sel; // null = livery
            public Btn cargo; // "LOAD CARGO": shown when the fitted mount carries units (0.35 custom cargo)
        }

        private class OptRow
        {
            public RectTransform rt;
            public Image bg, bar, chip;
            public TextMeshProUGUI name, qty, price;
            public GameObject optPart, headPart;
            public TextMeshProUGUI headLabel, headCount;
            public Image headRule;
            public Hit hit;
            public int option;
        }

        /// <summary>One line of the open list: an option of the game's dropdown, or (option -1) a group heading.</summary>
        private struct Entry { public int option; public string head; public int count; }
        private static readonly List<Entry> entries = new List<Entry>();
        private const float HeadH = 24f;

        // hover card: the hovered weapon's details beside the list (design: hangar canvas, weapon list artboard)
        private const float CardW = 300f, CardStatsH = 288f, CardGap = 16f;
        private static float cardH = CardStatsH;
        private static RectTransform card;
        private static TextMeshProUGUI cardName, cardChipText, cardDesc;
        private static GameObject cardDescRule;
        private static Image cardChip, cardIcon;
        private static readonly TextMeshProUGUI[] cardVals = new TextMeshProUGUI[6];
        private static WeaponMount cardFor;
        private static readonly string[] CardLabels = { "RANGE", "COST / ROUND", "AP", "HE", "RCS", "MASS / ROUND" };

        /// <summary>Hover and click for any of the screen's controls.</summary>
        private class Hit : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
        {
            public bool hover;
            public Action click, enter, exit;
            public void OnPointerEnter(PointerEventData e) { hover = true; enter?.Invoke(); }
            public void OnPointerExit(PointerEventData e) { hover = false; exit?.Invoke(); }
            public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) click?.Invoke(); }
        }

        /// <summary>A slider track (fuel, countermeasures): drag anywhere on it to set 0..1 along it.</summary>
        private class TrackDrag : MonoBehaviour, IPointerDownHandler, IDragHandler
        {
            public RectTransform track;
            public Action<float> set;
            public void OnPointerDown(PointerEventData e) => Set(e);
            public void OnDrag(PointerEventData e) => Set(e);
            private void Set(PointerEventData e)
            {
                if (track == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(track, e.position, e.pressEventCamera, out Vector2 p)) return;
                Rect r = track.rect;
                set?.Invoke(Mathf.Clamp01((p.x - r.xMin) / r.width));
            }
        }

        // ---------- per frame ----------

        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                FitAspect();
                if (!ShouldShow())
                {
                    if (Visible) Hide();
                    return;
                }
                if (root == null) Build();
                if (!root.activeSelf) root.SetActive(true);
                Visible = true;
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
            if (CargoManagerOpen()) return false; // the game's own cargo editor has the screen (see OpenCargo)
            return CameraStateManager.cameraMode == CameraMode.selection;
        }

        // ---------- custom cargo (0.35) ----------

        /// <summary>
        /// True while the game's cargo editor (CargoManagerUI) is open for any hardpoint. It lives inside the
        /// game's loadout panel, which this screen hides, so while it is open the hangar screen steps aside and
        /// the game's own menu shows: the editor, the cargo bay camera view and the game's cargo button that
        /// closes it. The hangar screen comes back once the editor closes.
        /// </summary>
        private static bool CargoManagerOpen()
        {
            var sels = F<List<WeaponSelector>>(F<LoadoutSelector>(menu, "loadoutSelector"), "weaponSelectors");
            if (sels == null) return false;
            foreach (WeaponSelector s in sels)
            {
                if (s == null) continue;
                var ui = F<CargoManagerUI>(s, "cargoManagerUI");
                if (ui != null && ui.gameObject.activeSelf) return true;
            }
            return false;
        }

        /// <summary>The game shows its cargo button exactly when the fitted mount's prefab carries units.</summary>
        private static bool HasCargo(WeaponSelector sel)
        {
            var b = F<Button>(sel, "cargoButton");
            return b != null && b.gameObject.activeSelf;
        }

        /// <summary>Opens the game's cargo editor for this hardpoint (the same call as its cargo button).</summary>
        private static void OpenCargo(WeaponSelector sel)
        {
            if (sel == null || !HasCargo(sel)) return;
            CloseList();
            try { sel.ManageCargo(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: opening the cargo editor: {e.Message}"); }
        }

        /// <summary>"Custom Cargo · 3 units" once something is loaded.</summary>
        private static string CargoValue(WeaponSelector sel, string value)
        {
            int n = 0;
            try { if (sel.TryGetUnitCargo(out UnitCargo uc)) n = uc.GetCargoDefinitions()?.Count ?? 0; }
            catch { /* prefab not spawned yet */ }
            return n > 0 ? $"{value} <color=#{ColorUtility.ToHtmlStringRGB(Dim)}><size=14>\u00B7 {n} unit{(n == 1 ? "" : "s")}</size></color>" : value;
        }

        private static void Hide()
        {
            Visible = false;
            CloseList();
            if (rosterSearch != null && rosterSearch.isFocused) rosterSearch.DeactivateInputField();
            RestoreGameMenu();
            if (root != null) root.SetActive(false);
        }

        // ---------- hiding the game's menu ----------

        /// <summary>
        /// Fades the game's hangar panels to nothing (and lets clicks through) by putting a CanvasGroup on the
        /// top-level object under the canvas that holds each of the menu's parts. Its pop-ups opt out.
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
            foreach (GameObject keep in new[]
            {
                F<GameObject>(menu, "contributePanel"), F<GameObject>(menu, "noHangarsPanel"),
                F<GameObject>(menu, "reserveNotice"), F<GameObject>(inv, "reserveNotice")
            })
            {
                if (keep != null) hiddenGroups.Add(Group(keep, 1f, true, true));
            }
        }

        private static Transform TopUnderCanvas(Component c)
        {
            if (c == null) return null;
            Canvas canvas = c.GetComponentInParent<Canvas>();
            if (canvas == null) return c.transform;
            Transform rootT = canvas.rootCanvas.transform, t = c.transform;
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

        // ---------- reading the game ----------

        private static void Refresh()
        {
            var inv = F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu");
            var loadout = F<LoadoutSelector>(menu, "loadoutSelector");
            var player = F<Player>(menu, "localPlayer");
            if (inv == null || loadout == null || player == null) return;

            // top left (names straight from the game's data: its labels for these stay blank while hidden)
            var airbase = F<Airbase>(menu, "airbase");
            var selectedDef = F<AircraftDefinition>(inv, "selectedType");
            string who = Txt(menu, "playerName");
            if (string.IsNullOrEmpty(who)) { try { who = player.GetDisplayName(PlayerNameContext.Other); } catch { who = ""; } }
            Ui.SetText(callsign, who);
            Ui.SetText(rankChipText, $"<cspace=0.08em>RANK {player.PlayerRank}</cspace>");
            rankChip.rectTransform.sizeDelta = new Vector2(rankChipText.GetPreferredValues(rankChipText.text).x + 12f, 16f);
            Ui.SetText(funds, Txt(menu, "playerAllocation"));
            string baseName = Txt(menu, "airbaseName");
            if (string.IsNullOrEmpty(baseName) && airbase != null) baseName = airbase.SavedAirbase?.DisplayName ?? airbase.name;
            Ui.SetText(spawnName, baseName ?? "");
            string acName = Txt(menu, "aircraftName");
            if (string.IsNullOrEmpty(acName) && selectedDef != null) acName = selectedDef.unitName;
            Ui.SetText(title, acName ?? "");

            // roster
            var selected = F<AircraftDefinition>(inv, "selectedType");
            DrawRoster(inv, player, selected);

            // description, grows to fit
            Ui.SetText(about, Txt(menu, "info"));
            float aboutH = Mathf.Max(180f, about.GetPreferredValues(about.text, 292f, 0f).y + 24f);
            aboutBox.anchoredPosition = new Vector2(ColX, -(rosterCard.sizeDelta.y + RosterY + 16f));
            aboutBox.sizeDelta = new Vector2(ColW, aboutH);

            // faction
            Ui.SetText(factionName, $"<cspace=0.1em>{Txt(menu, "factionName").ToUpperInvariant()}</cspace>");
            Ui.SetText(factionVals[0], Txt(menu, "factionScore"));
            Ui.SetText(factionVals[1], Txt(menu, "factionFunds"));
            Ui.SetText(factionVals[2], Txt(menu, "warheads"));
            var contribute = F<Button>(menu, "contributeButton");
            SetBtn(donateBtn, contribute != null && contribute.interactable);
            DrawEscalation();

            // aircraft stats
            Ui.SetText(valueVal, Txt(menu, "loadoutValue"));
            Ui.SetText(payloadVal, Txt(menu, "loadoutWeight"));
            Ui.SetText(fuelPct, Txt(loadout, "fuelPercentage"));
            Ui.SetText(fuelKg, Txt(menu, "fuelWeight"));
            Ui.SetText(totalVal, Txt(menu, "grossWeight"));
            Ui.SetText(pwLabel, Txt(menu, "TWRLabel").ToUpperInvariant());
            Ui.SetText(pwVal, Txt(menu, "TWR"));
            Ui.SetText(rcsVal, Txt(menu, "RCS"));
            var slider = F<Slider>(loadout, "fuelLevel");
            float f = slider != null ? Mathf.InverseLerp(slider.minValue, slider.maxValue, slider.value) : 0f;
            fuelFill.rectTransform.sizeDelta = new Vector2(fuelTrack.rect.width * f, 6f);
            fuelThumb.rectTransform.anchoredPosition = new Vector2(fuelTrack.rect.width * f, 0f);
            LayoutStats(DrawCountermeasures(loadout));

            // buy / sell / requisition
            if (selected != null)
            {
                int owned = player.OwnedAirframeTypeCount(selected, includeReserved: true);
                Ui.SetText(ownedText, player.PossessesReservedAirframe(selected) ? "REQUISITIONED" : $"OWNED {owned}");
                Ui.SetText(requestBtn.right, $"RANK {selected.aircraftParameters.rankRequired}");
                Ui.SetText(buyBtn.right, UnitConverter.ValueReading(selected.value));
                bool reserved = player.PossessesReservedAirframe(selected);
                Ui.SetText(sellBtn.label, reserved ? "Return" : owned > 0 ? "Sell" : "Return / sell");
                Ui.SetText(sellBtn.right, owned > 0 && !reserved ? "+" + UnitConverter.ValueReading(selected.value) : "");
            }
            SetBtn(requestBtn, F<Button>(inv, "requestButton")?.interactable ?? false);
            SetBtn(buyBtn, F<Button>(inv, "buyButton")?.interactable ?? false);
            buyBtn.right.color = buyBtn.enabled ? Ui.CText : Ui.Orange;
            SetBtn(sellBtn, F<Button>(inv, "sellButton")?.interactable ?? false);

            // fly
            var fly = F<Button>(menu, "flyButton");
            // The game only rechecks "can't afford this loadout" / "not enough warheads" when the aircraft or
            // loadout changes, so Fly can stay locked after funds or warheads change. Recheck while it's locked.
            if (fly != null && !fly.interactable && selected != null && player.OwnsAirframe(selected, includeReserved: true)
                && Time.unscaledTime >= nextFlyCheck)
            {
                nextFlyCheck = Time.unscaledTime + 0.5f;
                try { updateReadouts?.Invoke(menu, null); }
                catch (Exception e) { Plugin.Log.LogWarning($"Hangar: rechecking Fly: {e.InnerException?.Message ?? e.Message}"); nextFlyCheck = float.MaxValue; }
            }
            bool canFly = fly != null && fly.interactable;
            SetBtn(flyBtn, canFly);
            string reason = "";
            if (!canFly)
            {
                if (selected != null && !player.OwnsAirframe(selected, includeReserved: true)) reason = "BUY OR REQUISITION THIS AIRCRAFT";
                else if (On(menu, "loadoutUnaffordable")) reason = "CAN'T AFFORD THIS LOADOUT";
                else if (On(menu, "insufficientWarheads")) reason = "NOT ENOUGH WARHEADS HERE";
            }
            if (On(menu, "overWeight")) reason = reason.Length > 0 ? reason : "OVER MAX WEIGHT";
            Ui.SetText(flyReason, reason);

            // loadout
            DrawSlots(loadout);
            if (openSlot >= 0) DrawList();
            if (openSlot >= 0 && Input.mouseScrollDelta.y != 0f)
                listScroll = Mathf.Clamp(listScroll - (int)Mathf.Sign(Input.mouseScrollDelta.y), 0, MaxListScroll());
        }

        private static void DrawEscalation()
        {
            var mm = NetworkSceneSingleton<MissionManager>.i;
            if (mm == null) return;
            float e = mm.currentEscalation, tac = mm.tacticalThreshold, strat = mm.strategicThreshold;
            float pos;
            string state;
            Color chip, chipText;
            if (e < tac) { pos = Mathf.InverseLerp(0f, tac, e) / 3f; state = "NON-NUCLEAR"; chip = new Color(1, 1, 1, 0.14f); chipText = Ui.CText; }
            else if (e < strat) { pos = (1f + Mathf.InverseLerp(tac, strat, e)) / 3f; state = "TACTICAL"; chip = Ui.Amber; chipText = Ui.CInk; }
            else { pos = (2f + Mathf.InverseLerp(strat, 2f * strat, e)) / 3f; state = "STRATEGIC"; chip = Ui.Orange; chipText = Ui.CInk; }
            float w = escBar.rect.width;
            escFill.rectTransform.sizeDelta = new Vector2(w * pos, 12f);
            escMarker.rectTransform.anchoredPosition = new Vector2(w * pos - 1f, 4f);
            Ui.SetText(escState, state);
            escChip.color = chip;
            escState.color = chipText;
            escChip.rectTransform.sizeDelta = new Vector2(escState.GetPreferredValues(state).x + 12f, 16f);
        }

        // ---------- roster ----------

        private static void DrawRoster(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            var buttons = F<List<AircraftSelectionButton>>(inv, "listAircraftButtons");
            int n = buttons?.Count ?? 0;
            int shownCount = 0;
            for (int i = 0; i < n; i++)
            {
                AircraftDefinition d = buttons[i] != null ? buttons[i].definition : null;
                if (d != null && Matches(d)) shownCount++;
            }
            bool none = shownCount == 0 && n > 0;
            if (rosterEmpty.gameObject.activeSelf != none) rosterEmpty.gameObject.SetActive(none);
            int rows = Mathf.Max(1, Mathf.CeilToInt(shownCount / 5f));
            int shown = Mathf.Min(rows, MaxRosterRows);
            float gridH = rows * TileS + (rows - 1) * TileGap;
            rosterCard.sizeDelta = new Vector2(ColW, shown * TileS + (shown - 1) * TileGap + 20f);
            rosterContent.sizeDelta = new Vector2(ColW, gridH + 20f);
            bool scrolls = rows > MaxRosterRows;
            float gridW = 5 * TileS + 4 * TileGap, x0 = (ColW - (scrolls ? 10f : 0f) - gridW) / 2f; // room for the scroll bar
            int slot = 0;
            for (int i = 0; i < n; i++)
            {
                if (i >= tiles.Count) tiles.Add(MakeTile(i));
                Tile t = tiles[i];
                AircraftDefinition def = buttons[i] != null ? buttons[i].definition : null;
                if (def == null || !Matches(def)) { if (t.rt.gameObject.activeSelf) t.rt.gameObject.SetActive(false); continue; }
                if (!t.rt.gameObject.activeSelf) t.rt.gameObject.SetActive(true);
                t.rt.anchoredPosition = new Vector2(x0 + (slot % 5) * (TileS + TileGap), -(10f + (slot / 5) * (TileS + TileGap)));
                slot++;
                if (t.def != def)
                {
                    t.def = def;
                    t.icon.sprite = Ui.LineIcon(def.mapIcon, onlyOnBlack: true); // a few map icons sit on black
                    t.name.text = def.code;
                }
                bool sel = def == selected;
                bool here = menu.CanFlyAircraft(def);
                bool rankLocked = player.PlayerRank < def.aircraftParameters.rankRequired;
                int supply = player.HQ != null ? player.HQ.GetUnitSupply(def) : 0;
                int owned = player.OwnedAirframeTypeCount(def, includeReserved: true);
                bool reserved = player.PossessesReservedAirframe(def);

                t.bg.color = sel ? new Color(1f, 181 / 255f, 71 / 255f, 0.18f)
                    : t.hit.hover ? new Color(44 / 255f, 50 / 255f, 56 / 255f, 0.92f)
                    : here ? new Color(20 / 255f, 24 / 255f, 28 / 255f, 0.85f) : new Color(20 / 255f, 24 / 255f, 28 / 255f, 0.5f);
                Color ink = sel ? Ui.Amber : here ? Ui.CText : Dim;
                t.icon.color = here || sel ? ink : ink.WithAlphaC(0.55f);
                t.name.color = sel ? Ui.CText : here ? Ui.CText : Dim.WithAlphaC(0.8f);

                bool showSupply = !rankLocked;
                t.supplyChip.gameObject.SetActive(showSupply);
                if (showSupply)
                {
                    Ui.SetText(t.supply, supply.ToString());
                    t.supplyChip.color = sel ? Ui.Amber : supply > 0 ? Blue.WithAlphaC(0.22f) : new Color(1, 1, 1, 0.12f);
                    t.supply.color = sel ? Ui.CInk : supply > 0 ? Blue : Ui.CDim;
                    t.supplyChip.rectTransform.sizeDelta = new Vector2(t.supply.GetPreferredValues(t.supply.text).x + 8f, 16f);
                }
                t.lockIcon.SetActive(rankLocked);
                bool showOwned = owned > 0 || reserved;
                t.ownedChip.gameObject.SetActive(showOwned);
                if (showOwned)
                {
                    Ui.SetText(t.owned, reserved ? "R" : owned.ToString());
                    t.ownedChip.rectTransform.sizeDelta = new Vector2(t.owned.GetPreferredValues(t.owned.text).x + 8f, 16f);
                }
            }
            for (int i = n; i < tiles.Count; i++)
                if (tiles[i].rt.gameObject.activeSelf) tiles[i].rt.gameObject.SetActive(false);
        }

        /// <summary>Search: the typed text anywhere in the aircraft's code (F-4E) or name, any case.</summary>
        private static bool Matches(AircraftDefinition d)
        {
            if (rosterQuery.Length == 0) return true;
            return (d.code != null && d.code.IndexOf(rosterQuery, StringComparison.OrdinalIgnoreCase) >= 0)
                || (d.unitName != null && d.unitName.IndexOf(rosterQuery, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static void ClickTile(Tile t)
        {
            var inv = F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu");
            if (inv == null || t.def == null) return;
            CloseList();
            inv.SetSelectedType(t.def);
        }

        // ---------- loadout slots ----------

        private static void DrawSlots(LoadoutSelector loadout)
        {
            var sels = F<List<WeaponSelector>>(loadout, "weaponSelectors");
            var active = new List<WeaponSelector>();
            if (sels != null)
                foreach (WeaponSelector s in sels)
                    if (s != null && s.gameObject.activeSelf) active.Add(s);
            int n = active.Count + 1; // + livery
            float w = (SlotsW - SlotGap * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                if (i >= slots.Count) slots.Add(MakeSlot(i));
                Slot s = slots[i];
                if (!s.rt.gameObject.activeSelf) s.rt.gameObject.SetActive(true);
                s.rt.anchoredPosition = new Vector2(i * (w + SlotGap), 0f);
                s.rt.sizeDelta = new Vector2(w, SlotH);
                bool open = openSlot == i;
                bool usable;
                string label, value;
                if (i == 0)
                {
                    s.sel = null;
                    var dd = F<TMP_Dropdown>(loadout, "liveryDropdown");
                    label = "LIVERY";
                    value = dd != null && dd.options.Count > 0 ? dd.options[Mathf.Clamp(dd.value, 0, dd.options.Count - 1)].text : "-";
                    usable = dd != null && dd.options.Count > 1;
                }
                else
                {
                    s.sel = active[i - 1];
                    var dd = F<TMP_Dropdown>(s.sel, "dropdown");
                    label = Txt(s.sel, "hardpointName").ToUpperInvariant();
                    value = dd != null && dd.options.Count > 0 ? dd.options[Mathf.Clamp(dd.value, 0, dd.options.Count - 1)].text : "-";
                    usable = dd != null && dd.interactable;
                }
                bool cargo = s.sel != null && usable && HasCargo(s.sel);
                if (cargo) value = CargoValue(s.sel, value);
                if (s.cargo.rt.gameObject.activeSelf != cargo) s.cargo.rt.gameObject.SetActive(cargo);
                if (cargo) s.cargo.bg.color = s.cargo.hit.hover ? s.cargo.hover : s.cargo.normal;
                Ui.SetText(s.title, $"<cspace=0.06em>{label}</cspace>");
                Ui.SetText(s.value, value);
                s.head.color = open ? Ui.Amber : new Color(1, 1, 1, s.hit.hover && usable ? 0.22f : 0.14f);
                s.title.color = open ? Ui.CInk : Ui.CText;
                s.bg.color = open ? new Color(20 / 255f, 24 / 255f, 28 / 255f, 0.96f) : new Color(12 / 255f, 16 / 255f, 20 / 255f, 0.82f);
                s.value.color = !usable || value == "Empty" || value == "-" ? Dim : Ui.CText;
            }
            for (int i = n; i < slots.Count; i++)
                if (slots[i].rt.gameObject.activeSelf) slots[i].rt.gameObject.SetActive(false);
            if (openSlot >= n) CloseList();
        }

        private static TMP_Dropdown SlotDropdown(int i)
        {
            var loadout = F<LoadoutSelector>(menu, "loadoutSelector");
            if (i == 0) return F<TMP_Dropdown>(loadout, "liveryDropdown");
            Slot s = i < slots.Count ? slots[i] : null;
            return s?.sel != null ? F<TMP_Dropdown>(s.sel, "dropdown") : null;
        }

        private static void ClickSlot(int i)
        {
            if (openSlot == i) { CloseList(); return; }
            TMP_Dropdown dd = SlotDropdown(i);
            if (dd == null || (i > 0 && !dd.interactable) || dd.options.Count == 0) return;
            openSlot = i;
            BuildEntries(dd);
            int cur = entries.FindIndex(e => e.option == dd.value);
            listScroll = Mathf.Clamp(cur - MaxOptRows / 2, 0, MaxListScroll()); // the fitted weapon roughly mid-list
            listRoot.gameObject.SetActive(true);
            listBlocker.gameObject.SetActive(true);
            DrawList();
        }

        private static void CloseList()
        {
            if (openSlot >= 1) ShowMountInfo(null);
            openSlot = -1;
            if (listRoot != null) listRoot.gameObject.SetActive(false);
            if (listBlocker != null) listBlocker.gameObject.SetActive(false);
            if (card != null) card.gameObject.SetActive(false);
        }

        private static readonly Regex Multi = new Regex(@"^(.*?)\s*[x×]\s*(\d+)$", RegexOptions.IgnoreCase);
        private static readonly Regex Rounds = new Regex(@"^(.*?)\s*\((\d+)\s*rounds?\)$", RegexOptions.IgnoreCase);

        /// <summary>"AGM-48 x2" → ("AGM-48", "2"); "12.7mm Machine Gun (500 rounds)" → (…, "500"); single → "1".</summary>
        private static void Split(string text, bool weapons, out string name, out string qty)
        {
            name = text;
            qty = "";
            if (!weapons || text == "Empty" || text == "-") return;
            Match m = Rounds.Match(text);
            if (!m.Success) m = Multi.Match(text);
            if (m.Success) { name = m.Groups[1].Value; qty = m.Groups[2].Value; }
            else qty = "1";
        }

        private static void DrawList()
        {
            TMP_Dropdown dd = SlotDropdown(openSlot);
            if (dd == null || openSlot >= slots.Count) { CloseList(); return; }
            bool weapons = openSlot > 0;
            optNames.Clear();
            foreach (TMP_Dropdown.OptionData o in dd.options) optNames.Add(o.text);
            BuildEntries(dd);
            float viewH = ListViewH();
            listScroll = Mathf.Clamp(listScroll, 0, MaxListScroll());

            Ui.SetText(listHeadName, weapons ? "<cspace=0.08em>WEAPON</cspace>" : "<cspace=0.08em>LIVERY</cspace>");
            Ui.SetText(listHeadQty, weapons ? "<cspace=0.08em>QTY</cspace>" : "");
            Ui.SetText(listHeadPrice, weapons ? "<cspace=0.08em>PRICE</cspace>" : "");
            IList mounts = weapons && slots[openSlot].sel != null ? F<IList>(slots[openSlot].sel, "dropdownOptions") : null;
            int hardpoints = 1;
            if (weapons && slots[openSlot].sel != null)
            {
                var set = F<HardpointSet>(slots[openSlot].sel, "hardpointSet");
                if (set != null && set.hardpoints != null) hardpoints = Mathf.Max(set.hardpoints.Count, 1);
            }
            float h = ListHeadH + 8f + viewH;
            Slot s = slots[openSlot];
            float cx = SlotsX + s.rt.anchoredPosition.x + s.rt.sizeDelta.x / 2f;
            float canvasW = Mathf.Max(1920f, ((RectTransform)root.transform).rect.width);
            float left = Mathf.Clamp(cx - ListW / 2f, 8f, canvasW - ListW - 8f);
            listRoot.anchoredPosition = new Vector2(left, -(SlotsY - 10f - h));
            listRoot.sizeDelta = new Vector2(ListW, h);

            listRows.sizeDelta = new Vector2(ListW, viewH);
            int r = 0;
            float y = 0f;
            for (int e = listScroll; e < entries.Count && y < viewH; e++, r++)
            {
                if (r >= optRows.Count) optRows.Add(MakeOptRow(r));
                OptRow row = optRows[r];
                if (!row.rt.gameObject.activeSelf) row.rt.gameObject.SetActive(true);
                Entry en = entries[e];
                float rowH = en.option < 0 ? HeadH : OptH;
                row.rt.anchoredPosition = new Vector2(0f, -y);
                row.rt.sizeDelta = new Vector2(ListW, rowH);
                y += rowH;
                row.option = en.option;
                bool isHead = en.option < 0;
                if (row.headPart.activeSelf != isHead) row.headPart.SetActive(isHead);
                if (row.optPart.activeSelf == isHead) row.optPart.SetActive(!isHead);
                if (isHead)
                {
                    Ui.SetText(row.headLabel, $"<cspace=0.1em>{en.head}</cspace>");
                    Ui.SetText(row.headCount, en.count.ToString());
                    float x0 = 14f + row.headLabel.GetPreferredValues(row.headLabel.text).x + 10f;
                    float x1 = ListW - 12f - row.headCount.GetPreferredValues(row.headCount.text).x - 10f;
                    row.headRule.rectTransform.anchoredPosition = new Vector2(x0, -HeadH / 2f);
                    row.headRule.rectTransform.sizeDelta = new Vector2(Mathf.Max(0f, x1 - x0), 1f);
                    row.bg.color = new Color32(0x1B, 0x21, 0x27, 255); // opaque: covers the column lines
                    continue;
                }
                int o = en.option;
                Split(optNames[o], weapons, out string name, out string qty);
                bool fitted = o == dd.value;
                Ui.SetText(row.name, name);
                Ui.SetText(row.qty, qty);
                Ui.SetText(row.price, weapons ? Price(mounts, o, hardpoints) : "");
                row.price.color = fitted ? Ui.Amber : Ui.CText;
                row.name.color = name == "Empty" ? Dim : Ui.CText;
                row.qty.color = fitted ? Ui.Amber : Ui.CDim;
                row.chip.gameObject.SetActive(fitted);
                row.bg.color = fitted ? new Color(1f, 181 / 255f, 71 / 255f, 0.14f) : row.hit.hover ? new Color(1, 1, 1, 0.10f) : Color.clear;
                row.bar.color = fitted ? Ui.Amber : row.hit.hover ? Blue : Color.clear;
            }
            for (; r < optRows.Count; r++)
                if (optRows[r].rt.gameObject.activeSelf) optRows[r].rt.gameObject.SetActive(false);
            DrawCard(weapons, left, h);
        }

        // ---------- hover card ----------

        private static WeaponMount MountAt(int option)
        {
            if (openSlot < 1 || openSlot >= slots.Count || slots[openSlot].sel == null) return null;
            var list = F<IList>(slots[openSlot].sel, "dropdownOptions");
            if (list == null || option < 0 || option >= list.Count) return null;
            object tuple = list[option];
            return tuple?.GetType().GetField("Item2")?.GetValue(tuple) as WeaponMount;
        }

        /// <summary>
        /// The card beside the list for the weapon row under the pointer: top level with the row, right of the list
        /// (left when there's no room). Read from the row's hover state every frame, so it follows scrolling.
        /// </summary>
        private static void DrawCard(bool weapons, float listLeft, float listH)
        {
            OptRow hovered = null;
            if (weapons)
                foreach (OptRow row in optRows)
                    if (row.rt.gameObject.activeSelf && row.option >= 0 && row.hit.hover) { hovered = row; break; }
            WeaponMount m = hovered != null ? MountAt(hovered.option) : null;
            if (m == null || m.info == null) { if (card.gameObject.activeSelf) card.gameObject.SetActive(false); return; }
            if (!card.gameObject.activeSelf) card.gameObject.SetActive(true);
            if (cardFor != m) { cardFor = m; FillCard(m); }

            float canvasW = Mathf.Max(1920f, ((RectTransform)root.transform).rect.width);
            float x = listLeft + ListW + CardGap;
            if (x + CardW > canvasW - 8f) x = listLeft - CardGap - CardW;
            float listTop = SlotsY - 10f - listH;
            float y = listTop + ListHeadH + 4f - hovered.rt.anchoredPosition.y;
            y = Mathf.Clamp(y, 8f, SlotsY - 10f - cardH);
            card.anchoredPosition = new Vector2(x, -y);
        }

        private static void FillCard(WeaponMount m)
        {
            WeaponInfo info = m.info;
            string name = !string.IsNullOrEmpty(info.weaponName) ? info.weaponName : m.mountName;
            Ui.SetText(cardName, name);
            string g = GroupOf(m) ?? "OTHER";
            Ui.SetText(cardChipText, $"<cspace=0.08em>{g}</cspace>");
            float cw = cardChipText.GetPreferredValues(cardChipText.text).x + 12f;
            cardChip.rectTransform.sizeDelta = new Vector2(cw, 18f);
            cardChip.rectTransform.anchoredPosition = new Vector2(CardW - 12f - cw, -11f);
            cardName.rectTransform.sizeDelta = new Vector2(CardW - 18f - 12f - cw - 10f, 40f);

            cardIcon.sprite = info.weaponIcon;
            cardIcon.enabled = info.weaponIcon != null;

            // the same sources as the game's own weapon card (AircraftSelectionMenu): the missile prefab when there
            // is one, else the WeaponInfo; cargo and troops have no figures
            string[] v = { "-", "-", "-", "-", "-", "-" };
            try
            {
                if (!(info.cargo || info.troops || m.Cargo || m.Troops))
                {
                    Missile missile = info.weaponPrefab != null ? info.weaponPrefab.GetComponent<Missile>() : null;
                    if (info.targetRequirements.maxRange > 0f) v[0] = UnitConverter.DistanceReading(info.targetRequirements.maxRange);
                    if (info.costPerRound > 0f) v[1] = UnitConverter.ValueReading(info.costPerRound);
                    float ap = missile != null ? missile.GetPierce() : info.pierceDamage;
                    float he = missile != null ? missile.GetYield() : info.blastDamage;
                    v[2] = ap.ToString("0.#");
                    v[3] = UnitConverter.YieldReading(he);
                    if (missile != null && missile.definition != null) v[4] = missile.definition.radarSize.ToString("0.0###");
                    if (info.massPerRound > 0f) v[5] = UnitConverter.WeightReading(info.massPerRound);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: weapon card for {m.name}: {e.Message}"); }
            for (int i = 0; i < 6; i++) Ui.SetText(cardVals[i], v[i]);

            // the description (the line the game shows in the About panel), under the figures; the card grows to fit
            string desc = info.description?.Trim() ?? "";
            Ui.SetText(cardDesc, desc);
            bool hasDesc = desc.Length > 0;
            cardDesc.gameObject.SetActive(hasDesc);
            cardDescRule.SetActive(hasDesc);
            float descH = hasDesc ? Mathf.Ceil(cardDesc.GetPreferredValues(desc, CardW - 32f, 0f).y) : 0f;
            cardDesc.rectTransform.sizeDelta = new Vector2(CardW - 32f, descH);
            cardH = hasDesc ? CardStatsH + 12f + descH + 14f : CardStatsH;
            card.sizeDelta = new Vector2(CardW, cardH);
        }

        private static void BuildCard(Transform t)
        {
            Image bg = Box(t, "WeaponCard", 0, 0, CardW, CardStatsH, new Color(14 / 255f, 18 / 255f, 22 / 255f, 0.96f));
            card = bg.rectTransform;
            var cg = card.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false; // never takes the pointer off the list
            cg.interactable = false;
            Image tick = Ui.Image(card, "Tick", Blue); // full height, whatever the card grows to
            tick.rectTransform.anchorMin = Vector2.zero;
            tick.rectTransform.anchorMax = new Vector2(0, 1);
            tick.rectTransform.pivot = new Vector2(0, 0.5f);
            tick.rectTransform.offsetMin = Vector2.zero;
            tick.rectTransform.offsetMax = new Vector2(4, 0);
            cardName = Text(card, "Name", 21, Ui.CText, TextAlignmentOptions.MidlineLeft, 18, 0, CardW - 120, 40);
            cardName.enableWordWrapping = false;
            cardName.overflowMode = TextOverflowModes.Ellipsis;
            cardChip = Box(card, "Chip", CardW - 60, 11, 48, 18, Blue.WithAlphaC(0.18f));
            cardChipText = Text(cardChip.rectTransform, "T", 11, Blue, TextAlignmentOptions.Center, 0, 0, 0, 0);
            Ui.Fill(cardChipText.rectTransform);
            Box(card, "Rule1", 4, 40, CardW - 4, 1, Line);
            Image iconBg = Box(card, "IconArea", 4, 41, CardW - 4, 92, new Color(1, 1, 1, 0.03f));
            cardIcon = Ui.Image(iconBg.rectTransform, "Icon", Body);
            cardIcon.preserveAspect = true;
            Ui.Fill(cardIcon.rectTransform, 30, 14, 30, 14);
            Box(card, "Rule2", 4, 133, CardW - 4, 1, Line);
            float colW = (CardW - 18f - 14f - 12f) / 2f;
            for (int i = 0; i < 6; i++)
            {
                float x = 18f + (i % 2) * (colW + 12f), y = 146f + (i / 2) * 46f;
                var label = Text(card, "L" + i, 10, Ui.CDim, TextAlignmentOptions.TopLeft, x, y, colW, 14);
                label.text = $"<cspace=0.08em>{CardLabels[i]}</cspace>";
                cardVals[i] = Text(card, "V" + i, 17, Ui.CText, TextAlignmentOptions.TopLeft, x, y + 16f, colW, 22);
                cardVals[i].enableWordWrapping = false;
            }
            cardDescRule = Box(card, "Rule3", 4, CardStatsH, CardW - 4, 1, Line).gameObject;
            cardDesc = Text(card, "Desc", 15, Body, TextAlignmentOptions.TopLeft, 18, CardStatsH + 12f, CardW - 32f, 20, bold: false);
            cardDesc.enableWordWrapping = true;
            cardDesc.overflowMode = TextOverflowModes.Overflow;
            Ui.Border(card, Line, 1f);
            card.gameObject.SetActive(false);
        }

        // ---------- grouping the open list by guidance ----------

        // Headings in this order; a label a mod invents goes after these (A-Z), then OTHER last.
        private static readonly string[] GroupOrder = { "IR", "ARH", "SARH", "ARAD", "LASER", "OPTICAL", "INS", "GUN", "ENERGY", "POD", "CARGO" };
        private static readonly Dictionary<WeaponMount, string> groupCache = new Dictionary<WeaponMount, string>();

        /// <summary>
        /// The heading a mount goes under: the guidance label the game itself shows on the weapon card
        /// (AircraftSelectionMenu: the seeker's GetSeekerType(), or Gun / Laser without a missile prefab), so modded
        /// weapons sort by what their seeker reports. Jammers, radar and countermeasure pods, drop tanks and other
        /// non-firing stores go under POD; the energy weapons under ENERGY (the game calls them "Laser" too).
        /// </summary>
        private static string GroupOf(WeaponMount m)
        {
            if (m == null) return null;
            if (groupCache.TryGetValue(m, out string g)) return g;
            g = "OTHER";
            try
            {
                WeaponInfo info = m.info;
                if (m.Cargo || m.Troops || (info != null && (info.cargo || info.troops))) g = "CARGO";
                else if (m.radar || m.countermeasure || (info != null && info.jammer)) g = "POD";
                else if (info == null) g = "OTHER";
                else if (info.weaponPrefab == null) g = info.energy ? "ENERGY" : info.gun ? "GUN" : "POD";
                else
                {
                    var seeker = info.weaponPrefab.GetComponent<MissileSeeker>();
                    string s = seeker != null ? seeker.GetSeekerType() : null;
                    if (!string.IsNullOrWhiteSpace(s))
                    {
                        s = s.Trim().ToUpperInvariant();
                        g = s.StartsWith("INS") ? "INS" : s; // "INS / Opt." (cruise missiles) with the INS ones
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: weapon group for {m.name}: {e.Message}"); }
            groupCache[m] = g;
            return g;
        }

        private static int GroupRank(string g)
        {
            int i = Array.IndexOf(GroupOrder, g);
            if (i >= 0) return i;
            return g == "OTHER" ? 1000 : 500; // unknown labels between the known ones and OTHER
        }

        /// <summary>
        /// The open list as shown: options that are no weapon (Empty, "different values") first with no heading,
        /// then one heading per group that has weapons here, each followed by its weapons in the game's own A-Z
        /// order. The livery list, or a list the game's option data doesn't match, stays as the game has it.
        /// </summary>
        private static void BuildEntries(TMP_Dropdown dd)
        {
            entries.Clear();
            int n = dd.options.Count;
            IList mounts = openSlot > 0 && openSlot < slots.Count && slots[openSlot].sel != null
                ? F<IList>(slots[openSlot].sel, "dropdownOptions") : null;
            if (mounts == null || mounts.Count != n)
            {
                for (int i = 0; i < n; i++) entries.Add(new Entry { option = i });
                return;
            }
            var grouped = new List<(int rank, string group, int option)>();
            for (int i = 0; i < n; i++)
            {
                object tuple = mounts[i];
                var mount = tuple?.GetType().GetField("Item2")?.GetValue(tuple) as WeaponMount;
                string g = GroupOf(mount);
                if (g == null) entries.Add(new Entry { option = i });
                else grouped.Add((GroupRank(g), g, i));
            }
            grouped.Sort((a, b) =>
            {
                int c = a.rank.CompareTo(b.rank);
                if (c == 0) c = string.CompareOrdinal(a.group, b.group);
                return c != 0 ? c : a.option.CompareTo(b.option);
            });
            for (int k = 0; k < grouped.Count; k++)
            {
                if (k == 0 || grouped[k].group != grouped[k - 1].group)
                {
                    int count = 0;
                    for (int j = k; j < grouped.Count && grouped[j].group == grouped[k].group; j++) count++;
                    entries.Add(new Entry { option = -1, head = grouped[k].group, count = count });
                }
                entries.Add(new Entry { option = grouped[k].option });
            }
        }

        private static float EntryH(int e) => entries[e].option < 0 ? HeadH : OptH;

        /// <summary>Height of the list's rows area: everything, or MaxOptRows options' worth (then it scrolls).</summary>
        private static float ListViewH()
        {
            float all = 0f;
            for (int e = 0; e < entries.Count; e++) all += EntryH(e);
            return Mathf.Min(all, MaxOptRows * OptH);
        }

        /// <summary>Furthest scroll (first entry shown) that still fills the list to the bottom.</summary>
        private static int MaxListScroll()
        {
            float view = ListViewH(), fromEnd = 0f;
            int s = entries.Count;
            while (s > 0 && fromEnd + EntryH(s - 1) <= view + 0.01f) { fromEnd += EntryH(s - 1); s--; }
            return Mathf.Min(s, Mathf.Max(0, entries.Count - 1));
        }

        /// <summary>
        /// What an option adds to the loadout, as the game charges it (WeaponChecker): the mount and its full
        /// ammo, on every hardpoint of the set. "" for Empty or when the game's option list can't be read.
        /// </summary>
        private static string Price(IList mounts, int option, int hardpoints)
        {
            if (mounts == null || option < 0 || option >= mounts.Count) return "";
            object tuple = mounts[option];
            var mount = tuple?.GetType().GetField("Item2")?.GetValue(tuple) as WeaponMount;
            if (mount == null) return "";
            float each = mount.emptyCost + (mount.info != null ? mount.info.costPerRound * mount.ammo : 0f);
            return UnitConverter.ValueReading(each * hardpoints);
        }

        private static void PickOption(int option)
        {
            TMP_Dropdown dd = SlotDropdown(openSlot);
            int slot = openSlot;
            CloseList();
            if (dd == null || option < 0 || option >= dd.options.Count) return;
            if (dd.value != option) dd.value = option; // fires the game's own change handler
            if (slot == 0) F<LoadoutSelector>(menu, "loadoutSelector")?.SelectLivery();
        }

        private static void ShowMountInfo(WeaponMount mount)
        {
            try { F<LoadoutSelector>(menu, "loadoutSelector")?.ShowMountInfo(mount); } catch { /* menu going away */ }
        }

        private static void SetFuel(float t)
        {
            var loadout = F<LoadoutSelector>(menu, "loadoutSelector");
            var a = F<Slider>(loadout, "fuelLevel");
            var b = F<Slider>(menu, "fuelLevel");
            if (a != null) a.value = Mathf.Lerp(a.minValue, a.maxValue, t);
            if (b != null && b != a) b.value = Mathf.Lerp(b.minValue, b.maxValue, t);
        }

        // ---------- buttons ----------

        private static void Press(Button b)
        {
            if (b != null && b.interactable) b.onClick.Invoke();
        }

        private static void SetBtn(Btn b, bool enabled)
        {
            b.enabled = enabled;
            b.bg.color = !enabled ? b.disabled : b.hit.hover ? b.hover : b.normal;
            if (b.label != null) b.label.color = enabled ? (b == flyBtn ? Ui.CInk : b == sellBtn ? Body : Ui.CText) : Dim;
        }

        // ---------- building ----------

        private static RectTransform TL(Transform parent, string name, float x, float y, float w, float h)
        {
            Vector2 tl = new Vector2(0, 1);
            return Ui.Place(Ui.Rect(name, parent), tl, tl, new Vector2(x, -y), new Vector2(w, h));
        }

        private static Image Box(Transform parent, string name, float x, float y, float w, float h, Color c)
        {
            Image img = Ui.Image(parent, name, c);
            Vector2 tl = new Vector2(0, 1);
            Ui.Place(img.rectTransform, tl, tl, new Vector2(x, -y), new Vector2(w, h));
            return img;
        }

        private static TextMeshProUGUI Text(Transform parent, string name, float size, Color c, TextAlignmentOptions a,
            float x, float y, float w, float h, bool bold = true)
        {
            var t = Ui.Label(parent, name, size, c, a, bold);
            Vector2 tl = new Vector2(0, 1);
            Ui.Place(t.rectTransform, tl, tl, new Vector2(x, -y), new Vector2(w, h));
            return t;
        }

        private static Btn MakeBtn(Transform parent, string name, float x, float y, float w, float h, Color normal, Color hover, Color disabled, Action click)
        {
            var b = new Btn { normal = normal, hover = hover, disabled = disabled };
            b.bg = Box(parent, name, x, y, w, h, normal);
            b.bg.raycastTarget = true;
            b.rt = b.bg.rectTransform;
            b.hit = b.bg.gameObject.AddComponent<Hit>();
            b.hit.click = () => { if (b.enabled) click(); };
            return b;
        }

        private static CanvasScaler scaler;
        private static RectTransform rightCol, centerCol;

        /// <summary>Wider than 16:9 keeps the full 1080 height (scale by height); narrower keeps the 1920 width.</summary>
        private static void FitAspect()
        {
            if (scaler == null) return;
            float m = Screen.width >= Screen.height * (16f / 9f) - 1f ? 1f : 0f;
            if (scaler.matchWidthOrHeight != m) scaler.matchWidthOrHeight = m;
        }

        private static void Build()
        {
            root = new GameObject("NOWT.HangarScreen");
            UnityEngine.Object.DontDestroyOnLoad(root);
            root.layer = 5;
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            FitAspect();
            root.AddComponent<GraphicRaycaster>();
            Transform t = root.transform;

            // The layout is drawn for 1920x1080. Wider screens: the left column stays on the left edge, the right
            // column moves with the right edge and the title stays centred (1920-wide frames anchored there).
            rightCol = Ui.Place(Ui.Rect("Right", t), new Vector2(1, 1), new Vector2(1, 1), Vector2.zero, new Vector2(1920, 1080));
            centerCol = Ui.Place(Ui.Rect("Centre", t), new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(1920, 1080));

            // bottom fade over the 3D hangar so the loadout row reads
            var shade = TL(t, "BottomShade", 0, 640, 1920, 440).gameObject.AddComponent<FadeRect>();
            shade.rectTransform.anchorMin = new Vector2(0, 0);
            shade.rectTransform.anchorMax = new Vector2(1, 0);
            shade.rectTransform.pivot = new Vector2(0, 0);
            shade.rectTransform.offsetMin = Vector2.zero;
            shade.rectTransform.offsetMax = new Vector2(0, 440);
            shade.color = new Color(18 / 255f, 22 / 255f, 26 / 255f, 0.85f);
            shade.FromBottom = true;
            shade.SolidFrac = 0.35f;
            shade.raycastTarget = false;
            shade.transform.SetSiblingIndex(rightCol.GetSiblingIndex()); // under the columns, or it dims Fly and the right-hand panels

            BuildTopLeft(t);
            BuildTitle(centerCol);
            BuildRoster(t);
            BuildAbout(t);
            BuildFaction(rightCol);
            BuildStats(rightCol);
            BuildAcquire(rightCol);
            BuildLoadout(t);
            BuildFly(t);
            BuildList(t);
            Plugin.Log.LogInfo("Hangar screen built.");
        }

        private static void BuildTopLeft(Transform t)
        {
            backBtn = MakeBtn(t, "Back", ColX, 20, 96, 56, Card, new Color(44 / 255f, 50 / 255f, 56 / 255f, 0.92f), Card,
                () => { CloseList(); menu.ReturnToMap(); });
            backBtn.label = Text(backBtn.rt, "Label", 20, Ui.CText, TextAlignmentOptions.Center, 0, 0, 96, 56);
            backBtn.label.text = "<cspace=0.08em>‹ BACK</cspace>";

            Image player = Box(t, "Player", 128, 20, 276, 56, Card);
            callsign = Text(player.rectTransform, "Callsign", 20, Ui.CText, TextAlignmentOptions.MidlineLeft, 14, 4, 136, 30);
            rankChip = Box(player.rectTransform, "RankChip", 14, 33, 60, 16, new Color(1f, 181 / 255f, 71 / 255f, 0.18f));
            rankChipText = Text(rankChip.rectTransform, "Rank", 10, Ui.Amber, TextAlignmentOptions.Center, 0, 0, 0, 0);
            Ui.Fill(rankChipText.rectTransform);
            funds = Text(player.rectTransform, "Funds", 20, Ui.CText, TextAlignmentOptions.MidlineRight, 150, 0, 112, 56);

            RectTransform spawn = TL(t, "Spawn", ColX, 92, ColW, 56);
            prevBtn = MakeBtn(spawn, "Prev", 0, 0, 44, 56, Card, new Color(44 / 255f, 50 / 255f, 56 / 255f, 0.92f), Card,
                () => { CloseList(); menu.GoToPreviousAirbase(); });
            prevBtn.label = Text(prevBtn.rt, "Arrow", 22, Ui.Amber, TextAlignmentOptions.Center, 0, 0, 44, 56);
            prevBtn.label.text = "‹";
            nextBtn = MakeBtn(spawn, "Next", ColW - 44, 0, 44, 56, Card, new Color(44 / 255f, 50 / 255f, 56 / 255f, 0.92f), Card,
                () => { CloseList(); menu.GoToNextAirbase(); });
            nextBtn.label = Text(nextBtn.rt, "Arrow", 22, Ui.Amber, TextAlignmentOptions.Center, 0, 0, 44, 56);
            nextBtn.label.text = "›";
            Image mid = Box(spawn, "Name", 48, 0, ColW - 96, 56, new Color(20 / 255f, 24 / 255f, 28 / 255f, 0.92f));
            var spawnAt = Text(mid.rectTransform, "SpawnAt", 10, Ui.CDim, TextAlignmentOptions.Center, 0, 8, ColW - 96, 14);
            spawnAt.text = "<cspace=0.1em>SPAWN AT</cspace>";
            spawnName = Text(mid.rectTransform, "Airbase", 22, Ui.CText, TextAlignmentOptions.Center, 6, 20, ColW - 108, 32);
        }

        private static void BuildTitle(Transform t)
        {
            var box = TL(t, "TitleShade", 600, 0, 720, 120).gameObject.AddComponent<FadeRect>();
            box.color = new Color(8 / 255f, 10 / 255f, 12 / 255f, 0.9f);
            box.SolidFrac = 0.7f;
            box.raycastTarget = false;
            title = Text(t, "Aircraft", 52, Ui.CText, TextAlignmentOptions.Center, 420, 22, 1080, 74);
        }

        private static void BuildRoster(Transform t)
        {
            // search field above the tiles (design: hangar canvas, HangarScreen artboard)
            rosterSearch = MenuKit.Field(t, ColX, 164, ColW, 36, "Search aircraft");
            rosterSearch.pointSize = 18;
            ((TextMeshProUGUI)rosterSearch.placeholder).fontSize = 18;
            ((TextMeshProUGUI)rosterSearch.placeholder).color = Dim;
            Ui.Fill((RectTransform)rosterSearch.textViewport, 38, 4, 12, 4);
            rosterSearch.onValueChanged.AddListener(s =>
            {
                rosterQuery = (s ?? "").Trim();
                if (rosterScroll != null) rosterScroll.verticalNormalizedPosition = 1f;
            });
            // magnifier: ring from four bars plus a handle
            RectTransform mag = TL(rosterSearch.transform, "Magnifier", 12, 10, 16, 16);
            Box(mag, "T", 3, 1, 7, 2, Dim);
            Box(mag, "B", 3, 10, 7, 2, Dim);
            Box(mag, "L", 1, 3, 2, 7, Dim);
            Box(mag, "R", 10, 3, 2, 7, Dim);
            Image handle0 = Box(mag, "Handle", 10.5f, 11f, 6, 2.2f, Dim);
            handle0.rectTransform.pivot = new Vector2(0, 0.5f);
            handle0.rectTransform.localEulerAngles = new Vector3(0, 0, -45f);

            Image card = Box(t, "Roster", ColX, RosterY, ColW, 236, Panel);
            rosterCard = card.rectTransform;
            rosterEmpty = Text(rosterCard, "NoMatch", 16, Dim, TextAlignmentOptions.Center, 0, 0, ColW, 88);
            rosterEmpty.text = "No aircraft match";

            // Fixed-height card (MaxRosterRows); modded aircraft lists scroll with the wheel or the bar.
            Image vp = Ui.Image(rosterCard, "Viewport", Color.clear);
            vp.raycastTarget = true; // wheel works over the gaps between tiles too
            Ui.Fill(vp.rectTransform);
            vp.gameObject.AddComponent<RectMask2D>();
            rosterContent = TL(vp.transform, "Tiles", 0, 0, ColW, 0);

            Image track = Ui.Image(rosterCard, "Scrollbar", new Color(1f, 1f, 1f, 0.08f));
            track.raycastTarget = true;
            RectTransform tr = track.rectTransform;
            tr.anchorMin = new Vector2(1, 0);
            tr.anchorMax = new Vector2(1, 1);
            tr.pivot = new Vector2(1, 0.5f);
            tr.offsetMin = new Vector2(-9, 10);
            tr.offsetMax = new Vector2(-4, -10);
            Image handle = Ui.Image(tr, "Handle", Dim.WithAlphaC(0.7f));
            handle.raycastTarget = true;
            Ui.Fill(handle.rectTransform);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.transition = Selectable.Transition.ColorTint;
            var cb = bar.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.3f, 1.3f, 1.3f, 1f);
            cb.pressedColor = Ui.Amber;
            cb.selectedColor = Color.white;
            bar.colors = cb;
            bar.navigation = new Navigation { mode = Navigation.Mode.None };

            rosterScroll = vp.gameObject.AddComponent<ScrollRect>();
            rosterScroll.content = rosterContent;
            rosterScroll.viewport = vp.rectTransform;
            rosterScroll.horizontal = false;
            rosterScroll.movementType = ScrollRect.MovementType.Clamped;
            rosterScroll.scrollSensitivity = 40f;
            rosterScroll.verticalScrollbar = bar;
            rosterScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        private static Tile MakeTile(int i)
        {
            var tile = new Tile();
            tile.bg = Box(rosterContent, "Tile" + i, 0, 0, TileS, TileS, Card);
            tile.bg.raycastTarget = true;
            tile.rt = tile.bg.rectTransform;
            tile.hit = tile.bg.gameObject.AddComponent<Hit>();
            tile.hit.click = () => ClickTile(tile);
            tile.icon = Box(tile.rt, "Icon", 16, 12, 36, 30, Ui.CText);
            tile.icon.preserveAspect = true;
            tile.name = Text(tile.rt, "Name", 15, Ui.CText, TextAlignmentOptions.Bottom, 0, 46, TileS, 18);
            tile.name.overflowMode = TextOverflowModes.Truncate;

            Vector2 tr = new Vector2(1, 1);
            tile.supplyChip = Ui.Image(tile.rt, "Supply", Blue);
            Ui.Place(tile.supplyChip.rectTransform, tr, tr, new Vector2(-2, -2), new Vector2(16, 16));
            tile.supply = Text(tile.supplyChip.rectTransform, "N", 11, Blue, TextAlignmentOptions.Center, 0, 0, 0, 0);
            Ui.Fill(tile.supply.rectTransform);

            tile.ownedChip = Box(tile.rt, "Owned", 2, 2, 16, 16, Ui.Amber);
            tile.owned = Text(tile.ownedChip.rectTransform, "N", 11, Ui.CInk, TextAlignmentOptions.Center, 0, 0, 0, 0);
            Ui.Fill(tile.owned.rectTransform);

            // padlock: body + shackle drawn from three bars
            RectTransform lk = Ui.Place(Ui.Rect("Lock", tile.rt), tr, tr, new Vector2(-6, -6), new Vector2(10, 13));
            Box(lk, "Body", 1, 5.5f, 8, 7.5f, Dim);
            Box(lk, "L", 2.2f, 1.5f, 1.5f, 4.5f, Dim);
            Box(lk, "R", 6.3f, 1.5f, 1.5f, 4.5f, Dim);
            Box(lk, "Top", 2.2f, 0.5f, 5.6f, 1.5f, Dim);
            tile.lockIcon = lk.gameObject;
            return tile;
        }

        private static void BuildAbout(Transform t)
        {
            var fade = TL(t, "About", ColX, 416, ColW, 180).gameObject.AddComponent<FadeRect>();
            fade.color = Panel;
            fade.Horizontal = true;
            fade.SolidFrac = 300f / 380f;
            fade.raycastTarget = false;
            aboutBox = fade.rectTransform;
            about = Ui.Label(aboutBox, "Text", 17, Body, TextAlignmentOptions.TopLeft);
            about.enableWordWrapping = true;
            about.overflowMode = TextOverflowModes.Overflow;
            about.lineSpacing = 4f;
            Ui.Fill(about.rectTransform, 14, 10, 74, 12);
        }

        private static void BuildFaction(Transform t)
        {
            Image card = Box(t, "Faction", RightX, 20, ColW, 166, Panel);
            RectTransform c = card.rectTransform;
            Box(c, "Tick", 0, 0, 4, 36, Blue);
            Box(c, "Rule", 0, 36, ColW, 2, Blue);
            factionName = Text(c, "Name", 20, Ui.CText, TextAlignmentOptions.MidlineLeft, 14, 0, 262, 36);
            factionName.enableAutoSizing = true;
            factionName.fontSizeMin = 13f;
            factionName.fontSizeMax = 20f;
            donateBtn = MakeBtn(c, "Donate", ColW - 86, 7, 76, 22, new Color(1f, 181 / 255f, 71 / 255f, 0.16f),
                new Color(1f, 181 / 255f, 71 / 255f, 0.3f), new Color(1, 1, 1, 0.06f), () => Press(F<Button>(menu, "contributeButton")));
            donateBtn.label = Text(donateBtn.rt, "Label", 11, Ui.Amber, TextAlignmentOptions.Center, 0, 0, 76, 22);
            donateBtn.label.text = "<cspace=0.08em>DONATE</cspace>";

            string[] labels = { "FACTION SCORE", "FACTION FUNDS", "NUCLEAR STOCKPILE" };
            float colW = (ColW - 28f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                Text(c, "L" + i, 10, Ui.CDim, TextAlignmentOptions.BottomLeft, 14 + i * colW, 46, colW - 4, 14).text = labels[i];
                factionVals[i] = Text(c, "V" + i, 20, Ui.CText, TextAlignmentOptions.TopLeft, 14 + i * colW, 61, colW - 4, 24);
            }

            Text(c, "EscLabel", 10, Ui.CDim, TextAlignmentOptions.MidlineLeft, 14, 96, 150, 16).text = "<cspace=0.1em>ESCALATION</cspace>";
            escChip = Ui.Image(c, "EscChip", Color.white);
            Ui.Place(escChip.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-14, -96), new Vector2(80, 16));
            escState = Text(escChip.rectTransform, "State", 11, Ui.CText, TextAlignmentOptions.Center, 0, 0, 0, 0);
            Ui.Fill(escState.rectTransform);

            escBar = TL(c, "Bar", 14, 118, ColW - 28, 12);
            float segW = (ColW - 28f - 4f) / 3f;
            Box(escBar, "S0", 0, 0, segW, 12, new Color(1, 1, 1, 0.14f));
            Box(escBar, "S1", segW + 2, 0, segW, 12, new Color(1f, 181 / 255f, 71 / 255f, 0.32f));
            Box(escBar, "S2", 2 * (segW + 2), 0, segW, 12, new Color(1f, 122 / 255f, 69 / 255f, 0.42f));
            escFill = Box(escBar, "Fill", 0, 0, 0, 12, new Color(1, 1, 1, 0.55f));
            escMarker = Ui.Image(escBar, "Marker", Ui.CText);
            Ui.Place(escMarker.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(3, 20));
            string[] zones = { "NON-NUCLEAR", "TACTICAL", "STRATEGIC" };
            Color[] zc = { Dim, Ui.Amber, Ui.Orange };
            for (int i = 0; i < 3; i++)
                Text(c, "Z" + i, 10, zc[i], TextAlignmentOptions.MidlineLeft, 14 + i * (segW + 2), 134, segW, 14).text = zones[i];
        }

        private static void BuildStats(Transform t)
        {
            Image card = Box(t, "Stats", RightX, StatsY, ColW, 262, Panel);
            statsCard = card.rectTransform;
            float y = 12;
            valueVal = StatRow(statsCard, "VALUE", ref y);
            payloadVal = StatRow(statsCard, "PAYLOAD", ref y);

            y += 4;
            Text(statsCard, "FuelL", 12, Ui.CDim, TextAlignmentOptions.BaselineLeft, 14, y, 100, 24).text = "FUEL";
            fuelKg = Text(statsCard, "FuelKg", 13, Ui.CDim, TextAlignmentOptions.BaselineRight, ColW - 104, y, 90, 24);
            fuelPct = Text(statsCard, "FuelPct", 20, Ui.CText, TextAlignmentOptions.BaselineRight, ColW - 214, y, 104, 24);
            y += 28;
            RectTransform hitArea = TL(statsCard, "FuelHit", 14, y, ColW - 28, 20);
            var hitImg = hitArea.gameObject.AddComponent<Image>();
            hitImg.color = Color.clear;
            fuelTrack = TL(hitArea, "Track", 0, 7, ColW - 28, 6);
            var fuelDrag = hitArea.gameObject.AddComponent<TrackDrag>();
            fuelDrag.track = fuelTrack;
            fuelDrag.set = SetFuel;
            fuelTrack.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.16f);
            fuelTrack.GetComponent<Image>().raycastTarget = false;
            fuelFill = Box(fuelTrack, "Fill", 0, 0, 0, 6, Blue);
            fuelThumb = Ui.Image(fuelTrack, "Thumb", Ui.Amber);
            Ui.Place(fuelThumb.rectTransform, new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12, 20));
            y += 30;

            BuildCountermeasures(statsCard, y); // CNO-EVIL's loadout sliders; hidden unless it is installed

            // The rows under the countermeasures move down while those show.
            statsLowerY = y;
            statsLower = TL(statsCard, "Lower", 0, y, ColW, 90);
            float ly = 0;
            totalVal = StatRow(statsLower, "TOTAL", ref ly);
            pwVal = StatRow(statsLower, "P/W", ref ly, out pwLabel);
            rcsVal = StatRow(statsLower, "RCS", ref ly);
            statsBaseH = y + ly + 8;
            statsCard.sizeDelta = new Vector2(ColW, statsBaseH);
        }

        private static TextMeshProUGUI StatRow(RectTransform card, string label, ref float y) => StatRow(card, label, ref y, out _);

        private static TextMeshProUGUI StatRow(RectTransform card, string label, ref float y, out TextMeshProUGUI labelText)
        {
            labelText = Text(card, label + "L", 12, Ui.CDim, TextAlignmentOptions.BaselineLeft, 14, y, 140, 24);
            labelText.text = label;
            var v = Text(card, label + "V", 20, Ui.CText, TextAlignmentOptions.BaselineRight, 150, y, ColW - 164, 24);
            y += 30;
            return v;
        }

        private const float StatsY = 236f, AcquireY = 566f;

        /// <summary>
        /// Countermeasure rows (cmH tall, 0 = hidden) push the lower stat rows down and grow the card; the acquire
        /// card then sits under it, else at its usual place.
        /// </summary>
        private static void LayoutStats(float cmH)
        {
            statsLower.anchoredPosition = new Vector2(0f, -(statsLowerY + cmH));
            statsCard.sizeDelta = new Vector2(ColW, statsBaseH + cmH);
            float ay = cmH > 0f ? Mathf.Max(AcquireY, StatsY + statsBaseH + cmH + 16f) : AcquireY;
            acquireCard.anchoredPosition = new Vector2(RightX, -ay);
        }

        private static void BuildAcquire(Transform t)
        {
            Image card = Box(t, "Acquire", RightX, AcquireY, ColW, 186, Panel);
            RectTransform c = card.rectTransform;
            acquireCard = c;
            Text(c, "Head", 10, Ui.CDim, TextAlignmentOptions.MidlineLeft, 14, 10, 160, 16).text = "<cspace=0.1em>THIS AIRFRAME</cspace>";
            ownedText = Text(c, "Owned", 11, Blue, TextAlignmentOptions.MidlineRight, 180, 10, ColW - 194, 16);
            var hoverBlue = new Color(108 / 255f, 184 / 255f, 1f, 0.3f);
            requestBtn = AcquireBtn(c, "Requisition via rank", 32, new Color(108 / 255f, 184 / 255f, 1f, 0.18f), hoverBlue, Blue,
                () => Press(F<Button>(F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu"), "requestButton")));
            buyBtn = AcquireBtn(c, "Purchase", 80, new Color(1, 1, 1, 0.08f), new Color(1, 1, 1, 0.16f), Ui.CText,
                () => Press(F<Button>(F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu"), "buyButton")));
            buyBtn.disabled = new Color(1f, 122 / 255f, 69 / 255f, 0.10f);
            sellBtn = AcquireBtn(c, "Return / sell", 128, new Color(1, 1, 1, 0.06f), new Color(1, 1, 1, 0.14f), Ui.CDim,
                () => Press(F<Button>(F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu"), "sellButton")));
        }

        private static Btn AcquireBtn(RectTransform c, string label, float y, Color normal, Color hover, Color rightColor, Action click)
        {
            Btn b = MakeBtn(c, label, 14, y, ColW - 28, 42, normal, hover, new Color(1, 1, 1, 0.04f), click);
            b.label = Text(b.rt, "Label", 19, Ui.CText, TextAlignmentOptions.MidlineLeft, 12, 0, 220, 42);
            b.label.text = label;
            b.right = Text(b.rt, "Right", 12, rightColor, TextAlignmentOptions.MidlineRight, 200, 0, ColW - 28 - 212, 42);
            return b;
        }

        private static void BuildLoadout(Transform t)
        {
            slotsRoot = TL(t, "Loadout", SlotsX, SlotsY, SlotsW, SlotH);
        }

        private static Slot MakeSlot(int i)
        {
            var s = new Slot();
            s.bg = Box(slotsRoot, "Slot" + i, 0, 0, 200, SlotH, Card);
            s.bg.raycastTarget = true;
            s.rt = s.bg.rectTransform;
            s.hit = s.bg.gameObject.AddComponent<Hit>();
            int idx = i;
            s.hit.click = () => ClickSlot(idx);
            s.head = Ui.Image(s.rt, "Head", new Color(1, 1, 1, 0.14f));
            s.head.rectTransform.anchorMin = new Vector2(0, 1);
            s.head.rectTransform.anchorMax = new Vector2(1, 1);
            s.head.rectTransform.pivot = new Vector2(0.5f, 1);
            s.head.rectTransform.offsetMin = new Vector2(0, -24);
            s.head.rectTransform.offsetMax = Vector2.zero;
            s.title = Ui.Label(s.head.rectTransform, "Title", 12, Ui.CText, TextAlignmentOptions.MidlineLeft, bold: true);
            Ui.Fill(s.title.rectTransform, 12, 0, 8, 0);
            s.value = Ui.Label(s.rt, "Value", 20, Ui.CText, TextAlignmentOptions.MidlineLeft, bold: true);
            Ui.Fill(s.value.rectTransform, 12, 24, 8, 0);

            // top right of the slot, over the head strip; its own click handler, so it doesn't open the list
            s.cargo = MakeBtn(s.rt, "Cargo", 0, 0, 96, 18, new Color(1f, 181 / 255f, 71 / 255f, 0.16f),
                new Color(1f, 181 / 255f, 71 / 255f, 0.3f), new Color(1, 1, 1, 0.06f), () => OpenCargo(s.sel));
            Vector2 tr = new Vector2(1, 1);
            Ui.Place(s.cargo.rt, tr, tr, new Vector2(-3f, -3f), new Vector2(96f, 18f));
            s.cargo.label = Text(s.cargo.rt, "Label", 11, Ui.Amber, TextAlignmentOptions.Center, 0, 0, 96, 18);
            s.cargo.label.text = "<cspace=0.08em>LOAD CARGO</cspace>";
            s.cargo.rt.gameObject.SetActive(false);
            return s;
        }

        private static void BuildFly(Transform t)
        {
            flyBtn = MakeBtn(rightCol, "Fly", 1706, 976, 190, 80, Ui.Amber, Ui.AmberLight, new Color(1, 1, 1, 0.10f), () =>
            {
                CloseList();
                Press(F<Button>(menu, "flyButton"));
            });
            flyBtn.label = Text(flyBtn.rt, "Label", 40, Ui.CInk, TextAlignmentOptions.MidlineLeft, 22, 0, 120, 80);
            flyBtn.label.text = "<cspace=0.14em>FLY</cspace>";
            var arrow = Text(flyBtn.rt, "Arrow", 44, Ui.CInk, TextAlignmentOptions.MidlineRight, 120, -2, 50, 80);
            arrow.text = "›";
            flyReason = Text(t, "FlyReason", 11, Ui.Orange, TextAlignmentOptions.BottomRight, 1500, 950, 396, 20);
        }

        private static void BuildList(Transform t)
        {
            // full-screen click catcher under the list: clicking anywhere else closes it
            listBlocker = Ui.Image(t, "ListBlocker", Color.clear);
            Ui.Fill(listBlocker.rectTransform);
            listBlocker.raycastTarget = true;
            listBlocker.gameObject.AddComponent<Hit>().click = CloseList;
            listBlocker.gameObject.SetActive(false);

            // a slot under the blocker must still toggle the list: the slots sit above it
            slotsRoot.SetAsLastSibling();

            Image bg = Box(t, "OptionList", 0, 0, ListW, 200, new Color(14 / 255f, 18 / 255f, 22 / 255f, 0.96f));
            listRoot = bg.rectTransform;
            bg.raycastTarget = true;

            Image qtyCol = Ui.Image(listRoot, "QtyCol", new Color(1, 1, 1, 0.05f));
            qtyCol.rectTransform.anchorMin = new Vector2(1, 0);
            qtyCol.rectTransform.anchorMax = new Vector2(1, 1);
            qtyCol.rectTransform.pivot = new Vector2(1, 0.5f);
            qtyCol.rectTransform.offsetMin = new Vector2(-QtyW, 2);
            qtyCol.rectTransform.offsetMax = new Vector2(-2, -2);
            Image priceSep = Ui.Image(listRoot, "PriceSep", Line);
            priceSep.rectTransform.anchorMin = new Vector2(0, 0);
            priceSep.rectTransform.anchorMax = new Vector2(0, 1);
            priceSep.rectTransform.pivot = new Vector2(0, 0.5f);
            priceSep.rectTransform.offsetMin = new Vector2(PriceW, 2);
            priceSep.rectTransform.offsetMax = new Vector2(PriceW + 1, -2);
            foreach (float x in new[] { QtyW, QtyW + StatusW })
            {
                Image sep = Ui.Image(listRoot, "Sep", Line);
                sep.rectTransform.anchorMin = new Vector2(1, 0);
                sep.rectTransform.anchorMax = new Vector2(1, 1);
                sep.rectTransform.pivot = new Vector2(1, 0.5f);
                sep.rectTransform.offsetMin = new Vector2(-x - 1, 2);
                sep.rectTransform.offsetMax = new Vector2(-x, -2);
            }

            RectTransform head = TL(listRoot, "Head", 0, 0, ListW, ListHeadH);
            Image rule = Ui.Image(head, "Rule", Line);
            Ui.Place(rule.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(ListW, 1));
            listHeadPrice = Text(head, "Price", 10, Ui.CDim, TextAlignmentOptions.MidlineRight, 0, 0, PriceW - 12, ListHeadH);
            listHeadName = Text(head, "Name", 10, Ui.CDim, TextAlignmentOptions.MidlineLeft, NameX, 0, 160, ListHeadH);
            listHeadQty = Text(head, "Qty", 10, Ui.CDim, TextAlignmentOptions.MidlineRight, ListW - QtyW, 0, QtyW - 12, ListHeadH);
            listRows = TL(listRoot, "Rows", 0, ListHeadH + 4, ListW, 10);
            listRows.gameObject.AddComponent<RectMask2D>(); // a long list clips its last row part-way
            Ui.Border(listRoot, Ui.Amber, 2f); // amber outline round the whole list, header included (drawn last, on top)
            listRoot.gameObject.SetActive(false);
            BuildCard(t);
        }

        private static OptRow MakeOptRow(int r)
        {
            var row = new OptRow();
            row.bg = Box(listRows, "Opt" + r, 0, r * OptH, ListW, OptH, Color.clear);
            row.bg.raycastTarget = true;
            row.rt = row.bg.rectTransform;
            row.hit = row.bg.gameObject.AddComponent<Hit>();
            row.hit.click = () => { if (row.option >= 0) PickOption(row.option); }; // headings do nothing
            // hovering shows the weapon in the card beside the list (DrawCard); the About panel keeps the aircraft's text
            RectTransform op = TL(row.rt, "Option", 0, 0, ListW, OptH);
            row.optPart = op.gameObject;
            row.bar = Box(op, "Bar", 0, 0, 4, OptH, Color.clear);
            row.price = Text(op, "Price", 13, Ui.CText, TextAlignmentOptions.MidlineRight, 0, 0, PriceW - 12, OptH);
            row.name = Text(op, "Name", 18, Ui.CText, TextAlignmentOptions.MidlineLeft, NameX, 0, ListW - NameX - QtyW - StatusW - 8, OptH);
            row.chip = Box(op, "Equipped", ListW - QtyW - StatusW + (StatusW - 64) / 2f, 7, 64, 16, Ui.Amber);
            var chipText = Text(row.chip.rectTransform, "T", 10, Ui.CInk, TextAlignmentOptions.Center, 0, 0, 0, 0);
            Ui.Fill(chipText.rectTransform);
            chipText.text = "EQUIPPED";
            row.qty = Text(op, "Qty", 13, Ui.CDim, TextAlignmentOptions.MidlineRight, ListW - QtyW, 0, QtyW - 12, OptH);

            // group heading (design: hangar canvas, "Hangar weapon list: grouped by guidance")
            RectTransform hp = TL(row.rt, "Heading", 0, 0, ListW, HeadH);
            row.headPart = hp.gameObject;
            Box(hp, "Top", 0, 0, ListW, 1, Line);
            row.headLabel = Text(hp, "Label", 11, Blue, TextAlignmentOptions.MidlineLeft, 14, 0, 120, HeadH);
            row.headLabel.enableWordWrapping = false;
            row.headLabel.overflowMode = TextOverflowModes.Overflow;
            row.headCount = Text(hp, "Count", 11, Dim, TextAlignmentOptions.MidlineRight, ListW - 60, 0, 48, HeadH);
            row.headRule = Box(hp, "Rule", 0, HeadH / 2f, 10, 1, Blue.WithAlphaC(0.25f));
            row.headPart.SetActive(false);
            return row;
        }
    }

    /// <summary>
    /// Flat colour that fades to clear over the far part of its box: Horizontal fades out to the right,
    /// otherwise downward (or upward, from clear at the top, with FromBottom). SolidFrac = the solid share.
    /// </summary>
    internal class FadeRect : MaskableGraphic
    {
        public bool Horizontal, FromBottom;
        public float SolidFrac = 0.7f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            Color c = color, clear = color;
            clear.a = 0f;
            if (Horizontal)
            {
                float x = r.xMin + r.width * SolidFrac;
                Quad(vh, new Vector2(r.xMin, r.yMax), new Vector2(x, r.yMin), c, c, true);
                Quad(vh, new Vector2(x, r.yMax), new Vector2(r.xMax, r.yMin), c, clear, true);
            }
            else if (FromBottom)
            {
                float y = r.yMin + r.height * SolidFrac;
                Quad(vh, new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, y), clear, c, false);
                Quad(vh, new Vector2(r.xMin, y), new Vector2(r.xMax, r.yMin), c, c, false);
            }
            else
            {
                float y = r.yMax - r.height * SolidFrac;
                Quad(vh, new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, y), c, c, false);
                Quad(vh, new Vector2(r.xMin, y), new Vector2(r.xMax, r.yMin), c, clear, false);
            }
        }

        /// <summary>Quad from top-left to bottom-right; colour a → b left-to-right (horizontal) or top-to-bottom.</summary>
        private static void Quad(VertexHelper vh, Vector2 tl, Vector2 br, Color a, Color b, bool horizontal)
        {
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(tl.x, tl.y), a, Vector2.zero);
            vh.AddVert(new Vector3(br.x, tl.y), horizontal ? b : a, Vector2.zero);
            vh.AddVert(new Vector3(br.x, br.y), b, Vector2.zero);
            vh.AddVert(new Vector3(tl.x, br.y), horizontal ? a : b, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }

    [HarmonyPatch(typeof(AircraftSelectionMenu), "OnEnable")]
    internal static class HangarMenuPatch
    {
        private static void Postfix(AircraftSelectionMenu __instance) => HangarScreen.menu = __instance;
    }
}
