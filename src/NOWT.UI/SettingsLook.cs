using TMPro;
using UnityEngine;
using UnityEngine.UI;
using F = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>The settings' boxes, buttons and labels, which the other menus share: flat plates and Saira (SortieKit has the look rule).</summary>
    internal static partial class SettingsScreen
    {
        /// <summary>60% black as it looks: the game blends in linear space, where 0.6 darkens far less.</summary>
        private static float OverMenuShade => QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f - Mathf.Pow(0.4f, 2.2f) : 0.6f;

        internal static readonly Color RowLine = S.Line;

        /// <summary>A Saira label in the regular weight (MenuKit.Label's signature).</summary>
        internal static TextMeshProUGUI L(Transform p, string name, float size, Color c, float x, float y, float w, float h,
            TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft, bool bold = true)
            => MenuKit.Label(p, name, size, c, x, y, w, h, a, false);

        /// <summary>A wrapping Saira label.</summary>
        internal static TextMeshProUGUI P(Transform p, string name, float size, Color c, float x, float y, float w, float h)
        {
            var t = MenuKit.Para(p, name, size, c, x, y, w, h);
            t.lineSpacing = -4f;
            return t;
        }

        /// <summary>A Saira label in the medium weight (tabs, titles, button text).</summary>
        internal static TextMeshProUGUI W(Transform p, string name, float size, Color c, float x, float y, float w, float h,
            TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft)
            => S.Label(p, name, F.TextMedium, size, c, x, y, w, h, 0f, a);

        /// <summary>A flat box, the pointer's target too.</summary>
        internal static Plate NBox(Transform p, string name, float x, float y, float w, float h, Color? fill = null)
        {
            var plate = MenuKit.TL(p, name, x, y, w, h).gameObject.AddComponent<Plate>();
            plate.raycastTarget = false;
            plate.SetFill(fill ?? S.Panel);
            return plate;
        }

        /// <summary>As <see cref="NBox"/>, in a button's colour.</summary>
        internal static Plate NBtn(Transform p, string name, float x, float y, float w, float h) => NBox(p, name, x, y, w, h, S.Button);

        /// <summary>The plate of a text field.</summary>
        internal static void FieldLook(TMP_InputField f)
        {
            if (f == null) return;
            var bg = f.GetComponent<Image>();
            if (bg != null) bg.color = S.Field;
            f.caretColor = S.White;
            f.selectionColor = MenuKit.A(S.White, 0.25f);
        }

        /// <summary>A button's plate: lighter when picked or pointed at, gone when it can't be used.</summary>
        internal static void PaintPlate(Plate p, bool picked, bool hover, bool enabled = true)
        {
            p.SetPicked(enabled && picked);
            p.SetFill(!enabled ? Color.clear : hover ? S.ButtonHot : S.Button);
        }
    }
}
