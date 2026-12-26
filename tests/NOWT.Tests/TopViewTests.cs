using Xunit;

namespace NOWT.Tests
{
    public class TopViewTests
    {
        private static readonly int[] Square = { 0, 1, 2, 0, 2, 3 };

        private static float[] Plate(float x0, float x1, float z0, float z1, float y) =>
            new[] { x0, y, z0, x1, y, z0, x1, y, z1, x0, y, z1 };

        /// <summary>A 10 m plate as part 0, with a smaller one as part 1 over (or under) its front right quarter.</summary>
        private static TopView Two(float secondHeight)
        {
            var v = new TopView(-5f, 5f, -5f, 5f);
            v.Add(Plate(-5f, 5f, -5f, 5f, 0f), Square, 0);
            v.Add(Plate(0f, 5f, 0f, 5f, secondHeight), Square, 1);
            v.Finish();
            return v;
        }

        private static (byte r, byte g, byte b, byte a) Point(byte[] picture, int column, int row)
        {
            int at = ((TopView.PictureSize - 1 - row) * TopView.PictureSize + column) * 4; // the bottom row comes first
            return (picture[at], picture[at + 1], picture[at + 2], picture[at + 3]);
        }

        [Fact]
        public void The_front_is_up_and_the_right_is_right()
        {
            TopView v = Two(1f);
            Assert.Equal(1, v.PartAt(384, 128));
            Assert.Equal(0, v.PartAt(128, 128));
            Assert.Equal(0, v.PartAt(384, 384));
        }

        [Fact]
        public void The_highest_part_is_seen() => Assert.Equal(0, Two(-1f).PartAt(384, 128));

        [Fact]
        public void Keeps_its_proportions()
        {
            var v = new TopView(-1f, 1f, -5f, 5f); // long and narrow
            v.Add(Plate(-1f, 1f, -5f, 5f, 0f), Square, 0);
            Assert.Equal(0, v.PartAt(256, 10));
            Assert.Equal(-1, v.PartAt(100, 256));
        }

        [Fact]
        public void Each_part_gets_the_colour_of_its_own_health()
        {
            byte[] p = Two(1f).Paint(new[] { 1f, 0.05f }, 255, 255, 255);
            TopView.Fill(1f, out byte r, out byte g, out byte b);
            Assert.Equal((r, g, b, (byte)255), Point(p, 64, 64));
            TopView.Fill(0.05f, out r, out g, out b);
            Assert.Equal((r, g, b, (byte)255), Point(p, 192, 64));
        }

        [Fact]
        public void A_lost_part_is_empty_inside_a_broken_outline()
        {
            byte[] p = Two(1f).Paint(new[] { 1f, TopView.Lost }, 255, 255, 255);
            Assert.Equal(0, Point(p, 192, 64).a);
            int drawn = 0, open = 0;
            for (int column = 140; column < 240; column++)
                if (Point(p, column, 1).a > 0) drawn++; else open++;
            Assert.True(drawn > 20 && open > 20, $"{drawn} drawn, {open} open");
        }

        [Fact]
        public void A_part_without_a_health_counts_as_whole()
        {
            byte[] p = Two(1f).Paint(new[] { 1f }, 255, 255, 255);
            Assert.Equal(Point(p, 64, 64), Point(p, 192, 64));
        }

        [Fact]
        public void Damage_goes_from_yellow_to_red()
        {
            TopView.Fill(0.9f, out _, out byte yellow, out _);
            TopView.Fill(0.45f, out _, out byte orange, out _);
            TopView.Fill(0f, out byte red, out byte low, out _);
            Assert.True(yellow > orange && orange > low);
            Assert.True(red > 2 * low);
        }

        [Fact]
        public void Broken_models_do_no_harm()
        {
            var v = new TopView(0f, 0f, 0f, 0f);
            v.Add(new[] { float.NaN, 0f, 0f, 1f, 0f, 1f, 0f, 0f, 1f }, new[] { 0, 1, 2 }, 0);
            v.Add(Plate(-1e9f, 1e9f, -1e9f, 1e9f, 0f), Square, 9999);
            Assert.Equal(TopView.MaxParts - 1, v.PartAt(256, 256));
        }
    }
}
