using TMPro;
using UnityEngine;
using C = NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The aircraft's livery in the hangar. Step 1 steps through all of them with an arrow at each side of the name, step 2
    /// lists them. The game's own livery dropdown holds the choice; the preview wears it at once.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float LiveryRowH = C.ButtonH;

        private static SBtn liveryPrev, liveryNext;
        private static TextMeshProUGUI liveryLine;
        private static bool liveryDue; // chosen, but not on the preview yet

        private static TMP_Dropdown LiveryDropdown => F<TMP_Dropdown>(F<LoadoutSelector>(menu, "loadoutSelector"), "liveryDropdown");

        private static void BuildLiveryRow(RectTransform panel)
        {
            const float arrow = LiveryRowH, middle = arrow / 2f;
            liveryPrev = PanelBtn(panel, "LiveryPrev", C.Pad, 0, "", false, () => StepLivery(-1), arrow, LiveryRowH);
            LineMark.Chevron(liveryPrev.rt, middle, middle, S.White, true, 1.3f);
            liveryNext = PanelBtn(panel, "LiveryNext", C.Pad + InfoIn - arrow, 0, "", false, () => StepLivery(1), arrow, LiveryRowH);
            LineMark.Chevron(liveryNext.rt, middle, middle, S.White, false, 1.3f);
            const float textX = arrow + C.TileGap;
            liveryLine = Cut(panel, "Livery", Fc.Text, C.Reading, S.White, C.Pad + textX, 0, InfoIn - 2f * textX, LiveryRowH, TextAlignmentOptions.Center);
            ShrinkToFit(liveryLine, 21f);
        }

        /// <summary>"2/6  Shark mouth" between the arrows, at y.</summary>
        private static void DrawLiveryRow(float y)
        {
            TMP_Dropdown dd = LiveryDropdown;
            int count = dd != null ? dd.options.Count : 0;
            foreach (SBtn b in new[] { liveryPrev, liveryNext })
            {
                b.rt.anchoredPosition = new Vector2(b.rt.anchoredPosition.x, -y);
                Paint(b, count > 1);
            }
            liveryLine.rectTransform.anchoredPosition = new Vector2(liveryLine.rectTransform.anchoredPosition.x, -y);
            Ui.SetText(liveryLine, count > 1 ? $"{S.DimTag}{dd.value + 1}/{count}</color>  {MissionsScreen.Esc(LiveryName(dd))}" : "One livery");
            liveryLine.color = count > 1 ? S.White : S.Dim;
        }

        private static void StepLivery(int by)
        {
            TMP_Dropdown dd = LiveryDropdown;
            if (dd != null && dd.options.Count > 1) ChooseLivery((dd.value + by + dd.options.Count) % dd.options.Count);
        }

        private static void ChooseLivery(int option)
        {
            TMP_Dropdown dd = LiveryDropdown;
            if (dd == null || option < 0 || option >= dd.options.Count) return;
            dd.SetValueWithoutNotify(option);
            dd.RefreshShownValue();
            F<LoadoutSelector>(menu, "loadoutSelector").SaveDefaults(); // the game remembers it for this aircraft
            liveryDue = true;
        }

        /// <summary>
        /// Puts the chosen livery on the preview. The game refuses a new one while it still loads the last, so on quick
        /// clicks this waits, then goes straight to the one chosen last.
        /// </summary>
        private static void WearLivery()
        {
            Aircraft preview = liveryDue ? F<Aircraft>(menu, "previewAircraft") : null;
            if (preview == null || preview.GetLiveryBehaviour().IsLoading) return;
            liveryDue = false;
            F<LoadoutSelector>(menu, "loadoutSelector").SelectLivery();
        }

        /// <summary>The chosen livery as the player reads it, "-" without any.</summary>
        private static string LiveryName(TMP_Dropdown dd) =>
            dd != null && dd.options.Count > 0 ? HangarText.Livery(dd.options[Mathf.Clamp(dd.value, 0, dd.options.Count - 1)].text) : "-";
    }
}
