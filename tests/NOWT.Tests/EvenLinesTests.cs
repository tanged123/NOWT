using System;
using Xunit;

namespace NOWT.Tests
{
    public class EvenLinesTests
    {
        /// <summary>A square outline, its lines this wide and bright, at a tenth of the picture from each side.</summary>
        private static byte[] Square(int size, int line, byte light, bool onBlack)
        {
            var rgba = new byte[size * size * 4];
            int from = size / 10, to = size - size / 10;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool inside = x >= from && x < to && y >= from && y < to;
                    bool core = x >= from + line && x < to - line && y >= from + line && y < to - line;
                    int i = (y * size + x) * 4;
                    bool on = inside && !core;
                    rgba[i] = rgba[i + 1] = rgba[i + 2] = onBlack ? (on ? light : (byte)0) : (byte)255;
                    rgba[i + 3] = onBlack ? (byte)255 : (on ? light : (byte)0);
                }
            return rgba;
        }

        /// <summary>How much light a cut through the middle of the left line has, in points of a drawing 504 wide.</summary>
        private static float Line(byte[] rgba, int width, int height, int channel)
        {
            float sum = 0;
            for (int x = 0; x < width / 2; x++) sum += rgba[(height / 2 * width + x) * 4 + channel] / 255f;
            return sum * EvenLines.Longest / (width * 0.8f);
        }

        [Theory]
        [InlineData(1280, 2, 120, true)]
        [InlineData(1280, 6, 255, true)]
        [InlineData(1280, 3, 90, false)]
        [InlineData(640, 1, 255, false)]
        [InlineData(320, 1, 140, true)]
        public void Drawings_of_any_size_and_strength_get_about_the_same_lines(int size, int line, byte light, bool onBlack)
        {
            byte[] made = EvenLines.Redraw(Square(size, line, light, onBlack), size, size, out int w, out int h);
            Assert.InRange(Line(made, w, h, onBlack ? 0 : 3), 1.4f, 3.6f);
        }

        [Fact]
        public void The_ground_stays_as_it_was()
        {
            byte[] black = EvenLines.Redraw(Square(640, 2, 200, true), 640, 640, out _, out _);
            Assert.Equal(new byte[] { 0, 0, 0, 255 }, black[..4]);
            byte[] clear = EvenLines.Redraw(Square(640, 2, 200, false), 640, 640, out _, out _);
            Assert.Equal(new byte[] { 255, 255, 255, 0 }, clear[..4]);
        }

        [Fact]
        public void The_drawing_keeps_its_place()
        {
            byte[] made = EvenLines.Redraw(Square(1280, 4, 200, true), 1280, 1280, out int w, out int h);
            Assert.Equal(w, h);
            int first = 0;
            while (made[(h / 2 * w + first) * 4] < 128) first++;
            Assert.InRange(first / (float)w, 0.095f, 0.105f);
        }

        [Fact]
        public void A_small_drawing_is_not_made_larger()
        {
            EvenLines.Redraw(Square(256, 1, 200, true), 256, 256, out int w, out int h);
            Assert.Equal((256, 256), (w, h));
        }

        [Fact]
        public void An_empty_picture_gives_nothing() => Assert.Null(EvenLines.Redraw(new byte[16 * 16 * 4], 16, 16, out _, out _));
    }
}
