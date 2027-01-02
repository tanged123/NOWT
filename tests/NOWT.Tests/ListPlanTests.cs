using System.Collections.Generic;
using System.Linq;
using NOWT;
using Xunit;
using Kind = NOWT.ListFilter.Kind;

namespace NOWT.Tests
{
    public class ListPlanTests
    {
        private static ListEntry E(string name, int group, float strength, string nation = "US", string family = null, float price = 0f) =>
            new ListEntry
            {
                name = name, group = group, strength = strength, price = price, family = family,
                tags = AircraftTags.Read(new[] { "Elite", "", nation }), words = new[] { name, nation, null }
            };

        private static readonly ListEntry Hog = E("A-10E", 1, 2, price: 40f), Frogfoot = E("Su-25", 1, 1, "Russia", price: 50f),
            Vortex = E("FS-20", 0, 3, "Boscali", "FS-20"), VortexC = E("FS-20C", 0, 1, "Boscali", "FS-20"), Felon = E("Su-57", 0, 4, "Russia"),
            Shrike = E("F-99", 0, 1, "Boscali");
        private static readonly ListEntry[] All = { Hog, Frogfoot, Vortex, VortexC, Felon, Shrike };

        private static int Nation(string name) => AircraftTags.Read(new[] { "", "", name }).Nation;
        private static string Names(IEnumerable<ListEntry> of) => string.Join(" ", of.Select(e => e.name));
        /// <summary>"[1" is a caption, "*4" a family of four, "*4:" an open one, "-" stands before its versions.</summary>
        private static string Lines(ListFilter f, bool sections = false, ListEntry opened = null) =>
            string.Join(" ", ListPlan.Lines(ListPlan.Listed(All, f, ListOrder.Strength), f, sections, opened).Select(l =>
                l.entry == null ? $"[{l.section}" : (l.version ? "-" : "") + l.entry.name + (l.count > 1 ? "*" + l.count : "") + (l.open ? ":" : "")));

        [Fact]
        public void Order_IsByGroup_AndAFamilyStandsWhereItsFirstDoes()
        {
            var f = new ListFilter();
            Assert.Equal("F-99 FS-20 FS-20C Su-57 Su-25 A-10E", Names(ListPlan.Listed(All, f, ListOrder.Strength)));
            Assert.EndsWith("A-10E Su-25", Names(ListPlan.Listed(All, f, ListOrder.Price)));
            Assert.EndsWith("A-10E Su-25", Names(ListPlan.Listed(All, f, ListOrder.Name)));
        }

        [Fact]
        public void EveryGroup_StandsUnderItsName() => Assert.Equal("[0 F-99 FS-20*2 Su-57 [1 Su-25 A-10E", Lines(new ListFilter()));

        [Fact]
        public void Family_IsOneItem()
        {
            var f = new ListFilter();
            f.ShowGroup(0);
            Assert.Equal("F-99 FS-20*2 Su-57", Lines(f));
            Assert.True(ListPlan.Same(Vortex, VortexC));
            Assert.True(ListPlan.Same(Shrike, Shrike));
            Assert.False(ListPlan.Same(Shrike, Felon)); // neither has a family
            Assert.False(ListPlan.Same(Vortex, null));
        }

        [Fact]
        public void OpenFamily_HasItsVersionsUnderIt()
        {
            var f = new ListFilter();
            const string open = "[0 F-99 FS-20*2: -FS-20 -FS-20C Su-57 [1 Su-25 A-10E";
            Assert.Equal(open, Lines(f, opened: Vortex));
            Assert.Equal(open, Lines(f, opened: VortexC)); // any member opens it
            Assert.Equal(Lines(f), Lines(f, opened: Shrike)); // nothing to open
        }

        [Fact]
        public void OpenFamily_WithOneMatch_IsThatVersionAlone()
        {
            var f = new ListFilter();
            f.Search("fs-20c");
            Assert.Equal("[0 FS-20C", Lines(f, opened: Vortex));
        }

        [Fact]
        public void OneGroup_HasCaptionsForItsRanks_WhenAsked()
        {
            var f = new ListFilter();
            f.ShowGroup(1);
            Assert.Equal("Su-25 A-10E", Lines(f));
            Assert.Equal("[1 Su-25 [2 A-10E", Lines(f, sections: true));
        }

        [Fact]
        public void Widen_DropsAllButTheGroup()
        {
            var f = new ListFilter();
            f.ShowGroup(1);
            f.Toggle(Kind.Nation, Nation("Russia"));
            Assert.True(f.Narrowed);
            Assert.Equal("Su-25", Lines(f));
            f.Search("a-10");
            f.Widen();
            Assert.False(f.Narrowed);
            Assert.Equal(1, f.Group);
            f.Toggle(Kind.Nation, 1);
            f.Clear(Kind.Nation);
            Assert.False(f.Narrowed);
        }

        [Fact]
        public void Search_LooksThroughEveryGroup_AndGivesThePickedOneBack()
        {
            var f = new ListFilter();
            f.ShowGroup(1);
            f.Search(" russ");
            Assert.Equal("[0 Su-57 [1 Su-25", Lines(f));
            f.Search("russia");
            f.Search("");
            Assert.Equal(1, f.Group);

            f.Search("su");
            f.ShowGroup(0); // picked while searching
            Assert.Equal("Su-57", Lines(f));
            f.Search("");
            Assert.Equal(0, f.Group);
        }

        [Fact]
        public void Kinds_AllHaveToPass_AnyValueWithinOne()
        {
            var f = new ListFilter();
            Assert.False(f.Any);
            f.Toggle(Kind.Nation, Nation("Russia"));
            f.Toggle(Kind.Nation, Nation("US"));
            Assert.Equal("Su-57 Su-25 A-10E", Names(ListPlan.Listed(All, f, ListOrder.Strength)));
            Assert.True(f.Passes(Shrike, Kind.Nation)); // what choosing its nation too would show
            f.Toggle(Kind.Rank, 4);
            f.Toggle(Kind.Nation, Nation("Russia")); // off again
            Assert.Empty(ListPlan.Listed(All, f, ListOrder.Strength));
            f.Clear();
            Assert.False(f.Any);
            Assert.Equal(All.Length, ListPlan.Listed(All, f, ListOrder.Strength).Count);
        }

        [Fact]
        public void OnlyAvailable_LeavesOutTheRest_UntilTheFiltersAreCleared()
        {
            ListEntry own = E("FS-20", 0, 3, "Boscali", "FS-20"), locked = E("FS-20C", 0, 1, "Boscali", "FS-20"), other = E("Su-25", 1, 1, "Russia");
            locked.available = other.available = false;
            ListEntry[] all = { own, locked, other };
            var f = new ListFilter();
            Assert.Equal(3, ListPlan.Listed(all, f, ListOrder.Strength).Count);

            f.OnlyAvailable = true;
            Assert.True(f.Narrowed);
            Assert.Equal("FS-20", Names(ListPlan.Listed(all, f, ListOrder.Strength))); // the family's other version is gone too
            Assert.Equal(new[] { 1, 0 }, ListPlan.GroupCounts(all, f, 2));

            f.Widen();
            Assert.False(f.OnlyAvailable);
            Assert.False(f.Narrowed);
        }

        [Fact]
        public void Ranks_AreAFilterOfTheirOwn()
        {
            var f = new ListFilter();
            f.Toggle(Kind.Rank, 4);
            Assert.True(f.Passes(new ListEntry { rank = 4 }));
            Assert.False(f.Passes(new ListEntry { rank = 5 }));
            Assert.False(f.Passes(new ListEntry()));
        }

        [Fact]
        public void GroupCounts_CountAFamilyOnce_AndIgnoreThePickedGroup()
        {
            var f = new ListFilter();
            f.ShowGroup(1);
            Assert.Equal(new[] { 3, 2, 0 }, ListPlan.GroupCounts(All, f, 3));
            f.Search("russia");
            Assert.Equal(new[] { 1, 1, 0 }, ListPlan.GroupCounts(All, f, 3));
        }

        /// <summary>A carrier (group 0) with a gun (group 1) and a missile version (group 1), among others of both groups.</summary>
        private static List<ListEntry> Vehicles()
        {
            var all = new List<ListEntry> { E("AFV8 SAM", 1, 0, price: 9f), E("Abrams", 0, 0, price: 10f), E("Zulu", 1, 0, price: 1f), E("AFV8 AA", 1, 0, price: 7f), E("AFV8 APC", 0, 0, price: 5f) };
            UnitFamilies.Arrange(all, e => e.name.StartsWith("AFV8") ? new FamilyPlace("AFV8", "", e.name == "AFV8 APC" ? 0 : e.name == "AFV8 AA" ? 1 : 2) : default);
            return all;
        }

        private static string Show(List<ListEntry> all, ListFilter f, ListEntry opened = null, ListOrder order = ListOrder.Name) =>
            string.Join(" ", ListPlan.Lines(ListPlan.Listed(all, f, order), f, false, opened).Select(l =>
                l.entry == null ? $"[{l.section}" : (l.version ? "-" + l.entry.version : l.count > 1 ? l.entry.title + "*" + l.count : l.entry.name.Replace(' ', '_')) + (l.open ? ":" : "")));

        [Fact]
        public void FamilyAcrossGroups_StandsOnceUnderItsHome_WithAllItsVersions()
        {
            List<ListEntry> all = Vehicles();
            Assert.Equal("[0 Abrams AFV8*3 [1 Zulu", Show(all, new ListFilter()));
            Assert.Equal("[0 Abrams AFV8*3: -APC -AA -SAM [1 Zulu", Show(all, new ListFilter(), all.Find(e => e.name == "AFV8 SAM")));
            Assert.Equal("[0 AFV8*3 Abrams [1 Zulu", Show(all, new ListFilter(), order: ListOrder.Price));
        }

        [Fact]
        public void FamilyAcrossGroups_HoldsOnlyThePickedGroups()
        {
            List<ListEntry> all = Vehicles();
            var f = new ListFilter();
            f.ShowGroup(1);
            Assert.Equal("AFV8*2 Zulu", Show(all, f));
            f.ShowGroup(0);
            Assert.Equal("Abrams AFV8_APC", Show(all, f)); // alone, so a unit with its full name
            Assert.Equal(new[] { 2, 2 }, ListPlan.GroupCounts(all, f, 2));
        }

        [Fact]
        public void Search_OpensWhatItFinds_AndALoneVersionStandsUnderItsOwnGroup()
        {
            List<ListEntry> all = Vehicles();
            var f = new ListFilter();
            f.Search("AFV8 A");
            Assert.Equal("[0 AFV8*2: -APC -AA", Show(all, f));
            f.Search("SAM");
            Assert.Equal("[1 AFV8_SAM", Show(all, f));
        }

        [Fact]
        public void Prices_SpanWhatIsListedOfAFamily()
        {
            List<ListEntry> all = Vehicles();
            Assert.Equal((5f, 9f), ListPlan.Prices(all, all.Find(e => e.name == "AFV8 AA")));
            Assert.Equal((10f, 10f), ListPlan.Prices(all, all.Find(e => e.name == "Abrams")));
        }

        [Theory]
        [InlineData("GROUND AND SHIPS", "Ground and ships")]
        [InlineData("SAM", "SAM")]
        [InlineData("AA GUNS", "AA guns")]
        [InlineData("ANTI-AIR", "Anti-air")]
        public void Plain_ReadsAsASentence(string heading, string plain) => Assert.Equal(plain, ListPlan.Plain(heading));

        [Fact]
        public void Whole_IsFalseForWhatTheEdgeCuts()
        {
            Assert.True(ListPlan.Whole(100f, 150f, 100f, 200f));
            Assert.False(ListPlan.Whole(90f, 140f, 100f, 200f));
            Assert.False(ListPlan.Whole(260f, 310f, 100f, 200f));
        }
    }
}
