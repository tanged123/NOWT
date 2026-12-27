using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// NO Aces High's own HUD pieces as part of NOWT's HUD. Without UI Plus it draws them with IMGUI: a threat gauge
    /// (text over a thin bar), the squadron health bars (a name over a row of red bars, two thirds of the screen
    /// wide) and a "squadron destroyed" card. While NOWT's HUD shows, these patches take the readings its draw calls
    /// are given and skip its drawing; <see cref="AcesHud"/> and <see cref="AcesDownCard"/> then show the same
    /// readings in the flight HUD's style and at NOWT's own places. When NOWT's HUD is hidden, in NO Aces High's
    /// layout editor, or with "Restyle NO Aces High" off, it draws as before, at the spots set in its config.
    /// Without NO Aces High (or if a method is renamed) nothing is patched.
    /// </summary>
    [HarmonyPatch]
    internal static class AcesThreatRestyle
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = LoadedTypes.Find("NOAcesHigh.ThreatBar");
            target = t != null ? AccessTools.Method(t, "DrawImgui") : null;
            return target != null && AcesHud.Look();
        }

        private static MethodBase TargetMethod() => target;

        [HarmonyPriority(Priority.First)]
        private static bool Prefix(object[] __args) => !AcesHud.TakeThreat(__args[0]);
    }

    /// <summary>Squadron health bars half of <see cref="AcesThreatRestyle"/>.</summary>
    [HarmonyPatch]
    internal static class AcesHealthRestyle
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = LoadedTypes.Find("NOAcesHigh.SquadronHealth");
            target = t != null ? AccessTools.Method(t, "DrawImgui") : null;
            return target != null && AcesHud.Look();
        }

        private static MethodBase TargetMethod() => target;

        [HarmonyPriority(Priority.First)]
        private static bool Prefix(object[] __args) => !AcesHud.TakeHealth(__args[0] as string, __args[1] as IList);
    }

    /// <summary>
    /// NO Aces High's threat gauge and squadron health bars as one block of NOWT's HUD, in style B: under the
    /// countermeasures line at the bottom right, as wide as that line (340). The minimap's column rises to make room
    /// (<see cref="Room"/>); nothing else moves.
    /// • One line: what is going on ("ACE THREAT", "ACES INBOUND", "ACES ENGAGED"; inverse once aces are up or about to
    ///   be), the squadron's name, and on the right the reading ("62%", "3/4 +1" = aces left, other squadrons).
    /// • Under it a thin outlined bar like the capacitor's: the threat, or with aces up one bar each, filled to its
    ///   health, eight to a row. An ace that is leaving is faded.
    /// Around the big map (<see cref="MapHud"/>) the same block sits in the middle of the bottom edge, under the map.
    /// In the RTS command view (<see cref="CommandHud"/>) it sits under the top edge while a squadron hunts your side.
    /// Pulses while NO Aces High's gauge does (threat high, aces inbound).
    /// NO Aces High draws in OnGUI, after this runs, so the block shows the previous frame's readings; a reading
    /// older than <see cref="Stale"/> seconds is dropped.
    /// </summary>
    internal class AcesHud
    {
        internal const float W = 340;
        private const float Stale = 0.25f;
        private const float X = 1567, Margin = 10;        // the countermeasures line's column; its gap to the screen edge
        private const float LineH = 20, Size = 14, Pad = 6, Gap = 10;
        private const float BarTop = 24, BarH = 7, BarGap = 6, RowStep = 10;
        private const float Clear = 8;                              // between the block and the countermeasures line

        private static bool looked, ok;
        private static FieldInfo rFill, rText, rPulse;
        private static FieldInfo eHealth, eLeft;
        private static PropertyInfo editing;

        private struct Threat { public float Time, Fill; public string Text; public bool Pulse; }
        private static Threat threat = new Threat { Time = -1f, Text = "" };
        private static float healthTime = -1f;
        private static string squadron = "";
        private static readonly List<(float health, bool left)> aces = new List<(float, bool)>();

        /// <summary>Finds NO Aces High's reading and entry fields; false (patches not applied) if any is missing.</summary>
        internal static bool Look()
        {
            if (looked) return ok;
            looked = true;
            Type threatBar = LoadedTypes.Find("NOAcesHigh.ThreatBar");
            Type health = LoadedTypes.Find("NOAcesHigh.SquadronHealth");
            Type bridge = LoadedTypes.Find("NOAcesHigh.HudLayoutBridge");
            Type reading = threatBar != null ? AccessTools.Inner(threatBar, "Reading") : null;
            Type entry = health != null ? AccessTools.Inner(health, "Entry") : null;
            if (reading != null && entry != null && bridge != null)
            {
                rFill = AccessTools.Field(reading, "Fill");
                rText = AccessTools.Field(reading, "Text");
                rPulse = AccessTools.Field(reading, "Pulse");
                eHealth = AccessTools.Field(entry, "Health");
                eLeft = AccessTools.Field(entry, "Left");
                editing = AccessTools.Property(bridge, "Editing");
                ok = rFill != null && rText != null && rPulse != null && eHealth != null && eLeft != null && editing != null;
            }
            if (!ok) Plugin.Log.LogWarning("NO Aces High's HUD readings can't be read: its threat gauge and health bars keep their own look.");
            return ok;
        }

        /// <summary>True when NOWT draws NO Aces High's pieces this frame (so its own drawing is skipped).</summary>
        internal static bool Restyling
        {
            get
            {
                try
                {
                    return ok && Plugin.Cfg.HudRestyleAces.Value && NowtCore.Cfg.AcesHighIntegration.Value && (HudRoot.Visible || MapHud.Visible || CommandHud.Visible)
                           && !(bool)editing.GetValue(null);
                }
                catch { return false; }
            }
        }

        internal static bool TakeThreat(object reading)
        {
            if (!Restyling) return false;
            try
            {
                threat = new Threat
                {
                    Time = Time.unscaledTime,
                    Fill = (float)rFill.GetValue(reading),
                    Text = rText.GetValue(reading) as string ?? "",
                    Pulse = (bool)rPulse.GetValue(reading)
                };
                return true;
            }
            catch { return false; }
        }

        internal static bool TakeHealth(string name, IList entries)
        {
            if (!Restyling || entries == null) return false;
            try
            {
                aces.Clear();
                foreach (object e in entries) aces.Add(((float)eHealth.GetValue(e), (bool)eLeft.GetValue(e)));
                squadron = (name ?? "").ToUpperInvariant();
                healthTime = Time.unscaledTime;
                return true;
            }
            catch { return false; }
        }

        /// <summary>Readings from <see cref="AcesWatch"/>, for the command view: NO Aces High gives them only to someone in an aircraft.</summary>
        internal static void Take(string name, List<(float health, bool left)> members)
        {
            aces.Clear();
            aces.AddRange(members);
            squadron = (name ?? "").ToUpperInvariant();
            healthTime = Time.unscaledTime;
        }

        // --- drawing ---

        private readonly RectTransform root;
        private readonly CanvasGroup group;
        private readonly HudB.Tag state;
        private readonly TextMeshProUGUI detail, reading;
        private readonly List<(RectTransform slot, CanvasGroup group, RectTransform fill)> bars = new List<(RectTransform, CanvasGroup, RectTransform)>();
        private readonly AcesDownCard down; // null around the big map
        private readonly bool onMap;
        private string shownText;
        private float shownLeft;

        /// <summary>Height the minimap's column gives up to the block this frame (0 while it is hidden).</summary>
        public float Room { get; private set; }

        /// <summary>The block's top edge, counted from the bottom of its layer.</summary>
        public float Top { get; private set; }

        public AcesHud(Transform parent, bool onMap = false)
        {
            this.onMap = onMap;
            root = HudB.ScreenBox(parent, "Aces", onMap ? (1920f - W) / 2f : X, 1080 - Margin, W, BarTop + BarH, bottom: true);
            if (!onMap) HudPieces.Add(root);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            state = new HudB.Tag(root, "State", Size, TextAlignmentOptions.Midline);
            HudB.At(state.Rect, 0, 0, 10, LineH);
            detail = Line("Detail", TextAlignmentOptions.MidlineLeft);
            detail.overflowMode = TextOverflowModes.Ellipsis;
            reading = Line("Reading", TextAlignmentOptions.MidlineRight);
            root.gameObject.SetActive(false);
            if (!onMap) down = new AcesDownCard(parent);
        }

        private TextMeshProUGUI Line(string name, TextAlignmentOptions align)
        {
            var t = HudB.LabelAt(root, name, Size, 0, 0, W, align);
            t.rectTransform.sizeDelta = new Vector2(W, LineH);
            t.enableWordWrapping = false;
            t.richText = false;
            return t;
        }

        /// <summary>space: height free at the bottom edge; the block shrinks to fit it.</summary>
        public void Update(float space = float.MaxValue)
        {
            down?.Update();
            float now = Time.unscaledTime;
            bool on = Restyling;
            bool hasThreat = on && now - threat.Time < Stale;
            bool hasAces = on && now - healthTime < Stale && aces.Count > 0;
            bool show = hasThreat || hasAces;
            if (root.gameObject.activeSelf != show) { root.gameObject.SetActive(show); shownText = null; } // measured hidden, text can come out too narrow
            if (!show) { Room = 0f; return; }

            int count = hasAces ? aces.Count : 1;
            float height = BarTop + (ForeignHudMath.AcesRows(count) - 1) * RowStep + BarH;
            root.sizeDelta = new Vector2(W, height);
            float scale = Mathf.Clamp(space / (Margin + height), 0.5f, 1f);
            root.localScale = Vector3.one * scale;
            root.anchoredPosition = new Vector2(onMap ? -W * scale / 2f : root.anchoredPosition.x, (Margin + height) * scale);
            Room = height + Clear;
            Top = (Margin + height) * scale;

            Text(hasThreat ? threat.Text : HealthText(), hasAces || (hasThreat && threat.Pulse));
            group.alpha = hasThreat && threat.Pulse ? 0.75f + 0.25f * Mathf.Sin(now * 6f) : 1f;

            while (bars.Count < count) bars.Add(MakeBar());
            for (int i = 0; i < bars.Count; i++)
            {
                (RectTransform slot, CanvasGroup g, RectTransform fill) = bars[i];
                bool use = i < count;
                if (slot.gameObject.activeSelf != use) slot.gameObject.SetActive(use);
                if (!use) continue;
                ForeignHudMath.AcesBar(i, count, W, BarGap, out int row, out float x, out float w);
                HudB.At(slot, x, BarTop + row * RowStep, w, BarH);
                (float health, bool left) = hasAces ? aces[i] : (threat.Fill, false);
                fill.sizeDelta = new Vector2((w - 4f) * Mathf.Clamp01(health), BarH - 4f);
                g.alpha = left ? 0.4f : 1f;
            }
        }

        /// <summary>The line when only the health bars show (NO Aces High's threat gauge is off): its name and the aces left.</summary>
        private static string HealthText()
        {
            int alive = 0;
            foreach ((float health, bool _) in aces) if (health > 0f) alive++;
            int more = squadron.IndexOf("  \u00B7  +", StringComparison.Ordinal); // "NAME  ·  +1 MORE SQUADRON"
            string name = more >= 0 ? squadron.Substring(0, more) : squadron;
            return $"ACES ENGAGED \u00B7 {name} {alive}/{aces.Count}";
        }

        private void Text(string text, bool alert)
        {
            ForeignHudMath.AcesThreatParts(text, out string s, out string d, out string r);
            float left = state.Set(s, alert, false, Pad) + Gap; // also turns inverse when only the alert changed
            if (text == shownText && left == shownLeft) return;
            shownText = text;
            shownLeft = left;
            reading.text = r;
            detail.text = d;
            float right = r.Length > 0 ? reading.GetPreferredValues(r).x + Gap : 0f;
            HudB.At(detail.rectTransform, left, 0, Mathf.Max(0f, W - left - right), LineH);
        }

        private (RectTransform, CanvasGroup, RectTransform) MakeBar()
        {
            RectTransform slot = HudB.Box(root, "Bar", 0, 0, W, BarH);
            Ui.Border(slot, HudB.Ink, 1f);
            Image fill = HudB.Fill(slot, "Fill", 2, 2, 0, BarH - 4);
            return (slot, slot.gameObject.AddComponent<CanvasGroup>(), fill.rectTransform);
        }
    }
}
