using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Overwatch's own radio panel: skipped while <see cref="OverwatchPanel"/> shows the same radio in NOWT's HUD.
    /// (It draws only in the cockpit, at the top centre, where NOWT's missile camera and messages are.)
    /// </summary>
    [HarmonyPatch]
    internal static class OverwatchPanelRestyle
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = LoadedTypes.Find("Overwatch.Game.RadioNetPanel");
            target = t != null ? AccessTools.Method(t, "Draw", Type.EmptyTypes) : null;
            return target != null && OverwatchPanel.Look();
        }

        private static MethodBase TargetMethod() => target;

        private static bool Prefix() => !OverwatchPanel.Restyling;
    }

    /// <summary>
    /// Overwatch's radio as a block of NOWT's HUD, in style B, in the top left corner and in chase view too:
    /// • the channel you are tuned to and its signal; on the right TX or RX while anyone transmits;
    /// • the four channels: yours underlined, receiving inverse, the ones you don't hear faded;
    /// • who is talking, and on the right the bearing of a radar warning, or the channel they are on;
    /// • the relay or tower you are talking through, or what is wrong with the radio (no microphone, say);
    /// The last two fold away while nobody talks, unless there is a warning, tower guidance or a problem to show.
    /// • under it what Overwatch last wants from you, and the counter-battery search, when there is any.
    /// <see cref="OverwatchNotices"/> brings the parts Overwatch would draw as boxes of its own.
    /// The readings and their wording are Overwatch's own (RadioHudCompactView). Follows its "ShowDisplay" setting.
    /// </summary>
    internal class OverwatchPanel
    {
        private const float X = LeftColumn.X, Y = LeftColumn.Top, W = LeftColumn.W;
        private const float Size = 14, LineH = 20, Small = 12, SmallH = 18, Gap = 10;
        private const float ChipY = 22, ChipH = 18, SpeechY = 44, LinkY = 66;
        private const float Linger = 8f; // seconds the block stays open after a call, so its caption doesn't jump
        private const float Every = 0.1f; // seconds between readings

        private static bool looked, ok, broken;
        private static FieldInfo active, selected, lastTransmit, transmitting, priority, activity;
        private static MethodInfo build, signal, connection;
        private static PropertyInfo receptionOn, headset, towerThere, towerName, task, radarBearing;
        private static FieldInfo towerGuidance;
        private static FieldInfo vTitle, vBadge, vSpeech, vContext, vChips, chText, chSelected, chReceiving, chEnabled;
        private static Delegate monitored;
        private static int towerNet;

        internal static bool Look()
        {
            if (looked) return ok;
            looked = true;
            Type T(string name) => LoadedTypes.Find("Overwatch.Game." + name);
            Type panel = T("RadioNetPanel");
            if (panel == null) return false; // not installed
            Type compact = T("RadioHudCompactView"), reception = T("RadioReceptionWorld"), tower = T("TowerControlWorld"),
                feedback = T("PlayerTaskFeedback"), surface = T("HeadsetRadioSurface"), bearing = T("LocalRadarBearing");
            Type view = compact != null ? AccessTools.Inner(compact, "View") : null;
            Type chip = compact != null ? AccessTools.Inner(compact, "Chip") : null;
            try
            {
                if (view != null && chip != null && reception != null && tower != null && feedback != null && surface != null)
                {
                    active = AccessTools.Field(panel, "Active");
                    selected = AccessTools.Field(panel, "Selected");
                    lastTransmit = AccessTools.Field(panel, "LastTransmit");
                    transmitting = AccessTools.Field(panel, "Transmitting");
                    priority = AccessTools.Field(panel, "MonitorCommand");
                    activity = AccessTools.Field(panel, "Activity");
                    build = AccessTools.Method(compact, "Build");
                    signal = AccessTools.Method(reception, "SignalLabel");
                    connection = AccessTools.Method(reception, "ConnectionLabel");
                    receptionOn = AccessTools.Property(reception, "Enabled");
                    headset = AccessTools.Property(surface, "Active");
                    towerThere = AccessTools.Property(tower, "Available");
                    towerName = AccessTools.Property(tower, "Display");
                    towerGuidance = AccessTools.Field(tower, "Guidance");
                    task = AccessTools.Property(feedback, "Text");
                    radarBearing = bearing != null ? AccessTools.Property(bearing, "Display") : null; // only in the builds for game 0.35
                    vTitle = AccessTools.Field(view, "Title");
                    vBadge = AccessTools.Field(view, "Badge");
                    vSpeech = AccessTools.Field(view, "Speech");
                    vContext = AccessTools.Field(view, "Context");
                    vChips = AccessTools.Field(view, "Chips");
                    chText = AccessTools.Field(chip, "Text");
                    chSelected = AccessTools.Field(chip, "Selected");
                    chReceiving = AccessTools.Field(chip, "Receiving");
                    chEnabled = AccessTools.Field(chip, "Enabled");
                    MethodInfo isMonitored = AccessTools.Method(panel, "IsMonitored");
                    ok = active != null && selected != null && lastTransmit != null && transmitting != null && priority != null && activity != null
                         && build != null && build.GetParameters().Length == 7 && signal != null && connection != null && receptionOn != null
                         && headset != null && towerThere != null && towerName != null && towerGuidance != null && task != null
                         && vTitle != null && vBadge != null && vSpeech != null && vContext != null && vChips != null
                         && chText != null && chSelected != null && chReceiving != null && chEnabled != null && isMonitored != null;
                    if (ok)
                    {
                        monitored = Delegate.CreateDelegate(build.GetParameters()[5].ParameterType, isMonitored);
                        towerNet = Convert.ToInt32(Enum.Parse(selected.FieldType, "Tower"));
                    }
                }
            }
            catch (Exception e) { ok = false; Plugin.Log.LogWarning($"Overwatch's radio panel: {e.Message}"); }
            if (!ok) Plugin.Log.LogWarning("Overwatch's radio panel can't be read (renamed in an update?): it keeps its own look.");
            return ok;
        }

        /// <summary>True while NOWT's HUD is up to show the radio, in flight or around the big map.</summary>
        internal static bool Restyling =>
            ok && !broken && (HudRoot.Visible || MapHud.Visible) && Plugin.Cfg.HudRestyleOverwatch.Value && ModCompat.Overwatch.Installed
            && !(bool)headset.GetValue(null);

        private readonly RectTransform root;
        /// <summary>True while the block is on screen.</summary>
        internal static bool Showing => shown && Restyling;
        private static bool shown;

        /// <summary>Board y under the last line showing (0 while the block is hidden), for what stacks under it.</summary>
        internal static float Bottom => Showing ? Y + height : 0f;
        private static float height = SpeechY;

        private readonly TextMeshProUGUI title, speech, context, link, task_, search;
        private readonly HudB.Tag badge;
        private readonly HudB.Tag[] chips = new HudB.Tag[4];
        private readonly Image underline;
        private float next, openUntil;

        public OverwatchPanel(Transform parent)
        {
            root = HudB.ScreenBox(parent, "OverwatchRadio", X, Y, W, LinkY + 3 * SmallH);
            title = Line("Title", Size, 0, TextAlignmentOptions.MidlineLeft);
            badge = new HudB.Tag(root, "Badge", Size, TextAlignmentOptions.Midline);
            HudB.At(badge.Rect, 0, 0, 10, LineH);
            speech = Line("Speech", Size, SpeechY, TextAlignmentOptions.MidlineLeft);
            context = Line("Context", Small, SpeechY, TextAlignmentOptions.MidlineRight);
            for (int i = 0; i < chips.Length; i++)
            {
                chips[i] = new HudB.Tag(root, "Chip" + i, Small, TextAlignmentOptions.Midline);
                HudB.At(chips[i].Rect, i * W / chips.Length, ChipY, 10, ChipH);
            }
            underline = HudB.Fill(root, "Tuned", 0, ChipY + ChipH, 10, 1.5f);
            link = Line("Link", Small, LinkY, TextAlignmentOptions.MidlineLeft);
            task_ = Line("Task", Small, LinkY + SmallH, TextAlignmentOptions.MidlineLeft);
            search = Line("Search", Small, LinkY + 2 * SmallH, TextAlignmentOptions.MidlineLeft);
            root.gameObject.SetActive(false);
        }

        private TextMeshProUGUI Line(string name, float size, float y, TextAlignmentOptions align)
        {
            var t = HudB.LabelAt(root, name, size, 0, y, W, align);
            t.rectTransform.sizeDelta = new Vector2(W, LineH);
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.richText = false; // names from the mission and other players
            return t;
        }

        /// <summary>fits: false while there is no room for the block (beside the big map).</summary>
        public void Update(bool fits = true)
        {
            try
            {
                bool show = fits && Restyling && (bool)active.GetValue(null) && ModCompat.Overwatch.Option("RadioChannels", "ShowDisplay", true);
                if (root.gameObject.activeSelf != show) { root.gameObject.SetActive(show); next = 0f; }
                shown = show;
                if (!show || Time.unscaledTime < next) return;
                next = Time.unscaledTime + Every;
                Paint();
            }
            catch (Exception e)
            {
                broken = true;
                shown = false;
                root.gameObject.SetActive(false);
                Plugin.Log.LogWarning($"Overwatch's radio panel goes back to its own look for this session: {(e.InnerException ?? e).Message}");
            }
        }

        private void Paint()
        {
            object net = selected.GetValue(null);
            object view = build.Invoke(null, new[] { activity.GetValue(null), net, lastTransmit.GetValue(null), transmitting.GetValue(null),
                priority.GetValue(null), monitored, Time.time });
            bool reception = (bool)receptionOn.GetValue(null);
            string badgeText = vBadge.GetValue(view) as string ?? "";
            string warning = radarBearing?.GetValue(null) as string;

            Ui.SetText(title, vTitle.GetValue(view) + (reception ? "  " + signal.Invoke(null, new[] { net }) : ""));
            bool busy = badgeText != "STBY";
            float bw = badge.Set(busy ? badgeText : "", busy, !busy);
            HudB.At(badge.Rect, W - bw, 0, bw, LineH);
            title.rectTransform.sizeDelta = new Vector2(W - bw - Gap, LineH);

            Ui.SetText(speech, busy ? vSpeech.GetValue(view) as string ?? "" : "");
            Ui.SetText(context, warning ?? OverwatchNotices.Voice ?? vContext.GetValue(view) as string ?? "");
            context.alpha = warning != null || OverwatchNotices.Voice != null ? 1f : HudB.InkDim.a;
            float cw = context.text.Length > 0 ? context.GetPreferredValues(context.text).x + Gap : 0f;
            speech.rectTransform.sizeDelta = new Vector2(W - cw, LineH);

            int i = 0;
            foreach (object c in (IEnumerable)vChips.GetValue(view))
            {
                if (i == chips.Length) break;
                bool sel = (bool)chSelected.GetValue(c);
                float w = chips[i].Set(RadioText.Channel(chText.GetValue(c) as string), (bool)chReceiving.GetValue(c), !(bool)chEnabled.GetValue(c), 4f);
                if (sel) HudB.At(underline.rectTransform, i * W / chips.Length, ChipY + ChipH, w, 1.5f);
                i++;
            }

            bool tower = Convert.ToInt32(net) == towerNet && (bool)towerThere.GetValue(null);
            string problem = OverwatchNotices.Problem;
            string guidance = tower ? towerGuidance.GetValue(null) as string : null;
            Ui.SetText(link, problem ?? guidance ?? (tower ? towerName.GetValue(null) as string ?? ""
                : reception ? connection.Invoke(null, new[] { net }) as string ?? "" : ""));
            link.alpha = problem != null ? 1f : HudB.InkDim.a;
            Ui.SetText(task_, task.GetValue(null) as string ?? "");
            Ui.SetText(search, OverwatchNotices.CounterBattery ?? "");

            if (busy || OverwatchNotices.Voice != null) openUntil = Time.unscaledTime + Linger;
            bool open = Time.unscaledTime < openUntil;
            bool talk = open || warning != null, relay = open || problem != null || !string.IsNullOrEmpty(guidance);
            speech.enabled = open;
            context.enabled = talk;
            link.enabled = relay;
            float y = SpeechY;
            if (talk) y += LinkY - SpeechY;
            y = Stack(link, relay, y);
            y = Stack(task_, task_.text.Length > 0, y);
            height = Stack(search, search.text.Length > 0, y);
        }

        /// <summary>Puts a small line at y if it shows; returns where the next one goes.</summary>
        private static float Stack(TextMeshProUGUI line, bool shows, float y)
        {
            if (!shows) return y;
            HudB.At(line.rectTransform, 0, y, W, LineH);
            return y + SmallH;
        }
    }
}
