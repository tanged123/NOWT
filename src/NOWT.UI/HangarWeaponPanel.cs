using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using C = NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Hangar step 2, the panel at the right: the weapon under the pointer, else the open station's fitted one, with its
    /// model (HangarModelPreview), figures and the description the game's own menu shows. As tall as that; no weapon, no panel.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float WPanelW = 660f, WPanelIn = WPanelW - 2f * C.Pad, ModelY = 14f + C.HeadingH + 4f, ModelH = 184f;
        private const float FigureH = 70f, FiguresY = ModelY + ModelH + C.Gap, TextY = FiguresY + 2f * FigureH + 4f;
        private static float WPanelX => W - C.Edge - WPanelW;

        private static RectTransform weaponPanel;
        private static TextMeshProUGUI weaponName, weaponType, weaponText;
        private static readonly TextMeshProUGUI[] figureVals = new TextMeshProUGUI[6];
        private static readonly string[] FigureLabels = { "RANGE", "AP", "HE", "COST", "MASS", "RCS" };
        private static (WeaponMount m, int option) panelFor;

        private static void BuildWeaponPanel(Transform p)
        {
            weaponPanel = C.Panel(p, "Weapon", WPanelX, C.PanelY, WPanelW, 400f);
            weaponName = S.Label(weaponPanel, "Name", Fc.Wide, C.Label, S.White, C.Pad, 14, WPanelIn, C.HeadingH, 0.05f);
            ShrinkToFit(weaponName, 13f);
            weaponType = S.Label(weaponPanel, "Type", Fc.Wide, C.Label, S.Blue, C.Pad, 14, WPanelIn, C.HeadingH, 0.05f, TextAlignmentOptions.MidlineRight);
            BuildDisplay(weaponPanel, C.Pad, ModelY, WPanelIn, ModelH);
            const float colW = WPanelIn / 3f;
            for (int i = 0; i < 6; i++)
            {
                float x = C.Pad + i % 3 * colW, y = FiguresY + i / 3 * FigureH;
                Caption(weaponPanel, FigureLabels[i], x, y, colW - 16f);
                figureVals[i] = Cut(weaponPanel, "V" + i, Fc.TextMedium, 32, S.White, x, y + 24f, colW - 16f, 40);
                ShrinkToFit(figureVals[i], 22f);
            }
            weaponText = S.Label(weaponPanel, "Text", Fc.Text, C.Reading, S.Body, C.Pad, TextY, WPanelIn, 10, 0f, TextAlignmentOptions.TopLeft);
            weaponText.enableWordWrapping = true;
            weaponText.lineSpacing = -8f;
            weaponText.overflowMode = TextOverflowModes.Ellipsis;
            weaponPanel.gameObject.SetActive(false);
        }

        private static void DrawWeaponPanel()
        {
            WeaponMount m = null;
            int option = -1;
            if (selSlot > 0)
            {
                foreach (OptRow row in optRows)
                    if (row.rt.gameObject.activeSelf && row.option >= 0 && row.hit.hover) { option = row.option; m = MountAt(selSlot, option); break; }
                TMP_Dropdown dd = m == null ? SlotDropdown(selSlot) : null;
                if (dd != null && dd.value >= 0) { option = dd.value; m = MountAt(selSlot, option); }
            }
            previewHover = m; // some have no weapon data: ECM pods, power modules, tail hooks
            if (weaponPanel.gameObject.activeSelf != (m != null)) weaponPanel.gameObject.SetActive(m != null);
            if (m == null || (panelFor.m == m && panelFor.option == option)) return;
            panelFor = (m, option);
            FillFigures(m, option);
            FillText(m);
        }

        private static void FillFigures(WeaponMount m, int option)
        {
            WeaponInfo info = m.info;
            string name = info != null && !string.IsNullOrEmpty(info.weaponName) ? info.weaponName : m.mountName ?? m.name;
            weaponType.text = GroupOf(m) ?? "OTHER";
            weaponName.text = MissionsScreen.Esc(name).ToUpperInvariant();
            weaponName.rectTransform.sizeDelta = new Vector2(WPanelIn - S.Width(weaponType) - C.Pad, C.HeadingH);

            // the same sources as the game's own weapon card (AircraftSelectionMenu): the missile prefab when there
            // is one, else the WeaponInfo; cargo, troops, sonobuoys and pods without weapon data have no figures
            string[] v = { "-", "-", "-", "-", "-", "-" };
            try
            {
                IList mounts = F<IList>(slots[selSlot].sel, "dropdownOptions");
                string price = Price(mounts, option, Hardpoints(selSlot));
                if (price.Length > 0) v[3] = price;
                if (info != null && !(info.cargo || info.troops || m.Cargo || m.Troops) && GroupOf(m) != NavalStores.Sonobuoy)
                {
                    Missile missile = info.weaponPrefab != null ? info.weaponPrefab.GetComponent<Missile>() : null;
                    if (info.targetRequirements.maxRange > 0f) v[0] = UnitConverter.DistanceReading(info.targetRequirements.maxRange);
                    float ap = missile != null ? missile.GetPierce() : info.pierceDamage;
                    float he = WeaponFacts.Blast(m);
                    v[1] = ap.ToString("0.#");
                    if (he > 0f) v[2] = UnitConverter.YieldReading(he);
                    if (info.massPerRound > 0f) v[4] = UnitConverter.WeightReading(info.massPerRound);
                    if (missile != null && missile.definition != null) v[5] = missile.definition.radarSize.ToString("0.0###");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Hangar: weapon figures for {m.name}: {e.Message}"); }
            for (int i = 0; i < 6; i++) figureVals[i].text = v[i];
        }

        /// <summary>
        /// The description, and with it the panel's height. A row under the pointer can't be left to scroll the text, so one
        /// that is too long gets smaller letters.
        /// </summary>
        private static void FillText(WeaponMount m)
        {
            string text = m.info != null ? m.info.description : null;
            if (string.IsNullOrWhiteSpace(text)) text = m.description;
            text = (text ?? "").Trim();
            weaponText.text = text;
            float h = 0f;
            if (text.Length > 0)
            {
                float room = C.PanelMost - TextY - C.Pad, size = C.Reading;
                do
                {
                    weaponText.fontSize = size;
                    h = Mathf.Ceil(MenuKit.Height(weaponText, text, WPanelIn)) + 4f;
                }
                while (h > room && (size -= 1f) >= 20f);
                h = Mathf.Min(h, room);
            }
            weaponText.rectTransform.sizeDelta = new Vector2(WPanelIn, h);
            weaponPanel.sizeDelta = new Vector2(WPanelW, TextY + h + (h > 0f ? 14f : 0f));
        }
    }
}
