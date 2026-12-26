using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>What NOWT's server browser shows of one game server or player-hosted game.</summary>
    internal sealed class ServerEntry
    {
        public string Name = "", Mission = "", Map = "";
        public int Players, Max;
        public int? Ping;          // null: not known (yet)
        public DateTime? Started;  // UTC; null: no game running, or not told
        public bool Locked, Modded, Dedicated;
        public ServerMode Mode;

        public bool Full => Max > 0 && Players >= Max;
    }

    /// <summary>Same values as the game's MissionPvpType.</summary>
    internal enum ServerMode { Any = 0, Pvp = 1, Pve = 2 }

    internal enum ServerHost { Any, Dedicated, Player }

    internal enum ServerSort { Name, Mission, Map, Players, Time, Ping }

    internal sealed class ServerFilter
    {
        public bool HideFull, HideEmpty, HideLocked;
        public ServerMode Mode;
        public ServerHost Host;
        public int MaxPing;        // 0: any
        public string Search = "";

        public bool Active => HideFull || HideEmpty || HideLocked || Mode != ServerMode.Any || Host != ServerHost.Any || MaxPing > 0
                              || !string.IsNullOrWhiteSpace(Search);
    }

    /// <summary>Filtering, sorting and wording of the server browser's list. No game or Unity types.</summary>
    internal static class ServerListMath
    {
        public static bool Shows(ServerFilter f, ServerEntry s)
        {
            if (f.HideFull && s.Full) return false;
            if (f.HideEmpty && s.Players == 0) return false;
            if (f.HideLocked && s.Locked) return false;
            if (f.Mode != ServerMode.Any && s.Mode != f.Mode) return false;
            if (f.Host != ServerHost.Any && s.Dedicated != (f.Host == ServerHost.Dedicated)) return false;
            if (f.MaxPing > 0 && s.Ping >= f.MaxPing) return false; // an unknown ping stays, as in the game's list
            string search = (f.Search ?? "").Trim();
            return search.Length == 0 || Has(s.Name, search) || Has(s.Mission, search) || Has(s.Map, search);
        }

        private static bool Has(string text, string part) => text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>The direction a column starts with: names from A, the nearest first, the fullest and longest running first.</summary>
        public static bool StartsAscending(ServerSort by) => by != ServerSort.Players && by != ServerSort.Time;

        /// <summary>
        /// Order of two servers. What isn't known goes last either way round, and equals go by players, then name, so
        /// the list doesn't shuffle when it is sorted again.
        /// </summary>
        public static int Compare(ServerEntry a, ServerEntry b, ServerSort by, bool ascending)
        {
            int c;
            switch (by)
            {
                case ServerSort.Mission: c = Text(a.Mission, b.Mission, ascending); break;
                case ServerSort.Map: c = Text(a.Map, b.Map, ascending); break;
                case ServerSort.Players: c = Turn(a.Players.CompareTo(b.Players), ascending); break;
                case ServerSort.Time: c = Known(a.Started, b.Started, !ascending); break; // a later start has run for less
                case ServerSort.Ping: c = Known(a.Ping, b.Ping, ascending); break;
                default: c = Text(a.Name, b.Name, ascending); break;
            }
            if (c != 0) return c;
            c = b.Players.CompareTo(a.Players);
            return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        private static int Turn(int c, bool ascending) => ascending ? c : -c;

        private static int Text(string a, string b, bool ascending)
        {
            bool noA = string.IsNullOrEmpty(a), noB = string.IsNullOrEmpty(b);
            if (noA || noB) return noA.CompareTo(noB);
            return Turn(string.Compare(a, b, StringComparison.OrdinalIgnoreCase), ascending);
        }

        private static int Known<T>(T? a, T? b, bool ascending) where T : struct, IComparable<T>
        {
            if (!a.HasValue || !b.HasValue) return b.HasValue.CompareTo(a.HasValue);
            return Turn(a.Value.CompareTo(b.Value), ascending);
        }

        public static void Sort<T>(List<T> list, Func<T, ServerEntry> entry, ServerSort by, bool ascending) =>
            list.Sort((a, b) => Compare(entry(a), entry(b), by, ascending));

        public static string PlayersText(ServerEntry s) => s.Max > 0 ? $"{s.Players} / {s.Max}" : "";

        public static string PingText(int? ping) => ping.HasValue ? $"{ping.Value} ms" : "";

        /// <summary>How long a game has run: "2:05" hours and minutes, or nothing when that isn't known.</summary>
        public static string RunningFor(DateTime? startedUtc, DateTime nowUtc)
        {
            if (!startedUtc.HasValue) return "";
            TimeSpan t = nowUtc - startedUtc.Value;
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return $"{(int)t.TotalHours}:{t.Minutes:D2}";
        }

        /// <summary>The first and one past the last of the rows to draw for a scrolled list.</summary>
        public static (int first, int end) RowsInView(float scrolled, float viewHeight, float rowHeight, int count)
        {
            int first = Math.Max(0, Math.Min(count, (int)Math.Floor(scrolled / rowHeight)));
            int end = Math.Min(count, (int)Math.Ceiling((Math.Max(0f, scrolled) + viewHeight) / rowHeight));
            return (first, Math.Max(first, end));
        }
    }
}
