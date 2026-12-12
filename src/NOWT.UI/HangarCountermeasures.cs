using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// CNO-EVIL's countermeasure loadout on the hangar screen (design "Hangar + CNO-EVIL countermeasures").
    /// CNO-EVIL puts Flares / Chaff / Decoys sliders under the fuel slider of the game's loadout menu, which this
    /// screen hides. So the aircraft card gets a COUNTERMEASURES block under FUEL whose rows drive those hidden
    /// sliders, the same way our fuel bar drives the game's. CNO-EVIL's own listener keeps the total inside the
    /// aircraft's budget, caps the decoys, saves the choice and sends it on Fly (its FlyAircraft prefix, which our
    /// Fly button reaches by pressing the game's). A row shows only while CNO-EVIL shows its row: it hides them
    /// for aircraft without flares and while it is switched off.
    /// </summary>
    internal static partial class HangarScreen
    {
        private static readonly string[] CmRowNames = { "CnoEvil_FlareSelector", "CnoEvil_ChaffSelector", "CnoEvil_DecoySelector" };
        private static readonly string[] CmLabels = { "FLARES", "CHAFF", "DECOYS" };
        private const float CmHeadH = 30f, CmRowH = 48f, CmPadBottom = 4f;
        private const int CmFlareRow = 0, CmDecoyRow = 2;

        private class CmRow
        {
            public RectTransform rt, track;
            public TextMeshProUGUI value;
            public Image fill, thumb;
            public GameObject src;  // CNO-EVIL's row (in the hidden menu)
            public Slider slider;   // its slider
        }

        private static RectTransform cmBlock;
        private static TextMeshProUGUI cmFree;
        private static readonly CmRow[] cmRows = new CmRow[3];
        private static AircraftSelectionMenu cmFoundFor;
        private static float cmNextLook;

        private static void BuildCountermeasures(RectTransform card, float y)
        {
            cmBlock = TL(card, "Countermeasures", 0, y, ColW, CmHeadH + 3 * CmRowH + CmPadBottom);
            Box(cmBlock, "Rule", 14, 2, ColW - 28, 1, Line);
            Text(cmBlock, "Head", 10, Ui.CDim, TextAlignmentOptions.MidlineLeft, 14, 10, 200, 16).text = "<cspace=0.1em>COUNTERMEASURES</cspace>";
            cmFree = Text(cmBlock, "Free", 11, Blue, TextAlignmentOptions.MidlineRight, 180, 10, ColW - 194, 16);

            for (int i = 0; i < cmRows.Length; i++)
            {
                int row = i;
                var r = new CmRow { rt = TL(cmBlock, CmLabels[i], 0, CmHeadH + i * CmRowH, ColW, CmRowH) };
                Text(r.rt, "Label", 12, Ui.CDim, TextAlignmentOptions.BaselineLeft, 14, 0, 140, 24).text = CmLabels[i];
                r.value = Text(r.rt, "Value", 20, Ui.CText, TextAlignmentOptions.BaselineRight, 150, 0, ColW - 164, 24);

                RectTransform hitArea = TL(r.rt, "Hit", 14, 24, ColW - 28, 20);
                hitArea.gameObject.AddComponent<Image>().color = Color.clear;
                r.track = TL(hitArea, "Track", 0, 7, ColW - 28, 6);
                var trackImg = r.track.gameObject.AddComponent<Image>();
                trackImg.color = new Color(1, 1, 1, 0.16f);
                trackImg.raycastTarget = false;
                r.fill = Box(r.track, "Fill", 0, 0, 0, 6, Blue);
                r.fill.raycastTarget = false;
                r.thumb = Ui.Image(r.track, "Thumb", Ui.Amber);
                r.thumb.raycastTarget = false;
                Ui.Place(r.thumb.rectTransform, new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12, 20));
                var drag = hitArea.gameObject.AddComponent<TrackDrag>();
                drag.track = r.track;
                drag.set = t => SetCountermeasure(row, t);
                cmRows[i] = r;
            }
            cmBlock.gameObject.SetActive(false);
        }

        /// <summary>Updates the rows from CNO-EVIL's sliders. Returns the block's height, 0 while hidden.</summary>
        private static float DrawCountermeasures(LoadoutSelector loadout)
        {
            if (!FindCountermeasureRows(loadout))
            {
                if (cmBlock.gameObject.activeSelf) cmBlock.gameObject.SetActive(false);
                return 0f;
            }

            int shown = 0, total = 0;
            for (int i = 0; i < cmRows.Length; i++)
            {
                CmRow r = cmRows[i];
                bool on = r.src != null && r.src.activeSelf && r.slider != null;
                if (r.rt.gameObject.activeSelf != on) r.rt.gameObject.SetActive(on);
                if (!on) continue;
                r.rt.anchoredPosition = new Vector2(0f, -(CmHeadH + shown * CmRowH));
                shown++;

                Slider s = r.slider;
                int count = Mathf.RoundToInt(s.value);
                total += count;
                string note = i == CmDecoyRow ? $"<size=12><color=#B8C3CC> / {Mathf.RoundToInt(s.maxValue)} MAX</color></size>" : "";
                Ui.SetText(r.value, count + note);
                float f = s.maxValue > s.minValue ? Mathf.InverseLerp(s.minValue, s.maxValue, s.value) : 0f;
                float w = r.track.rect.width;
                r.fill.rectTransform.sizeDelta = new Vector2(w * f, 6f);
                r.thumb.rectTransform.anchoredPosition = new Vector2(w * f, 0f);
            }
            if (shown == 0)
            {
                if (cmBlock.gameObject.activeSelf) cmBlock.gameObject.SetActive(false);
                return 0f;
            }
            if (!cmBlock.gameObject.activeSelf) cmBlock.gameObject.SetActive(true);

            // CNO-EVIL sets the flare and chaff sliders' max to the aircraft's whole budget.
            CmRow budgetRow = cmRows[CmFlareRow].rt.gameObject.activeSelf ? cmRows[CmFlareRow] : cmRows[1];
            int budget = budgetRow.slider != null ? Mathf.RoundToInt(budgetRow.slider.maxValue) : 0;
            Ui.SetText(cmFree, $"{Mathf.Max(0, budget - total)} FREE<color=#8D99A3> OF {budget}</color>");
            return CmHeadH + shown * CmRowH + CmPadBottom;
        }

        /// <summary>Drag on our row: sets CNO-EVIL's slider (whole counts); its listener clamps to the budget.</summary>
        private static void SetCountermeasure(int row, float t)
        {
            Slider s = cmRows[row].slider;
            if (s == null) return;
            float v = Mathf.Round(Mathf.Lerp(s.minValue, s.maxValue, t));
            if (!Mathf.Approximately(s.value, v)) s.value = v;
        }

        /// <summary>
        /// Finds CNO-EVIL's rows in the game's (hidden) hangar menu. It builds them when the loadout menu first
        /// shows an aircraft, so until found this looks again about once a second.
        /// </summary>
        private static bool FindCountermeasureRows(LoadoutSelector loadout)
        {
            if (!ModCompat.CnoEvil.Installed || menu == null) return false;
            if (cmFoundFor == menu && cmRows[0].src != null) return true;
            if (cmFoundFor != menu) { cmFoundFor = menu; cmNextLook = 0f; ClearCountermeasureRows(); }
            if (Time.unscaledTime < cmNextLook) return false;
            cmNextLook = Time.unscaledTime + 1f;

            Transform searchRoot = loadout != null ? loadout.transform.root : menu.transform.root;
            int found = 0;
            foreach (Transform tr in searchRoot.GetComponentsInChildren<Transform>(true))
            {
                int i = Array.IndexOf(CmRowNames, tr.name);
                if (i < 0 || cmRows[i].src != null) continue;
                Slider s = tr.GetComponentInChildren<Slider>(true);
                if (s == null) continue;
                cmRows[i].src = tr.gameObject;
                cmRows[i].slider = s;
                found++;
            }
            if (found > 0) Plugin.Log.LogInfo($"Hangar screen: CNO-EVIL countermeasure sliders found ({found}).");
            return cmRows[0].src != null;
        }

        private static void ClearCountermeasureRows()
        {
            foreach (CmRow r in cmRows)
            {
                if (r == null) continue;
                r.src = null;
                r.slider = null;
            }
        }
    }
}
