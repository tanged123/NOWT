using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class RangePlanTests
    {
        [Theory]
        [InlineData("TR_land_15_MBT", "land")]
        [InlineData("TR_2082_1_Ship", "2082")]
        [InlineData("TR_land", null)]
        [InlineData("TR__1", null)]
        [InlineData("Carrier_land_1", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        public void AreaOf_ReadsTheNamePart(string name, string area) => Assert.Equal(area, RangePlan.AreaOf(name));

        [Theory]
        [InlineData("Modpack Test Range", true)]
        [InlineData("Modpack Test Range Kaizen", true)]
        [InlineData("Modpack Test Ranger", false)]
        [InlineData("Modpack Test RTS", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsRange_KnowsTheRangeOnEveryMap(string mission, bool range) => Assert.Equal(range, RangePlan.IsRange(mission));

        [Fact]
        public void AirStart_IsAPlaceOnTheMissionsOwnMap()
        {
            Assert.Equal((45000f, 0f, 160f), RangePlan.AirStart("Modpack Test Range"));
            Assert.Equal((4000f, 18000f, 242f), RangePlan.AirStart("Modpack Test Range Kaizen"));
        }

        [Fact]
        public void Area_ThatStartsEmptyFillsWhenYouComeNear()
        {
            var a = new RangeArea(cleared: true);
            Assert.Equal(RangeArea.Change.None, a.Step(25000f, 10f));
            Assert.True(a.Cleared);
            Assert.Equal(RangeArea.Change.Return, a.Step(17000f, 20f));
            Assert.False(a.Cleared);
        }

        [Fact]
        public void SideOffset_SpreadsOpponentsAboutTheLine()
        {
            Assert.Equal(0f, RangePlan.SideOffset(0, 1, 500f));
            Assert.Equal(-250f, RangePlan.SideOffset(0, 2, 500f));
            Assert.Equal(250f, RangePlan.SideOffset(1, 2, 500f));
        }

        [Fact]
        public void Area_ClearsOnlyAfterAWhileFarAway()
        {
            var a = new RangeArea();
            Assert.Equal(RangeArea.Change.None, a.Step(40000f, 100f));
            Assert.Equal(RangeArea.Change.None, a.Step(40000f, 119f));
            Assert.Equal(RangeArea.Change.Clear, a.Step(40000f, 120f));
            Assert.True(a.Cleared);
            Assert.Equal(RangeArea.Change.None, a.Step(40000f, 200f));
        }

        [Fact]
        public void Area_ComingBackInRangeStartsTheWaitAgain()
        {
            var a = new RangeArea();
            a.Step(40000f, 100f);
            a.Step(25000f, 110f);
            Assert.Equal(RangeArea.Change.None, a.Step(40000f, 121f));
        }

        [Fact]
        public void Area_ReturnsWhenYouAreNear()
        {
            var a = new RangeArea();
            a.Step(40000f, 0f);
            a.Step(40000f, 20f);
            Assert.Equal(RangeArea.Change.None, a.Step(20000f, 30f));
            Assert.Equal(RangeArea.Change.Return, a.Step(17000f, 40f));
            Assert.False(a.Cleared);
        }

        [Fact]
        public void Area_StaysAsItIsWhileYouAreNotFlying()
        {
            var a = new RangeArea();
            a.Step(40000f, 0f);
            Assert.Equal(RangeArea.Change.None, a.Step(null, 30f));
            Assert.Equal(RangeArea.Change.None, a.Step(40000f, 31f));
        }

        [Fact]
        public void AirStart_JetsHigh_HelicoptersLow()
        {
            Assert.Equal(3000f, RangePlan.EntryHeight(RangePlan.AirStartHeight, 10f, false));
            Assert.Equal(1010f, RangePlan.EntryHeight(RangePlan.AirStartHeight, 10f, true));
        }

        [Fact]
        public void Respawn_WaitsFromTheMomentItDied()
        {
            var r = new RangeRespawn();
            Assert.False(r.Due(true, true, 0f));
            Assert.False(r.Due(false, true, 100f));
            Assert.False(r.Due(false, true, 99f + RangePlan.RespawnSeconds));
            Assert.True(r.Due(false, true, 100f + RangePlan.RespawnSeconds));
        }

        [Fact]
        public void Respawn_OffKeepsItDown_UnlessAskedForAtOnce()
        {
            var r = new RangeRespawn();
            r.Due(false, false, 0f);
            Assert.False(r.Due(false, false, 1000f));
            r.AtOnce();
            Assert.True(r.Due(false, false, 1000f));
            Assert.False(r.Due(true, false, 1001f)); // back: the request is used up
            Assert.False(r.Due(false, false, 1002f));
        }
    }
}
