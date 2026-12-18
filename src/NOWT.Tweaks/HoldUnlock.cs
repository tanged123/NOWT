using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Hold the lock button ("Select" in the game's controls) to drop every lock, like the game's
    /// long-press Cancel. A click still locks as normal. The game (0.35) locks on every release of
    /// Select, so the release that ends an unlock hold is swallowed. While this is on, the
    /// game's own hold-to-paint (lock every target near the cursor) is turned off, as it uses the
    /// same hold. Off by default, so the game's hold-to-paint works as it always did.
    /// </summary>
    internal static class HoldUnlock
    {
        private static bool firedThisPress;

        /// <summary>True from the moment a hold fires until the frame after Select is let go.</summary>
        public static bool SwallowRelease => firedThisPress && Active;

        public static bool Active => Plugin.Cfg.HoldToUnlock.Value && Plugin.AllowedHere();

        public static void Tick(CombatHUD hud)
        {
            if (!Active || hud.aircraft == null || GameManager.playerInput == null) return;
            var player = GameManager.playerInput;
            if (!player.GetButton("Select"))
            {
                // Keep the flag through the release frame, so TargetSelect on that release is swallowed.
                if (!player.GetButtonUp("Select")) firedThisPress = false;
                return;
            }
            if (firedThisPress || DynamicMap.mapMaximized || !GameManager.flightControlsEnabled) return;

            float hold = Mathf.Max(Plugin.Cfg.HoldToUnlockTime.Value, 0.15f);
            if (player.GetButtonTimePressed("Select") < hold) return;
            firedThisPress = true;
            if (!hud.HasTargets) return;
            hud.DeselectAll(withAudio: true);
            if (hud.aircraft.targetCam != null) hud.aircraft.targetCam.CancelTarget();
        }
    }

    [HarmonyPatch(typeof(CombatHUD), "LateUpdate")]
    internal static class HoldUnlockPatch
    {
        private static void Prefix(CombatHUD __instance, bool __runOriginal)
        {
            if (__runOriginal) HoldUnlock.Tick(__instance); // not on the call NOWT-UI's AfterCamera holds back
        }
    }

    /// <summary>No hold-to-paint while hold-to-unlock is on (same button, same hold), and no lock
    /// on the release that ends an unlock hold.</summary>
    [HarmonyPatch(typeof(CombatHUD), "TargetSelect")]
    internal static class NoPaintPatch
    {
        private static bool Prefix(bool paint) => paint ? !HoldUnlock.Active : !HoldUnlock.SwallowRelease;
    }
}
