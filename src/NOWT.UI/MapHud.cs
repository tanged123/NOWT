using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The parts of NOWT's HUD that stay up around the game's full-screen map while you fly, so what other mods draw
    /// there keeps NOWT's look and clears the map and its buttons:
    /// • the left column (Overwatch's radio panel, then the captions and kill feed of <see cref="Feeds"/>) beside the
    ///   map, on the side without an open map panel (see <see cref="MapSide"/>);
    /// • NO Aces High's threat gauge and health bars as one block under the map, below the game's airbase name. Its
    ///   squadron destroyed card waits until the map closes.
    /// The map, its buttons and panels are the game's own. The spawn map has <see cref="SpawnScreen"/> instead.
    /// </summary>
    internal static class MapHud
    {
        private const float Gap = 4f; // between the aces block and the airbase name

        /// <summary>True while the big map is open in flight and NOWT draws around it.</summary>
        public static bool Visible { get; private set; }

        /// <summary>Where the left column goes this frame.</summary>
        public static MapSide Side { get; private set; }

        private static GameObject root;
        private static RectTransform column;
        private static OverwatchPanel overwatch;
        private static AcesHud aces;
        private static VirtualMFD mfd;
        private static float nextFind;
        private static bool failed;
        private static readonly Vector3[] corners = new Vector3[4];

        /// <summary>Called every frame before the Feeds, which follow the column.</summary>
        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                Visible = ShouldShow();
                if (root != null && root.activeSelf != Visible) root.SetActive(Visible);
                if (!Visible) return;
                if (root == null) Build();

                Side = Measure();
                Place(column);
                overwatch.Update(Side.Fits);
                aces.Update(AcesRoom());
                AcesDownCard.Hold();
            }
            catch (System.Exception e)
            {
                failed = true;
                Visible = false;
                Plugin.Log.LogError($"HUD around the big map: error, turning it off for this session: {e}");
                try { if (root != null) root.SetActive(false); } catch { /* ignore */ }
            }
        }

        private static bool ShouldShow() =>
            DynamicMap.mapMaximized && Plugin.Cfg.NewHud.Value && !ModCompat.UiPlus.OwnsHud && Plugin.AllowedHere()
            && !GameplayUI.GameIsPaused && !SpawnScreen.Visible && !HangarScreen.Visible
            && !ModCompat.GroundControl.CommanderActive && !ModCompat.AcesHigh.IntroCinematic
            && GameManager.GetLocalAircraft(out Aircraft ac) && ac != null && !ac.disabled;

        private static void Build()
        {
            RectTransform layer = HudCanvas.Layer("NOWT.Map", 0);
            root = layer.gameObject;
            root.SetActive(true);
            column = Ui.Fill(Ui.Rect("Column", layer));
            overwatch = new OverwatchPanel(column);
            aces = new AcesHud(layer, onMap: true);
        }

        /// <summary>Puts a full-size layer that holds a part of the left column where the column goes on the map, or back.</summary>
        internal static void Place(RectTransform layer)
        {
            MapSide side = Side;
            bool moved = Visible && side.Fits;
            layer.pivot = new Vector2(0f, 1f); // it shrinks towards its top left corner
            layer.localScale = Vector3.one * (moved ? side.Scale : 1f);
            layer.anchoredPosition = new Vector2(moved ? side.Shift : 0f, 0f);
        }

        /// <summary>The free strips beside the map: outside its buttons, or outside the panel that is open on that side.</summary>
        private static MapSide Measure()
        {
            if (mfd == null && Time.unscaledTime >= nextFind)
            {
                nextFind = Time.unscaledTime + 1f;
                mfd = Object.FindObjectOfType<VirtualMFD>();
            }
            RectTransform area = HudCanvas.Area;
            float width = area.rect.width, left = width / 2f, right = width / 2f;
            if (mfd == null) return default;
            // The HUD's canvas and the game's are both overlays: world units are screen pixels.
            area.GetWorldCorners(corners);
            float origin = corners[0].x, scale = area.lossyScale.x;
            void Clear(Component c)
            {
                if (c == null || !c.gameObject.activeInHierarchy) return;
                ((RectTransform)c.transform).GetWorldCorners(corners);
                left = Mathf.Min(left, (corners[0].x - origin) / scale);
                right = Mathf.Max(right, (corners[2].x - origin) / scale);
            }
            foreach (Button b in Game.LeftButtons(mfd)) Clear(b);
            foreach (Button b in Game.RightButtons(mfd)) Clear(b);
            foreach (MFDScreen s in Game.LeftScreens(mfd)) if (s != null && s.isActive) Clear(s);
            foreach (MFDScreen s in Game.RightScreens(mfd)) if (s != null && s.isActive) Clear(s);
            return MapSide.Place(width, left, right);
        }

        /// <summary>Height free at the bottom of the screen, under the game's airbase name or else the map.</summary>
        private static float AcesRoom()
        {
            GameplayUI ui = SceneSingleton<GameplayUI>.i;
            GameObject name = ui != null ? Game.AirbasePanel(ui) : null;
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            RectTransform above = name != null && name.activeInHierarchy ? (RectTransform)name.transform
                : map != null && map.mapBackground != null ? map.mapBackground.rectTransform : null;
            if (above == null) return float.MaxValue;
            above.GetWorldCorners(corners);
            return corners[0].y / HudCanvas.Area.lossyScale.y - Gap;
        }

        /// <summary>The game's own fields. Apart, so one renamed in a game update only turns this class off, not the HUD that asks <see cref="Visible"/>.</summary>
        internal static class Game
        {
            internal static readonly AccessTools.FieldRef<VirtualMFD, List<Button>> LeftButtons = AccessTools.FieldRefAccess<VirtualMFD, List<Button>>("leftButtons");
            internal static readonly AccessTools.FieldRef<VirtualMFD, List<Button>> RightButtons = AccessTools.FieldRefAccess<VirtualMFD, List<Button>>("rightButtons");
            internal static readonly AccessTools.FieldRef<VirtualMFD, List<MFDScreen>> LeftScreens = AccessTools.FieldRefAccess<VirtualMFD, List<MFDScreen>>("leftScreens");
            internal static readonly AccessTools.FieldRef<VirtualMFD, List<MFDScreen>> RightScreens = AccessTools.FieldRefAccess<VirtualMFD, List<MFDScreen>>("rightScreens");
            internal static readonly AccessTools.FieldRef<GameplayUI, GameObject> AirbasePanel = AccessTools.FieldRefAccess<GameplayUI, GameObject>("selectAirbasePanel");
        }
    }
}
