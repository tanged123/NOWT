using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Hit and kill notifications in style B (board "Flight HUD · B Collimated"): 16px lines right of the sight
    /// at (1247, 518), newest on top, older lines fainter.
    ///  - HIT (your gun hits; repeats on the same target stack as "HIT x3"),
    ///  - CRITICAL HIT (a part breaks off a target you just hit; shows the part),
    ///  - DESTROYED (inverse) with the target and the cash reward (the game's kill credit),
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
            public HudB.Tag title;
            public TextMeshProUGUI rest;
        }

        private const int Max = 4;
        private const float Life = 4.5f, Fade = 1f;
        private const float X = 1247, Y = 518, W = 360, Size = 16, LineH = 27.2f; // 16px at line-height 1.7
        private static readonly List<Entry> entries = new List<Entry>();
        private static bool dirty;

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();

        public KillFeed(Transform parent)
        {
            // Right of the sight, rows pinned left. Pinned to the centre so it stays beside the sight on any screen width.
            root = HudB.ScreenBox(parent, "KillFeed", X, Y, W, Max * LineH, anchorX: 0.5f);
        }

        // ---------- events ----------

        internal static bool Enabled => Plugin.Cfg.HudKillFeed.Value && HudRoot.Visible;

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
                    title = "DESTROYED",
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

        private Row MakeRow(int i)
        {
            var r = new Row();
            r.rt = HudB.Box(root, "Row" + i, 0, 0, W, LineH);
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            r.title = new HudB.Tag(r.rt, "Title", Size, TextAlignmentOptions.Midline);
            HudB.At(r.title.Rect, -6, 1, 10, LineH - 2);
            r.rest = HudB.LabelAt(r.rt, "Rest", Size, 0, 0, W, TextAlignmentOptions.MidlineLeft);
            r.rest.rectTransform.sizeDelta = new Vector2(W, LineH);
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
                float stackFade = i == 0 ? 1f : i == 1 ? 0.9f : i == 2 ? 0.75f : 0.6f;
                rows[i].group.alpha = fade * stackFade;
            }
        }

        private void Rebuild()
        {
            dirty = false;
            for (int i = 0; i < entries.Count; i++)
            {
                if (i >= rows.Count) rows.Add(MakeRow(i));
                Row r = rows[i];
                Entry e = entries[i];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                r.rt.anchoredPosition = new Vector2(0, -i * LineH);

                bool kill = e.kind == Kind.Kill || e.kind == Kind.Ground;
                float tw = r.title.Set(e.title, kill);
                string rest = e.target;
                if (!string.IsNullOrEmpty(e.cash)) rest = string.IsNullOrEmpty(rest) ? e.cash : rest + " " + e.cash;
                Ui.SetText(r.rest, rest);
                r.rest.rectTransform.anchoredPosition = new Vector2(kill ? tw + 4f : tw - 12f + 9.6f, 0f); // after the block, or one space after the text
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
            if (actionType == FactionHQ.RewardType.Kill && killedUnit != null) KillNotes.Add(killedUnit.unit); // impact cameras
            if (!KillFeed.Enabled) return;
            KillFeed.OnCredit(killedUnit, creditGiven, actionType);
            var t = KillTextRef(__instance);
            if (t != null) t.enabled = false;
        }
    }

    /// <summary>A part breaking off a unit you hit in the last 2 s counts as a critical hit.</summary>
    // 0.35: parts break off through UnitPart.Break (AeroPart/ShipPart overrides call base), which
    // returns early for a part that already broke; __state skips those repeat calls.
    [HarmonyPatch(typeof(UnitPart), nameof(UnitPart.Break))]
    internal static class PartDetachPatch
    {
        // UnitPart.attachInfo and its struct type are protected: read AttachInfo.Broken by reflection.
        private static readonly System.Reflection.FieldInfo AttachF = AccessTools.Field(typeof(UnitPart), "attachInfo");
        private static readonly System.Reflection.FieldInfo BrokenF = AttachF == null ? null : AccessTools.Field(AttachF.FieldType, "Broken");

        private static bool Broken(UnitPart p) => BrokenF != null && p != null && (bool)BrokenF.GetValue(AttachF.GetValue(p));

        private static void Prefix(UnitPart __instance, out bool __state) => __state = Broken(__instance);

        private static void Postfix(UnitPart __instance, bool __state)
        {
            if (!KillFeed.Enabled || __instance == null || __state || !Broken(__instance)) return;
            Unit u = __instance.parentUnit;
            if (u == null || u != HitNotes.LastHitUnit || Time.time - HitNotes.LastHitTime > 2f) return;
            KillFeed.OnCrit(u, KillFeed.PartName(__instance.name));
        }
    }
}
