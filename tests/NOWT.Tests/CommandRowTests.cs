using System;
using System.Collections.Generic;
using Xunit;

namespace NOWT.Tests
{
    public class CommandRowTests
    {
        private static object[] Raw(string kind = "button", string place = "order", float value = 0f, float min = 0f, float max = 0f) =>
            new object[] { kind, place, "stop", "STOP", true, false, "Cancels every order.", value, min, max, null };

        private static CommandRow Row(CommandKind kind, float value = 0f, float max = 0f) => new CommandRow { Kind = kind, Value = value, Max = max };

        [Fact]
        public void A_row_is_read_as_the_mod_hands_it_over()
        {
            CommandRow r = CommandRow.From(Raw("slider", "slot", 3000f, 0f, 12000f));
            Assert.Equal(CommandKind.Slider, r.Kind);
            Assert.Equal(CommandPlace.Slot, r.Place);
            Assert.Equal("stop", r.Key);
            Assert.True(r.Enabled);
            Assert.Equal("", r.Text);
            Assert.Equal(0.25f, r.Share);
        }

        [Theory]
        [InlineData("gauge", "order")]
        [InlineData("button", "roof")]
        public void What_a_newer_mod_adds_is_left_out(string kind, string place) => Assert.Null(CommandRow.From(Raw(kind, place)));

        [Fact]
        public void A_slider_may_say_where_the_unit_is_now()
        {
            Assert.True(float.IsNaN(CommandRow.From(Raw("slider", "slot", 0.5f, 0f, 1f)).Now));
            var longer = new List<object>(Raw("slider", "slot", 0.5f, 0f, 1f)) { 0.3f };
            Assert.Equal(0.3f, CommandRow.From(longer.ToArray()).Now);
        }

        [Fact]
        public void A_row_that_is_too_short_is_refused() => Assert.Throws<FormatException>(() => CommandRow.From(new object[] { "button" }));

        [Fact]
        public void The_share_stays_within_its_ends()
        {
            Assert.Equal(1f, CommandRow.From(Raw(value: 9f, max: 4f)).Share);
            Assert.Equal(0f, CommandRow.From(Raw(value: 9f)).Share);
        }

        [Fact]
        public void Ammunition_counts_each_weapon_alike()
        {
            var rows = new List<CommandRow> { Row(CommandKind.Weapon, 1000f, 1000f), Row(CommandKind.Weapon, 0f, 2f), Row(CommandKind.Button) };
            Assert.Equal(0.5f, CommandRow.Ammunition(rows));
            Assert.Equal(-1f, CommandRow.Ammunition(new List<CommandRow>()));
        }

        [Fact]
        public void Buttons_follow_their_stock_and_wrap_when_the_line_is_full()
        {
            var rows = new List<CommandRow> { Row(CommandKind.Stock), Row(CommandKind.Button), Row(CommandKind.Button), Row(CommandKind.Stock), Row(CommandKind.Button) };
            var spots = new List<CommandLayout.Spot>();
            int lines = CommandLayout.Flow(rows, new List<float> { 400f, 100f, 100f, 400f, 100f }, 600f, 10f, spots);
            Assert.Equal(3, lines);
            Assert.Equal(new[] { 0, 0, 1, 2, 2 }, spots.ConvertAll(s => s.Line));
            Assert.Equal(new[] { 0f, 410f, 0f, 0f, 410f }, spots.ConvertAll(s => s.X));
        }

        [Fact]
        public void Nothing_takes_no_line() =>
            Assert.Equal(0, CommandLayout.Flow(new List<CommandRow>(), new List<float>(), 600f, 10f, new List<CommandLayout.Spot>()));

        [Theory]
        [InlineData(0f, 2580f, 0f, 1f)]      // an open ultrawide screen: the middle
        [InlineData(771f, 2580f, 237f, 1f)]  // beside a window
        [InlineData(700f, 1920f, 350f, 1192f / 1484f)] // a 16:9 screen with a window: smaller
        [InlineData(1800f, 1920f, 0f, 1f)]   // no room at all: over the window
        public void The_bar_goes_where_there_is_room(float left, float right, float offset, float scale)
        {
            CommandLayout.Fit(left, right, right, 1484f, 14f, out float o, out float s);
            Assert.Equal(offset, o, 2);
            Assert.Equal(scale, s, 3);
        }

        [Theory]
        [InlineData(5, 8, 5)]
        [InlineData(8, 8, 8)]
        [InlineData(9, 8, 7)]
        public void The_last_place_is_kept_for_the_rest(int count, int places, int shown) => Assert.Equal(shown, CommandLayout.Shown(count, places));
    }
}
