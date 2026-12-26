using System;
using System.Collections.Generic;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The Hide HUD key: takes everything drawn over the view off the screen in flight, and brings it back.
    /// • NOWT's HUD, all modules: the shared canvas goes invisible (<see cref="HudCanvas.Hidden"/>);
    /// • the game's flat HUD, messages and chat: their canvases are faded with a CanvasGroup, since the game switches the
    ///   canvases themselves on and off with the camera and the map;
    /// • the game's 3D HUD: its camera draws nothing. (The pause menu's "Hide HUD" switches the 3D HUD off for itself);
    /// • other mods' pieces: <see cref="MenuCover"/>, as under a menu.
    /// Only drawing stops, so aiming, locks, warnings and radio voices go on. While there is something to click (a menu, a
    /// mission's dialogue, the big map, the chat) everything shows as usual. The HUD is back for good with the next
    /// aircraft or mission, so nobody starts one without a HUD and wonders why.
    /// </summary>
    internal static class HudToggle
    {
        /// <summary>The HUD is off the screen this frame.</summary>
        internal static bool Hiding { get; private set; }

        private static bool wanted, failed;
        private static Aircraft pressedIn; // null: pressed while watching
        private static GameplayUI pressedOn;

        /// <summary>Called every frame before the HUD.</summary>
        internal static void Hotkey()
        {
            KeyCode key = Plugin.Cfg.HideHudKey.Value;
            if (failed || key == KeyCode.None || !Input.GetKeyDown(key) || !CanHide()) return;
            wanted = !wanted;
            pressedIn = Own();
            pressedOn = SceneSingleton<GameplayUI>.i;
            Plugin.Log.LogInfo(wanted ? $"HUD hidden with {key}" : "HUD shown again");
        }

        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                // by reference: an aircraft that is gone compares equal to null, which here stands for watching
                if (wanted && (pressedOn == null || !ReferenceEquals(Own(), pressedIn)))
                {
                    wanted = false;
                    Plugin.Log.LogInfo("HUD shown again: another aircraft or mission");
                }
                bool hide = wanted && CanHide();
                if (hide != Hiding)
                {
                    Hiding = hide;
                    HudCanvas.Hidden = hide;
                    if (!hide) GameHud.Show();
                }
                if (hide) GameHud.Hide();
            }
            catch (Exception e)
            {
                failed = true;
                Hiding = false;
                HudCanvas.Hidden = false;
                Plugin.Log.LogError($"Hide HUD key error, turning it off for this session: {e}");
                try { GameHud.Show(); } catch { /* ignore */ }
            }
        }

        /// <summary>In a mission with nothing open that has to be seen. A cursor over another window (alt-tab) doesn't count.</summary>
        private static bool CanHide() =>
            Plugin.AllowedHere() && !MainMenuWorld.InWorld && SceneSingleton<GameplayUI>.i != null
            && !GameplayUI.GameIsPaused && !DynamicMap.mapMaximized && !MenuClicks.MenuOpen
            && !(Cursor.visible && Application.isFocused) && !ModCompat.GroundControl.CommanderActive;

        /// <summary>Your aircraft while it lives, else null.</summary>
        private static Aircraft Own() => GameManager.GetLocalAircraft(out Aircraft ac) && ac != null && !ac.disabled ? ac : null;

        /// <summary>The game's HUD, invisible while hidden and as it was afterwards.</summary>
        private static class GameHud
        {
            private sealed class Faded
            {
                public CanvasGroup group;
                public bool added;
                public float alpha;
            }

            private static readonly Dictionary<GameObject, Faded> faded = new Dictionary<GameObject, Faded>();
            private static Camera hudCamera;
            private static int oldMask;

            internal static void Hide()
            {
                GameplayUI ui = SceneSingleton<GameplayUI>.i;
                Fade(ui.gameplayCanvas);
                Fade(ui.chatCanvas);
                FlightHud flight = SceneSingleton<FlightHud>.i;
                CombatHUD combat = SceneSingleton<CombatHUD>.i;
                if (flight != null) Fade(CanvasOf(flight.HMDCenter));
                if (combat != null) Fade(CanvasOf(combat.iconLayer));

                PhysicalHUDRoot root = SceneSingleton<PhysicalHUDRoot>.i;
                Camera cam = root != null ? root.HUDOverlayCamera : null;
                if (cam != hudCamera)
                {
                    ShowCamera();
                    hudCamera = cam;
                    if (cam != null) oldMask = cam.cullingMask;
                }
                if (cam != null && cam.cullingMask != 0) cam.cullingMask = 0; // still clears its picture, so no old one stays up
            }

            internal static void Show()
            {
                foreach (Faded f in faded.Values)
                {
                    if (f.group == null) continue;
                    if (f.added) UnityEngine.Object.DestroyImmediate(f.group); // Destroy waits for the end of the frame
                    else f.group.alpha = f.alpha;
                }
                faded.Clear();
                ShowCamera();
            }

            private static void ShowCamera()
            {
                if (hudCamera != null) hudCamera.cullingMask = oldMask;
                hudCamera = null;
            }

            /// <summary>The whole canvas a part of the HUD is on, also while the game has it switched off.</summary>
            private static Canvas CanvasOf(Component part)
            {
                Canvas c = part != null ? part.GetComponentInParent<Canvas>(true) : null;
                return c != null ? c.rootCanvas : null;
            }

            private static void Fade(Canvas canvas)
            {
                if (canvas == null || canvas.renderMode == RenderMode.WorldSpace) return; // a screen in the cockpit stays
                if (!faded.TryGetValue(canvas.gameObject, out Faded f) || f.group == null)
                {
                    f = new Faded { group = canvas.GetComponent<CanvasGroup>() };
                    f.added = f.group == null;
                    if (f.added) f.group = canvas.gameObject.AddComponent<CanvasGroup>();
                    f.alpha = f.group.alpha;
                    faded[canvas.gameObject] = f;
                }
                if (f.group.alpha != 0f) f.group.alpha = 0f;
            }
        }
    }
}
