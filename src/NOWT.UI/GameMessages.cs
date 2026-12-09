using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Style C game messages (design "C · Game messages (above minimap)"): replaces the game's grey
    /// top-left message box (airbase captures, nuclear launch warnings, donations, mission messages),
    /// which sits under the flight data, for the whole mission (drawn on the Feeds layer). Chat stays in the game's box.
    /// The same trapezoid card as the bottom-centre status messages, 14px text, every card 340px wide
    /// (20px past each side of the minimap), centred on the minimap and stacked on top of it: newest at
    /// the bottom next to the map, older ones above, fading. Long lines wrap.
    /// Captures: the place in bold white, the capturing faction blue (your side) or red (enemy).
    /// Alerts (the nuclear launch, lines the game colours whole) get orange text.
    /// </summary>
    internal class GameMessages
    {
        private class Entry
        {
            public string text;
            public bool warn;
            public float start, life;
        }

        private class Row
        {
            public RectTransform rt;
            public CanvasGroup group;
            public TrapCard card;
            public TextMeshProUGUI text;
        }

        private const int Max = 3;
        private const float W = 340f, MinH = 28f, PadX = 18f, PadY = 5f, Gap = 5f, Fade = 0.5f, Inset = 5f;
        private const float MapRight = 32f, MapBottom = 32f, AboveMap = 8f;
        private static readonly float[] StackFade = { 1f, 0.9f, 0.7f };
        private static readonly Color Blue = new Color32(0x6F, 0xB7, 0xFF, 255), Red = new Color32(0xFF, 0x6B, 0x5E, 255);
        private static readonly Regex ColorTag = new Regex(@"<color=#?([0-9A-Fa-f]{6,8}|[a-z]+)>(.*?)</color>");
        private static readonly Regex AnyTag = new Regex("<[^>]*>");
        private static readonly Regex IsHex = new Regex("^[0-9A-F]{6,8}$");
        private static readonly Regex Captured = new Regex(@"^(.+?) has been captured by (.+)$");

        private static readonly List<Entry> entries = new List<Entry>(); // oldest first

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();
        private int shownCount = -1;
        private Entry shownNewest;

        /// <summary>Top of the stack in reference px above the screen bottom (bottom dock lift included); 0 while nothing shows.</summary>
        public float Top { get; private set; }

        public GameMessages(Transform parent)
        {
            Vector2 br = new Vector2(1, 0);
            // Card right edge 20px past the minimap's right edge, so the 340px cards centre on the 300px map.
            root = Ui.Place(Ui.Rect("GameMessages", parent), br, br, new Vector2(-(MapRight - (W - MinimapFrame.W) / 2f), MapBottom), new Vector2(W, 300));
        }

        internal static bool Replacing => Plugin.Cfg.HudGameMessages.Value && Feeds.Active; // for the whole mission (see Feeds)

        // ---------- input ----------

        /// <summary>A game message, split into lines; with lineDelay each line arrives that much after the last (as the game does).</summary>
        internal static void Add(string message, float lineDelay)
        {
            if (string.IsNullOrEmpty(message)) return;
            float now = Time.time;
            float life = 8f + message.Length * 0.1f; // the game's own timing
            string[] lines = message.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string text = Format(lines[i], out bool warn);
                if (text == null) continue;
                float start = now + (lineDelay > 0f ? lineDelay * (i + 1) : 0f);
                entries.RemoveAll(e => e.text == text); // the same line again: refresh it
                entries.Add(new Entry { text = text, warn = warn, start = start, life = life });
            }
            while (entries.Count > 8) entries.RemoveAt(0);
        }

        /// <summary>One line to rich text; null if empty.</summary>
        private static string Format(string line, out bool warn)
        {
            warn = false;
            string raw = line.Trim();
            string plain = AnyTag.Replace(raw, "").Trim();
            if (plain.Length == 0) return null;

            // Coloured whole by the game (chat command errors, warnings) or a nuclear launch: an alert.
            if ((raw.StartsWith("<color") && raw.EndsWith("</color>") && ColorTag.Matches(raw).Count == 1)
                || plain.StartsWith("Nuclear weapon launched"))
            {
                warn = true;
                return Esc(plain);
            }

            string dim = Ui.Hex(Ui.CDim);
            Match cap = Captured.Match(plain);
            if (cap.Success)
            {
                string by = cap.Groups[2].Value;
                bool ours = GameManager.GetLocalHQ(out FactionHQ hq) && hq != null && hq.faction != null && hq.faction.factionExtendedName == by;
                return $"<b>{Esc(cap.Groups[1].Value)}</b> <color={dim}>has been captured by</color> <b><color={Ui.Hex(ours ? Blue : Red)}>{Esc(by)}</color></b>";
            }

            // Anything else: plain text, with the game's faction-coloured names in blue / red and bold.
            string friendly = KillLog.FriendlyHex();
            var sb = new StringBuilder();
            int last = 0;
            foreach (Match m in ColorTag.Matches(raw))
            {
                sb.Append(Esc(AnyTag.Replace(raw.Substring(last, m.Index - last), "")));
                string hex = m.Groups[1].Value.ToUpperInvariant();
                Color c;
                if (friendly != null && IsHex.IsMatch(hex)) c = hex.StartsWith(friendly.Substring(0, 6)) ? Blue : Red;
                else if (!ColorUtility.TryParseHtmlString("#" + hex, out c) && !ColorUtility.TryParseHtmlString(m.Groups[1].Value, out c)) c = Ui.CText;
                sb.Append($"<b><color={Ui.Hex(c)}>{Esc(AnyTag.Replace(m.Groups[2].Value, ""))}</color></b>");
                last = m.Index + m.Length;
            }
            sb.Append(Esc(AnyTag.Replace(raw.Substring(last), "")));
            return sb.ToString().Trim();
        }

        /// <summary>Game text (player and unit names) shown as typed, never as markup.</summary>
        private static string Esc(string s) => s.Length == 0 ? s : "<noparse>" + s + "</noparse>";

        // ---------- drawing ----------

        private Row MakeRow(int i)
        {
            var r = new Row();
            Vector2 bc = new Vector2(0.5f, 0);
            r.rt = Ui.Place(Ui.Rect("Row" + i, root), bc, bc, Vector2.zero, new Vector2(W, MinH));
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            // Trapezoid, narrow at the top and wide at the bottom, as the status messages.
            r.card = Ui.Trap(r.rt, "Card", Ui.CCard, Ui.CEdge, 0f);
            r.card.SetInsets(Inset, Inset, 0, 0);
            Ui.Fill(r.card.rectTransform);
            r.text = Ui.Label(r.card.rectTransform, "Text", 14, Ui.CText, TextAlignmentOptions.Center);
            r.text.enableWordWrapping = true;
            r.text.overflowMode = TextOverflowModes.Overflow;
            r.text.richText = true;
            Ui.Fill(r.text.rectTransform, PadX, PadY, PadX, PadY);
            return r;
        }

        public void Update()
        {
            float now = Time.time;
            entries.RemoveAll(e => now - e.start > e.life);

            // Shown: started, newest last; at most Max.
            var shown = new List<Entry>(Max);
            for (int i = entries.Count - 1; i >= 0 && shown.Count < Max; i--)
                if (entries[i].start <= now) shown.Add(entries[i]); // shown[0] = newest

            // Stand on the minimap that is showing, wherever the bottom dock has raised it (NO Aces High).
            float mapH = Plugin.Cfg.HudMinimapV2.Value ? MinimapV2.H : MinimapFrame.H;
            float baseY = HudRoot.BottomInset + MapBottom + mapH + AboveMap;
            if (root.anchoredPosition.y != baseY) root.anchoredPosition = new Vector2(root.anchoredPosition.x, baseY);

            Entry newest = shown.Count > 0 ? shown[0] : null;
            if (shown.Count != shownCount || newest != shownNewest) Rebuild(shown);

            float y = 0f;
            for (int i = 0; i < shown.Count; i++)
            {
                Entry e = shown[i];
                float fade = Mathf.Clamp01((e.life - (now - e.start)) / Fade);
                rows[i].group.alpha = fade * StackFade[Mathf.Min(i, StackFade.Length - 1)];
                y += rows[i].rt.sizeDelta.y + (i > 0 ? Gap : 0f);
            }
            Top = shown.Count > 0 ? baseY + y : 0f;
        }

        private void Rebuild(List<Entry> shown)
        {
            shownCount = shown.Count;
            shownNewest = shown.Count > 0 ? shown[0] : null;
            float y = 0f;
            for (int i = 0; i < shown.Count; i++)
            {
                if (i >= rows.Count) rows.Add(MakeRow(i));
                Row r = rows[i];
                Entry e = shown[i];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                r.card.color = e.warn ? Ui.CCardStrong : Ui.CCard;
                r.text.color = e.warn ? Ui.Orange : Ui.CText;
                r.text.text = e.text;
                float h = Mathf.Max(MinH, r.text.GetPreferredValues(e.text, W - 2f * PadX, 0f).y + 2f * PadY);
                r.rt.sizeDelta = new Vector2(W, h);
                r.rt.anchoredPosition = new Vector2(0f, y);
                y += h + Gap;
            }
            for (int i = shown.Count; i < rows.Count; i++)
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// The game's message box lines go to the new stack while it shows. Chat (player messages, server
    /// messages, chat command replies and errors) stays in the game's box, where the chat input is.
    /// </summary>
    [HarmonyPatch]
    internal static class GameMessageRedirect
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameplayUI), nameof(GameplayUI.GameMessage), new[] { typeof(string) })]
        private static bool Now(string message) => !Take(message, 0f);

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameplayUI), nameof(GameplayUI.GameMessage), new[] { typeof(string), typeof(float) })]
        private static bool Delayed(string message, float delay) => !Take(message, delay);

        private static bool Take(string message, float delay)
        {
            if (!GameMessages.Replacing || FromChat()) return false;
            GameMessages.Add(message, delay);
            return true;
        }

        /// <summary>Called from the game's chat code? (Messages are rare, so walking the stack is cheap enough.)</summary>
        private static bool FromChat()
        {
            try
            {
                StackFrame[] frames = new StackTrace(2, false).GetFrames();
                if (frames == null) return false;
                foreach (StackFrame f in frames)
                {
                    System.Type t = f.GetMethod()?.DeclaringType;
                    if (t == null) continue;
                    if (t.Namespace == "NuclearOption.Chat" || t == typeof(ChatBox)) return true;
                }
            }
            catch { /* unknown caller: treat as a game message */ }
            return false;
        }
    }
}
