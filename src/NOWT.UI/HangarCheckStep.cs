using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Hangar step 3, Fuel and check: fuel, takeoff weight, the aircraft's value and Save loadout on the left;
    /// the display and a check list of everything fitted on the right; Fly (with the reason it's locked) below.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float S3BodyH = H - 40f - 128f - BodyY, S3LeftW = 560f;
        private static float S3RightW => WideLayout.SidePanel(W - 2 * Pad - S3LeftW - Gap, ExtraW, 1700f);
        private static float S3RightX => W - Pad - S3RightW;
        private const float FlyW = 440f, FlyH = 112f, BarW = S3LeftW - 48f;

        private static TextMeshProUGUI fuelVal, weightVal, valueVal, weightSums, checkLbl, flyReason;
        private static Track fuelTrack;
        private static RectTransform weightBar;
        private static readonly Image[] weightSegs = new Image[3];
        private static GameObject spareFrame;
        private static RectTransform spareRt;
        private static Image overMark;
        private static SBtn toLoadoutBtn2, flyBtn, donateBtn;
        private static TextMeshProUGUI factionName;
        private static readonly TextMeshProUGUI[] factionVals = new TextMeshProUGUI[3];
        private static RectTransform checkRoot, checkBox;
        private const float CheckPad = 28f;
        private static readonly List<(TextMeshProUGUI label, TextMeshProUGUI value, Image rule)> checkRows = new List<(TextMeshProUGUI, TextMeshProUGUI, Image)>();

        private static void BuildCheckStep(RectTransform p)
        {
            float y = BodyY;
            // fuel
            RectTransform fuel = SBox(p, "Fuel", Pad, y, S3LeftW, 124);
            Lbl(fuel, "FUEL", 24, 22);
            fuelVal = S.Label(fuel, "Value", Fc.Text, 30, S.White, 200, 12, S3LeftW - 224, 44, 0f, TextAlignmentOptions.MidlineRight);
            fuelTrack = MakeSlider(fuel, "Slider", 24, 66, BarW, SetFuel);
            y += 124 + 28;

            // takeoff weight: airframe, fuel and stores in a bar against the aircraft's maximum, the sums on one line
            RectTransform wt = SBox(p, "Weight", Pad, y, S3LeftW, 156);
            Lbl(wt, "TAKEOFF WEIGHT", 24, 22);
            weightVal = S.Label(wt, "Value", Fc.Text, 30, S.White, 284, 12, S3LeftW - 308, 44, 0f, TextAlignmentOptions.MidlineRight);
            weightVal.enableAutoSizing = true;
            weightVal.fontSizeMin = 16f;
            weightVal.fontSizeMax = 30f;
            weightBar = MenuKit.TL(wt, "Bar", 24, 68, BarW, 16);
            Color[] segC = { S.Body, S.Blue, S.Gold };
            for (int i = 0; i < 3; i++) weightSegs[i] = MenuKit.Box(weightBar, "Seg" + i, 0, 0, 0, 16, segC[i]);
            spareRt = MenuKit.TL(weightBar, "Spare", 0, 0, 0, 16);
            spareFrame = S.Outline(spareRt, S.Edge);
            overMark = MenuKit.Box(weightBar, "Max", 0, -6, 4, 28, S.Red);
            weightSums = Cut(wt, "Sums", Fc.Text, 24, S.Dim, 24, 96, BarW, 40);
            weightSums.enableAutoSizing = true;
            weightSums.fontSizeMin = 16f;
            weightSums.fontSizeMax = 24f;
            y += 156 + 28;

            // the aircraft's value (its figures are on step 1)
            RectTransform info = SBox(p, "Info", Pad, y, S3LeftW, 92);
            valueVal = InfoRow(info, "Aircraft value", 24, out _);
            y += 92 + 28;

            BuildSaveBox(p, y);
            y += SaveBoxH + 28;

            // faction, with Donate (the game's donate panel opens above this screen)
            RectTransform fac = SBox(p, "Faction", Pad, y, S3LeftW, 236);
            Lbl(fac, "FACTION", 24, 20);
            factionName = S.Label(fac, "Name", Fc.Wide, 20, S.White, 24, 48, S3LeftW - 220, 30, 0.1f);
            factionName.overflowMode = TextOverflowModes.Ellipsis;
            donateBtn = MakeBtn(fac, "Donate", 0, 24, 60, "DONATE", true, () => Press(F<Button>(menu, "contributeButton")), 0f, 18f);
            donateBtn.rt.anchoredPosition = new Vector2(S3LeftW - 24 - donateBtn.rt.sizeDelta.x, -24f);
            string[] fl = { "Faction funds", "Faction score", "Nuclear stockpile" };
            for (int i = 0; i < 3; i++) factionVals[i] = InfoRow(fac, fl[i], 96 + i * 40, out _);

            // right: open (the game's own hangar camera on the aircraft), CHECK and the list in a panel at the bottom
            checkBox = SBox(p, "CheckBox", S3RightX, BodyY + 300, S3RightW, 400);
            NeonOf(checkBox)?.SetFill(OverView);
            checkLbl = Lbl(p, "CHECK", S3RightX + CheckPad, BodyY + 324);
            checkRoot = MenuKit.TL(p, "Check", S3RightX + CheckPad, BodyY + 360, S3RightW - 2 * CheckPad, 400);

            // footer
            toLoadoutBtn2 = MakeBtn(p, "ToLoadout", Pad, FootY, BtnH, "‹ LOADOUT", false, () => GoTo(1), shape: Shape.Back);
            flyBtn = MakeBtn(p, "Fly", W - Pad - FlyW, H - 40 - FlyH, FlyH, "FLY", true, () => Press(F<Button>(menu, "flyButton")), FlyW, 32f, 0.4f);
            flyBtn.fill = 0.1f;
            flyReason = S.Label(p, "Reason", Fc.Text, 26, S.Red, 600, H - 40 - FlyH, W - Pad - FlyW - Gap - 600, FlyH, 0f, TextAlignmentOptions.MidlineRight);
        }

        private static TextMeshProUGUI InfoRow(Transform box, string label, float y, out TextMeshProUGUI labelText)
        {
            labelText = Cut(box, label, Fc.Text, 28, S.Dim, 24, y, 260, 44);
            labelText.text = label;
            return Cut(box, label + "V", Fc.Text, 28, S.White, 240, y, S3LeftW - 264, 44, TextAlignmentOptions.MidlineRight);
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
            Paint(toLoadoutBtn2, true);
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
                float w = parts[i] / scale * BarW;
                MenuKit.Move(weightSegs[i].rectTransform, x, 0, Mathf.Max(0f, w - (w > 3f ? 2f : 0f)), 16);
                x += w;
            }
            float spare = max - gross;
            bool hasSpare = spare > 0f;
            if (spareRt.gameObject.activeSelf != hasSpare) spareRt.gameObject.SetActive(hasSpare);
            if (hasSpare) MenuKit.Move(spareRt, x, 0, BarW - x, 16);
            bool over = gross > max;
            if (overMark.gameObject.activeSelf != over) overMark.gameObject.SetActive(over);
            if (over) overMark.rectTransform.anchoredPosition = new Vector2(max / scale * BarW - 2f, 6f);

            Ui.SetText(weightSums, $"Airframe {UnitConverter.WeightReading(airframe)} · Fuel {UnitConverter.WeightReading(fuel)} · "
                + $"Stores {UnitConverter.WeightReading(stores)} · "
                + (over ? "<color=#E06A3A>Over " + UnitConverter.WeightReading(-spare) + "</color>" : "Spare " + UnitConverter.WeightReading(spare)));
        }

        /// <summary>Every hardpoint, the countermeasures (CNO-EVIL), the livery and the pilot's skill, two to a row.</summary>
        private static void DrawCheckList(LoadoutSelector loadout, Player player)
        {
            var items = new List<(string label, string value)>();
            foreach (WeaponSelector s in ActiveSelectors(loadout))
            {
                var dd = F<TMP_Dropdown>(s, "dropdown");
                string v = dd != null && dd.options.Count > 0 ? dd.options[Mathf.Clamp(dd.value, 0, dd.options.Count - 1)].text : "-";
                string label = Txt(s, "hardpointName");
                if (string.IsNullOrWhiteSpace(label) && IsLinkedPair(s)) label = PairName(s);
                if (label.Length > 1) label = char.ToUpperInvariant(label[0]) + label.Substring(1).ToLowerInvariant();
                items.Add((label, Pretty(v)));
            }
            string cm = CountermeasureSummary(loadout);
            if (cm != null) items.Add(("Countermeasures", cm));
            var lv = F<TMP_Dropdown>(loadout, "liveryDropdown");
            if (lv != null && lv.options.Count > 0) items.Add(("Livery", lv.options[Mathf.Clamp(lv.value, 0, lv.options.Count - 1)].text));
            if (Bridge.PilotLevel != null && HasLivingPilot()) items.Add(("Pilot", PilotSkills.Short(Bridge.PilotLevel(player))));

            const float colGap = 48f, rowH = 56f;
            float colW = (S3RightW - 2 * CheckPad - colGap) / 2f;
            for (int i = 0; i < items.Count; i++)
            {
                if (i >= checkRows.Count)
                {
                    var l = Cut(checkRoot, "L" + i, Fc.Text, 26, S.Dim, 0, 0, 10, 44);
                    var v = Cut(checkRoot, "V" + i, Fc.Text, 26, S.White, 0, 0, 10, 44, TextAlignmentOptions.MidlineRight);
                    var rule = MenuKit.Box(checkRoot, "Rule" + i, 0, 0, colW, 2, Neon.Faint(0.55f));
                    checkRows.Add((l, v, rule));
                }
                var (label, value, line) = checkRows[i];
                float x = (i % 2) * (colW + colGap), y = (i / 2) * rowH;
                if (!label.gameObject.activeSelf) { label.gameObject.SetActive(true); value.gameObject.SetActive(true); line.gameObject.SetActive(true); }
                Ui.SetText(label, items[i].label);
                Ui.SetText(value, items[i].value);
                value.color = items[i].value == "Empty" || items[i].value == "-" ? S.Faint : S.White;
                float lw = Mathf.Min(S.Width(label) + 4f, colW * 0.45f);
                MenuKit.Move(label.rectTransform, x, y, lw, 44);
                MenuKit.Move(value.rectTransform, x + lw + 16f, y, colW - lw - 16f, 44);
                MenuKit.Move(line.rectTransform, x, y + 48f, colW, 2);
            }
            // the panel sits on the bottom of the body: CHECK, then the list
            float listH = Mathf.Ceil(items.Count / 2f) * rowH;
            float listY = BodyY + S3BodyH - 24f - listH;
            MenuKit.Move(checkRoot, S3RightX + CheckPad, listY, S3RightW - 2 * CheckPad, listH);
            checkLbl.rectTransform.anchoredPosition = new Vector2(S3RightX + CheckPad, -(listY - 40f));
            MenuKit.Move(checkBox, S3RightX, listY - 64f, S3RightW, listH + 88f);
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
        private static void DrawFly(SBtn button, TextMeshProUGUI reasonText, Player player, AircraftDefinition selected, string notOwned)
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
            Ui.SetText(reasonText, reason);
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
