using System;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The parts of NOWT's HUD that stay up in Theater Command's command view, in the free part between its windows
    /// (<see cref="CommandRoom"/>): the radio captions with the last few below them (drawn by <see cref="Feeds"/>), NO
    /// Aces High's squadron block while one hunts your side, and its "squadron destroyed" card. The block is left out
    /// with a Theater Command that shows the aces in its own top bar. The mod's windows are drawn over all of it, and no
    /// click lands on it.
    /// </summary>
    internal static class CommandHud
    {
        /// <summary>True while the command view is open and NOWT draws in it.</summary>
        public static bool Visible { get; private set; }

        /// <summary>Where things go this frame.</summary>
        public static CommandRoom Room { get; private set; }

        private const string OwnAces = "GroundControlRts.CommanderAceUi"; // Theater Command's mark and list of the aces, from 0.35.0

        private static GameObject root;
        private static RectTransform block;
        private static AcesHud aces; // null: Theater Command shows the aces itself
        private static AcesDownCard down;
        private static bool failed;
        private static readonly Vector3[] corners = new Vector3[4];

        /// <summary>Called every frame before the Feeds, which put the captions where <see cref="Room"/> says.</summary>
        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                Visible = ShouldShow();
                if (Visible)
                {
                    if (root == null) Build();
                    Room = Measure();
                }
                bool show = Visible && Room.FitsAces;
                if (root != null && root.activeSelf != show) root.SetActive(show);
                if (!Visible) return;
                if (aces != null) AcesWatch.Update();
                if (!show) { AcesDownCard.Hold(); return; } // the card waits until the large map closes
                if (aces != null)
                {
                    aces.Update();
                    Rect area = HudCanvas.Area.rect;
                    block.anchoredPosition = new Vector2(Room.AcesX - (area.width - AcesHud.W) / 2f, area.height - aces.Top - Room.Y);
                }
                down.Update();
            }
            catch (Exception e)
            {
                failed = true;
                Visible = false;
                Plugin.Log.LogError($"Radio and aces in the command view: error, turning them off for this session: {e}");
                try { if (root != null) root.SetActive(false); } catch { /* ignore */ }
            }
        }

        /// <summary>Puts a full-size layer that holds the left column where the captions go.</summary>
        internal static void Place(RectTransform layer)
        {
            layer.pivot = new Vector2(0f, 1f);
            layer.localScale = Vector3.one;
            layer.anchoredPosition = new Vector2(Room.X - LeftColumn.X, LeftColumn.Top - Room.Y);
        }

        private static bool ShouldShow()
        {
            if (!ModCompat.GroundControl.CommanderActive) return false;
            CommandBridge.Look();
            return CommandBridge.Works && Plugin.Cfg.NewHud.Value && !ModCompat.UiPlus.OwnsHud && Plugin.AllowedHere()
                && !GameplayUI.GameIsPaused && !MenuClicks.MenuOpen && !ModCompat.AcesHigh.IntroCinematic;
        }

        private static void Build()
        {
            RectTransform layer = HudCanvas.Layer("NOWT.Command", 0);
            root = layer.gameObject;
            if (LoadedTypes.Find(OwnAces) == null)
            {
                block = Ui.Fill(Ui.Rect("Aces", layer));
                aces = new AcesHud(block, onMap: true);
            }
            down = new AcesDownCard(layer);
        }

        /// <summary>The free part of the screen on the HUD's board, beside NOWT's own panel when one is open there.</summary>
        private static CommandRoom Measure()
        {
            Rect free = CommandBridge.FreeRoom();
            Rect panel = LoadoutPicker.IsOpen() ? LoadoutPicker.Covered() : CargoPicker.IsOpen() ? CargoPicker.Covered() : default;
            if (panel.width > 0f && panel.Overlaps(free)) free.xMin = Mathf.Min(panel.xMax, free.xMax);
            // The HUD's canvas is an overlay: world units are screen pixels.
            RectTransform area = HudCanvas.Area;
            area.GetWorldCorners(corners);
            float scale = area.lossyScale.x, x = corners[1].x, y = Screen.height - corners[1].y;
            float width = area.rect.width;
            return CommandRoom.Place(width, Mathf.Max(0f, (free.xMin - x) / scale), (free.yMin - y) / scale,
                Mathf.Min(width, (free.xMax - x) / scale), (free.yMax - y) / scale, AcesHud.W);
        }
    }
}
