using Xunit;

namespace NOWT.Tests
{
    public class CommandShapeTests
    {
        private static readonly float SixOrders = CommandShape.Foot(6, 0f);

        [Fact]
        public void A_tank_gets_a_narrower_bar_than_a_jet()
        {
            CommandShape tank = CommandShape.One(new[] { 96f, 110f, 230f }, 1, 230f, SixOrders);
            CommandShape jet = CommandShape.One(new[] { 104f, 104f, 84f, 80f, 80f, 220f }, 4, 270f, CommandShape.Foot(6, CommandShape.SlotW));
            Assert.True(tank.W < jet.W);
            Assert.Equal(tank.H, jet.H); // the bar doesn't change its height from one to the other
        }

        [Theory]
        [InlineData(1, 100f)]
        [InlineData(4, 300f)]
        [InlineData(0, 0f)]
        public void The_columns_follow_each_other_and_end_at_the_margin(int guns, float gunsW)
        {
            CommandShape s = CommandShape.One(new[] { 96f, 110f, 230f }, guns, gunsW, SixOrders);
            Assert.Equal(CommandShape.X0, s.CellX(0));
            for (int i = 0; i < 2; i++) Assert.Equal(s.CellX(i) + s.CellW(i) + CommandShape.Gap, s.CellX(i + 1));
            Assert.Equal(s.HeadEnd, s.CellX(2) + s.CellW(2), 3);
            Assert.True(s.CellW(2) >= 230f);
            if (guns > 0) Assert.Equal(s.Right, s.GunX + gunsW, 3);
            else Assert.Equal(s.Right, s.HeadEnd);
        }

        [Fact]
        public void The_orders_always_fit()
        {
            float foot = CommandShape.Foot(6, CommandShape.SlotW);
            Assert.True(CommandShape.One(new[] { 110f }, 0, 0f, foot).Right - CommandShape.X0 >= foot);
            Assert.True(CommandShape.Several(1, foot).Right - CommandShape.X0 >= foot);
            Assert.True(CommandShape.Store(false, foot).Right - CommandShape.X0 >= foot);
        }

        [Fact]
        public void An_armed_depot_has_room_for_a_stock_and_its_buttons()
        {
            CommandShape armed = CommandShape.One(new[] { 108f, 230f }, 3, 200f, CommandShape.Foot(1, CommandShape.SlotW), lines: true);
            Assert.True(armed.Right - CommandShape.X0 >= CommandShape.LineW);
            CommandShape store = CommandShape.Store(true, 0f);
            Assert.True(store.Right - CommandShape.StoreX >= CommandShape.LineW);
        }

        [Fact]
        public void Many_weapons_make_it_higher()
        {
            float low = CommandShape.One(new[] { 96f }, 4, 200f, 0f).FootY;
            CommandShape ship = CommandShape.One(new[] { 96f }, 6, 200f, 0f);
            Assert.True(ship.FootY > low);
            Assert.True(ship.FootY >= CommandShape.GunY + 6 * CommandShape.GunRow);
        }

        [Theory]
        [InlineData(1, 1, 1)]
        [InlineData(3, 3, 1)]
        [InlineData(8, 4, 2)]
        public void Cards_stand_side_by_side_above_the_orders(int cards, int columns, int lines)
        {
            CommandShape s = CommandShape.Several(cards, SixOrders);
            Assert.Equal(columns, s.Columns);
            Assert.True(CommandShape.X0 + columns * s.CardW + (columns - 1) * CommandShape.ButtonGap <= s.Right + 0.01f);
            Assert.True(CommandShape.CardY + lines * (CommandShape.CardH + CommandShape.CardGap) <= s.FootY);
        }

        [Fact]
        public void A_foot_without_orders_needs_no_room() => Assert.Equal(0f, CommandShape.Foot(0, 0f));
    }
}
