using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The hangar's flat display on step 2: the hovered or fitted weapon's model on the <see cref="WeaponTurntable"/>;
    /// drag to turn it by hand. A weapon without a model shows its icon.
    /// </summary>
    internal static partial class HangarScreen
    {
        private static readonly RectTransform[] displays = new RectTransform[3];
        private static readonly TextMeshProUGUI[] displayLabels = new TextMeshProUGUI[3];
        private static RawImage previewView;
        internal static WeaponMount previewHover; // set by the weapon list while a row is hovered
        private static Image previewIcon; // for a weapon without a model, such as a built-in gun
        private static float previewInset;

        /// <summary>A display box: dark green-black, hairline edge, scanlines, a small label top left. Drag spins.</summary>
        private static void BuildDisplay(Transform p, int i, float x, float y, float w, float h)
        {
            Image bg = MenuKit.Box(p, "Display", x, y, w, h, WeaponTurntable.Backdrop);
            displays[i] = bg.rectTransform;
            MenuKit.Hit(bg, null).drag = e => WeaponTurntable.Turn(e.delta.x);
            // green and dark scanlines with a band sweeping left to right (the screen's own band rolls down)
            bg.gameObject.AddComponent<RectMask2D>();
            displayLabels[i] = S.Label(bg.transform, "Label", Fc.Wide, 18, new Color(207 / 255f, 232 / 255f, 224 / 255f, 0.75f), 24, 18, w - 48, 24, 0.14f);
            // the lit outline goes over everything in the box, outside the box's clip so its glow shows
            displayNeon[i] = MenuKit.TL(p, "DisplayNeon", x, y, w, h);
            Neon.Add(displayNeon[i]);
            SetDisplaySize(i, w, h);
        }

        private static readonly RectTransform[] displayNeon = new RectTransform[3];

        private static void SetDisplaySize(int i, float w, float h)
        {
            RectTransform d = displays[i];
            if (d.sizeDelta.x == w && d.sizeDelta.y == h) return;
            d.sizeDelta = new Vector2(w, h);
            displayNeon[i].sizeDelta = new Vector2(w, h);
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
            icon.anchorMin = new Vector2(0.25f, 0.25f);
            icon.anchorMax = new Vector2(0.75f, 0.75f);
            icon.offsetMin = icon.offsetMax = Vector2.zero;
            previewIcon.enabled = false;
        }

        private static void UpdatePreview(AircraftDefinition def)
        {
            if (previewView == null) return;
            // the view sits in the current step's display, under its scanlines (left of the weapon card on step 2)
            RectTransform host = displays[step];
            if (host == null) { HidePreview(); return; } // the check step has no display
            if (previewView.transform.parent != host)
            {
                previewView.transform.SetParent(host, false);
                previewView.transform.SetAsFirstSibling();
            }
            float inset = step == 1 ? previewInset : 0f;
            Ui.Fill(previewView.rectTransform, 2, 2, 2, 2 + inset); // above the weapon's figures on step 2

            // weapons only: the aircraft is the game's own hangar view
            if (def == null || def.unitPrefab == null || previewHover == null) { HidePreview(); return; }
            previewView.enabled = WeaponTurntable.Show(previewHover, host.rect.width - 4f, host.rect.height - 4f - inset, canvas != null ? canvas.scaleFactor : 1f);
            previewView.texture = WeaponTurntable.Picture;
            previewIcon.sprite = previewHover.info != null ? previewHover.info.weaponIcon : null;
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
