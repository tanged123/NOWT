using System;
using Xunit;

namespace NOWT.Tests
{
    public class PartLinesTests
    {
        private const int Size = 400;

        /// <summary>A bright square outline 3 wide from 40 to 360, with this fill inside and ground outside.</summary>
        private static byte[] Square(byte fill, bool onBlack = true, bool cross = false)
        {
            var rgba = new byte[Size * Size * 4];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    bool inside = x >= 40 && x < 360 && y >= 40 && y < 360;
                    bool rim = inside && (x < 43 || x >= 357 || y < 43 || y >= 357);
                    bool line = cross && inside && (Math.Abs(x - 200) < 3 || Math.Abs(y - 200) < 3);
                    byte v = rim || line ? (byte)255 : inside ? fill : (byte)0;
                    int i = (y * Size + x) * 4;
                    rgba[i] = rgba[i + 1] = rgba[i + 2] = onBlack ? v : (byte)255;
                    rgba[i + 3] = onBlack ? (byte)255 : v;
                }
            return rgba;
        }

        /// <summary>A filled picture over the damage picture from (x0, y0) to (x1, y1), both 0 to 1.</summary>
        private static PartLines.Part Box(float x0, float y0, float x1, float y1)
        {
            var lit = new bool[64 * 64];
            Array.Fill(lit, true);
            return new PartLines.Part
            {
                Lit = lit, Width = 64, Height = 64,
                Ux = 1f / (x1 - x0), Uy = 0f, U0 = -x0 / (x1 - x0), Vx = 0f, Vy = 1f / (y1 - y0), V0 = -y0 / (y1 - y0),
            };
        }

        private static int At(byte[] rgba, int width, int x, int y, int channel = 0) => rgba[(y * width + x) * 4 + channel];

        [Theory]
        [InlineData(0, true)]
        [InlineData(64, true)]
        [InlineData(64, false)]
        [InlineData(255, true)]
        public void An_outline_is_empty_whatever_its_fill(byte fill, bool onBlack) =>
            Assert.True(PartLines.Empty(Square(fill, onBlack), Size, Size));

        [Fact]
        public void A_picture_with_lines_inside_is_left_alone() => Assert.False(PartLines.Empty(Square(0, cross: true), Size, Size));

        [Fact]
        public void A_black_picture_is_left_alone()
        {
            Assert.False(PartLines.Empty(new byte[Size * Size * 4], Size, Size));
            Assert.Null(PartLines.Draw(new byte[Size * Size * 4], Size, Size, new PartLines.Part[0], out _, out _));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void The_seam_between_two_parts_is_drawn_and_the_fill_goes(bool onBlack)
        {
            int channel = onBlack ? 0 : 3;
            byte[] made = PartLines.Draw(Square(64, onBlack), Size, Size, new[] { Box(0f, 0f, 0.5f, 1f), Box(0.5f, 0f, 1f, 1f) }, out int w, out int h);
            Assert.Equal((Size, Size), (w, h));
            Assert.True(Math.Max(At(made, w, 199, 120, channel), At(made, w, 200, 120, channel)) > 150);
            Assert.True(At(made, w, 40, 120, channel) > 150);
            Assert.Equal(0, At(made, w, 120, 120, channel));
            Assert.Equal(0, At(made, w, 20, 120, channel));
        }

        [Fact]
        public void A_small_part_shows_on_a_large_one_whichever_comes_first()
        {
            PartLines.Part small = Box(0.4f, 0.4f, 0.6f, 0.6f), large = Box(0f, 0f, 1f, 1f);
            byte[] first = PartLines.Draw(Square(64), Size, Size, new[] { small, large }, out int w, out _);
            byte[] last = PartLines.Draw(Square(64), Size, Size, new[] { large, small }, out _, out _);
            Assert.Equal(first, last);
            Assert.True(Math.Max(At(first, w, 159, 200), At(first, w, 160, 200)) > 150);
        }

        [Fact]
        public void Parts_that_cover_little_of_the_aircraft_give_the_outline_alone()
        {
            byte[] made = PartLines.Draw(Square(64), Size, Size, new[] { Box(0.1f, 0.1f, 0.3f, 0.3f) }, out int w, out _);
            Assert.True(At(made, w, 40, 200) > 150);
            for (int x = 60; x < 340; x++) Assert.Equal(0, At(made, w, x, 80));
        }

        [Fact]
        public void A_narrow_gap_between_parts_becomes_one_seam()
        {
            byte[] made = PartLines.Draw(Square(64), Size, Size, new[] { Box(0f, 0f, 0.49f, 1f), Box(0.51f, 0f, 1f, 1f) }, out int w, out _);
            int lines = 0;
            for (int x = 60; x < 340; x++) if (At(made, w, x, 120) > 100 && At(made, w, x - 1, 120) <= 100) lines++;
            Assert.Equal(1, lines);
        }
    }
}
