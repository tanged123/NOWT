using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class BottomLeftLayoutTests
    {
        [Fact]
        public void WeaponsHeight_SelectedOnly_HasNoRule()
        {
            Assert.Equal(BottomLeftLayout.Pad * 2 + BottomLeftLayout.SelectedH, BottomLeftLayout.WeaponsHeight(0));
        }

        [Fact]
        public void WeaponsHeight_GrowsOneRowPerWeapon()
        {
            float one = BottomLeftLayout.WeaponsHeight(1), three = BottomLeftLayout.WeaponsHeight(3);
            Assert.Equal(2 * BottomLeftLayout.RowH, three - one);
            Assert.Equal(BottomLeftLayout.WeaponsHeight(0) + 1f + BottomLeftLayout.RuleGap + BottomLeftLayout.RowH, one);
        }

        [Fact]
        public void SystemsBottom_SitsOnMarginWithoutWeapons()
        {
            Assert.Equal(BottomLeftLayout.Margin, BottomLeftLayout.SystemsBottom(false, 4));
        }

        [Fact]
        public void SystemsBottom_ClearsWeaponsCardByGap()
        {
            Assert.Equal(BottomLeftLayout.Margin + BottomLeftLayout.WeaponsHeight(3) + BottomLeftLayout.GroupGap,
                BottomLeftLayout.SystemsBottom(true, 3));
        }

        [Fact]
        public void CycleOrder_StartsAfterSelectedAndWraps()
        {
            Assert.Equal(new[] { 3, 0, 1 }, BottomLeftLayout.CycleOrder(4, 2));
        }

        [Fact]
        public void CycleOrder_NoSelection_ListsAll()
        {
            Assert.Equal(new[] { 0, 1, 2 }, BottomLeftLayout.CycleOrder(3, -1));
        }

        [Fact]
        public void CycleOrder_Empty()
        {
            Assert.Empty(BottomLeftLayout.CycleOrder(0, 0));
        }
    }
}
