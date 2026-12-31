using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Kind = NOWT.CountermeasureAdvice.Kind;

namespace NOWT.UI
{
    /// <summary>
    /// Countermeasures, gear and brake in style B (board "Flight HUD · B Collimated"): one line under the minimap
    /// (board left 1567, top 1048, 340 wide, centred; a longer line, e.g. CNO-EVIL's chaff and decoy stations, grows
    /// left from the right edge). 15px, 28px apart:
    /// • each countermeasure station "FLR 60", "ECM 100%" (the radar jammer's strength now; the active one inverse, empty ones faded; both
    ///   inverse while they fire together). The one that answers the missile coming at you turns amber: pulsing
    ///   while it isn't selected, steady once it is ("Countermeasure Advice"). The FR-80's towed decoy reads
    ///   "TOW OUT" while it is on its line (HuntsmanCompat);
    /// • GEAR DN / GEAR MOV / GEAR UP (UP hides 3 s after the gear locks up). Inverse when the gear is down
    ///   above the game's gear speed limit, and "GEAR UP" inverse when low, slow and sinking with the gear up
    ///   (the game's own lower-gear rule; held 4 s);
    /// • BRAKE while the brake is held, PARK when stopped with the throttle under 10% (the game's parking brake),
    ///   both inverse and only with the gear down, like the game's brake icon.
    /// Replaces the game's countermeasure box and GearIndicator (hidden by GameHudHider; its voice warnings keep playing).
    /// </summary>
    internal class SystemsLine
    {
        private const float X = 1567, Y = 1048, W = 340, H = 22, Size = 15, Pad = 6, Gap = 28 - 2 * Pad;
        private const float PulseHz = 2f;

        private readonly RectTransform row;
        private readonly List<HudB.Tag> tags = new List<HudB.Tag>();
        private int n;
        private float total;

        private float upSince = -1f, warnUntil;
        private int limitFrame;
        private float speedLimit; // m/s, from the game's GearIndicator; 0 = unknown
        private Aircraft limitFor;
        private static readonly AccessTools.FieldRef<GearIndicator, float> SpeedLimitRef =
            AccessTools.FieldRefAccess<GearIndicator, float>("speedLimit");

        public SystemsLine(Transform parent)
        {
            row = HudB.ScreenBox(parent, "Systems", X, Y, W, H, bottom: true);
        }

        public void Update(Aircraft ac)
        {
            n = 0;
            total = 0f;

            CountermeasureManager cm = ac.countermeasureManager;
            IList list = cm != null ? CmReflect.Stations(cm) : null;
            bool together = Bridge.BothCountermeasures(ac);
            Kind advice = list != null ? Advice(ac) : Kind.None;
            if (list != null)
                for (int s = 0; s < list.Count; s++)
                {
                    object station = list[s];
                    if (station == null) continue;
                    int ammo = CmReflect.Ammo(station);
                    string name = CmReflect.Name(station);
                    // Ace Combat Reloads: reserve after the count, RLD while a reload runs.
                    bool tracked = AceCombatReloadsCompat.Countermeasure(ac, name, out int reserve, out float progress);
                    string count = AmmoText.Format(ammo, tracked, reserve) + (tracked && progress >= 0f ? " RLD" : "");
                    Kind kind = CmReflect.KindOf(station);
                    // FR-80's towed decoy: TOW OUT while it is on its line.
                    string label = HuntsmanCompat.Tow(CmReflect.First(station), out string tow, out bool towed) ? tow : ShortCm(name);
                    string text = label + " " + count;
                    // The jammer never runs out; what changes is its strength, which follows the capacitor.
                    if (CmReflect.First(station) is RadarJammer && ac.GetPowerSupply() is PowerSupply power)
                        text = JammerMath.Tag(label, power.GetPowerAvailable());
                    Add(text, s == cm.activeIndex || together && kind != Kind.None,
                        ammo <= 0 && !towed && !(tracked && reserve > 0), advised: ammo > 0 && (kind & advice) != 0);
                }

            Gear(ac);

            ControlInputs inputs = ac.GetInputs();
            bool gearDown = ac.gearState == LandingGear.GearState.LockedExtended;
            bool brake = gearDown && inputs != null && inputs.brake > 0.02f;
            bool park = gearDown && inputs != null && ac.speed < 1f && inputs.throttle < 0.1f;
            if (brake) Add("BRAKE", true);
            else if (park) Add("PARK", true);

            for (int k = n; k < tags.Count; k++)
                if (tags[k].Rect.gameObject.activeSelf) tags[k].Rect.gameObject.SetActive(false);
            if (n == 0) return;

            float w = total + (n - 1) * Gap;
            float x = Mathf.Min((W - w) / 2f, W - w); // centred; longer than the box: grows left from its right edge
            for (int k = 0; k < n; k++)
            {
                RectTransform rt = tags[k].Rect;
                if (!Mathf.Approximately(rt.anchoredPosition.x, x)) rt.anchoredPosition = new Vector2(x, 0f);
                x += rt.sizeDelta.x + Gap;
            }
        }

        private void Gear(Aircraft ac)
        {
            LandingGear.GearState gs = ac.gearState;
            if (gs == LandingGear.GearState.Uninitialized) return;
            ControlInputs inputs = ac.GetInputs();
            float t = Time.time;

            // The game's lower-gear rule, without its 60 s cooldown (held 4 s).
            AircraftParameters p = ac.definition != null ? ac.definition.aircraftParameters : null;
            if (gs == LandingGear.GearState.LockedRetracted && p != null && inputs != null
                && inputs.throttle < 0.5f && ac.radarAlt < 30f && ac.rb != null && ac.rb.velocity.y < -0.5f
                && ac.speed < p.takeoffSpeed * 1.5f)
                warnUntil = t + 4f;
            bool warn = t < warnUntil && gs == LandingGear.GearState.LockedRetracted;

            if (gs == LandingGear.GearState.LockedRetracted) { if (upSince < 0f) upSince = t; }
            else upSince = -1f;
            if (!warn && upSince >= 0f && t - upSince >= 3f) return;

            if (limitFor != ac)
            {
                limitFor = ac;
                speedLimit = 0f;
                limitFrame = Time.frameCount + 3;
            }
            if (limitFrame > 0 && Time.frameCount >= limitFrame)
            {
                // Once per aircraft (one with only a 3D HUD has no such gauge), and not in its first frame: the gauge
                // turns its limit from km/h into m/s when it starts, and the last aircraft's gauge is still there.
                limitFrame = 0;
                var gi = GameHudParts.First<GearIndicator>();
                if (gi != null) { try { speedLimit = SpeedLimitRef(gi); } catch { /* renamed in an update */ } }
            }

            switch (gs)
            {
                case LandingGear.GearState.LockedExtended:
                    Add("GEAR DN", speedLimit > 1f && ac.speed > speedLimit);
                    break;
                case LandingGear.GearState.Extending:
                case LandingGear.GearState.Retracting:
                    Add("GEAR MOV", false);
                    break;
                default:
                    Add("GEAR UP", warn, !warn);
                    break;
            }
        }

        private readonly List<(string, float)> incoming = new List<(string, float)>();

        /// <summary>What answers the missiles the game has warned you about.</summary>
        private Kind Advice(Aircraft ac)
        {
            incoming.Clear();
            MissileWarning mw = Plugin.Cfg.HudCountermeasureAdvice.Value ? ac.GetMissileWarningSystem() : null;
            if (mw == null || mw.knownMissiles == null) return Kind.None;
            foreach (Missile m in mw.knownMissiles)
            {
                if (m == null || m.disabled || m.targetID != ac.persistentID) continue;
                string seeker;
                try { seeker = m.GetSeekerType(); } catch { continue; } // no seeker
                incoming.Add((seeker, Vector3.Distance(m.transform.position, ac.transform.position)));
            }
            return CountermeasureAdvice.Now(incoming);
        }

        private void Add(string text, bool inverse, bool faded = false, bool advised = false)
        {
            if (n >= tags.Count)
            {
                var tag = new HudB.Tag(row, "S" + n, Size, TextAlignmentOptions.Midline);
                HudB.At(tag.Rect, 0, 0, 10, H);
                tags.Add(tag);
            }
            HudB.Tag t = tags[n++];
            if (!t.Rect.gameObject.activeSelf) t.Rect.gameObject.SetActive(true);
            total += t.Set(text, inverse, faded, Pad);
            // Tags are reused, so the colour is set either way.
            Color c = HudB.Ink;
            if (advised) c = inverse ? Ui.HudWarning : Color.Lerp(c, Ui.HudWarning, 0.5f - 0.5f * Mathf.Cos(Time.time * PulseHz * 2f * Mathf.PI));
            else if (faded) c.a = HudB.InkDim.a;
            if (inverse) { if (t.Back.color != c) t.Back.color = c; }
            else if (t.Text.color != c) t.Text.color = c;
        }

        /// <summary>"IR FLARES" → "FLR", "CHAFF" → "CHF", "RADAR ECM" → "ECM"; else the last word.</summary>
        private static string ShortCm(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            if (name.Contains("FLARE")) return "FLR";
            if (name.Contains("CHAFF")) return "CHF";
            if (name.Contains("DECOY")) return "DCY";
            if (name.Contains("ECM") || name.Contains("JAM")) return "ECM";
            int sp = name.LastIndexOf(' ');
            return sp >= 0 ? name.Substring(sp + 1) : name;
        }

        /// <summary>CountermeasureManager keeps its stations in a private list of a private class.</summary>
        private static class CmReflect
        {
            private static FieldInfo listField, nameField, ammoField, threatsField, countermeasuresField;
            private static bool ready, broken;

            private static bool Init(object station)
            {
                if (ready) return true;
                if (broken || station == null) return false;
                try
                {
                    Type t = station.GetType();
                    nameField = AccessTools.Field(t, "displayName");
                    ammoField = AccessTools.Field(t, "ammo");
                    threatsField = AccessTools.Field(t, "threatTypes"); // missing: no advice, the rest still shows
                    countermeasuresField = AccessTools.Field(t, "countermeasures"); // missing: no TOW OUT
                    ready = nameField != null && ammoField != null;
                    if (!ready) Broken("station fields not found");
                }
                catch (Exception e) { Broken(e.Message); }
                return ready;
            }

            private static void Broken(string why)
            {
                broken = true;
                Plugin.Log.LogWarning($"HUD: can't read countermeasures ({why}); they won't show.");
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

            public static string Name(object s) => (nameField.GetValue(s) as string ?? "").ToUpperInvariant();
            public static Kind KindOf(object s) => CountermeasureAdvice.Of(threatsField?.GetValue(s) as List<string>);
            public static Countermeasure First(object s) =>
                countermeasuresField?.GetValue(s) is List<Countermeasure> l && l.Count > 0 ? l[0] : null;
            public static int Ammo(object s) => Convert.ToInt32(ammoField.GetValue(s));
        }
    }
}
