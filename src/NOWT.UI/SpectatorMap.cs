using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// The big map while spectating (no side joined): one header strip with the mission, the clock and JOIN A SIDE, in
    /// place of the game's own button and clock above the map, and no empty map buttons. The map and its panels stay the
    /// game's. The game's pieces are only made invisible, and return after an error.
    /// </summary>
    internal static class SpectatorMap
    {
        private const float Pad = 34, HeadH = 82, BtnH = 50;
        private const float Every = 0.25f; // seconds between two reads

        private static readonly FieldInfo PanelF = AccessTools.Field(typeof(GameplayUI), "spectatorPanel");
        private static readonly FieldInfo TimeF = AccessTools.Field(typeof(VirtualMFD), "missionTime");

        private static GameObject root;
        private static TextMeshProUGUI title, clock;
        private static HangarScreen.SBtn join;
        private static readonly List<CanvasGroup> veils = new List<CanvasGroup>();
        private static readonly List<(CanvasGroup group, TMP_Text label)> buttons = new List<(CanvasGroup, TMP_Text)>();
        private static GameplayUI veiledUi;
        private static VirtualMFD mfd;
        private static float nextFind, nextRead;
        private static bool failed, shown;

        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                bool show = ShouldShow();
                if (show) Find();
                if (show != shown) Show(show);
                if (!show) return;
                HangarScreen.Paint(join, true);
                if (Time.unscaledTime < nextRead) return;
                nextRead = Time.unscaledTime + Every;
                VeilEmptyButtons(true);
                title.text = $"SPECTATING  <color=#{ColorUtility.ToHtmlStringRGB(S.Gold)}>{MissionManager.CurrentMission?.Name?.ToUpperInvariant()}</color>";
                clock.text = UnitConverter.TimeOfDay(NetworkSceneSingleton<MissionManager>.i.MissionTime / 3600f, includeSeconds: true);
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Spectator's map header error, using the game's own from now on: {e}");
                try { Show(false); } catch { /* the scene is going away */ }
            }
        }

        private static bool ShouldShow() =>
            DynamicMap.mapMaximized && Plugin.Cfg.HudSpectator.Value && Plugin.Cfg.NewHud.Value && !ModCompat.UiPlus.OwnsHud && Plugin.AllowedHere()
            && !GameplayUI.GameIsPaused && !GameplayUI.UIHidden && !SpawnScreen.Visible && !HangarScreen.Visible && !MainMenuWorld.InWorld
            && !ModCompat.GroundControl.CommanderActive && NetworkSceneSingleton<MissionManager>.i != null
            && SceneSingleton<GameplayUI>.i != null && GameplayUI.ShouldShowSpectatorPanel();

        /// <summary>The game's pieces belong to the mission's scene, so every mission has new ones.</summary>
        private static void Find()
        {
            GameplayUI ui = SceneSingleton<GameplayUI>.i;
            if ((ui == veiledUi && mfd != null) || Time.unscaledTime < nextFind) return;
            nextFind = Time.unscaledTime + 1f;
            veiledUi = ui;
            mfd = UnityEngine.Object.FindObjectOfType<VirtualMFD>();
            veils.Clear();
            buttons.Clear();
            if (PanelF?.GetValue(ui) is GameObject panel)
                foreach (Transform piece in panel.transform)
                    if (piece.GetComponentInChildren<InfoPanel_Faction>(true) == null) AddVeil(piece.gameObject);
            if (mfd != null)
            {
                if (TimeF?.GetValue(mfd) is TMP_Text time && time.transform.parent != null) AddVeil(time.transform.parent.gameObject);
                foreach (Button b in MapHud.Game.LeftButtons(mfd)) AddButton(b);
                foreach (Button b in MapHud.Game.RightButtons(mfd)) AddButton(b);
            }
            if (shown) Veil(true);
        }

        private static void AddButton(Button b)
        {
            TMP_Text label = b != null ? b.GetComponentInChildren<TMP_Text>(true) : null;
            if (label != null) buttons.Add((Group(b.gameObject), label));
        }

        private static void AddVeil(GameObject piece) => veils.Add(Group(piece));

        private static CanvasGroup Group(GameObject piece)
        {
            CanvasGroup c = piece.GetComponent<CanvasGroup>();
            return c != null ? c : piece.AddComponent<CanvasGroup>();
        }

        private static void Veil(bool on)
        {
            foreach (CanvasGroup c in veils) Set(c, on);
            VeilEmptyButtons(on);
        }

        /// <summary>Read again each time: other mods put their own pages on the empty buttons after the map is up.</summary>
        private static void VeilEmptyButtons(bool on)
        {
            foreach ((CanvasGroup group, TMP_Text label) in buttons)
                if (label != null) Set(group, on && label.text.Trim() == "-");
        }

        private static void Set(CanvasGroup c, bool hide)
        {
            if (c == null) return;
            c.alpha = hide ? 0f : 1f;
            c.blocksRaycasts = !hide;
        }

        private static void Show(bool on)
        {
            shown = on;
            if (on && root == null) Build();
            if (root != null) root.SetActive(on);
            Veil(on);
            nextRead = 0f;
        }

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.SpectatorMap", 100, menu: false);
            Transform t = Ui.Place(Ui.Rect("Frame", root.transform), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(MenuKit.Wide, 1080));
            MenuKit.HeadStrip(t, HeadH);
            title = SS.W(t, "Title", 13, S.Dim, Pad, 16, 800, BtnH, TextAlignmentOptions.MidlineLeft, 0.1f);
            clock = SS.W(t, "Clock", 20, S.White, MenuKit.Wide / 2f - 200, 16, 400, BtnH, TextAlignmentOptions.Center, 0.16f);
            join = HangarScreen.MakeBtn(t, "Join", 0, 16, BtnH, "JOIN A SIDE", true, () => SceneSingleton<GameplayUI>.i.ShowJoinMenu(), 0f, 14);
            float w = join.rt.sizeDelta.x;
            MenuKit.Move(join.rt, MenuKit.Wide - Pad - w, 16, w, BtnH);
            Plugin.Log.LogInfo("Spectator's map header built.");
        }
    }
}
