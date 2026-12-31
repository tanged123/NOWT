using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using static NOWT.UI.Compact;
using static NOWT.UI.EncyclopediaKit;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The encyclopedia's aircraft page: the modpack's guide as a showcase. A narrow list on the left (EncyclopediaRoster), the
    /// aircraft itself in the middle over one line with its name, and on the right either its facts (EncyclopediaFacts)
    /// or its weapons, which hang on the aircraft as they are picked (EncyclopediaLoadout, AircraftFitting).
    /// The game still spawns the aircraft and turns the camera; EncyclopediaScreen drives its browser.
    /// This file: the page itself, what the name bar adds for aircraft, and the view.
    /// </summary>
    internal static partial class EncyclopediaAircraft
    {
        private static GameObject root;
        private static bool failed, visible, wasTyping;
        internal static bool Visible => visible;
        private static AircraftDefinition current; // what the page is drawn for
        private static Aircraft shown;             // the game's spawned aircraft

        /// <summary>Draws the page for this frame. False when it has failed: the plain page shows aircraft then.</summary>
        public static bool Show()
        {
            if (failed) return false;
            try
            {
                if (MenuKit.Outdated(ref root)) { Hide(); Build(); }
                if (!visible)
                {
                    visible = true;
                    root.SetActive(true);
                    curtain.Set(false);
                    ModCompat.F35Bays.Fill();
                    ReadCrafts();
                }
                Refresh();
                return true;
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Encyclopedia aircraft page error, using the plain page for this session: {e}");
                Hide();
                return false;
            }
        }

        public static void Hide()
        {
            if (!visible) return;
            visible = false;
            view.Release();
            DropFitting();
            current = null;
            shown = null;
            if (root != null) root.SetActive(false);
        }

        private static void Refresh()
        {
            if (Keys()) return; // left the page
            if (EncyclopediaScreen.BrowseList.Count != rosterFor) ReadCrafts();
            var aircraft = EncyclopediaScreen.ShownUnit as Aircraft;
            if (aircraft != shown)
            {
                shown = aircraft;
                DropFitting();
                canopyOpen = false;
                paint = 0;
            }
            var def = aircraft != null ? aircraft.definition : null;
            if (def != null && def != current)
            {
                current = def;
                list.SetCurrent(CraftOf(def));
                ShowCard(CraftOf(def));
                ShowFacts(CraftOf(def));
                StartLoadout();
            }
            list.Draw();
            DrawCard();
            DrawTabs();
            if (onLoadout) DrawLoadout();
            else DrawVersions();
            FitSide();
            frame.Paint(0);
            FrameView();
            DrawPylonMarks();
        }

        // ---------- moving about ----------

        /// <summary>Goes to another aircraft. The weapons come off first: some are bodies of their own to the game.</summary>
        private static void Pick(Craft c)
        {
            if (c == null || c.def == current) return;
            DropFitting();
            EncyclopediaScreen.Jump(c.index);
        }

        private static void Step(int by)
        {
            IReadOnlyList<ListEntry> listed = list.Listed;
            if (listed.Count == 0) return;
            int at = -1;
            for (int i = 0; i < listed.Count && at < 0; i++) if (((Craft)listed[i]).def == current) at = i;
            Pick((Craft)listed[at < 0 ? 0 : (at + by + listed.Count) % listed.Count]);
        }

        private static void Leave()
        {
            Hide();
            EncyclopediaScreen.Back();
        }

        private static void GoToCategory(int i)
        {
            if (i == 0) return;
            Hide();
            EncyclopediaScreen.SelectCat(i);
        }

        /// <summary>True when a key left the page.</summary>
        private static bool Keys()
        {
            // the frame that ends the typing is still the text field's: Esc leaves the field, not the page
            bool typing = list.search.isFocused || weaponSearch.isFocused || saveName.isFocused, mine = !typing && !wasTyping;
            wasTyping = typing;
            if (!mine) return false;
            if (Input.GetKeyDown(KeyCode.Escape)) { Leave(); return true; }
            if (Input.GetKeyDown(KeyCode.H)) curtain.Toggle();
            if (Input.GetKeyDown(KeyCode.LeftArrow)) Step(-1);
            if (Input.GetKeyDown(KeyCode.RightArrow)) Step(1);
            if (Input.GetKeyDown(KeyCode.Tab)) SetTab(!onLoadout);
            return false;
        }

        // ---------- build ----------

        private const float LoadoutW = 1000f, HeadH = 84f;
        private static Curtain curtain;
        private static Frame frame;
        private static readonly Tab[] sideTabs = new Tab[2];
        private static RectTransform side, sideHead, factsPage, loadoutPage;
        private static bool onLoadout;

        private static void Build()
        {
            // nothing of a page built before for another screen
            pylons.Clear();
            weaponRows.Clear();
            savedRows.Clear();
            dots.Clear();
            entriesFor = null;
            infoFor = null;
            savedVersion = -1;
            onLoadout = false;
            root = MenuKit.Canvas("NOWT.EncyclopediaAircraft", 121, Scale);
            curtain = new Curtain(root.transform);
            Transform t = curtain.panels;
            BuildPylonMarks(t); // under the boxes
            frame = new Frame(t, Leave, GoToCategory, (ArrowKeys, "Previous / next"), ("Tab", "Facts / loadout"), ("H", "Hide panels"));

            BuildRoster(t);
            BuildCard(t);

            side = Panel(t, "Side", ScreenW - Edge - FactsW, PanelY, FactsW, PanelMost);
            factsPage = MenuKit.TL(side, "Facts", 0, 0, FactsW, PanelMost);
            loadoutPage = MenuKit.TL(side, "Loadout", 0, HeadH, LoadoutW, LoadoutH);
            sideHead = MenuKit.TL(side, "Tabs", 0, 0, FactsW, HeadH);
            float x = Pad;
            sideTabs[0] = MakeTab(sideHead, "Facts", ref x, 8f, HeadH - 8f, () => SetTab(false));
            sideTabs[1] = MakeTab(sideHead, "Loadout", ref x, 8f, HeadH - 8f, () => SetTab(true));
            sheet = new FactSheet(factsPage, HeadH - Gap);
            BuildLoadout(loadoutPage);
            loadoutPage.gameObject.SetActive(false);

            Plugin.Log.LogInfo("Encyclopedia aircraft page built.");
        }

        /// <summary>The panel is only as large as what it shows. Its tabs stay at the right, under the pointer that clicks them.</summary>
        private static void FitSide()
        {
            float w = onLoadout ? LoadoutW : FactsW;
            MenuKit.Move(side, ScreenW - Edge - w, PanelY, w, !onLoadout ? sheet.panelH : HeadH + (noStations ? NoStationsH : LoadoutH));
            sideHead.anchoredPosition = new Vector2(w - FactsW, 0f);
        }

        private static void SetTab(bool loadout)
        {
            if (onLoadout == loadout) return;
            onLoadout = loadout;
            factsPage.gameObject.SetActive(!loadout);
            loadoutPage.gameObject.SetActive(loadout);
            if (fitting != null) fitting.OpenBays(loadout);
        }

        private static void DrawTabs()
        {
            PaintTab(sideTabs[0], !onLoadout);
            PaintTab(sideTabs[1], onLoadout);
        }

        // ---------- the name bar, under the aircraft ----------

        private static NameCard card;
        private static TextMeshProUGUI paintText;
        private static H.SBtn canopyBtn, paintPrev, paintNext;

        private static void BuildCard(Transform t)
        {
            card = new NameCard(t, Step, LoadoutW, frame.keys);
            const float paintW = 226f;
            canopyBtn = card.Button("Canopy", "Canopy", 150f, ToggleCanopy);
            paintPrev = card.Button("PaintPrev", "", 60f, () => Repaint(-1));
            LineMark.Chevron(paintPrev.rt, 30f, ButtonH / 2f, S.White, true, 1.3f);
            paintText = H.Cut(card.line, "Paint", Fc.Text, Caption, S.Body, card.Take(paintW), NameCard.NameH, paintW, ButtonH, TextAlignmentOptions.Center);
            H.ShrinkToFit(paintText, 20f);
            paintNext = card.Button("PaintNext", "", 60f, () => Repaint(1));
            LineMark.Chevron(paintNext.rt, 30f, ButtonH / 2f, S.White, false, 1.3f);
        }

        /// <summary>Fills the bar for a newly shown aircraft.</summary>
        private static void ShowCard(Craft c)
        {
            AircraftDefinition d = c.def;
            string code = d.code ?? "", rest = d.unitName ?? "";
            rest = AircraftFamilies.WithoutCode(code, rest);
            card.name.text = code.Length == 0 ? MissionsScreen.Esc(rest) : rest.Length == 0 ? MissionsScreen.Esc(code)
                : $"{MissionsScreen.Esc(code)}  <size=62%>{S.DimTag}{MissionsScreen.Esc(rest)}</color></size>";
            card.SetText(d.description);

            liveries.Clear();
            try { LoadoutSelector.GetLiveryOptions(liveries, d, null, true); }
            catch (Exception e) { Plugin.Log.LogWarning($"Encyclopedia: paint schemes of {d.name}: {e.Message}"); }
        }

        private static void DrawCard()
        {
            card.Paint(list.Listed.Count > 1);
            canopyBtn.picked = canopyOpen;
            H.Paint(canopyBtn, HasCanopy);
            bool many = liveries.Count > 1;
            H.Paint(paintPrev, many);
            H.Paint(paintNext, many);
            Ui.SetText(paintText, liveries.Count == 0 ? "One paint scheme"
                : $"{paint + 1}/{liveries.Count}  {MissionsScreen.Esc(HangarText.Livery(liveries[Mathf.Min(paint, liveries.Count - 1)].label))}");
        }

        // ---------- canopy and paint ----------

        private static readonly List<(LiveryKey key, string label)> liveries = new List<(LiveryKey key, string label)>();
        private static int paint;
        private static bool canopyOpen;
        private static readonly HarmonyLib.AccessTools.FieldRef<Aircraft, Canopy[]> canopiesOf = HarmonyLib.AccessTools.FieldRefAccess<Aircraft, Canopy[]>("canopies");

        private static bool HasCanopy => shown != null && canopiesOf(shown) is Canopy[] all && all.Length > 0;

        private static void ToggleCanopy()
        {
            if (!HasCanopy) return;
            canopyOpen = !canopyOpen;
            foreach (Canopy c in canopiesOf(shown))
            {
                if (c == null) continue;
                if (canopyOpen) c.OpenHinges(); else c.CloseHinges();
            }
        }

        private static void Repaint(int by) => SetPaint((paint + by + liveries.Count) % Mathf.Max(1, liveries.Count));

        private static void SetPaint(int i)
        {
            if (shown == null || i < 0 || i >= liveries.Count || shown.GetLiveryBehaviour().IsLoading) return;
            paint = i;
            shown.SetLiveryKey(liveries[i].key, loadIfUnspawned: true);
        }

        // ---------- the view ----------

        private static readonly ShiftedView view = new ShiftedView();
        private static readonly List<FreeArea> free = new List<FreeArea>();
        private static Camera cam;
        private static bool viewFailed;

        /// <summary>Puts the aircraft between the list and the side panel. An error here costs only that.</summary>
        private static void FrameView()
        {
            cam = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : null;
            if (cam == null || viewFailed) return;
            try
            {
                Vector2 size = ((RectTransform)root.transform).rect.size;
                if (size.x <= 0f || size.y <= 0f) return;
                free.Clear();
                free.Add(UnitRoom(curtain, LoadoutW, card.top));
                view.Place(cam, shown, free, size);
            }
            catch (Exception e)
            {
                viewFailed = true;
                Plugin.Log.LogError($"Encyclopedia view error, leaving the game's view as it is for this session: {e}");
                view.Release();
            }
        }
    }
}
