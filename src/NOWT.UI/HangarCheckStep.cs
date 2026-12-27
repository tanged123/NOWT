using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using C = NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Hangar step 3, Fuel and check: at the left one panel with fuel, takeoff weight, the aircraft's value, Save loadout
    /// and the faction; at the right a list of everything fitted; Fly in the corner, with the reason while it is locked.
    /// The aircraft stands between them.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float S3W = 720f, S3In = S3W - 2f * C.Pad, FlyH = 88f;
        private static float CheckX => W - C.Edge - S3W;

        private static TextMeshProUGUI fuelVal, weightVal, valueVal, weightSums;
        private static Reason flyReason;
        private static Track fuelTrack;
        private static RectTransform weightBar;
        private static readonly Image[] weightSegs = new Image[3];
        private static GameObject spareFrame;
        private static RectTransform spareRt;
        private static Image overMark;
        private static SBtn flyBtn, donateBtn;
        private static C.KeyStrip checkKeys;
        private static TextMeshProUGUI factionName;
        private static readonly TextMeshProUGUI[] factionVals = new TextMeshProUGUI[3];
        private static RectTransform checkBox;
        private static readonly List<(TextMeshProUGUI label, TextMeshProUGUI value, Image rule)> checkRows = new List<(TextMeshProUGUI, TextMeshProUGUI, Image)>();

        private static void BuildCheckStep(RectTransform p)
        {
            RectTransform left = C.Panel(p, "Fuel", C.Edge, C.PanelY, S3W, 200f);
            TextMeshProUGUI Value(string name, float y) =>
                Cut(left, name, Fc.Text, C.Reading, S.White, C.Pad + 260f, y, S3In - 260f, C.HeadingH, TextAlignmentOptions.MidlineRight);
            void Rule(float y) => MenuKit.Box(left, "Rule", C.Pad, y, S3In, 2, S.Line);

            Caption(left, "FUEL", C.Pad, 22);
            fuelVal = Value("FuelValue", 14);
            fuelTrack = MakeSlider(left, "Slider", C.Pad, 54, S3In, SetFuel);
            float y0 = 102f;
            Rule(y0);

            // takeoff weight: airframe, fuel and stores in a bar against the aircraft's maximum, the sums on one line
            Caption(left, "TAKEOFF WEIGHT", C.Pad, y0 + 20f);
            weightVal = Value("WeightValue", y0 + 12f);
            ShrinkToFit(weightVal, 18f);
            weightBar = MenuKit.TL(left, "Bar", C.Pad, y0 + 60f, S3In, 14);
            Color[] segC = { S.Body, S.Blue, S.Gold };
            for (int i = 0; i < 3; i++) weightSegs[i] = MenuKit.Box(weightBar, "Seg" + i, 0, 0, 0, 14, segC[i]);
            spareRt = MenuKit.TL(weightBar, "Spare", 0, 0, 0, 14);
            spareFrame = S.Outline(spareRt, S.Edge);
            overMark = MenuKit.Box(weightBar, "Max", 0, -6, 4, 26, S.Red);
            weightSums = Cut(left, "Sums", Fc.Text, 27, S.Dim, C.Pad, y0 + 80f, S3In, C.HeadingH);
            ShrinkToFit(weightSums, 20f);
            y0 += 128f;
            Rule(y0);

            valueVal = InfoRow(left, "Aircraft value", y0 + 4f); // its figures are on step 1
            y0 += C.FactH + 8f;
            Rule(y0);

            BuildSaveBox(left, y0 + 8f, S3In);
            y0 += 8f + SaveBoxH + 16f;
            Rule(y0);

            // faction, with Donate (the game's donate panel opens above this screen)
            y0 += C.Gap;
            Caption(left, "FACTION", C.Pad, y0 + 14f, 130f);
            donateBtn = PanelBtn(left, "Donate", 0, y0, "DONATE", false, () => Press(F<Button>(menu, "contributeButton")));
            donateBtn.rt.anchoredPosition = new Vector2(C.Pad + S3In - donateBtn.rt.sizeDelta.x, -y0);
            factionName = S.Label(left, "FactionName", Fc.Wide, C.Label, S.White, C.Pad + 130f, y0, S3In - 130f - donateBtn.rt.sizeDelta.x - C.Gap, C.ButtonH, 0.05f);
            ShrinkToFit(factionName, 13f);
            y0 += C.ButtonH + 4f;
            string[] fl = { "Faction funds", "Faction score", "Nuclear stockpile" };
            for (int i = 0; i < 3; i++, y0 += C.FactH) factionVals[i] = InfoRow(left, fl[i], y0);
            left.sizeDelta = new Vector2(S3W, y0 + C.Gap);

            checkBox = C.Panel(p, "Check", CheckX, C.PanelY, S3W, 200f);
            S.Label(checkBox, "Title", Fc.Wide, C.Label, S.Gold, C.Pad, 14, S3In, C.HeadingH, 0.05f).text = "CHECK";

            checkKeys = new C.KeyStrip(p, "‹ LOADOUT", () => GoTo(1), ("H", "HIDE PANELS"));
            flyBtn = MakeBtn(p, "Fly", W - C.Edge - 360f, H - C.Edge - FlyH, FlyH, "FLY", true, () => Press(F<Button>(menu, "flyButton")), 360f, 32f, 0.3f);
            flyBtn.fill = 0.1f;
            flyReason = new Reason(p, flyBtn);
        }

        private static TextMeshProUGUI InfoRow(Transform box, string label, float y)
        {
            Cut(box, label, Fc.Text, C.Reading, S.Body, C.Pad, y, 300, C.FactH).text = label;
            return Cut(box, label + "V", Fc.Text, C.Reading, S.White, C.Pad + 300f, y, S3In - 300f, C.FactH, TextAlignmentOptions.MidlineRight);
        }

        private static void DrawCheck(LoadoutSelector loadout, Player player, AircraftDefinition selected)
        {
            // fuel
            Ui.SetText(fuelVal, $"{Txt(loadout, "fuelPercentage")} · {Txt(menu, "fuelWeight")}");
            var slider = F<Slider>(loadout, "fuelLevel");
            fuelTrack.Set(slider != null ? Mathf.InverseLerp(slider.minValue, slider.maxValue, slider.value) : 0f);

            DrawWeight(selected);
            Ui.SetText(valueVal, Txt(menu, "loadoutValue"));

            DrawCheckList(loadout, player);
            DrawSaveBox(selected);
            Ui.SetText(factionName, Txt(menu, "factionName").ToUpperInvariant());
            Ui.SetText(factionVals[0], Txt(menu, "factionFunds"));
            Ui.SetText(factionVals[1], Txt(menu, "factionScore"));
            Ui.SetText(factionVals[2], Txt(menu, "warheads"));
            var contribute = F<Button>(menu, "contributeButton");
            Paint(donateBtn, contribute != null && contribute.interactable);
            checkKeys.Paint();
            DrawFly(flyBtn, flyReason, player, selected, "Buy or requisition this aircraft first (step 1)");
        }

        /// <summary>
        /// The bar: airframe, fuel and stores as shares of the maximum takeoff weight (or of the gross weight when
        /// over it, with a red mark at the maximum), the spare room outlined. Sums as the game's own readout does.
        /// </summary>
        private static void DrawWeight(AircraftDefinition selected)
        {
            Ui.SetText(weightVal, Txt(menu, "grossWeight"));
            Aircraft live = F<Aircraft>(menu, "previewAircraft");
            float gross = Num(menu, "cachedGrossWeight");
            float max = selected != null && selected.aircraftInfo != null ? selected.aircraftInfo.maxWeight : 0f;
            bool ok = live != null && gross > 0f && max > 0f;
            if (weightBar.gameObject.activeSelf != ok) weightBar.gameObject.SetActive(ok);
            if (!ok) return;
            float fuel = 0f, stores = 0f;
            try { fuel = live.GetFuelQuantity(); } catch { /* aircraft going away */ }
            try { if (live.weaponManager != null) stores = live.weaponManager.GetCurrentMass(); } catch { /* same */ }
            float airframe = Mathf.Max(0f, gross - fuel - stores);
            float scale = Mathf.Max(gross, max);
            float[] parts = { airframe, fuel, stores };
            float x = 0f;
            for (int i = 0; i < 3; i++)
            {
                float w = parts[i] / scale * S3In;
                MenuKit.Move(weightSegs[i].rectTransform, x, 0, Mathf.Max(0f, w - (w > 3f ? 2f : 0f)), 14);
                x += w;
            }
            float spare = max - gross;
            bool hasSpare = spare > 0f;
            if (spareRt.gameObject.activeSelf != hasSpare) spareRt.gameObject.SetActive(hasSpare);
            if (hasSpare) MenuKit.Move(spareRt, x, 0, S3In - x, 14);
            bool over = gross > max;
            if (overMark.gameObject.activeSelf != over) overMark.gameObject.SetActive(over);
            if (over) overMark.rectTransform.anchoredPosition = new Vector2(max / scale * S3In - 2f, 6f);

            Ui.SetText(weightSums, $"Airframe {UnitConverter.WeightReading(airframe)} · Fuel {UnitConverter.WeightReading(fuel)} · "
                + $"Stores {UnitConverter.WeightReading(stores)} · "
                + (over ? "<color=#E06A3A>Over " + UnitConverter.WeightReading(-spare) + "</color>" : "Spare " + UnitConverter.WeightReading(spare)));
        }

        /// <summary>Every hardpoint, the countermeasures (CNO-EVIL), the livery and the pilot's skill, a line each.</summary>
        private static void DrawCheckList(LoadoutSelector loadout, Player player)
        {
            var items = new List<(string label, string value)>();
            foreach (WeaponSelector s in ActiveSelectors(loadout))
            {
                var dd = F<TMP_Dropdown>(s, "dropdown");
                string v = dd != null && dd.options.Count > 0 ? dd.options[Mathf.Clamp(dd.value, 0, dd.options.Count - 1)].text : "-";
                string label = Txt(s, "hardpointName");
                if (string.IsNullOrWhiteSpace(label) && IsLinkedPair(s)) label = PairName(s);
                label = NOWT.HangarText.Sentence(label);
                items.Add((label, Pretty(v)));
            }
            string cm = CountermeasureSummary(loadout);
            if (cm != null) items.Add(("Countermeasures", cm));
            var lv = F<TMP_Dropdown>(loadout, "liveryDropdown");
            if (lv != null && lv.options.Count > 0) items.Add(("Livery", lv.options[Mathf.Clamp(lv.value, 0, lv.options.Count - 1)].text));
            if (Bridge.PilotLevel != null && HasLivingPilot()) items.Add(("Pilot", PilotSkills.Short(Bridge.PilotLevel(player))));

            const float top = 14f + C.HeadingH + 4f;
            for (int i = 0; i < items.Count; i++)
            {
                if (i >= checkRows.Count)
                {
                    float y = top + i * C.FactH;
                    var l = Cut(checkBox, "L" + i, Fc.Text, C.Reading, S.Body, C.Pad, y, 10, C.FactH);
                    var v = Cut(checkBox, "V" + i, Fc.Text, C.Reading, S.White, 0, y, 10, C.FactH, TextAlignmentOptions.MidlineRight);
                    ShrinkToFit(v, 21f);
                    checkRows.Add((l, v, MenuKit.Box(checkBox, "Rule" + i, C.Pad, y + C.FactH - 2f, S3In, 2, S.Line)));
                }
                var (label, value, line) = checkRows[i];
                if (!label.gameObject.activeSelf) { label.gameObject.SetActive(true); value.gameObject.SetActive(true); line.gameObject.SetActive(true); }
                value.color = items[i].value == "Empty" || items[i].value == "-" ? S.Faint : S.White;
                if (label.text == items[i].label && value.text == items[i].value) continue;
                label.text = items[i].label;
                value.text = items[i].value;
                float lw = Mathf.Min(S.Width(label) + 4f, S3In * 0.5f), y0 = -label.rectTransform.anchoredPosition.y;
                label.rectTransform.sizeDelta = new Vector2(lw, C.FactH);
                MenuKit.Move(value.rectTransform, C.Pad + lw + 16f, y0, S3In - lw - 16f, C.FactH);
            }
            checkBox.sizeDelta = new Vector2(S3W, top + items.Count * C.FactH + C.Gap);
            for (int i = items.Count; i < checkRows.Count; i++)
            {
                var (label, value, line) = checkRows[i];
                if (label.gameObject.activeSelf) { label.gameObject.SetActive(false); value.gameObject.SetActive(false); line.gameObject.SetActive(false); }
            }
        }

        /// <summary>Not a drone: those have no pilot who could black out.</summary>
        private static bool HasLivingPilot()
        {
            Aircraft live = F<Aircraft>(menu, "previewAircraft");
            return live != null && live.pilots != null && live.pilots.Length > 0 && live.pilots[0] != null && live.pilots[0].category == Pilot.Category.Living;
        }

        /// <summary>A Fly button and why it can't be pressed: steps 1 and 3 have one each.</summary>
        private static void DrawFly(SBtn button, Reason why, Player player, AircraftDefinition selected, string notOwned)
        {
            var fly = F<Button>(menu, "flyButton");
            // The game only rechecks "can't afford this loadout" / "not enough warheads" when the aircraft or
            // loadout changes, so Fly can stay locked after funds or warheads change. Recheck while it's locked.
            if (fly != null && !fly.interactable && selected != null && player.OwnsAirframe(selected, includeReserved: true)
                && Time.unscaledTime >= nextFlyCheck)
            {
                nextFlyCheck = Time.unscaledTime + 0.5f;
                try { updateReadouts?.Invoke(menu, null); }
                catch (Exception e) { Plugin.Log.LogWarning($"Hangar: rechecking Fly: {e.InnerException?.Message ?? e.Message}"); nextFlyCheck = float.MaxValue; }
            }
            bool canFly = fly != null && fly.interactable;
            Paint(button, canFly);
            string reason = "";
            if (!canFly)
            {
                if (selected != null && !player.OwnsAirframe(selected, includeReserved: true)) reason = notOwned;
                else if (On(menu, "loadoutUnaffordable")) reason = "You can't afford this loadout";
                else if (On(menu, "insufficientWarheads")) reason = "Not enough warheads at this base";
            }
            if (reason.Length == 0 && On(menu, "overWeight")) reason = "Over max takeoff weight";
            why.Set(reason);
        }

        private static void SetFuel(float t)
        {
            var loadout = F<LoadoutSelector>(menu, "loadoutSelector");
            var a = F<Slider>(loadout, "fuelLevel");
            var b = F<Slider>(menu, "fuelLevel");
            if (a != null) a.value = Mathf.Lerp(a.minValue, a.maxValue, t);
            if (b != null && b != a) b.value = Mathf.Lerp(b.minValue, b.maxValue, t);
        }
    }
}
