using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Hides KaceyTronic RWR's scope and billboard while NOWT's HUD is up: NOWT's missile radar carries the same
    /// threat picture in NOWT's style. Its warning sounds are untouched. The RWR places its panels every frame
    /// in Update; this runs after (in the HUD's LateUpdate) and scales them to zero, so they never draw. Nothing
    /// is kept between frames: once this stops (setting off, the missile radar off, NOWT's HUD down) the RWR shows them again on its
    /// next frame, where its own settings put them.
    /// </summary>
    internal static class KaceyRwrHider
    {
        public static void Update()
        {
            // Only while NOWT's missile radar, its replacement, is on.
            if (!Plugin.Cfg.HudHideKaceyRwr.Value || !Plugin.Cfg.HudMissileRadar.Value || !ModCompat.KaceyTronic.TryGetPanels(out var panels)) return;
            Hide(panels.Scope);
            Hide(panels.Billboard);
            Hide(panels.CompactBillboard);
        }

        private static void Hide(RectTransform panel)
        {
            if (panel != null && panel.localScale != Vector3.zero) panel.localScale = Vector3.zero;
        }
    }
}
