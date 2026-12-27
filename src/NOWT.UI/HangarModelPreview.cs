using UnityEngine;
using UnityEngine.UI;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The hangar's flat display on step 2: the hovered or fitted weapon's model on the <see cref="WeaponTurntable"/>;
    /// drag to turn it by hand. A weapon without a model shows its icon.
    /// </summary>
    internal static partial class HangarScreen
    {
        private static RectTransform display;
        private static RawImage previewView;
        internal static WeaponMount previewHover; // set by the weapon list while a row is hovered
        private static Image previewIcon; // for a weapon without a model, such as a built-in gun

        /// <summary>The dark box the model turns in.</summary>
        private static void BuildDisplay(Transform p, float x, float y, float w, float h)
        {
            Image bg = MenuKit.Box(p, "Display", x, y, w, h, WeaponTurntable.Backdrop);
            display = bg.rectTransform;
            bg.gameObject.AddComponent<RectMask2D>();
            WeaponTurntable.TurnOn(bg);
            BuildPreview(display);
        }

        private static void BuildPreview(RectTransform host)
        {
            previewView = Ui.Rect("View", host).gameObject.AddComponent<RawImage>();
            previewView.raycastTarget = false;
            previewView.transform.SetAsFirstSibling();
            Ui.Fill(previewView.rectTransform, 2, 2, 2, 2);
            previewView.enabled = false;

            previewIcon = Ui.Rect("Icon", previewView.transform).gameObject.AddComponent<Image>();
            previewIcon.raycastTarget = false;
            previewIcon.preserveAspect = true;
            previewIcon.color = MenuKit.A(S.White, 0.75f);
            RectTransform icon = previewIcon.rectTransform;
            icon.anchorMin = new Vector2(0.08f, 0.12f);
            icon.anchorMax = new Vector2(0.92f, 0.88f);
            icon.offsetMin = icon.offsetMax = Vector2.zero;
            previewIcon.enabled = false;
        }

        private static void UpdatePreview(AircraftDefinition def)
        {
            if (previewView == null) return;
            if (step != 1) { HidePreview(); return; }

            // weapons only: the aircraft is the game's own hangar view
            if (def == null || def.unitPrefab == null || previewHover == null) { HidePreview(); return; }
            previewView.enabled = WeaponTurntable.Show(previewHover, display.rect.width - 4f, display.rect.height - 4f, canvas != null ? canvas.scaleFactor : 1f);
            previewView.texture = WeaponTurntable.Picture;
            previewIcon.sprite = WeaponFacts.Drawing(previewHover);
            previewIcon.enabled = !previewView.enabled && !WeaponTurntable.Loading && previewIcon.sprite != null;
        }

        private static void HidePreview()
        {
            if (previewView != null) previewView.enabled = false;
            if (previewIcon != null) previewIcon.enabled = false;
            WeaponTurntable.Hide();
        }
    }
}
