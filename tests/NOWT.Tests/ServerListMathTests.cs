using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace NOWT.Tests
{
    public class ServerListMathTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

        private static ServerEntry Server(string name, int players = 1, int max = 16, int? ping = 50, bool locked = false,
            bool dedicated = true, ServerMode mode = ServerMode.Pvp, string mission = "Escalation", string map = "Heartland", DateTime? started = null) =>
            new ServerEntry { Name = name, Players = players, Max = max, Ping = ping, Locked = locked, Dedicated = dedicated, Mode = mode, Mission = mission, Map = map, Started = started, Modded = false };

        private static string Sorted(ServerSort by, bool ascending, params ServerEntry[] servers)
        {
            List<ServerEntry> list = servers.ToList();
            ServerListMath.Sort(list, s => s, by, ascending);
            return string.Join(" ", list.Select(s => s.Name));
        }

        [Fact]
        public void NoFilterShowsEverything()
        {
            var none = new ServerFilter();
            Assert.False(none.Active);
            Assert.True(ServerListMath.Shows(none, Server("a", 16, 16, null, true, false, ServerMode.Any)));
        }

        [Fact]
        public void EachFilterHidesItsOwn()
        {
            Assert.False(ServerListMath.Shows(new ServerFilter { HideFull = true }, Server("a", 16, 16)));
            Assert.True(ServerListMath.Shows(new ServerFilter { HideFull = true }, Server("a", 5, 0))); // the limit isn't known
            Assert.False(ServerListMath.Shows(new ServerFilter { HideEmpty = true }, Server("a", 0)));
            Assert.False(ServerListMath.Shows(new ServerFilter { HideLocked = true }, Server("a", locked: true)));
            Assert.False(ServerListMath.Shows(new ServerFilter { Mode = ServerMode.Pve }, Server("a")));
            Assert.True(ServerListMath.Shows(new ServerFilter { Mode = ServerMode.Pvp }, Server("a")));
            Assert.False(ServerListMath.Shows(new ServerFilter { Host = ServerHost.Player }, Server("a")));
            Assert.True(ServerListMath.Shows(new ServerFilter { Host = ServerHost.Dedicated }, Server("a")));
        }

        [Theory]
        [InlineData(89, true)]
        [InlineData(90, false)]
        [InlineData(null, true)]
        public void PingLimitKeepsUnknownPings(int? ping, bool shown) =>
            Assert.Equal(shown, ServerListMath.Shows(new ServerFilter { MaxPing = 90 }, Server("a", ping: ping)));

        [Theory]
        [InlineData("night", true)] // the name
        [InlineData(" ESCAL ", true)] // the mission
        [InlineData("heart", true)] // the map
        [InlineData("ignus", false)]
        [InlineData("  ", true)]
        public void SearchLooksInNameMissionAndMap(string search, bool shown) =>
            Assert.Equal(shown, ServerListMath.Shows(new ServerFilter { Search = search }, Server("Friday Night Ops")));

        [Fact]
        public void UnknownGoesLastBothWays()
        {
            ServerEntry near = Server("near", ping: 20), far = Server("far", ping: 200), unknown = Server("unknown", ping: null);
            Assert.Equal("near far unknown", Sorted(ServerSort.Ping, true, unknown, far, near));
            Assert.Equal("far near unknown", Sorted(ServerSort.Ping, false, unknown, near, far));
            ServerEntry noMap = Server("nomap", map: "");
            Assert.Equal("far nomap", Sorted(ServerSort.Map, true, noMap, far));
            Assert.Equal("far nomap", Sorted(ServerSort.Map, false, noMap, far));
        }

        [Fact]
        public void TimeSortsByHowLongAGameHasRun()
        {
            ServerEntry old = Server("old", started: Now.AddHours(-5)), young = Server("young", started: Now.AddMinutes(-5)), idle = Server("idle");
            Assert.Equal("old young idle", Sorted(ServerSort.Time, false, idle, young, old));
            Assert.Equal("young old idle", Sorted(ServerSort.Time, true, idle, old, young));
        }

        [Fact]
        public void EqualsGoByPlayersThenName()
        {
            Assert.Equal("c a b", Sorted(ServerSort.Ping, true, Server("b", 2), Server("a", 2), Server("c", 9)));
            Assert.Equal("c a b", Sorted(ServerSort.Players, false, Server("b", 2), Server("a", 2), Server("c", 9)));
        }

        [Fact]
        public void ColumnsStartWithTheUsefulEnd()
        {
            Assert.False(ServerListMath.StartsAscending(ServerSort.Players));
            Assert.False(ServerListMath.StartsAscending(ServerSort.Time));
            Assert.True(ServerListMath.StartsAscending(ServerSort.Ping));
            Assert.True(ServerListMath.StartsAscending(ServerSort.Name));
        }

        [Fact]
        public void Wording()
        {
            Assert.Equal("3 / 16", ServerListMath.PlayersText(Server("a", 3)));
            Assert.Equal("", ServerListMath.PlayersText(Server("a", 3, 0)));
            Assert.Equal("45 ms", ServerListMath.PingText(45));
            Assert.Equal("", ServerListMath.PingText(null));
            Assert.Equal("26:05", ServerListMath.RunningFor(Now.AddHours(-26).AddMinutes(-5), Now));
            Assert.Equal("0:00", ServerListMath.RunningFor(Now.AddMinutes(3), Now)); // the host's clock is ahead
            Assert.Equal("", ServerListMath.RunningFor(null, Now));
        }

        [Theory]
        [InlineData(0f, 100, 0, 10)]
        [InlineData(75f, 100, 1, 12)]
        [InlineData(4500f, 100, 90, 100)]
        [InlineData(4500f, 20, 20, 20)] // the list got shorter than where it was scrolled to
        [InlineData(-10f, 5, 0, 5)]
        public void OnlyRowsInViewAreDrawn(float scrolled, int count, int first, int end) =>
            Assert.Equal((first, end), ServerListMath.RowsInView(scrolled, 500f, 50f, count));
    }
}
