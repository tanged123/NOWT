using System;
using System.Collections.Generic;
using System.Linq;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class RangeFightsTests
    {
        private static RangePlane P(string key, AircraftGroup g, bool modded = true, bool air = true) =>
            new RangePlane { key = key, group = g, modded = modded, airToAir = air };

        private static readonly List<RangePlane> Planes = new List<RangePlane>
        {
            P("f1", AircraftGroup.Fighters), P("f2", AircraftGroup.Fighters), P("f3", AircraftGroup.Fighters),
            P("vanilla", AircraftGroup.Fighters, modded: false), P("bare", AircraftGroup.Fighters, air: false),
            P("s1", AircraftGroup.Superplanes), P("s2", AircraftGroup.Superplanes),
            P("b1", AircraftGroup.Bombers, air: false), P("c1", AircraftGroup.Support, air: false), P("h1", AircraftGroup.Helicopters),
            P("boat", AircraftGroup.Subs),
        };

        private static RangePicker Picker(int seed = 1) => new RangePicker(new Random(seed));

        [Theory]
        [InlineData("Multirole1", false)]
        [InlineData("cargojet1", false)]
        [InlineData("F16XL", true)]
        public void IsModded_IsAnythingNotTheGames(string key, bool modded) => Assert.Equal(modded, RangePicker.IsModded(key));

        [Fact]
        public void Fresh_NeverRepeatsBackToBack()
        {
            RangePicker p = Picker();
            string last = null;
            for (int i = 0; i < 200; i++)
            {
                string pick = p.Fresh(new[] { "a", "b", "c" }, x => x);
                Assert.NotEqual(last, pick);
                last = pick;
            }
        }

        [Fact]
        public void Fresh_LeavesOutTheRecentHalf()
        {
            RangePicker p = Picker();
            var all = Enumerable.Range(0, 10).Select(i => i.ToString()).ToList();
            List<string> picks = Enumerable.Range(0, 200).Select(_ => p.Fresh(all, x => x)).ToList();
            for (int i = 0; i + 6 <= picks.Count; i++) Assert.Equal(6, picks.Skip(i).Take(6).Distinct().Count());
        }

        [Fact]
        public void Fresh_CopesWithOneOrNoChoice()
        {
            RangePicker p = Picker();
            Assert.Equal("a", p.Fresh(new[] { "a" }, x => x));
            Assert.Equal("a", p.Fresh(new[] { "a" }, x => x));
            Assert.Null(p.Fresh(new string[0], x => x));
        }

        [Fact]
        public void Fresh_SkipsOneChosenByHand()
        {
            RangePicker p = Picker();
            p.Note("a");
            Assert.Equal("b", p.Fresh(new[] { "a", "b" }, x => x));
        }

        [Fact]
        public void ModdedJet_IsOneArmedModdedFighter()
        {
            RangePicker p = Picker();
            for (int i = 0; i < 50; i++)
            {
                List<RangePlane> f = p.Fight(RangeFight.ModdedJet, 3, Planes);
                Assert.Equal(3, f.Count);
                Assert.Single(f.Distinct());
                Assert.True(f[0].Fighter && f[0].modded);
            }
        }

        [Fact]
        public void ModdedJet_FallsBackOnTheGamesOwn() =>
            Assert.Equal("vanilla", Picker().Fight(RangeFight.ModdedJet, 1, Planes.Where(p => !p.modded).ToList()).Single().key);

        [Fact]
        public void Mixed_IsAllDifferentAndNeverOneAlone()
        {
            RangePicker p = Picker();
            Assert.Equal(4, p.Fight(RangeFight.Mixed, 4, Planes).Distinct().Count());
            Assert.Equal(2, p.Fight(RangeFight.Mixed, 1, Planes).Distinct().Count());
        }

        [Fact]
        public void Mixed_RepeatsItsTypesInALargeFight()
        {
            List<RangePlane> many = Enumerable.Range(0, 20).Select(i => P("m" + i, AircraftGroup.Fighters)).ToList();
            List<RangePlane> f = Picker().Fight(RangeFight.Mixed, 16, many);
            Assert.Equal(16, f.Count);
            Assert.Equal(RangePicker.MostTypes, f.Distinct().Count());
        }

        [Fact]
        public void Slots_AreRowsAboutTheMiddle()
        {
            Assert.Equal((0f, 0f), RangePlan.Slot(0, 1, 600f));
            Assert.Equal((-2100f, 0f), RangePlan.Slot(0, 16, 600f));
            Assert.Equal((-2100f, 1200f), RangePlan.Slot(8, 16, 600f));
            Assert.Equal((0f, 1200f), RangePlan.Slot(8, 9, 600f));
            Assert.Equal(16, Enumerable.Range(0, 16).Select(i => RangePlan.Slot(i, 16, 600f)).Distinct().Count());
        }

        [Fact]
        public void Boss_LeadsEscorts()
        {
            List<RangePlane> f = Picker().Fight(RangeFight.Boss, 1, Planes);
            Assert.Equal(RangePicker.WithEscorts, f.Count);
            Assert.True(f[0].Superplane);
            Assert.All(f.Skip(1), e => Assert.True(e.Fighter));
        }

        [Fact]
        public void Intercept_IsABomberOrSupportPlaneWithEscorts()
        {
            List<RangePlane> f = Picker().Fight(RangeFight.Intercept, 4, Planes);
            Assert.Equal(4, f.Count);
            Assert.Contains(f[0].key, new[] { "b1", "c1" });
            Assert.All(f.Skip(1), e => Assert.True(e.Fighter));
        }

        [Fact]
        public void Submarines_ComeOnlyWhenAskedFor()
        {
            RangePicker p = Picker();
            Assert.All(p.Fight(RangeFight.Submarine, 2, Planes), f => Assert.Equal("boat", f.key));
            foreach (RangeFight kind in Enum.GetValues(typeof(RangeFight)))
                for (int i = 0; i < 50 && kind != RangeFight.Submarine; i++)
                    Assert.DoesNotContain(p.Fight(kind, 3, Planes), f => f.group == AircraftGroup.Subs);
        }

        [Fact]
        public void NothingSuitable_IsAnEmptyFight() =>
            Assert.Empty(Picker().Fight(RangeFight.Boss, 2, Planes.Where(p => !p.Superplane).ToList()));

        [Fact]
        public void Entry_FitsTheAircraft()
        {
            Assert.Equal(250f, RangePlan.EntrySpeed(600f));
            Assert.Equal(60f, RangePlan.EntrySpeed(100f), 3);
            Assert.Equal(150f, RangePlan.EntrySpeed(0f));
            Assert.True(RangePlan.EntryDistance(60f) < RangePlan.EntryDistance(250f));
            Assert.Equal(2500f, RangePlan.EntryHeight(100f, 0f, false));
            Assert.Equal(4000f, RangePlan.EntryHeight(100f, 3000f, false));
            Assert.Equal(1500f, RangePlan.EntryHeight(8000f, 500f, true));
            Assert.Equal(700f, RangePlan.EntryHeight(100f, 500f, true));
        }
    }
}
