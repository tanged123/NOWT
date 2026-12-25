using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Buttons other mods add to the game's hangar menu for things this screen replaces: hidden with the menu, and back
    /// when it is (HideGameMenu's list keeps and restores them).
    /// </summary>
    internal static partial class HangarScreen
    {
        /// <summary>
        /// Eroge Weapon Pack's "Weapon Category: ON/OFF" switches grouping and search in the game's weapon dropdowns. The
        /// loadout step has its own, so the button does nothing here. The mod puts it straight on the root canvas.
        /// </summary>
        private const string ErogeCategories = "EWP Categories";
        private static Hidden modButton;
        private static float nextButtonLook;

        /// <summary>The mod adds its button when the game lists the pylons, which can be after our menu came up: keeps looking.</summary>
        private static void HideModButtons()
        {
            if (modButton != null && modButton.g != null && hiddenGroups.Contains(modButton)) return;
            if (Time.unscaledTime < nextButtonLook) return;
            nextButtonLook = Time.unscaledTime + 0.1f;
            Canvas canvasOf = menu.GetComponentInParent<Canvas>(true);
            Transform t = canvasOf != null ? canvasOf.rootCanvas.transform.Find(ErogeCategories) : null;
            if (t == null) return;
            modButton = Group(t.gameObject, 0f, false, true);
            hiddenGroups.Add(modButton);
        }
    }
}
