using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using L = NOWT.BottomLeftLayout;

namespace NOWT.UI
{
    /// <summary>
    /// Weapons and systems, bottom-left (docs/hud-layout.md, zones BL Weapons and BL Systems).
    ///  - Weapons card (320 wide, on the margin): the selected weapon as the bright top row (a small amber
    ///    caret, name, "reloading" / "empty" in orange, ammo on the right), then a rule, then every other station
    ///    as a dim plain row in the game's cycling order, so the top one is what "next weapon" picks.
    ///  - Systems card (above it): countermeasures (the active one's label in amber) and, on aircraft with an
    ///    energy weapon, the capacitor (charge in kJ, state, eight charge segments), split by thin rules.
    ///    Replaces the game's countermeasure box and top-right ChargeIndicator.
    /// Ammo shows the Ace Combat Reloads reserve when that mod tracks one ("6+64"), and a thin blue line under
    /// the selected row fills while it reloads.
    /// </summary>
    internal class WeaponsPanel
    {
        private const float PadX = 14f, CellPadX = 12f, CmCellW = 76f, CapCellW = 168f;
        private const int CapSegs = 8;

        private readonly RectTransform root;
        private readonly Image weaponsCard, rule, reloadLine;
        private readonly Graphic focus;
        private readonly TextMeshProUGUI selName, selStatus, selAmmo;
        private readonly List<Row> rows = new List<Row>();
        private readonly Image systemsCard;
        private readonly List<CmCell> cms = new List<CmCell>();
        private readonly List<Image> dividers = new List<Image>();
        private readonly RectTransform capCell;
        private readonly TextMeshProUGUI capLabel, capState, capValue;
        private readonly Image[] capSegs = new Image[CapSegs];
        private float lastCharge = -1f, firingUntil;
        private readonly List<WeaponStation> listed = new List<WeaponStation>();

        private float contentW, contentH;

        /// <summary>Right edge, bottom and top of the systems card (canvas px from the bottom-left).</summary>
        public float SystemsRight { get; private set; } = L.Margin;
        public float SystemsBottom { get; private set; } = L.Margin;

        private class Row
        {
            public RectTransform Rt;
            public CanvasGroup Group;
            public TextMeshProUGUI Name, Ammo;
        }

        private class CmCell
        {
            public RectTransform Rt;
            public TextMeshProUGUI Label, Value;
            public Image Reload;
        }

        /// <summary>
        /// The area the cards draw in, in the HUD canvas's local space. Zero size when nothing shows. Other HUD
        /// parts (objective markers) keep clear of it.
        /// </summary>
        public Rect Content(RectTransform canvas)
        {
            if (contentW <= 0f || contentH <= 0f || canvas == null) return default;
            Vector2 min = root.rect.min;
            Vector3 a = canvas.InverseTransformPoint(root.TransformPoint(new Vector3(min.x, min.y, 0f)));
            Vector3 b = canvas.InverseTransformPoint(root.TransformPoint(new Vector3(min.x + contentW, min.y + contentH, 0f)));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        public WeaponsPanel(Transform parent)
        {
            // Origin on the margin corner; children are placed from the root's bottom-left.
            root = Ui.Place(Ui.Rect("Weapons", parent), Vector2.zero, Vector2.zero, new Vector2(L.Margin, L.Margin), new Vector2(900, 400));
            Vector2 bl = Vector2.zero, tl = new Vector2(0, 1);

            weaponsCard = Ui.Image(root, "WeaponsCard", Ui.HudOpen);
            Ui.Place(weaponsCard.rectTransform, bl, bl, Vector2.zero, new Vector2(L.CardW, L.WeaponsHeight(0)));
            RectTransform wc = weaponsCard.rectTransform;

            var caret = Ui.Rect("Focus", wc).gameObject.AddComponent<TriangleRight>(); // small amber caret, Ace Combat style
            caret.color = Ui.HudCaution;
            caret.raycastTarget = false;
            focus = caret;
            Ui.Place(focus.rectTransform, tl, new Vector2(0, 0.5f), new Vector2(2, -(L.Pad + L.SelectedH / 2f)), new Vector2(8, 10));
            selName = Ui.Label(wc, "SelectedName", 22, Ui.HudPaper, TextAlignmentOptions.MidlineLeft, bold: true);
            selName.enableWordWrapping = false;
            selName.overflowMode = TextOverflowModes.Ellipsis; // DrawSelected sizes it to leave room for status and ammo
            Ui.Place(selName.rectTransform, tl, new Vector2(0, 0.5f), new Vector2(PadX, -(L.Pad + L.SelectedH / 2f)), new Vector2(170, L.SelectedH));
            selStatus = Ui.Label(wc, "SelectedStatus", 14, Ui.Orange, TextAlignmentOptions.MidlineLeft, bold: true);
            selStatus.overflowMode = TextOverflowModes.Overflow;
            selAmmo = Ui.Label(wc, "SelectedAmmo", 24, Ui.HudPaper, TextAlignmentOptions.MidlineRight, bold: true);
            selAmmo.overflowMode = TextOverflowModes.Overflow;
            selAmmo.richText = true;
            Ui.Place(selAmmo.rectTransform, new Vector2(1, 1), new Vector2(1, 0.5f), new Vector2(-PadX, -(L.Pad + L.SelectedH / 2f)), new Vector2(110, L.SelectedH));
            reloadLine = Ui.Image(wc, "Reload", Ui.HudGauge);
            Ui.Place(reloadLine.rectTransform, tl, tl, new Vector2(PadX, -(L.Pad + L.SelectedH - 3f)), new Vector2(0, 2));
            reloadLine.gameObject.SetActive(false);
            rule = Ui.Image(wc, "Rule", new Color(1f, 1f, 1f, 0.10f));
            Ui.Place(rule.rectTransform, tl, tl, new Vector2(10, -(L.Pad + L.SelectedH)), new Vector2(L.CardW - 20, 1));

            systemsCard = Ui.Image(root, "SystemsCard", Ui.HudOpen);
            Ui.Place(systemsCard.rectTransform, bl, bl, Vector2.zero, new Vector2(L.CardW, L.SystemsH));
            capCell = Ui.Place(Ui.Rect("Capacitor", systemsCard.rectTransform), tl, tl, Vector2.zero, new Vector2(CapCellW, L.SystemsH));
            capLabel = CellLabel(capCell, "CAPACITOR");
            capState = Ui.Label(capCell, "State", 11, Ui.HudLabel, TextAlignmentOptions.TopRight, bold: true);
            capState.characterSpacing = 6f;
            Ui.Place(capState.rectTransform, tl, tl, new Vector2(CellPadX, -9), new Vector2(CapCellW - 2 * CellPadX, 14));
            capValue = CellValue(capCell);
            float segX0 = CellPadX + 70f, segW = (CapCellW - CellPadX - segX0 - (CapSegs - 1) * 2f) / CapSegs;
            for (int i = 0; i < CapSegs; i++)
            {
                capSegs[i] = Ui.Image(capCell, "Seg" + i, Color.clear);
                Ui.Place(capSegs[i].rectTransform, tl, tl, new Vector2(segX0 + i * (segW + 2f), -36), new Vector2(segW, 10));
            }
        }

        private static TextMeshProUGUI CellLabel(RectTransform cell, string text)
        {
            var t = Ui.Label(cell, "Label", 12, Ui.HudLabel, TextAlignmentOptions.TopLeft, bold: true);
            t.text = text;
            t.characterSpacing = 9f;
            t.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(t.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(CellPadX, -9), new Vector2(120, 14));
            return t;
        }

        private static TextMeshProUGUI CellValue(RectTransform cell)
        {
            var t = Ui.Label(cell, "Value", 22, Ui.HudPaper, TextAlignmentOptions.MidlineLeft, bold: true);
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = true;
            Ui.Place(t.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(CellPadX, -24), new Vector2(120, 28));
            return t;
        }

        private Row MakeRow(int i)
        {
            var r = new Row();
            r.Rt = Ui.Place(Ui.Rect("Row" + i, weaponsCard.rectTransform), new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(L.CardW, L.RowH));
            r.Group = r.Rt.gameObject.AddComponent<CanvasGroup>();
            r.Group.blocksRaycasts = false;
            r.Name = Ui.Label(r.Rt, "Name", 17, Ui.HudLabel, TextAlignmentOptions.MidlineLeft, bold: true);
            r.Name.enableWordWrapping = false;
            r.Name.overflowMode = TextOverflowModes.Ellipsis;
            Ui.Place(r.Name.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(PadX, 0), new Vector2(190, L.RowH));
            r.Ammo = Ui.Label(r.Rt, "Ammo", 17, Ui.HudLabel, TextAlignmentOptions.MidlineRight, bold: true);
            r.Ammo.overflowMode = TextOverflowModes.Overflow;
            r.Ammo.richText = true;
            Ui.Place(r.Ammo.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-PadX, 0), new Vector2(100, L.RowH));
            return r;
        }

        private CmCell MakeCm(int i)
        {
            var c = new CmCell();
            c.Rt = Ui.Place(Ui.Rect("CM" + i, systemsCard.rectTransform), new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(CmCellW, L.SystemsH));
            c.Label = CellLabel(c.Rt, "");
            c.Value = CellValue(c.Rt);
            c.Reload = Ui.Image(c.Rt, "Reload", Ui.HudGauge);
            Ui.Place(c.Reload.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(CellPadX, 6), new Vector2(0, 2));
            c.Reload.gameObject.SetActive(false);
            return c;
        }

        private Image Divider(int i)
        {
            while (dividers.Count <= i)
            {
                Image d = Ui.Image(systemsCard.rectTransform, "Divider" + dividers.Count, new Color(1f, 1f, 1f, 0.10f));
                Ui.Place(d.rectTransform, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(1, L.SystemsH - 20));
                dividers.Add(d);
            }
            return dividers[i];
        }

        /// <summary>Ammo text with the reload reserve when Ace Combat Reloads tracks one, and the reload progress (&lt; 0: none).</summary>
        private static string AmmoFor(Aircraft ac, WeaponStation st, out float progress)
        {
            bool tracked = AceCombatReloadsCompat.Station(ac, st, out int reserve, out progress);
            return AmmoText.Format(st.Ammo, tracked, reserve);
        }

        public void Update(Aircraft ac)
        {
            // --- weapons card ---
            WeaponStation current = ac.weaponManager != null ? ac.weaponManager.currentWeaponStation : null;
            listed.Clear();
            foreach (WeaponStation st in ac.weaponStations)
                if (st != null && st.WeaponInfo != null) listed.Add(st);
            int sel = current != null ? listed.IndexOf(current) : -1;
            if (sel < 0 && listed.Count > 0) sel = 0;
            bool any = sel >= 0;
            List<int> order = L.CycleOrder(listed.Count, sel);
            if (weaponsCard.gameObject.activeSelf != any) weaponsCard.gameObject.SetActive(any);

            float weaponsH = 0f;
            if (any)
            {
                weaponsH = L.WeaponsHeight(order.Count);
                weaponsCard.rectTransform.sizeDelta = new Vector2(L.CardW, weaponsH);
                DrawSelected(ac, listed[sel]);
                if (rule.gameObject.activeSelf != order.Count > 0) rule.gameObject.SetActive(order.Count > 0);
                for (int i = 0; i < order.Count; i++)
                {
                    if (i >= rows.Count) rows.Add(MakeRow(i));
                    Row r = rows[i];
                    WeaponStation st = listed[order[i]];
                    if (!r.Rt.gameObject.activeSelf) r.Rt.gameObject.SetActive(true);
                    r.Rt.anchoredPosition = new Vector2(0, -(L.Pad + L.SelectedH + 1f + L.RuleGap + i * L.RowH));
                    Ui.SetText(r.Name, WeaponName(st.WeaponInfo));
                    Ui.SetText(r.Ammo, AmmoFor(ac, st, out _));
                    r.Group.alpha = st.Ammo <= 0 ? 0.45f : 1f;
                }
            }
            for (int i = any ? order.Count : 0; i < rows.Count; i++)
                if (rows[i].Rt.gameObject.activeSelf) rows[i].Rt.gameObject.SetActive(false);

            // --- systems card ---
            float bottom = L.SystemsBottom(any, order.Count) - L.Margin; // in root space
            float x = 0f;
            int cells = 0;
            CountermeasureManager cm = ac.countermeasureManager;
            IList list = cm != null ? CmReflect.Stations(cm) : null;
            int t = 0;
            if (list != null)
            {
                for (int s = 0; s < list.Count; s++)
                {
                    object station = list[s];
                    if (station == null) continue;
                    if (t >= cms.Count) cms.Add(MakeCm(t));
                    CmCell c = cms[t++];
                    if (!c.Rt.gameObject.activeSelf) c.Rt.gameObject.SetActive(true);
                    if (cells > 0) PlaceDivider(cells - 1, x);
                    c.Rt.anchoredPosition = new Vector2(x, 0);
                    x += CmCellW;
                    cells++;
                    bool active = s == cm.activeIndex;
                    int ammo = CmReflect.Ammo(station);
                    Ui.SetText(c.Label, ShortCm(CmReflect.Name(station)));
                    c.Label.color = active ? Ui.HudCaution : Ui.HudLabel;
                    bool tracked = AceCombatReloadsCompat.Countermeasure(ac, CmReflect.RawName(station), out int reserve, out float reloading);
                    Ui.SetText(c.Value, AmmoText.Format(ammo, tracked, reserve));
                    c.Value.color = ammo <= 0 ? Ui.Orange : Ui.HudPaper;
                    ShowReload(c.Reload, reloading, CmCellW - 2 * CellPadX);
                }
            }
            for (int k = t; k < cms.Count; k++)
                if (cms[k].Rt.gameObject.activeSelf) cms[k].Rt.gameObject.SetActive(false);

            bool cap = DrawCapacitor(ac);
            if (cap)
            {
                if (cells > 0) PlaceDivider(cells - 1, x);
                capCell.anchoredPosition = new Vector2(x, 0);
                x += CapCellW;
                cells++;
            }
            for (int k = Mathf.Max(0, cells - 1); k < dividers.Count; k++)
                if (dividers[k].gameObject.activeSelf) dividers[k].gameObject.SetActive(false);

            bool systems = cells > 0;
            if (systemsCard.gameObject.activeSelf != systems) systemsCard.gameObject.SetActive(systems);
            float systemsW = Mathf.Max(L.CardW, x);
            if (systems)
            {
                systemsCard.rectTransform.anchoredPosition = new Vector2(0, bottom);
                systemsCard.rectTransform.sizeDelta = new Vector2(systemsW, L.SystemsH);
            }

            SystemsBottom = L.Margin + bottom;
            SystemsRight = L.Margin + (systems ? systemsW : any ? L.CardW : 0f);
            contentW = systems ? systemsW : any ? L.CardW : 0f;
            contentH = systems ? bottom + L.SystemsH : weaponsH;
        }

        private void PlaceDivider(int i, float x)
        {
            Image d = Divider(i);
            if (!d.gameObject.activeSelf) d.gameObject.SetActive(true);
            d.rectTransform.anchoredPosition = new Vector2(x, -10);
        }

        private void DrawSelected(Aircraft ac, WeaponStation st)
        {
            bool empty = st.Ammo <= 0;
            Ui.SetText(selAmmo, AmmoFor(ac, st, out float reloading));
            selAmmo.color = empty ? Ui.Orange : Ui.HudPaper;
            bool isReloading = reloading >= 0f && reloading < 1f;
            string status = isReloading ? "reloading" : empty ? "empty" : "";
            Ui.SetText(selStatus, status);

            // The name gets what is left after the ammo and the status word, and ellipsizes past that.
            float ammoW = Mathf.Min(selAmmo.GetPreferredValues(selAmmo.text).x, 110f);
            float statusW = status.Length > 0 ? selStatus.GetPreferredValues(status).x + 10f : 0f;
            float maxNameW = Mathf.Max(40f, L.CardW - 2 * PadX - ammoW - 12f - statusW);
            Ui.SetText(selName, WeaponName(st.WeaponInfo));
            float nameW = Mathf.Min(selName.GetPreferredValues(selName.text).x, maxNameW);
            selName.rectTransform.sizeDelta = new Vector2(maxNameW, L.SelectedH);
            selName.color = empty ? Ui.HudLabel : Ui.HudPaper;
            Ui.Place(selStatus.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(PadX + nameW + 10f, -(L.Pad + L.SelectedH / 2f) - 1f), new Vector2(100, L.SelectedH));
            ShowReload(reloadLine, reloading, L.CardW - 2 * PadX);
        }

        private static void ShowReload(Image bar, float progress, float fullW)
        {
            bool on = progress >= 0f && progress < 1f;
            if (bar.gameObject.activeSelf != on) bar.gameObject.SetActive(on);
            if (on) bar.rectTransform.sizeDelta = new Vector2(fullW * Mathf.Clamp01(progress), 2f);
        }

        /// <summary>The capacitor cell, on aircraft with an energy weapon (PowerSupply users &gt; 0). Returns whether it shows.</summary>
        private bool DrawCapacitor(Aircraft ac)
        {
            PowerSupply ps = ac.GetPowerSupply();
            bool show = ps != null && ps.Users > 0;
            if (capCell.gameObject.activeSelf != show) capCell.gameObject.SetActive(show);
            if (!show) { lastCharge = -1f; return false; }

            float frac = Mathf.Clamp01(ps.GetCharge());
            if (lastCharge >= 0f && frac < lastCharge - 0.0005f) firingUntil = Time.time + 0.3f;
            lastCharge = frac;
            bool firing = Time.time < firingUntil, full = frac >= 0.999f, low = ps.GetPowerAvailable() < 0.4f;

            string st; Color stc;
            if (firing) { st = "FIRING"; stc = Ui.HudCaution; }
            else if (full) { st = "READY"; stc = Ui.HudLabel; }
            else if (low) { st = "LOW"; stc = Ui.Orange; }
            else { st = "CHARGING"; stc = Ui.HudLabel; }
            Ui.SetText(capState, st);
            capState.color = stc;
            Ui.SetText(capValue, $"{ps.GetChargeKJ():0}<size=13><color={Ui.Hex(Ui.HudLabel)}> kJ</color></size>");
            capValue.color = low ? Ui.Orange : Ui.HudPaper;

            int lit = Mathf.RoundToInt(frac * CapSegs);
            Color on = low ? Ui.Orange : Ui.HudPaper, off = new Color(1f, 1f, 1f, 0.15f);
            for (int i = 0; i < CapSegs; i++) capSegs[i].color = i < lit ? on : off;
            return true;
        }

        private static string WeaponName(WeaponInfo info)
        {
            string name = string.IsNullOrEmpty(info.shortName) ? info.weaponName : info.shortName;
            return name ?? "";
        }

        /// <summary>"IR FLARES" → "FLARE", "RADAR ECM" → "ECM"; else the last word.</summary>
        private static string ShortCm(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            if (name.Contains("FLARE")) return "FLARE";
            if (name.Contains("CHAFF")) return "CHAFF";
            if (name.Contains("ECM") || name.Contains("JAM")) return "ECM";
            int sp = name.LastIndexOf(' ');
            return sp >= 0 ? name.Substring(sp + 1) : name;
        }

        /// <summary>CountermeasureManager keeps its stations in a private list of a private class.</summary>
        private static class CmReflect
        {
            private static FieldInfo listField, nameField, iconField, ammoField;
            private static bool ready, broken;

            private static bool Init(object station)
            {
                if (ready) return true;
                if (broken || station == null) return false;
                try
                {
                    Type t = station.GetType();
                    nameField = AccessTools.Field(t, "displayName");
                    iconField = AccessTools.Field(t, "icon");
                    ammoField = AccessTools.Field(t, "ammo");
                    ready = nameField != null && ammoField != null;
                    if (!ready) Broken("station fields not found");
                }
                catch (Exception e) { Broken(e.Message); }
                return ready;
            }

            private static void Broken(string why)
            {
                broken = true;
                Plugin.Log.LogWarning($"HUD: can't read countermeasures ({why}); those tiles will stay hidden.");
            }

            public static IList Stations(CountermeasureManager cm)
            {
                if (broken) return null;
                if (listField == null)
                {
                    listField = AccessTools.Field(typeof(CountermeasureManager), "countermeasureStations");
                    if (listField == null) { Broken("list not found"); return null; }
                }
                var list = listField.GetValue(cm) as IList;
                if (list == null || list.Count == 0 || !Init(list[0])) return null;
                return list;
            }

            public static string Name(object s) => RawName(s).ToUpperInvariant();
            public static string RawName(object s) => nameField.GetValue(s) as string ?? "";
            public static Sprite Icon(object s) => iconField?.GetValue(s) as Sprite;
            public static int Ammo(object s) => Convert.ToInt32(ammoField.GetValue(s));
        }
    }
}
