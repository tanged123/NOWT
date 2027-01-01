using System;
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
        public void A_point_of_the_ground_has_its_place_in_the_picture()
        {
            var v = new TopView(-4f, 4f, -4f, 4f);
            Assert.Equal((0.5f, 0.5f), v.Place(0f, 0f));
            (float x, float y) = v.Place(2f, 2f); // to the right and to the front
            Assert.Equal(0.75f, x, 0.01f);
            Assert.Equal(0.25f, y, 0.01f);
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
        public void A_shared_piece_is_divided_by_where_it_is()
        {
            var v = new TopView(-4f, 4f, -4f, 4f);
            v.Add(Plate(-4f, 4f, -4f, 4f, 0f), Square, (x, z) => x > 2f ? 2 : z > 0f ? 1 : 0);
            Assert.Equal(2, v.PartAt(400, 400));
            Assert.Equal(1, v.PartAt(370, 100));
            Assert.Equal(0, v.PartAt(100, 400));
            Assert.Equal(0, v.PartAt(370, 400));
        }

        [Fact]
        public void Each_part_gets_the_colour_of_its_own_health()
        {
            byte[] p = Two(1f).Paint(new[] { 1f, 0.05f }, 255, 255, 255);
            Assert.Equal(0, Point(p, 64, 64).a); // whole: only its outline
            TopView.Tint(0.05f, out byte r, out byte g, out byte b, out byte opacity);
            Assert.Equal((r, g, b, opacity), Point(p, 192, 64));
        }

        [Fact]
        public void A_lost_part_keeps_its_place_in_a_colour_of_its_own()
        {
            byte[] p = Two(1f).Paint(new[] { 0f, TopView.Lost }, 255, 255, 255);
            Assert.Equal(((byte)0xB3, (byte)0, (byte)0x40, (byte)255), Point(p, 192, 64));
            Assert.NotEqual(Point(p, 64, 64), Point(p, 192, 64));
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
            TopView.Tint(0.9f, out byte red, out byte yellow, out _, out byte faint);
            TopView.Tint(0.25f, out _, out byte orange, out _, out byte strong);
            TopView.Tint(0f, out _, out byte none, out _, out byte full);
            Assert.True(red == 255 && yellow == 255 && yellow > orange && orange > none);
            Assert.True(faint < strong && strong < full);
        }

        [Fact]
        public void Broken_models_do_no_harm()
        {
            var v = new TopView(0f, 0f, 0f, 0f);
            v.Add(new[] { float.NaN, 0f, 0f, 1f, 0f, 1f, 0f, 0f, 1f }, new[] { 0, 1, 2 }, 0);
            v.Add(Plate(-1e9f, 1e9f, -1e9f, 1e9f, 0f), Square, 9999);
            Assert.Equal(TopView.MaxParts - 1, v.PartAt(256, 256));
        }

        [Fact]
        public void The_pieces_of_a_pilots_diagram_fit_together()
        {
            TopView v = Two(1f);
            TopView.Cut lines = v.Outline(), first = v.Filled(0), second = v.Filled(1);
            Assert.Null(v.Filled(2));
            foreach (TopView.Cut c in new[] { lines, first, second }) Assert.Equal(c.Width * c.Height * 4, c.Pixels.Length);
            // each part covers its own ground, at the place its health is painted at
            byte[] hurt = v.Paint(new[] { 1f, 0f }, 255, 255, 255);
            Assert.Equal(255, At(second, 192, 64));
            Assert.Equal(0, At(first, 192, 64));
            Assert.Equal(255, At(first, 64, 64));
            Assert.Equal(255, Point(hurt, 192, 64).a);
            Assert.Equal(0, At(lines, 192, 64)); // the lines leave it open
            Assert.Equal(lines.X, Math.Min(first.X, second.X));
            Assert.Equal(lines.X + lines.Width, Math.Max(first.X + first.Width, second.X + second.Width));
        }

        [Fact]
        public void An_empty_view_has_no_outline()
        {
            var v = new TopView(0f, 1f, 0f, 1f);
            Assert.Null(v.Outline());
        }

        /// <summary>The opacity of a cut at a point of the whole picture, counted from the top left.</summary>
        private static byte At(TopView.Cut c, int x, int fromTop)
        {
            int column = x - c.X, row = TopView.PictureSize - 1 - fromTop - c.Y;
            return column < 0 || row < 0 || column >= c.Width || row >= c.Height ? (byte)0 : c.Pixels[(row * c.Width + column) * 4 + 3];
        }
    }
}
