using System;
using System.Collections.Generic;
using System.Linq;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class NavalGroupsTests
    {
        private static readonly string[] Classes = { "carrier", "battleship", "cruiser", "destroyer", "frigate", "patrol", "submarine", "supply" };

        private static readonly List<RangeShip> Ships = Classes.SelectMany(c => new[] { "a", "b", "c" }.Select(n =>
            new RangeShip { key = c + n, group = UnitGroups.Ship(c, null, null).group })).ToList();

        private static string[] Pick(NavalGroup kind, IReadOnlyCollection<RangeShip> from = null) =>
            NavalGroups.Pick(kind, from ?? Ships, new RangePicker(new Random(1))).Select(s => s.key.Substring(0, s.key.Length - 1)).ToArray();

        [Fact]
        public void Pick_GivesEachGroupItsClasses()
        {
            Assert.Equal(new[] { "patrol", "patrol", "patrol" }, Pick(NavalGroup.Boats));
            Assert.Equal(new[] { "destroyer", "frigate" }, Pick(NavalGroup.Pair));
            Assert.Equal(new[] { "battleship", "cruiser", "destroyer", "destroyer", "frigate", "frigate" }, Pick(NavalGroup.Fleet));
            string[] strike = Pick(NavalGroup.Strike);
            Assert.Equal("cruiser", strike[0]);
            Assert.All(strike.Skip(1), s => Assert.Contains(s, new[] { "destroyer", "frigate" }));
        }

        [Theory]
        [InlineData(0, 3)]
        [InlineData(1, 2)]
        [InlineData(2, 4)]
        [InlineData(3, 6)]
        public void Size_IsWhatPickGives(int kind, int size)
        {
            Assert.Equal(size, NavalGroups.Size((NavalGroup)kind));
            Assert.Equal(size, Pick((NavalGroup)kind).Length);
        }

        [Fact]
        public void Pick_IsEmptyWithoutAClassItNeeds() =>
            Assert.Empty(Pick(NavalGroup.Fleet, Ships.Where(s => !s.key.StartsWith("cruiser")).ToList()));

        [Fact]
        public void Station_KeepsShipsApart()
        {
            var at = Enumerable.Range(0, 6).Select(i => { NavalGroups.Station(i, out float s, out float a); return (s, a); }).ToList();
            Assert.Equal((0f, 0f), at[0]);
            for (int i = 0; i < 6; i++)
                for (int k = 0; k < i; k++)
                    Assert.True(Math.Sqrt(Math.Pow(at[i].s - at[k].s, 2) + Math.Pow(at[i].a - at[k].a, 2)) >= 800);
        }

        [Fact]
        public void Find_TakesTheMiddleIfItWill()
        {
            Assert.True(PlaceSearch.Find(5000f, 1000f, (x, z) => true, out float x0, out float z0));
            Assert.Equal((0f, 0f), (x0, z0));
        }

        [Fact]
        public void Find_TakesTheNearestRing()
        {
            Assert.True(PlaceSearch.Find(9000f, 1000f, (x, z) => x > 2500f, out float x0, out float z0));
            Assert.Equal(3000.0, Math.Sqrt(x0 * x0 + z0 * z0), 1);
        }

        [Fact]
        public void Find_GivesUpAtItsReach() => Assert.False(PlaceSearch.Find(3000f, 1000f, (x, z) => x > 3500f, out _, out _));
    }
}
