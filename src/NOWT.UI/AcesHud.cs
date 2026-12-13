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
    /// NO Aces High's own HUD pieces in NOWT's style. Without UI Plus it draws them with IMGUI: a threat gauge
    /// (text over a thin bar) and the squadron health bars (a name over a row of red bars). While NOWT's HUD
    /// shows, these patches take the readings its draw calls are given (text, fill, colour, pulse; the squadron
    /// name and each ace's health) and skip its drawing; <see cref="AcesHud"/> then draws the same readings as
    /// NOWT cards, at the spots set in NO Aces High's layout (position, scale, rotation, width), so NOWT's
    /// docks still clear them. When NOWT's HUD is hidden, in its layout editor, or with "Restyle NO Aces High"
    /// off, NO Aces High draws as before. Without NO Aces High (or if a method is renamed) nothing is patched.
    /// </summary>
    [HarmonyPatch]
    internal static class AcesThreatRestyle
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = AccessTools.TypeByName("NOAcesHigh.ThreatBar");
            target = t != null ? AccessTools.Method(t, "DrawImgui") : null;
            return target != null && AcesHud.Look();
        }

        private static MethodBase TargetMethod() => target;

        [HarmonyPriority(Priority.First)]
        private static bool Prefix(object[] __args) => !AcesHud.TakeThreat(__args[0], __args[1]);
    }

    /// <summary>Squadron health bars half of <see cref="AcesThreatRestyle"/>.</summary>
    [HarmonyPatch]
    internal static class AcesHealthRestyle
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = AccessTools.TypeByName("NOAcesHigh.SquadronHealth");
            target = t != null ? AccessTools.Method(t, "DrawImgui") : null;
            return target != null && AcesHud.Look();
        }

        private static MethodBase TargetMethod() => target;

        [HarmonyPriority(Priority.First)]
        private static bool Prefix(object[] __args) => !AcesHud.TakeHealth(__args[0] as string, __args[1] as IList, __args[2]);
    }

    /// <summary>
    /// Draws NO Aces High's threat gauge and squadron health bars as NOWT cards from the readings the patches
    /// above take. NO Aces High draws in OnGUI, after this runs, so the cards show the previous frame's
    /// readings; a reading older than <see cref="Stale"/> seconds hides its card.
    ///
    /// Gauge: a dark card with a 1px edge; a small key word (ACES / ACE THREAT) then the rest of NO Aces High's
    /// text, and a 3px bar along the bottom filled to its reading. Accent: orange for aces (its red), amber for
    /// a high threat, white otherwise; pulsing readings pulse the bar.
    /// Health: the squadron name as a small label, each ace a thin bar on a dark track with a dark outline,
    /// in the same columns and rows as NO Aces High's own; orange, dimmed for an ace that is leaving.
    /// </summary>
    internal class AcesHud
    {
        private const float Stale = 0.25f;
        // NO Aces High's sizes at 1080p, before its scale setting.
        private const float GaugeW = 280f, GaugeH = 38f;
        private const float BarH = 6f, BarGap = 30f, RowStep = 22f, NameH = 22f;
        private const int PerRow = 8;

        private static bool looked, ok;
        private static FieldInfo rFill, rText, rColour, rPulse;
        private static FieldInfo pX, pY, pScale, pRotation, pWidth;
        private static FieldInfo eHealth, eLeft;
        private static PropertyInfo editing;

        private struct Threat { public float Time, Fill; public string Text; public Color Colour; public bool Pulse; public Place At; }
        private struct Place { public float X, Y, Scale, Rotation, Width; }
        private static Threat threat;
        private static float healthTime;
        private static string squadron = "";
        private static Place healthAt;
        private static readonly List<(float health, bool left)> aces = new List<(float, bool)>();

        /// <summary>Finds NO Aces High's reading, place and entry fields; false (patches not applied) if any is missing.</summary>
        internal static bool Look()
        {
            if (looked) return ok;
            looked = true;
            Type threatBar = AccessTools.TypeByName("NOAcesHigh.ThreatBar");
            Type health = AccessTools.TypeByName("NOAcesHigh.SquadronHealth");
            Type place = AccessTools.TypeByName("NOAcesHigh.HudPlace");
            Type bridge = AccessTools.TypeByName("NOAcesHigh.HudLayoutBridge");
            Type reading = threatBar != null ? AccessTools.Inner(threatBar, "Reading") : null;
            Type entry = health != null ? AccessTools.Inner(health, "Entry") : null;
            if (reading == null || place == null || entry == null || bridge == null) return ok = false;
            rFill = AccessTools.Field(reading, "Fill");
            rText = AccessTools.Field(reading, "Text");
            rColour = AccessTools.Field(reading, "Colour");
            rPulse = AccessTools.Field(reading, "Pulse");
            pX = AccessTools.Field(place, "X");
            pY = AccessTools.Field(place, "Y");
            pScale = AccessTools.Field(place, "Scale");
            pRotation = AccessTools.Field(place, "Rotation");
            pWidth = AccessTools.Field(place, "Width");
            eHealth = AccessTools.Field(entry, "Health");
            eLeft = AccessTools.Field(entry, "Left");
            editing = AccessTools.Property(bridge, "Editing");
            ok = rFill != null && rText != null && rColour != null && rPulse != null && pX != null && pY != null
                 && pScale != null && pRotation != null && pWidth != null && eHealth != null && eLeft != null && editing != null;
            if (!ok) Plugin.Log.LogWarning("NO Aces High's HUD readings can't be read: its threat gauge and health bars keep their own look.");
            return ok;
        }

        /// <summary>True when NOWT draws NO Aces High's pieces this frame (so its own drawing is skipped).</summary>
        private static bool Restyling()
        {
            try
            {
                return Plugin.Cfg.HudRestyleAces.Value && NowtCore.Cfg.AcesHighIntegration.Value && HudRoot.Visible
                       && !(bool)editing.GetValue(null);
            }
            catch { return false; }
        }

        internal static bool TakeThreat(object reading, object place)
        {
            if (!Restyling()) return false;
            try
            {
                threat = new Threat
                {
                    Time = Time.unscaledTime,
                    Fill = (float)rFill.GetValue(reading),
                    Text = rText.GetValue(reading) as string ?? "",
                    Colour = (Color)rColour.GetValue(reading),
                    Pulse = (bool)rPulse.GetValue(reading),
                    At = ReadPlace(place)
                };
                return true;
            }
            catch { return false; }
        }

        internal static bool TakeHealth(string name, IList entries, object place)
        {
            if (!Restyling() || entries == null) return false;
            try
            {
                aces.Clear();
                foreach (object e in entries) aces.Add(((float)eHealth.GetValue(e), (bool)eLeft.GetValue(e)));
                squadron = (name ?? "").ToUpperInvariant();
                healthAt = ReadPlace(place);
                healthTime = Time.unscaledTime;
                return true;
            }
            catch { return false; }
        }

        private static Place ReadPlace(object p) => new Place
        {
            X = (float)pX.GetValue(p), Y = (float)pY.GetValue(p), Scale = Mathf.Max(0.05f, (float)pScale.GetValue(p)),
            Rotation = (float)pRotation.GetValue(p), Width = (float)pWidth.GetValue(p)
        };

        // --- drawing ---

        private readonly RectTransform holder, gauge, strip;
        private readonly TextMeshProUGUI gaugeKey, gaugeText, name;
        private readonly Image gaugeFill;
        private readonly List<(RectTransform slot, Image fill)> bars = new List<(RectTransform, Image)>();

        public AcesHud(Transform parent)
        {
            holder = Ui.Fill(Ui.Rect("AcesHigh", parent));
            Vector2 mid = new Vector2(0.5f, 0.5f);

            gauge = Ui.Place(Ui.Rect("Gauge", holder), Vector2.zero, mid, Vector2.zero, new Vector2(GaugeW, 30f));
            Image card = Ui.Image(gauge, "Card", Ui.CCard);
            Ui.Fill(card.rectTransform);
            Ui.Border(card.rectTransform, Ui.CEdge, 1f);
            gaugeKey = Ui.Label(gauge, "Key", 11, Ui.CDim, TextAlignmentOptions.MidlineLeft, bold: true);
            gaugeKey.overflowMode = TextOverflowModes.Overflow;
            gaugeText = Ui.Label(gauge, "Text", 14, Ui.CText, TextAlignmentOptions.MidlineLeft, bold: true);
            gaugeText.overflowMode = TextOverflowModes.Overflow;
            Image track = Ui.Image(gauge, "Track", new Color(1f, 1f, 1f, 0.12f));
            Ui.Fill(track.rectTransform, 6, 0, 6, 0);
            track.rectTransform.anchorMax = new Vector2(1, 0);
            track.rectTransform.offsetMin = new Vector2(6, 4);
            track.rectTransform.offsetMax = new Vector2(-6, 7);
            gaugeFill = Ui.Image(track.rectTransform, "Fill", Ui.Orange);
            Ui.Fill(gaugeFill.rectTransform);

            strip = Ui.Place(Ui.Rect("Health", holder), Vector2.zero, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(100, BarH));
            name = Ui.Label(strip, "Squadron", 13, Ui.CText, TextAlignmentOptions.BottomLeft, bold: true);
            name.overflowMode = TextOverflowModes.Overflow;
            Ui.DropShadow(name);

            gauge.gameObject.SetActive(false);
            strip.gameObject.SetActive(false);
        }

        public void Update()
        {
            float now = Time.unscaledTime;
            bool showGauge = Restyling() && now - threat.Time < Stale;
            bool showHealth = Restyling() && now - healthTime < Stale && aces.Count > 0;
            if (gauge.gameObject.activeSelf != showGauge) gauge.gameObject.SetActive(showGauge);
            if (strip.gameObject.activeSelf != showHealth) strip.gameObject.SetActive(showHealth);
            float unit = PxPerUnit();
            if (showGauge) DrawGauge(unit);
            if (showHealth) DrawHealth(unit);
        }

        /// <summary>Screen pixels per canvas unit.</summary>
        private float PxPerUnit()
        {
            RectTransform canvas = HudCanvas.Rect;
            return canvas != null && canvas.rect.height > 1f ? Screen.height / canvas.rect.height : 1f;
        }

        /// <summary>A NO Aces High place (fractions of the screen, y up) on this holder.</summary>
        private Vector2 At(Place p)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(holder, new Vector2(Screen.width * p.X, Screen.height * p.Y), null, out Vector2 local);
            return local - holder.rect.min; // the cards anchor at the holder's bottom-left
        }

        private void DrawGauge(float unit)
        {
            Threat t = threat;
            // Its own box is 280x38 1080p px times its scale; ours keeps that width and centre.
            float k = Screen.height / 1080f / unit * t.At.Scale;
            gauge.anchoredPosition = At(t.At);
            gauge.localScale = new Vector3(k, k, 1f);
            gauge.localEulerAngles = new Vector3(0, 0, t.At.Rotation);

            Color accent = Accent(t.Colour);
            float pulse = t.Pulse ? 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f) : 1f;
            gaugeFill.color = new Color(accent.r, accent.g, accent.b, 0.9f * pulse);
            gaugeFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(t.Fill), 1f);

            // "ACES INBOUND  ·  AIST  4/4" → key "ACES", text "INBOUND · AIST 4/4".
            ForeignHudMath.AcesThreatKey(t.Text, out string key, out string rest);
            Ui.SetText(gaugeKey, key);
            gaugeKey.color = accent == Ui.CText ? Ui.CDim : accent;
            Ui.SetText(gaugeText, rest);
            float kw = gaugeKey.preferredWidth, tw = gaugeText.preferredWidth;
            float x0 = -(kw + 8f + tw) / 2f; // centred as one line
            Ui.Place(gaugeKey.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 0.5f), new Vector2(x0, 3f), new Vector2(kw + 2f, 18f));
            Ui.Place(gaugeText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 0.5f), new Vector2(x0 + kw + 8f, 3f), new Vector2(tw + 2f, 20f));
        }

        private void DrawHealth(float unit)
        {
            Place p = healthAt;
            // Its strip is Width of the screen wide at its scale, with 1080p-px gaps and rows; same here.
            float px1080 = Screen.height / 1080f;
            float k = px1080 / unit * p.Scale;
            float width = Screen.width * p.Width / p.Scale / px1080; // in 1080p px before scale
            strip.anchoredPosition = At(p);
            strip.localScale = new Vector3(k, k, 1f);
            strip.localEulerAngles = new Vector3(0, 0, p.Rotation);
            strip.sizeDelta = new Vector2(width, BarH);

            while (bars.Count < aces.Count) bars.Add(MakeBar(strip));
            int cols = Mathf.Clamp(aces.Count, 1, PerRow), rows = (aces.Count + PerRow - 1) / PerRow;
            float barW = (width - BarGap * (cols - 1)) / cols;
            for (int i = 0; i < bars.Count; i++)
            {
                bool on = i < aces.Count;
                if (bars[i].slot.gameObject.activeSelf != on) bars[i].slot.gameObject.SetActive(on);
                if (!on) continue;
                int row = i / PerRow, col = i % PerRow;
                Ui.Place(bars[i].slot, new Vector2(0, 0), new Vector2(0, 0), new Vector2(col * (barW + BarGap), row * RowStep), new Vector2(barW, BarH));
                (float health, bool left) = aces[i];
                bars[i].fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(health), 1f);
                Color c = Ui.Orange;
                bars[i].fill.color = new Color(c.r, c.g, c.b, left ? 0.35f : 1f);
            }
            Ui.SetText(name, squadron);
            Ui.Place(name.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, (rows - 1) * RowStep + BarH + 4f), new Vector2(600, NameH));
        }

        private static (RectTransform, Image) MakeBar(RectTransform parent)
        {
            RectTransform slot = Ui.Rect("Ace", parent);
            Image outline = Ui.Image(slot, "Outline", new Color(0.04f, 0.05f, 0.06f, 0.8f));
            Ui.Fill(outline.rectTransform, -1, -1, -1, -1);
            Image track = Ui.Image(slot, "Track", Ui.CCard);
            Ui.Fill(track.rectTransform);
            Image fill = Ui.Image(slot, "Fill", Ui.Orange);
            Ui.Fill(fill.rectTransform);
            fill.rectTransform.anchorMin = Vector2.zero;
            return (slot, fill);
        }

        /// <summary>NO Aces High's colours as NOWT accents: its red → orange, its amber → amber, anything else → white.</summary>
        private static Color Accent(Color c)
        {
            if (c.r > 0.85f && c.g < 0.5f) return Ui.Orange;
            if (c.r > 0.85f && c.g >= 0.5f && c.b < 0.4f) return Ui.Amber;
            return Ui.CText;
        }
    }
}
