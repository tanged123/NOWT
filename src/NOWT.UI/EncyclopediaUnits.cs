using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using H = NOWT.UI.HangarScreen;
using static NOWT.UI.Compact;
using static NOWT.UI.EncyclopediaKit;

namespace NOWT.UI
{
    /// <summary>
    /// The encyclopedia's page for vehicles, ships, buildings and missiles, laid out like the aircraft's: a list in groups
    /// with a search on the left (EncyclopediaUnitList), the unit in the middle over one line with its name, and its
    /// facts and weapons on the right (EncyclopediaUnitFacts). The game still spawns the unit and turns the camera.
    /// </summary>
    internal static partial class EncyclopediaUnits
    {
        private static GameObject root;
        private static bool failed, visible, wasTyping;
        internal static bool Visible => visible;
        private static int category = -1; // as EncyclopediaScreen.CatNames has them
        private static Entry current;      // what the page is drawn for
        private static Unit shown;         // the game's spawned unit
        private static Curtain curtain;
        private static Frame frame;
        private static NameCard card;
        private static FactSheet sheet;
        private static RectTransform side;

        /// <summary>Draws the page for this frame. False when it has failed: the plain page takes over then.</summary>
        public static bool Show(int cat)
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
                    category = -1; // read the list anew
                }
                Refresh(cat);
                return true;
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Encyclopedia unit page error, using the plain page for this session: {e}");
                Hide();
                return false;
            }
        }

        public static void Hide()
        {
            if (!visible) return;
            visible = false;
            view.Release();
            current = null;
            shown = null;
            if (root != null) root.SetActive(false);
        }

        private static void Refresh(int cat)
        {
            if (Keys()) return; // left the page
            if (cat != category || EncyclopediaScreen.BrowseList.Count != listFor) ReadEntries(cat);
            Entry now = entries.Find(e => e.index == EncyclopediaScreen.Index);
            if (now == null && entries.Count > 0) // the game starts on its first unit, even one it doesn't let you browse to
            {
                Pick(entries[0]);
                now = entries[0];
            }
            Unit unit = EncyclopediaScreen.ShownUnit;
            if (now != null && (now != current || unit != shown))
            {
                current = now;
                shown = unit;
                ShowCard();
                ShowFacts();
                list.SetCurrent(now);
            }
            list.Draw();
            card.Paint(list.Listed.Count > 1);
            frame.Paint(category);
            FrameView();
        }

        // ---------- moving about ----------

        private static void Pick(Entry e)
        {
            if (e == null || e == current) return;
            // a modded unit that can't be set up here must not take the page with it
            try { EncyclopediaScreen.Jump(e.index); }
            catch (Exception ex) { Plugin.Log.LogWarning($"Encyclopedia: {e.def.name} can't be shown: {ex}"); }
        }

        private static void Step(int by)
        {
            IReadOnlyList<ListEntry> listed = list.Listed;
            if (listed.Count == 0) return;
            int at = -1;
            for (int i = 0; i < listed.Count && at < 0; i++) if (listed[i] == current) at = i;
            Pick((Entry)listed[at < 0 ? 0 : (at + by + listed.Count) % listed.Count]);
        }

        private static void Leave()
        {
            Hide();
            EncyclopediaScreen.Back();
        }

        private static void GoToCategory(int i)
        {
            if (i != category) EncyclopediaScreen.SelectCat(i);
        }

        /// <summary>True when a key left the page.</summary>
        private static bool Keys()
        {
            // the frame that ends the typing is still the text field's: Esc leaves the field, not the page
            bool typing = list.search.isFocused, mine = !typing && !wasTyping;
            wasTyping = typing;
            if (!mine) return false;
            if (Input.GetKeyDown(KeyCode.Escape)) { Leave(); return true; }
            if (Input.GetKeyDown(KeyCode.H)) curtain.Toggle();
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.UpArrow)) Step(-1);
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.DownArrow)) Step(1);
            return false;
        }

        // ---------- build ----------

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.EncyclopediaUnits", 121, Scale);
            curtain = new Curtain(root.transform);
            Transform t = curtain.panels;
            frame = new Frame(t, Leave, GoToCategory, (ArrowKeys, "Previous / next"), ("H", "Hide panels"));
            BuildList(t);
            card = new NameCard(t, Step, FactsW, frame.keys);
            side = Panel(t, "Side", ScreenW - Edge - FactsW, PanelY, FactsW, PanelMost);
            sheet = new FactSheet(side, 0f);
            Plugin.Log.LogInfo("Encyclopedia unit page built.");
        }

        private static void ShowCard()
        {
            card.name.text = MissionsScreen.Esc(NameOf(current.def));
            card.SetText(SubHunt.IsBoat(current.def) ? UnitGroups.BoatDescription(current.def.description) : current.def.description);
        }

        // ---------- the view ----------

        private static readonly ShiftedView view = new ShiftedView();
        private static readonly List<FreeArea> free = new List<FreeArea>();
        private static bool viewFailed;

        /// <summary>Puts the unit between the list and the facts. An error here costs only that.</summary>
        private static void FrameView()
        {
            CameraStateManager csm = SceneSingleton<CameraStateManager>.i;
            if (csm == null || csm.mainCamera == null || viewFailed) return;
            try
            {
                Vector2 size = ((RectTransform)root.transform).rect.size;
                if (size.x <= 0f || size.y <= 0f) return;
                free.Clear();
                free.Add(UnitRoom(curtain, FactsW, card.top));
                view.Place(csm.mainCamera, shown, free, size);
            }
            catch (Exception e)
            {
                viewFailed = true;
                Plugin.Log.LogError($"Encyclopedia view error, leaving the game's view as it is for this session: {e}");
                view.Release();
            }
        }
    }

    /// <summary>
    /// The game fills its own encyclopedia texts right after it spawns a unit, and an error there would stop the rest: its
    /// weapon panel has a fixed number of rows, which ships with many weapons overrun, and it expects every missile to
    /// have a seeker. NOWT's page doesn't read those texts, so the unit is shown all the same.
    /// </summary>
    [HarmonyPatch]
    internal static class EncyclopediaTextsPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(EncyclopediaBrowser), "DisplayUnitInfo");
            yield return AccessTools.Method(typeof(EncyclopediaBrowser), "UpdateWeaponDisplay");
        }

        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null) Plugin.Log.LogInfo($"Encyclopedia: the game's own texts stopped at {__exception.GetType().Name}; NOWT's page doesn't need them.");
            return null;
        }
    }
}
