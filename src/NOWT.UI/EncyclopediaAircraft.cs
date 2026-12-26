using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using static NOWT.UI.EncyclopediaKit;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The encyclopedia's aircraft page: the modpack's guide as a showcase. The list on the left (EncyclopediaRoster), the
    /// aircraft itself in the middle over its name and description, and on the right either its facts (EncyclopediaFacts)
    /// or its weapons, which hang on the aircraft as they are picked (EncyclopediaLoadout, AircraftFitting).
    /// The game still spawns the aircraft and turns the camera; EncyclopediaScreen drives its browser.
    /// This file: the page itself, what the name card adds for aircraft, and the view.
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
                if (root == null) Build();
                if (!visible)
                {
                    visible = true;
                    root.SetActive(true);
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
                ShowCard(CraftOf(def));
                ShowFacts(CraftOf(def));
                StartLoadout();
            }
            DrawRoster();
            DrawCard();
            DrawTabs();
            if (onLoadout) DrawLoadout();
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
            if (listed.Count == 0) return;
            int at = listed.FindIndex(c => c.def == current);
            Pick(listed[at < 0 ? 0 : (at + by + listed.Count) % listed.Count]);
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
            bool typing = search.isFocused || weaponSearch.isFocused || saveName.isFocused, mine = !typing && !wasTyping;
            wasTyping = typing;
            if (!mine) return false;
            if (Input.GetKeyDown(KeyCode.Escape)) { Leave(); return true; }
            if (Input.GetKeyDown(KeyCode.LeftArrow)) Step(-1);
            if (Input.GetKeyDown(KeyCode.RightArrow)) Step(1);
            if (Input.GetKeyDown(KeyCode.Tab)) SetTab(!onLoadout);
            return false;
        }

        // ---------- build ----------

        private static Frame frame;
        private static readonly Tab[] sideTabs = new Tab[2];
        private static RectTransform factsPage, loadoutPage;
        private static bool onLoadout;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.EncyclopediaAircraft", 121, Scale);
            Transform t = root.transform;
            BuildPylonMarks(t); // under the boxes
            frame = new Frame(t, Leave, GoToCategory,
                (ArrowKeys, "PREVIOUS / NEXT"), ("TAB", "FACTS / LOADOUT"), ("HOLD RIGHT MOUSE", "LOOK AROUND"));

            BuildRoster((RectTransform)t);
            BuildCard(t);

            RectTransform side = H.SBox(t, "Side", RightX, BodyY, RightW, BodyB - BodyY);
            side.GetComponent<Image>().raycastTarget = true; // a click between the rows isn't one on the world
            sideTabs[0] = MakeTab(side, "FACTS", 0, 0, RightW / 2f, () => SetTab(false));
            sideTabs[1] = MakeTab(side, "LOADOUT", RightW / 2f, 0, RightW / 2f, () => SetTab(true));
            factsPage = MenuKit.TL(side, "Facts", 0, TabH, RightW, BodyB - BodyY - TabH);
            loadoutPage = MenuKit.TL(side, "Loadout", 0, TabH, RightW, BodyB - BodyY - TabH);
            sheet = new FactSheet(factsPage);
            BuildLoadout(loadoutPage);
            loadoutPage.gameObject.SetActive(false);

            Plugin.Log.LogInfo("Encyclopedia aircraft page built.");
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

        // ---------- the name card, under the aircraft ----------

        private const float ChipH = NameCard.ChipH, CardPad = NameCard.CardPad;
        private static NameCard card;
        private static TextMeshProUGUI paintText;
        private static H.SBtn canopyBtn, paintPrev, paintNext;
        private static RectTransform paintBox;
        private static readonly List<H.SBtn> variantBtns = new List<H.SBtn>();
        private static readonly List<Craft> variants = new List<Craft>();

        private static void BuildCard(Transform t)
        {
            card = new NameCard(t, Step);
            const float y = NameCard.ChipY;
            float x = MidW - CardPad;
            H.SBtn Small(string name, string text, float w, Action click)
            {
                x -= w;
                return H.MakeBtn(card.rt, name, x, y, ChipH, text, false, click, w, 12.5f, 0.06f);
            }
            paintNext = Small("PaintNext", "", ChipH, () => Repaint(1));
            MissionsScreen.Chevron(paintNext.rt, ChipH / 2f, ChipH / 2f, S.Body, false);
            const float paintW = 190f;
            x -= paintW;
            paintBox = H.SBox(card.rt, "Paint", x, y, paintW, ChipH);
            paintText = H.Cut(paintBox, "T", Fc.Text, 18, S.Body, 8, 0, paintW - 16, ChipH, TextAlignmentOptions.Center);
            paintPrev = Small("PaintPrev", "", ChipH, () => Repaint(-1));
            MissionsScreen.Chevron(paintPrev.rt, ChipH / 2f, ChipH / 2f, S.Body, true);
            x -= 8f;
            canopyBtn = Small("Canopy", "CANOPY", 112f, ToggleCanopy);
        }

        /// <summary>Fills the card for a newly shown aircraft; it is as tall as its texts need, from the bottom up.</summary>
        private static void ShowCard(Craft c)
        {
            AircraftDefinition d = c.def;
            string code = d.code ?? "", rest = d.unitName ?? "";
            if (code.Length > 0 && rest.StartsWith(code, StringComparison.OrdinalIgnoreCase)) rest = rest.Substring(code.Length).Trim(' ', '-');
            card.name.text = code.Length == 0 ? MissionsScreen.Esc(rest) : rest.Length == 0 ? MissionsScreen.Esc(code)
                : $"{MissionsScreen.Esc(code)}<size=54%><cspace=0.24em><color=#F2C14E>   {MissionsScreen.Esc(rest.ToUpperInvariant())}</color></cspace></size>";

            card.SetChips(canopyBtn.rt.anchoredPosition.x - 12f,
                c.tags.Tier >= 0 ? AircraftTags.TierLabels[c.tags.Tier] : "",
                c.tags.Nation >= 0 ? AircraftTags.Nations[c.tags.Nation].ToUpperInvariant() : "",
                MadeBy(c.facts.Known, c.facts.Modded, c.facts.Author));
            float y = NameCard.ChipY + ChipH + 8f;
            card.SetAbout(d.description, y + ShowVariants(c, y) + 6f);

            liveries.Clear();
            try { LoadoutSelector.GetLiveryOptions(liveries, d, null, true); }
            catch (Exception e) { Plugin.Log.LogWarning($"Encyclopedia: paint schemes of {d.name}: {e.Message}"); }
        }

        /// <summary>A button for each variant of the aircraft's family. Returns the height they take.</summary>
        private static float ShowVariants(Craft c, float y)
        {
            variants.Clear();
            if (c.family.all.Count > 1) variants.AddRange(c.family.all);
            while (variantBtns.Count < variants.Count)
            {
                int k = variantBtns.Count;
                variantBtns.Add(H.MakeBtn(card.rt, "Variant" + k, 0, 0, ChipH, "", false, () => { if (k < variants.Count) Pick(variants[k]); }, 10f, 14f, 0.04f));
            }
            for (int i = 0; i < variantBtns.Count; i++) variantBtns[i].rt.gameObject.SetActive(i < variants.Count);
            if (variants.Count == 0) return 0f;
            int perRow = WideLayout.Columns(MidW - 2 * CardPad, 120f, 8f, 1), rows = (variants.Count + perRow - 1) / perRow;
            for (int r = 0; r < rows; r++)
            {
                var row = new List<H.SBtn>();
                for (int i = r * perRow; i < Mathf.Min((r + 1) * perRow, variants.Count); i++)
                {
                    H.SBtn b = variantBtns[i];
                    b.label.text = variants[i].def.code ?? "";
                    b.rt.anchoredPosition = new Vector2(0f, -(y + r * (ChipH + 8f)));
                    row.Add(b);
                }
                H.SpreadFilters(row, CardPad, Mathf.Min(MidW - 2 * CardPad, row.Count * 200f), null);
            }
            return rows * (ChipH + 8f);
        }

        private static void DrawCard()
        {
            card.Paint(listed.Count > 1);
            for (int i = 0; i < variants.Count; i++)
            {
                H.SBtn b = variantBtns[i];
                H.Paint(b, true);
                bool on = variants[i].def == current;
                b.neon.SetGold(on);
                b.label.color = on ? S.Gold : b.hit.hover ? S.White : S.Body;
            }
            H.Paint(canopyBtn, HasCanopy);
            canopyBtn.neon.SetGold(canopyOpen);
            bool many = liveries.Count > 1;
            H.Paint(paintPrev, many);
            H.Paint(paintNext, many);
            Ui.SetText(paintText, liveries.Count == 0 ? "One paint scheme"
                : $"{paint + 1}/{liveries.Count}  {MissionsScreen.Esc(liveries[Mathf.Min(paint, liveries.Count - 1)].label)}");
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
                free.Add(new FreeArea(MidX, HeadH, MidW, card.top - HeadH));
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
