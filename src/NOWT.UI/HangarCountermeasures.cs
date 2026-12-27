using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using C = NOWT.UI.Compact;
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
        private const float CmHeadH = 44f, CmRowH = 78f, CmRowGap = 6f, CmBtnS = 42f, CmValW = 60f, LiveryH = 78f;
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
        private static TextMeshProUGUI cmFree, liveryName;
        private static Hit liveryHit;
        private static readonly CmRow[] cmRows = new CmRow[3];
        private static AircraftSelectionMenu cmFoundFor;
        private static float cmNextLook;

        /// <summary>
        /// The end of the stations' panel: COUNTERMEASURES (CNO-EVIL's Flares / Chaff / Decoys, one under the other, each
        /// − count + with a slider), then LIVERY, which opens the livery list. Without CNO-EVIL only the livery.
        /// </summary>
        private static void BuildCountermeasures(Transform p)
        {
            cmBox = MenuKit.TL(p, "Countermeasures", CardX, 0, CardW, 300);
            MenuKit.Box(cmBox, "Rule", 0, 0, CardW, 2, S.Line);
            cmHead = MenuKit.TL(cmBox, "Head", 0, 0, CardW, CmHeadH);
            // the label, then "N left" in the room left after it (smaller text when it's tight)
            TextMeshProUGUI head = Caption(cmHead, "COUNTERMEASURES", CardIn, 14);
            float fx = CardIn + S.Width(head) + 16f;
            cmFree = S.Label(cmHead, "Free", Fc.Text, 25, S.Dim, fx, 8, CardW - CardIn - fx, 36, 0f, TextAlignmentOptions.MidlineRight);
            ShrinkToFit(cmFree, 17f);
            const float rw = CardW - 2f * CardIn, mid = (CmBtnS - 20f) / 2f, bar = (CmBtnS - 3f) / 2f;

            for (int i = 0; i < cmRows.Length; i++)
            {
                int row = i;
                var r = new CmRow { rt = MenuKit.TL(cmBox, CmNames[i], CardIn, CmHeadH, rw, CmRowH) };
                r.name = S.Label(r.rt, "Name", Fc.Text, C.Reading, S.Body, 0, 0, rw - 170, CmBtnS);
                float px = rw - CmBtnS, vx = px - 4f - CmValW, mx = vx - 4f - CmBtnS;
                r.minus = MakeBtn(r.rt, "Less", mx, 0, CmBtnS, "", true, () => StepCountermeasure(row, -1), CmBtnS);
                MenuKit.Box(r.minus.rt, "Bar", mid, bar, 20, 3, S.Gold);
                r.plus = MakeBtn(r.rt, "More", px, 0, CmBtnS, "", true, () => StepCountermeasure(row, 1), CmBtnS);
                MenuKit.Box(r.plus.rt, "Bar", mid, bar, 20, 3, S.Gold);
                MenuKit.Box(r.plus.rt, "Stem", bar, mid, 3, 20, S.Gold);
                r.value = S.Label(r.rt, "Value", Fc.TextBold, C.Reading, S.White, vx, 0, CmValW, CmBtnS, 0f, TextAlignmentOptions.Center);
                r.track = MakeSlider(r.rt, "Slider", 0, 42, rw, t => SetCountermeasure(row, t));
                cmRows[i] = r;
            }

            // livery: the last line of the stations' panel
            Image lv = MenuKit.Box(cmBox, "Livery", 0, 0, CardW, LiveryH, Color.clear);
            liveryPart = lv.rectTransform;
            liveryHit = MenuKit.Hit(lv, () => SelectSlot(0));
            Caption(liveryPart, "LIVERY", CardIn, 8);
            liveryName = Cut(liveryPart, "Name", Fc.Text, C.Reading, S.White, CardIn, 30, CardW - 2f * CardIn - 30f, 44);
            ShrinkToFit(liveryName, 22f);
            ShrinkToFit(liveryName, 21f);
            LineMark.Chevron(liveryPart, CardW - CardIn - 8f, LiveryH / 2f, S.Dim, false, 1.3f);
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
                r.rt.anchoredPosition = new Vector2(CardIn, -(CmHeadH + shown * (CmRowH + CmRowGap)));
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
                Ui.SetText(cmFree, $"{Mathf.Max(0, budget - total)} of {budget} left");
            }

            float ly = cm ? CmHeadH + shown * (CmRowH + CmRowGap) : 0f;
            liveryPart.anchoredPosition = new Vector2(0f, -ly);
            float h = ly + LiveryH;
            cmBox.sizeDelta = new Vector2(CardW, h);

            bool open = selSlot == 0;
            Ui.SetText(liveryName, livery.valueText);
            liveryName.color = open ? S.Gold : livery.usable ? S.White : S.Faint;
            liveryPart.GetComponent<Image>().color = liveryHit.hover && livery.usable && !open ? MenuKit.A(S.White, 0.07f) : Color.clear;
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
