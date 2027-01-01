using Xunit;

namespace NOWT.Tests
{
    public class FreshRowsTests
    {
        private static readonly string[] Two = { "1 STRIKE  HUNT", "RELOADS 0" };

        [Fact]
        public void Shows_what_was_sent_until_it_is_old()
        {
            var rows = new FreshRows();
            rows.Set(Two, new[] { false, true }, 10f);
            Assert.Equal(2, rows.Count(10.5f, 9));
            Assert.Equal("RELOADS 0", rows.Text(1));
            Assert.False(rows.Warns(0));
            Assert.True(rows.Warns(1));
            Assert.Equal(0, rows.Count(11.5f, 9));
        }

        [Fact]
        public void Nothing_before_the_first_lines_and_after_empty_ones()
        {
            var rows = new FreshRows();
            Assert.Equal(0, rows.Count(0f, 9));
            rows.Set(null, null, 5f);
            Assert.Equal(0, rows.Count(5f, 9));
        }

        [Fact]
        public void Keeps_to_the_room_and_to_missing_warnings()
        {
            var rows = new FreshRows();
            rows.Set(Two, new bool[0], 5f);
            Assert.Equal(1, rows.Count(5f, 1));
            Assert.False(rows.Warns(1));
        }
    }
}
