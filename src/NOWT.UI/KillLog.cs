using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Kill feed in style B (board "Flight HUD · B Collimated"): replaces the game's top-left kill feed while the
    /// new HUD shows. Top-left at (32, 32), 15px lines. <see cref="KillBook"/> decides what shows, in which order and
    /// for how long: important kills on top with a bar beside them (in the enemy's colour when your side lost
    /// something), missiles shot down as a running count at the bottom. Names and counts in capitals, the words
    /// between them fainter, enemy names in the game's enemy colour. Everything the game sends to its kill feed (kills, captures,
    /// repairs) shows here, filtered by the game's own kill feed settings.
    /// </summary>
    internal class KillLog
    {
        private class Row
        {
            public RectTransform rt;
            public CanvasGroup group;
            public TextMeshProUGUI text;
            public Image bar;
        }

        private const int Max = 7;
        private const float Fade = 1f, H = 25.5f, Gap = 0f; // 15px at line-height 1.7
        private const float Widest = 640f; // a longer line would reach the game messages in the middle
        private const float WordsAlpha = 0.6f, NormalAlpha = 0.85f, MinorAlpha = 0.7f;
        private static readonly Regex ColorTag = new Regex(@"<color=#?([0-9A-Fa-f]{6,8})>(.*?)</color>");

        private static readonly KillBook book = new KillBook(Max);
        private static bool dirty;

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();
        private float room = float.MaxValue;

        public KillLog(Transform parent)
        {
            Vector2 tl = new Vector2(0, 1);
            root = Ui.Place(Ui.Rect("KillLog", parent), tl, tl, new Vector2(LeftColumn.X, -LeftColumn.Top), new Vector2(520, 200));
        }

        internal static bool Replacing => Plugin.Cfg.HudKillLog.Value && Feeds.Active; // for the whole mission (see Feeds)

        // ---------- input ----------

        internal static void Add(KillReport kill)
        {
            book.Add(kill, Time.time);
            dirty = true;
        }

        /// <summary>A game kill feed line of which only the text is known (repairs, pilots picked up).</summary>
        internal static void Add(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            var parts = new List<FeedPart>();
            int last = 0;
            foreach (Match m in ColorTag.Matches(message))
            {
                Words(parts, message.Substring(last, m.Index - last));
                parts.Add(new FeedPart(StripTags(m.Groups[2].Value).ToUpperInvariant(), true, SideOf(m.Groups[1].Value)));
                last = m.Index + m.Length;
            }
            Words(parts, message.Substring(last));
            if (parts.Count == 0) return;
            book.Add(parts, Time.time);
            dirty = true;
        }

        private static void Words(List<FeedPart> parts, string s)
        {
            s = StripTags(s).Trim();
            if (s.Length > 0) parts.Add(new FeedPart(s.ToUpperInvariant()));
        }

        private static string StripTags(string s) => Regex.Replace(s, "<[^>]*>", "");

        /// <summary>Whose unit a name is, from the colour the game gave it.</summary>
        private static FeedSide SideOf(string hex)
        {
            ThemeGroup theme = ThemeManager.Active;
            if (theme == null) return FeedSide.Neutral;
            hex = hex.Substring(0, 6);
            bool Is(Color c) => string.Equals(hex, ColorUtility.ToHtmlStringRGB(c), System.StringComparison.OrdinalIgnoreCase);
            return Is(theme.ColorTheme.ChatFriendly) ? FeedSide.Friendly : Is(theme.ColorTheme.ChatHostile) ? FeedSide.Hostile : FeedSide.Neutral;
        }

        // ---------- drawing ----------

        private Row MakeRow(int i)
        {
            var r = new Row();
            r.rt = Ui.Place(Ui.Rect("Row" + i, root), new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(100, H));
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            r.text = HudB.Label(r.rt, "Text", 15, TextAlignmentOptions.MidlineLeft);
            r.text.richText = true;
            r.text.overflowMode = TextOverflowModes.Ellipsis; // a line longer than the room beside the big map
            Ui.Fill(r.text.rectTransform);
            r.bar = HudB.Fill(r.rt, "Bar", -10f, 5f, 3f, H - 10f);
            return r;
        }

        /// <summary>top: board y to start at; the oldest lines that would reach past the column's end stay hidden. room: the widest a line may be.</summary>
        public void Update(float top, float room = float.MaxValue)
        {
            if (room != this.room) { this.room = room; dirty = true; }
            root.anchoredPosition = new Vector2(LeftColumn.X, -top);
            int fit = LeftColumn.Rows(top, H, Max);
            float now = Time.time;
            if (book.Expire(now)) dirty = true;
            if (dirty) Rebuild();

            IReadOnlyList<FeedLine> lines = book.Lines;
            for (int i = 0; i < lines.Count; i++)
                rows[i].group.alpha = i >= fit ? 0f : Mathf.Clamp01((lines[i].Life - (now - lines[i].Last)) / Fade) * Strength(lines[i]);
        }

        private static float Strength(FeedLine l) =>
            l.Yours || l.Rank == FeedRank.Major ? 1f : l.Rank == FeedRank.Normal ? NormalAlpha : MinorAlpha;

        /// <summary>Height of the rows showing from there, 0 with none.</summary>
        internal static float Height(float top)
        {
            int n = Mathf.Min(book.Lines.Count, LeftColumn.Rows(top, H, Max));
            return n > 0 ? n * (H + Gap) - Gap : 0f;
        }

        private void Rebuild()
        {
            dirty = false;
            Color ink = HudB.Ink, hostile = Plugin.Cfg.HudKillLogSides.Value ? Ui.HudHostile : ink;
            IReadOnlyList<FeedLine> lines = book.Lines;
            for (int i = 0; i < lines.Count; i++)
            {
                if (i >= rows.Count) rows.Add(MakeRow(i));
                Row r = rows[i];
                FeedLine line = lines[i];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                string text = Rich(line.Parts(), ink, hostile);
                r.text.text = text;
                r.rt.sizeDelta = new Vector2(Mathf.Min(r.text.GetPreferredValues(text).x + 8f, Mathf.Min(room, Widest)), H);
                r.rt.anchoredPosition = new Vector2(0f, -i * (H + Gap));
                r.bar.enabled = line.Rank == FeedRank.Major;
                r.bar.color = line.Loss ? hostile : ink;
            }
            for (int i = lines.Count; i < rows.Count; i++)
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
        }

        private static string Rich(List<FeedPart> parts, Color ink, Color hostile)
        {
            string words = Ui.Hex(HudB.WithAlpha(ink, WordsAlpha));
            var sb = new StringBuilder();
            foreach (FeedPart p in parts)
            {
                if (sb.Length > 0) sb.Append(' ');
                string color = !p.Bright ? words : Ui.Hex(p.Side == FeedSide.Hostile ? hostile : ink);
                sb.Append("<color=").Append(color).Append("><noparse>").Append(p.Text).Append("</noparse></color>");
            }
            return sb.ToString();
        }
    }

    /// <summary>Every line the game sends to its kill feed goes to the new one instead.</summary>
    [HarmonyPatch(typeof(GameplayUI), nameof(GameplayUI.KillFeed))]
    internal static class KillFeedRedirect
    {
        private static bool Prefix(string message)
        {
            if (!KillLog.Replacing || PlayerSettings.killFeedNbLines == 0) return true;
            if (KillRpcContext.Current != null) KillLog.Add(KillRpcContext.Current);
            else KillLog.Add(message);
            return false;
        }
    }

    /// <summary>
    /// Notes who killed what while the game reports a kill: it decides whether its settings list it, and if so sends its
    /// feed a line, which <see cref="KillFeedRedirect"/> swaps for this.
    /// </summary>
    [HarmonyPatch]
    internal static class KillRpcContext
    {
        internal static KillReport Current;

        private static bool warned;

        private static System.Reflection.MethodBase TargetMethod() => MirageRpc.UserCode(typeof(MessageManager), "RpcKillMessage");

        private static bool Prepare() => TargetMethod() != null;

        private static void Prefix(PersistentID killerID, PersistentID killedID, KillType killedType, KillCause cause)
        {
            Current = null;
            if (!KillLog.Replacing) return;
            try
            {
                Current = Read(killerID, killedID, killedType, cause);
            }
            catch (System.Exception e)
            {
                // The game's own words show instead.
                if (!warned) Plugin.Log.LogWarning($"Kill feed: can't read a kill, showing the game's line: {e}");
                warned = true;
            }
        }

        private static void Finalizer() => Current = null;

        private static KillReport Read(PersistentID killerID, PersistentID killedID, KillType type, KillCause cause)
        {
            if (!UnitRegistry.TryGetPersistentUnit(killedID, out PersistentUnit killed) || killed == null) return null;
            bool hasKiller = UnitRegistry.TryGetPersistentUnit(killerID, out PersistentUnit killer) && killer != null;
            FactionHQ killedHq = killed.GetHQ(), killerHq = hasKiller ? killer.GetHQ() : null;
            return new KillReport
            {
                Sort = SortOf(type),
                Killer = hasKiller ? killer.unitName ?? "" : null,
                KillerId = killerID.GetHashCode(),
                KillerTeam = Team(killerHq),
                KillerSide = Side(killerHq),
                YouKiller = hasKiller && GameManager.IsLocalPlayer(killer.player),
                KillerAce = hasKiller && AceUnits.IsAce(killer.unit),
                Verb = type.GetVerb(hasKiller, cause),
                Victim = killed.unitName,
                VictimTeam = Team(killedHq),
                VictimSide = Side(killedHq),
                YouVictim = GameManager.IsLocalPlayer(killed.player),
                VictimAce = AceUnits.IsAce(killed.unit),
                YourWeapon = killed.unit is Missile m && UnitRegistry.TryGetPersistentUnit(m.ownerID, out PersistentUnit owner)
                    && owner != null && GameManager.IsLocalPlayer(owner.player)
            };
        }

        private static KillSort SortOf(KillType type)
        {
            switch (type)
            {
                case KillType.Aircraft: return KillSort.Aircraft;
                case KillType.Ship: return KillSort.Ship;
                case KillType.Building: return KillSort.Building;
                case KillType.Missile: return KillSort.Munition;
                default: return KillSort.Vehicle;
            }
        }

        private static long Team(FactionHQ hq) => hq != null ? hq.GetInstanceID() : 0;

        private static FeedSide Side(FactionHQ hq) =>
            hq == null || !GameManager.GetLocalHQ(out FactionHQ local) || local == null ? FeedSide.Neutral
            : hq == local ? FeedSide.Friendly : FeedSide.Hostile;
    }

    /// <summary>Which aircraft are NO Aces High's aces; none without the mod.</summary>
    internal static class AceUnits
    {
        private static System.Func<Unit, bool> isAce;
        private static bool looked;

        internal static bool IsAce(Unit unit)
        {
            if (!(unit is Aircraft) || !ModCompat.AcesHigh.Installed) return false;
            if (!looked)
            {
                looked = true;
                System.Type t = LoadedTypes.Find("NOAcesHigh.Encounters");
                System.Reflection.MethodInfo m = t != null ? AccessTools.Method(t, "IsAce", new[] { typeof(Unit) }) : null;
                if (m != null && m.IsStatic && m.ReturnType == typeof(bool))
                    isAce = (System.Func<Unit, bool>)System.Delegate.CreateDelegate(typeof(System.Func<Unit, bool>), m);
                else Plugin.Log.LogWarning("Kill feed: can't tell NO Aces High's aces apart; they show as ordinary aircraft.");
            }
            return isAce != null && isAce(unit);
        }

        private static System.Reflection.MethodInfo encounterOf;
        private static System.Reflection.FieldInfo squadronName, squadronTier;
        private static bool lookedSquadron;

        /// <summary>The squadron an ace flies with and its tier; "" and 0 where NO Aces High doesn't say.</summary>
        internal static void Squadron(Aircraft ace, out string name, out int tier)
        {
            name = "";
            tier = 0;
            if (!lookedSquadron)
            {
                lookedSquadron = true;
                System.Type t = LoadedTypes.Find("NOAcesHigh.Encounters"), enc = LoadedTypes.Find("NOAcesHigh.ActiveEncounter");
                encounterOf = t != null ? AccessTools.Method(t, "EncounterOf", new[] { typeof(Aircraft) }) : null;
                squadronName = enc != null ? AccessTools.Field(enc, "SquadronName") : null;
                squadronTier = enc != null ? AccessTools.Field(enc, "Tier") : null;
                if (encounterOf == null || squadronName == null || squadronTier == null)
                    Plugin.Log.LogWarning("Spectator panel: can't read NO Aces High's squadrons; aces show without one.");
            }
            if (encounterOf == null || squadronName == null || squadronTier == null) return;
            object encounter = encounterOf.Invoke(null, new object[] { ace });
            if (encounter == null) return;
            name = squadronName.GetValue(encounter) as string ?? "";
            tier = squadronTier.GetValue(encounter) is int n ? n : 0;
        }
    }
}
