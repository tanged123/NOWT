using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Style C hit and kill notifications, stacked at the top centre of the screen, newest on top.
    /// Text only, no frames (design 2026-12-04): white with a soft drop shadow; kills are the largest.
    ///  - HIT (your gun hits; repeats on the same target stack as "x3"),
    ///  - CRITICAL HIT (a part breaks off a target you just hit; shows the part),
    ///  - AIRCRAFT DESTROYED / TARGET DESTROYED (the game's kill credit, with the cash reward),
    ///  - other rewards the game pays for (recon, jamming, resupply ...), with their cash.
    /// The game's own kill text is hidden while this shows; its sounds still play.
    /// </summary>
    internal class KillFeed
    {
        private enum Kind { Kill, Ground, Crit, Hit }

        private class Entry
        {
            public Kind kind;
            public string title, target, cash;
            public Unit unit;
            public int count = 1;
            public float time;
        }

        private class Row
        {
            public RectTransform rt;
            public CanvasGroup group;
            public TrapCard card, cashCard;
            public TextMeshProUGUI text, cashText;
        }

        private const int Max = 4;
        private const float Life = 4.5f, Fade = 1f, Gap = 4f;
        private static readonly List<Entry> entries = new List<Entry>();
        private static bool dirty;

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();

        public KillFeed(Transform parent)
        {
            // Right of the crosshair, rows pinned left (design: text left edge at 1087, first row 496 down).
            // Pinned to the centre so it stays beside the crosshair on any screen shape.
            root = Ui.PlaceDesign(Ui.Rect("KillFeed", parent), new Vector2(0.5f, 0.5f), new Vector2(0, 1), 1087, 496, 900, 200);
        }

        // ---------- events ----------

        internal static bool Enabled => Plugin.Cfg.HudKillFeed.Value && HudRoot.Visible && HudShare.Runs(Plugin.Cfg.KeepFeeds);

        public static void OnHit(Unit unit)
        {
            if (!Enabled || unit == null) return;
            Entry top = entries.Count > 0 ? entries[0] : null;
            if (top != null && top.kind == Kind.Hit && top.unit == unit && Time.time - top.time < 1.5f)
            {
                top.count++;
                top.target = "x" + top.count;
                top.time = Time.time;
            }
            else Add(new Entry { kind = Kind.Hit, title = "HIT", target = "", cash = "", unit = unit });
            dirty = true;
        }

        public static void OnCrit(Unit unit, string part)
        {
            if (!Enabled || unit == null) return;
            foreach (Entry e in entries)
                if (e.kind == Kind.Crit && e.unit == unit && e.target == part && Time.time - e.time < 2f) return;
            Add(new Entry { kind = Kind.Crit, title = "CRITICAL HIT", target = part, cash = "", unit = unit });
        }

        public static void OnCredit(PersistentUnit killed, float credit, FactionHQ.RewardType type)
        {
            if (!Plugin.Cfg.HudKillFeed.Value) return;
            string cash = credit > 0f ? "+" + UnitConverter.ValueReading(credit) : "";
            if (type == FactionHQ.RewardType.Kill && killed != null)
            {
                bool air = killed.unit is Aircraft || (killed.unit == null && killed.definition is AircraftDefinition);
                string name = killed.definition != null && !string.IsNullOrEmpty(killed.definition.unitName) ? killed.definition.unitName : killed.unitName;
                Add(new Entry
                {
                    kind = air ? Kind.Kill : Kind.Ground,
                    title = air ? "AIRCRAFT DESTROYED" : "TARGET DESTROYED",
                    target = (name ?? "").ToUpperInvariant(),
                    cash = cash,
                    unit = killed.unit
                });
                return;
            }
            string what;
            switch (type)
            {
                case FactionHQ.RewardType.Recon: what = "DETECTED UNITS"; break;
                case FactionHQ.RewardType.Jamming: what = "JAMMING RADAR"; break;
                case FactionHQ.RewardType.Supply:
                case FactionHQ.RewardType.Refuel: what = "RESUPPLIED UNITS"; break;
                case FactionHQ.RewardType.Repair: what = "REPAIRED UNIT"; break;
                case FactionHQ.RewardType.RescuePilots: what = "RESCUED PILOTS"; break;
                case FactionHQ.RewardType.CapturePilots: what = "CAPTURED PILOTS"; break;
                case FactionHQ.RewardType.CaptureLocation: what = "CAPTURED LOCATION"; break;
                default: return;
            }
            Add(new Entry { kind = Kind.Hit, title = what, target = "", cash = cash });
        }

        private static void Add(Entry e)
        {
            e.time = Time.time;
            entries.Insert(0, e);
            while (entries.Count > Max) entries.RemoveAt(entries.Count - 1);
            dirty = true;
        }

        // ---------- drawing ----------

        private static void Style(Kind k, out Color bg, out Color edge, out Color fg, out Color sub, out float size, out float h)
        {
            switch (k)
            {
                case Kind.Kill: size = 19; h = 31; break;
                case Kind.Ground: size = 16; h = 28; break;
                case Kind.Crit: size = 15; h = 25; break;
                default: size = 12.5f; h = 21; break;
            }
            bg = edge = Color.clear;
            fg = Color.white;
            sub = new Color(1f, 1f, 1f, 0.8f);
        }

        private Row MakeRow(int i)
        {
            var r = new Row();
            r.rt = Ui.Place(Ui.Rect("Row" + i, root), new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(100, 30));
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            r.card = Ui.Trap(r.rt, "Card", Ui.CCard, Ui.CEdge, 2.5f);
            r.text = Ui.Label(r.card.rectTransform, "Text", 15, Ui.CText, TextAlignmentOptions.MidlineLeft, bold: true);
            r.text.overflowMode = TextOverflowModes.Overflow;
            Ui.Fill(r.text.rectTransform, 0, 2, 0, 0);
            Ui.Outline(r.text);
            Ui.Smooth(r.text);
            Ui.DropShadow(r.text);
            r.cashCard = Ui.Trap(r.rt, "Cash", Color.clear, Color.clear, 0f);
            r.cashText = Ui.Label(r.cashCard.rectTransform, "Text", 11, new Color(1f, 1f, 1f, 0.8f), TextAlignmentOptions.Midline, bold: true);
            r.cashText.overflowMode = TextOverflowModes.Overflow;
            Ui.Fill(r.cashText.rectTransform, 0, 2, 0, 0);
            Ui.Outline(r.cashText);
            Ui.Smooth(r.cashText);
            Ui.DropShadow(r.cashText);
            return r;
        }

        public void Update()
        {
            float now = Time.time;
            for (int i = entries.Count - 1; i >= 0; i--)
                if (now - entries[i].time > Life) { entries.RemoveAt(i); dirty = true; }

            if (dirty) Rebuild();

            for (int i = 0; i < entries.Count && i < rows.Count; i++)
            {
                float age = now - entries[i].time;
                float fade = Mathf.Clamp01((Life - age) / Fade);
                float stackFade = i == 0 ? 1f : i == 1 ? 0.92f : i == 2 ? 0.8f : 0.6f;
                rows[i].group.alpha = fade * stackFade;
            }
        }

        private void Rebuild()
        {
            dirty = false;
            float y = 0f;
            for (int i = 0; i < entries.Count; i++)
            {
                if (i >= rows.Count) rows.Add(MakeRow(i));
                Row r = rows[i];
                Entry e = entries[i];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                Style(e.kind, out Color bg, out Color edge, out Color fg, out Color sub, out float size, out float h);

                r.card.color = bg;
                r.card.Edge = edge;
                r.text.color = fg;
                r.text.fontSize = size;
                string text = string.IsNullOrEmpty(e.target)
                    ? e.title
                    : $"{e.title}  <size={Mathf.Max(11f, size * 0.58f):0.#}><color={Ui.Hex(sub)}>{e.target}</color></size>";
                r.text.text = text;
                float tw = r.text.GetPreferredValues(text).x + 12f;

                bool hasCash = !string.IsNullOrEmpty(e.cash);
                float cw = 0f;
                r.cashCard.gameObject.SetActive(hasCash);
                if (hasCash)
                {
                    r.cashText.text = e.cash;
                    cw = r.cashText.GetPreferredValues(e.cash).x + 8f;
                }


                float total = tw + (hasCash ? 3f + cw : 0f);
                r.rt.sizeDelta = new Vector2(total, h);
                r.rt.anchoredPosition = new Vector2(0, -y);
                Ui.Place(r.card.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(tw, h));
                if (hasCash) Ui.Place(r.cashCard.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(cw, h));
                y += h + Gap;
            }
            for (int i = entries.Count; i < rows.Count; i++)
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
        }

        /// <summary>"wing_L(Clone)" → "WING L".</summary>
        internal static string PartName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            raw = raw.Replace("(Clone)", "").Replace('_', ' ').Replace('-', ' ').Trim();
            return raw.ToUpperInvariant();
        }
    }

    /// <summary>The game's kill/reward popup: feed our notifications, and hide its text while the new HUD shows.</summary>
    [HarmonyPatch(typeof(KillDisplay), nameof(KillDisplay.DisplayKill))]
    internal static class KillDisplayPatch
    {
        private static readonly AccessTools.FieldRef<KillDisplay, TextMeshProUGUI> KillTextRef =
            AccessTools.FieldRefAccess<KillDisplay, TextMeshProUGUI>("killText");

        private static void Postfix(KillDisplay __instance, PersistentUnit killedUnit, float creditGiven, FactionHQ.RewardType actionType)
        {
            if (!KillFeed.Enabled) return;
            KillFeed.OnCredit(killedUnit, creditGiven, actionType);
            var t = KillTextRef(__instance);
            if (t != null) t.enabled = false;
        }
    }

    /// <summary>A part breaking off a unit you hit in the last 2 s counts as a critical hit.</summary>
    [HarmonyPatch(typeof(UnitPart), nameof(UnitPart.Detach))]
    internal static class PartDetachPatch
    {
        private static void Postfix(UnitPart __instance)
        {
            if (!KillFeed.Enabled || __instance == null) return;
            Unit u = __instance.parentUnit;
            if (u == null || u != TargetCamPanel.LastHitUnit || Time.time - TargetCamPanel.LastHitTime > 2f) return;
            KillFeed.OnCrit(u, KillFeed.PartName(__instance.name));
        }
    }
}
