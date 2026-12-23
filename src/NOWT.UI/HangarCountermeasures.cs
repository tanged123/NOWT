using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// CNO-EVIL's countermeasure loadout on the hangar screen (step 2, under the pylon cards). CNO-EVIL puts Flares /
    /// Chaff / Decoys sliders under the fuel slider of the game's loadout menu, which this screen hides. So the
    /// COUNTERMEASURES box drives those hidden sliders: − and + step one, the slider sets any count. CNO-EVIL's
    /// own listener keeps the total inside the aircraft's budget, caps the decoys, saves the choice and sends it on
    /// Fly (its FlyAircraft prefix, which our Fly button reaches by pressing the game's). A row shows only while
    /// CNO-EVIL shows its row: it hides them for aircraft without flares and while it is switched off.
    /// </summary>
    internal static partial class HangarScreen
    {
        private static readonly string[] CmRowNames = { "CnoEvil_FlareSelector", "CnoEvil_ChaffSelector", "CnoEvil_DecoySelector" };
        private static readonly string[] CmNames = { "Flares", "Chaff", "Decoys" };
        private const float CmHeadH = 60f, CmRowH = 92f, CmRowGap = 12f, CmBtnS = 52f, CmValW = 64f, LiveryH = 108f;
        private const int CmFlareRow = 0, CmDecoyRow = 2;

        private class CmRow
        {
            public RectTransform rt;
            public TextMeshProUGUI name, value;
            public SBtn minus, plus;
            public Track track;
            public GameObject src;  // CNO-EVIL's row (in the hidden menu)
            public Slider slider;   // its slider
        }

        private static RectTransform cmBox, cmHead, liveryPart;
        private static TextMeshProUGUI cmFree, liveryName, liveryChev;
        private static Hit liveryHit;
        private static readonly CmRow[] cmRows = new CmRow[3];
        private static AircraftSelectionMenu cmFoundFor;
        private static float cmNextLook;

        /// <summary>
        /// The box under the pylon cards: COUNTERMEASURES (CNO-EVIL's Flares / Chaff / Decoys, one under the other,
        /// each − count + with a slider) and, joined to its bottom, the LIVERY button that opens the livery list.
        /// Without CNO-EVIL only the livery part shows.
        /// </summary>
        private static void BuildCountermeasures(Transform p)
        {
            cmBox = SBox(p, "Countermeasures", Pad, BodyY, HpW, 300);
            cmHead = MenuKit.TL(cmBox, "Head", 0, 0, HpW, CmHeadH);
            // the label, then "N free of M" in the room left after it (smaller text when it's tight)
            var head = Lbl(cmHead, "COUNTERMEASURES", 24, 18);
            float fx = 24f + S.Width(head) + 16f;
            cmFree = S.Label(cmHead, "Free", Fc.Text, 22, S.Dim, fx, 12, HpW - 24f - fx, 36, 0f, TextAlignmentOptions.MidlineRight);
            cmFree.enableAutoSizing = true;
            cmFree.fontSizeMin = 14f;
            cmFree.fontSizeMax = 22f;
            float rw = HpW - 48f;

            for (int i = 0; i < cmRows.Length; i++)
            {
                int row = i;
                var r = new CmRow { rt = MenuKit.TL(cmBox, CmNames[i], 24, CmHeadH, rw, CmRowH) };
                r.name = S.Label(r.rt, "Name", Fc.Text, 26, S.Body, 0, 0, rw - 200, CmBtnS);
                float px = rw - CmBtnS, vx = px - 8f - CmValW, mx = vx - 8f - CmBtnS;
                r.minus = MakeBtn(r.rt, "Less", mx, 0, CmBtnS, "", true, () => StepCountermeasure(row, -1), CmBtnS);
                MenuKit.Box(r.minus.rt, "Bar", 16, 24.5f, 20, 3, S.Gold);
                r.plus = MakeBtn(r.rt, "More", px, 0, CmBtnS, "", true, () => StepCountermeasure(row, 1), CmBtnS);
                MenuKit.Box(r.plus.rt, "Bar", 16, 24.5f, 20, 3, S.Gold);
                MenuKit.Box(r.plus.rt, "Stem", 24.5f, 16, 3, 20, S.Gold);
                r.value = S.Label(r.rt, "Value", Fc.TextBold, 32, S.White, vx, 0, CmValW, CmBtnS, 0f, TextAlignmentOptions.Center);
                r.track = MakeSlider(r.rt, "Slider", 0, 56, rw, t => SetCountermeasure(row, t));
                cmRows[i] = r;
            }

            // livery: a slightly darker band at the bottom of the same box, almost blending into it
            Image lv = MenuKit.Box(cmBox, "Livery", 2, 0, HpW - 4, LiveryH - 2, new Color32(0x12, 0x14, 0x17, 255));
            liveryPart = lv.rectTransform;
            MenuKit.Box(liveryPart, "Line", 0, 0, HpW - 4, 2, Neon.Faint(0.18f));
            Lbl(liveryPart, "LIVERY", 22, 16);
            Image btn = MenuKit.Box(liveryPart, "Choose", 22, 46, HpW - 48, 46, Color.clear);
            liveryHit = MenuKit.Hit(btn, () => SelectSlot(0));
            liveryName = Cut(btn.transform, "Name", Fc.Text, 28, S.White, 0, 0, HpW - 96, 46);
            liveryChev = S.Label(btn.transform, "Chev", Fc.Text, 30, S.Dim, HpW - 84, 0, 36, 46, 0f, TextAlignmentOptions.Center);
            liveryChev.text = "›";
        }

        /// <summary>Updates the box from CNO-EVIL's sliders and the livery. Returns its height (it's placed by DrawLoadout).</summary>
        private static float DrawCountermeasures(LoadoutSelector loadout, Slot livery)
        {
            bool found = FindCountermeasureRows(loadout);
            int shown = 0, total = 0;
            for (int i = 0; i < cmRows.Length; i++)
            {
                CmRow r = cmRows[i];
                bool on = found && r.src != null && r.src.activeSelf && r.slider != null;
                if (r.rt.gameObject.activeSelf != on) r.rt.gameObject.SetActive(on);
                if (!on) continue;
                r.rt.anchoredPosition = new Vector2(24f, -(CmHeadH + shown * (CmRowH + CmRowGap)));
                shown++;

                Slider s = r.slider;
                int count = Mathf.RoundToInt(s.value);
                total += count;
                Ui.SetText(r.name, i == CmDecoyRow ? $"{CmNames[i]} <size=85%><color=#8C9096>(max {Mathf.RoundToInt(s.maxValue)})</color></size>" : CmNames[i]);
                Ui.SetText(r.value, count.ToString());
                r.track.Set(s.maxValue > s.minValue ? Mathf.InverseLerp(s.minValue, s.maxValue, s.value) : 0f);
                Paint(r.minus, s.value > s.minValue);
                Paint(r.plus, s.value < s.maxValue);
            }
            bool cm = shown > 0;
            if (cmHead.gameObject.activeSelf != cm) cmHead.gameObject.SetActive(cm);
            if (cm)
            {
                // CNO-EVIL sets the flare and chaff sliders' max to the aircraft's whole budget.
                CmRow budgetRow = cmRows[CmFlareRow].rt.gameObject.activeSelf ? cmRows[CmFlareRow] : cmRows[1];
                int budget = budgetRow.slider != null ? Mathf.RoundToInt(budgetRow.slider.maxValue) : 0;
                Ui.SetText(cmFree, $"{Mathf.Max(0, budget - total)} free of {budget}");
            }

            float ly = cm ? CmHeadH + shown * CmRowH + (shown - 1) * CmRowGap + 20f : 2f;
            liveryPart.anchoredPosition = new Vector2(2f, -ly);
            liveryPart.sizeDelta = new Vector2(HpW - 4f, LiveryH - 2f - (cm ? 0f : 2f));
            float h = ly + LiveryH - 2f;
            cmBox.sizeDelta = new Vector2(HpW, h);

            bool open = selSlot == 0;
            Ui.SetText(liveryName, livery.valueText);
            liveryName.color = open ? S.Gold : livery.usable ? S.White : S.Faint;
            liveryChev.color = open ? S.Gold : liveryHit.hover && livery.usable ? S.White : S.Dim;
            return h;
        }

        /// <summary>"60 flares · 30 chaff · 2 decoys" for the check list, or null without CNO-EVIL's rows.</summary>
        private static string CountermeasureSummary(LoadoutSelector loadout)
        {
            if (!FindCountermeasureRows(loadout)) return null;
            var parts = new List<string>();
            for (int i = 0; i < cmRows.Length; i++)
            {
                CmRow r = cmRows[i];
                if (r.src != null && r.src.activeSelf && r.slider != null)
                    parts.Add($"{Mathf.RoundToInt(r.slider.value)} {CmNames[i].ToLowerInvariant()}");
            }
            return parts.Count > 0 ? string.Join(" · ", parts) : null;
        }

        /// <summary>Drag on our slider: sets CNO-EVIL's slider (whole counts); its listener clamps to the budget.</summary>
        private static void SetCountermeasure(int row, float t)
        {
            Slider s = cmRows[row].slider;
            if (s == null) return;
            float v = Mathf.Round(Mathf.Lerp(s.minValue, s.maxValue, t));
            if (!Mathf.Approximately(s.value, v)) s.value = v;
        }

        private static void StepCountermeasure(int row, int by)
        {
            Slider s = cmRows[row].slider;
            if (s == null) return;
            s.value = Mathf.Clamp(Mathf.Round(s.value) + by, s.minValue, s.maxValue);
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
