using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The encyclopedia's aircraft page: the modpack's guide as a showcase. The list on the left (EncyclopediaRoster), the
    /// aircraft itself in the middle over its name and description, and on the right either its facts (EncyclopediaFacts)
    /// or its weapons, which hang on the aircraft as they are picked (EncyclopediaLoadout, AircraftFitting).
    /// The game still spawns the aircraft and turns the camera; EncyclopediaScreen drives its browser.
    /// This file: the page itself, the header, the name card and the view. Sizes are for a canvas 1440 high.
    /// </summary>
    internal static partial class EncyclopediaAircraft
    {
        private const float Scale = 0.75f, Pad = 64f, Gap = 20f, BodyY = 164f, BodyB = 1272f, HeadH = 142f, FootY = 1284f;
        private static float W => MenuKit.Wide / Scale;
        private static float RightW => Mathf.Lerp(800f, 1006f, MenuKit.Extra / Scale / 880f); // 880: what 21:9 has over 16:9
        private static float RightX => W - Pad - RightW;
        private static float MidX => Pad + ListW + 16f + Gap;
        private static float MidW => RightX - Gap - MidX;

        private static GameObject root;
        private static bool failed, visible, wasTyping;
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
            for (int i = 0; i < catTabs.Length; i++) PaintTab(catTabs[i], i == 0);
            H.Paint(headBack, true);
            H.Paint(footBack, true);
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

        private class Tab { public Image bg, line; public TextMeshProUGUI label; public Hit hit; }
        private static readonly Tab[] catTabs = new Tab[EncyclopediaScreen.CatNames.Length];
        private static readonly Tab[] sideTabs = new Tab[2];
        private static RectTransform factsPage, loadoutPage;
        private static bool onLoadout;
        private static H.SBtn headBack, footBack;
        private static readonly Color TabLit = new Color32(0x24, 0x23, 0x1C, 255);

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.EncyclopediaAircraft", 121, Scale);
            Transform t = root.transform;
            BuildPylonMarks(t); // under the boxes
            MenuKit.Strips(t, HeadH, FootY); // the scene stays clear between them, and the game's camera still reads the mouse

            headBack = H.MakeBtn(t, "HeadBack", Pad, 44, 56, "", false, Leave, 56f);
            MissionsScreen.Chevron(headBack.rt, 28, 28, S.White, true, 1.2f);
            S.Label(t, "Title", Fc.Wide, 24, S.White, 142, 44, 420, 56, 0.08f).text = "ENCYCLOPEDIA";
            for (int i = 0; i < catTabs.Length; i++)
            {
                int cat = i;
                float w = MidW / catTabs.Length;
                catTabs[i] = MakeTab(t, EncyclopediaScreen.CatNames[i], MidX + i * w, 40, w, () => GoToCategory(cat));
            }

            BuildRoster((RectTransform)t);
            BuildCard(t);

            RectTransform side = H.SBox(t, "Side", RightX, BodyY, RightW, BodyB - BodyY);
            side.GetComponent<Image>().raycastTarget = true; // a click between the rows isn't one on the world
            sideTabs[0] = MakeTab(side, "FACTS", 0, 0, RightW / 2f, () => SetTab(false));
            sideTabs[1] = MakeTab(side, "LOADOUT", RightW / 2f, 0, RightW / 2f, () => SetTab(true));
            factsPage = MenuKit.TL(side, "Facts", 0, TabH, RightW, BodyB - BodyY - TabH);
            loadoutPage = MenuKit.TL(side, "Loadout", 0, TabH, RightW, BodyB - BodyY - TabH);
            BuildFacts(factsPage);
            BuildLoadout(loadoutPage);
            loadoutPage.gameObject.SetActive(false);

            float x = Pad;
            void Hint(string key, string what) { x = S.KeyHint(t, x, 1326, key, what, out _) + 28f; }
            Hint(S.Has(Fc.Wide, "←→") ? "← →" : "LEFT RIGHT", "PREVIOUS / NEXT");
            Hint("TAB", "FACTS / LOADOUT");
            Hint("HOLD RIGHT MOUSE", "LOOK AROUND");
            footBack = H.MakeBtn(t, "Back", W - Pad - 200f, 1312, 80, "BACK", false, Leave, 200f);
            Plugin.Log.LogInfo("Encyclopedia aircraft page built.");
        }

        private const float TabH = 62f;

        private static Tab MakeTab(Transform p, string text, float x, float y, float w, Action click)
        {
            var t = new Tab { bg = MenuKit.Box(p, "Tab " + text, x, y, w, TabH, Color.clear) };
            t.line = MenuKit.Box(t.bg.transform, "Line", 0, TabH - 4f, w, 4f, S.Line);
            t.label = S.Label(t.bg.transform, "L", Fc.Wide, 18, S.Dim, 0, 0, w, TabH, 0.08f, TextAlignmentOptions.Center);
            t.label.text = text;
            H.ShrinkToFit(t.label, 12f);
            t.hit = MenuKit.Hit(t.bg, click);
            return t;
        }

        private static void PaintTab(Tab t, bool on)
        {
            t.bg.color = on ? TabLit : Color.clear;
            t.line.color = on ? S.Gold : S.Line;
            t.label.color = on ? S.Gold : t.hit.hover ? S.White : S.Dim;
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

        private const float NameH = 84f, ChipH = 38f, AboutMax = 190f, CardPad = 28f;
        private static RectTransform card, aboutContent;
        private static ScrollRect aboutScroll;
        private static TextMeshProUGUI cardName, about, paintText;
        private static H.SBtn prevBtn, nextBtn, canopyBtn, paintPrev, paintNext;
        private static RectTransform paintBox;
        private class Chip { public RectTransform rt; public TextMeshProUGUI label; }
        private static readonly Chip[] chips = new Chip[3];
        private static readonly List<H.SBtn> variantBtns = new List<H.SBtn>();
        private static readonly List<Craft> variants = new List<Craft>();
        private static float cardTop = BodyB;

        private static void BuildCard(Transform t)
        {
            card = H.SBox(t, "Card", MidX, 922, MidW, 350);
            card.GetComponent<Image>().raycastTarget = true;
            prevBtn = H.MakeBtn(card, "Prev", 0, 0, NameH, "", false, () => Step(-1), NameH);
            MissionsScreen.Chevron(prevBtn.rt, NameH / 2f, NameH / 2f, S.Gold, true, 1.6f);
            nextBtn = H.MakeBtn(card, "Next", MidW - NameH, 0, NameH, "", false, () => Step(1), NameH);
            MissionsScreen.Chevron(nextBtn.rt, NameH / 2f, NameH / 2f, S.Gold, false, 1.6f);
            MenuKit.Box(card, "Rule", 0, NameH, MidW, 2, S.Gold);
            cardName = S.Label(card, "Name", Fc.Wide, 36, S.White, NameH + 12, 0, MidW - 2 * NameH - 24, NameH, 0.04f, TextAlignmentOptions.Center);
            H.ShrinkToFit(cardName, 16f);

            const float y = NameH + 16f;
            for (int i = 0; i < chips.Length; i++)
            {
                RectTransform rt = H.SBox(card, "Chip" + i, 0, y, 10, ChipH);
                chips[i] = new Chip { rt = rt, label = S.Label(rt, "T", Fc.Wide, 12.5f, S.Body, 0, 0, 10, ChipH, 0.06f, TextAlignmentOptions.Center) };
                chips[i].label.overflowMode = TextOverflowModes.Ellipsis;
            }
            float x = MidW - CardPad;
            H.SBtn Small(string name, string text, float w, Action click)
            {
                x -= w;
                return H.MakeBtn(card, name, x, y, ChipH, text, false, click, w, 12.5f, 0.06f);
            }
            paintNext = Small("PaintNext", "", ChipH, () => Repaint(1));
            MissionsScreen.Chevron(paintNext.rt, ChipH / 2f, ChipH / 2f, S.Body, false);
            const float paintW = 190f;
            x -= paintW;
            paintBox = H.SBox(card, "Paint", x, y, paintW, ChipH);
            paintText = H.Cut(paintBox, "T", Fc.Text, 18, S.Body, 8, 0, paintW - 16, ChipH, TextAlignmentOptions.Center);
            paintPrev = Small("PaintPrev", "", ChipH, () => Repaint(-1));
            MissionsScreen.Chevron(paintPrev.rt, ChipH / 2f, ChipH / 2f, S.Body, true);
            x -= 8f;
            canopyBtn = Small("Canopy", "CANOPY", 112f, ToggleCanopy);

            aboutScroll = H.Scroller(card, "About", CardPad, 0, MidW - 2 * CardPad + 12f, AboutMax, out aboutContent);
            about = S.Label(aboutContent, "Text", Fc.Text, 22, S.Body, 0, 0, MidW - 2 * CardPad - 6f, 10, 0f, TextAlignmentOptions.TopLeft);
            about.enableWordWrapping = true;
            about.lineSpacing = -8f;
        }

        /// <summary>Fills the card for a newly shown aircraft; it is as tall as its texts need, from the bottom up.</summary>
        private static void ShowCard(Craft c)
        {
            AircraftDefinition d = c.def;
            string code = d.code ?? "", rest = d.unitName ?? "";
            if (code.Length > 0 && rest.StartsWith(code, StringComparison.OrdinalIgnoreCase)) rest = rest.Substring(code.Length).Trim(' ', '-');
            cardName.text = code.Length == 0 ? MissionsScreen.Esc(rest) : rest.Length == 0 ? MissionsScreen.Esc(code)
                : $"{MissionsScreen.Esc(code)}<size=54%><cspace=0.24em><color=#F2C14E>   {MissionsScreen.Esc(rest.ToUpperInvariant())}</color></cspace></size>";

            string made = !c.facts.Known ? "" : !c.facts.Modded ? "THE GAME'S OWN" : c.facts.Author.Length > 0 ? "MOD BY " + c.facts.Author.ToUpperInvariant() : "MODDED";
            string[] texts =
            {
                c.tags.Tier >= 0 ? AircraftTags.TierLabels[c.tags.Tier] : "",
                c.tags.Nation >= 0 ? AircraftTags.Nations[c.tags.Nation].ToUpperInvariant() : "",
                made
            };
            float x = CardPad, end = canopyBtn.rt.anchoredPosition.x - 12f;
            for (int i = 0; i < chips.Length; i++)
            {
                Chip chip = chips[i];
                chip.label.text = MissionsScreen.Esc(texts[i]);
                float w = Mathf.Min(S.Width(chip.label) + 30f, end - x);
                bool any = texts[i].Length > 0 && w > 50f;
                chip.rt.gameObject.SetActive(any);
                if (!any) continue;
                chip.rt.anchoredPosition = new Vector2(x, chip.rt.anchoredPosition.y);
                chip.rt.sizeDelta = new Vector2(w, ChipH);
                chip.label.rectTransform.sizeDelta = new Vector2(w, ChipH);
                x += w + 8f;
            }

            float y = NameH + 16f + ChipH + 8f;
            y += ShowVariants(c, y);
            string text = (d.description ?? "").Trim();
            about.text = MissionsScreen.Esc(text);
            float textW = about.rectTransform.sizeDelta.x, h = Mathf.Ceil(MenuKit.Height(about, about.text, textW)) + 4f, shownH = Mathf.Min(h, AboutMax);
            about.rectTransform.sizeDelta = new Vector2(textW, h);
            aboutContent.sizeDelta = new Vector2(aboutContent.sizeDelta.x, h);
            aboutContent.anchoredPosition = Vector2.zero;
            y += 6f;
            MenuKit.Move(aboutScroll.viewport, CardPad, y, aboutScroll.viewport.sizeDelta.x, shownH);
            var bar = (RectTransform)aboutScroll.verticalScrollbar.transform;
            MenuKit.Move(bar, MidW - 14f, y, 6f, shownH);
            float all = y + shownH + 16f;
            cardTop = BodyB - all;
            MenuKit.Move(card, MidX, cardTop, MidW, all);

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
                variantBtns.Add(H.MakeBtn(card, "Variant" + k, 0, 0, ChipH, "", false, () => { if (k < variants.Count) Pick(variants[k]); }, 10f, 14f, 0.04f));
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
            H.Paint(prevBtn, listed.Count > 1);
            H.Paint(nextBtn, listed.Count > 1);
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
                free.Add(new FreeArea(MidX, HeadH, MidW, cardTop - HeadH));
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
