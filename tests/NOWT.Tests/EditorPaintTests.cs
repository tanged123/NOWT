using Xunit;

namespace NOWT.Tests
{
    public class EditorPaintTests
    {
        private static EditorPlate Plate(string sprite, float grey, float a = 1f, EditorPart of = EditorPart.None, EditorPart inside = EditorPart.None) =>
            new EditorPlate { sprite = sprite, r = grey, g = grey, b = grey, a = a, of = of, inside = inside };

        [Fact]
        public void A_window_gets_one_panel_and_loses_the_boxes_in_it()
        {
            EditorPlate p = Plate("Background", 0.38f, 0.9f);
            Assert.Equal(PlateLook.Panel, EditorPaint.Plate(p));
            p.onPanel = true;
            Assert.Equal(PlateLook.Clear, EditorPaint.Plate(p));
            Assert.Equal(PlateLook.Clear, EditorPaint.Plate(Plate("outline", 0.3f)));
        }

        [Fact]
        public void What_dims_the_screen_or_is_a_picture_stays()
        {
            EditorPlate shade = Plate(null, 0f, 0.6f);
            shade.stretched = true;
            Assert.Equal(PlateLook.Keep, EditorPaint.Plate(shade));
            Assert.Equal(PlateLook.Keep, EditorPaint.Plate(Plate("tankIcon", 1f)));
            Assert.Equal(PlateLook.Keep, EditorPaint.Plate(Plate(null, 1f))); // where a mission's picture comes
            EditorPlate p = Plate("Background", 0.1f, 0.8f); // a popup's shade over the whole screen
            p.stretched = true;
            Assert.Equal(PlateLook.Clear, EditorPaint.Plate(p));
        }

        [Fact]
        public void A_control_keeps_a_plate_on_a_panel_too()
        {
            foreach ((EditorPart of, PlateLook look) in new[]
            {
                (EditorPart.Button, PlateLook.Button), (EditorPart.Toggle, PlateLook.Button), (EditorPart.Field, PlateLook.Field),
                (EditorPart.Dropdown, PlateLook.Field), (EditorPart.Slider, PlateLook.Knob), (EditorPart.ScrollBar, PlateLook.Knob)
            })
            {
                EditorPlate p = Plate("UISprite", 1f, 1f, of);
                p.onPanel = true;
                Assert.Equal(look, EditorPaint.Plate(p));
            }
        }

        [Fact]
        public void Only_a_full_green_button_turns_gold()
        {
            var p = new EditorPlate { r = 0.35f, g = 0.88f, b = 0.53f, a = 1f, of = EditorPart.Button };
            Assert.Equal(PlateLook.Gold, EditorPaint.Plate(p));
            p.a = 0.1f; // the game's open tab
            Assert.Equal(PlateLook.Button, EditorPaint.Plate(p));
            Assert.Equal(PlateLook.Button, EditorPaint.Plate(new EditorPlate { r = 0.86f, g = 0.2f, b = 0.27f, a = 1f, of = EditorPart.Button }));
        }

        [Fact]
        public void The_counts_of_warnings_and_errors_keep_their_colours()
        {
            Assert.Equal(PlateLook.Keep, EditorPaint.Plate(new EditorPlate { sprite = "Background", r = 0.85f, a = 1f, inside = EditorPart.Button }));
            Assert.Equal(PlateLook.Clear, EditorPaint.Plate(new EditorPlate { sprite = "UISprite", r = 0.35f, g = 0.5f, b = 0.43f, a = 1f, inside = EditorPart.Button }));
        }

        [Fact]
        public void What_shows_that_a_switch_is_on_stays_visible()
        {
            EditorPlate p = Plate("UISprite", 0.5f, 1f, EditorPart.None, EditorPart.Toggle);
            Assert.Equal(PlateLook.Clear, EditorPaint.Plate(p));
            p.mark = true;
            Assert.Equal(PlateLook.ButtonOn, EditorPaint.Plate(p));
        }

        [Fact]
        public void Texts_are_light_whatever_they_were()
        {
            Assert.Equal(TextLook.White, EditorPaint.Text(0.2f, 0.2f, 0.2f, 14f, EditorPart.Button, false, false));
            Assert.Equal(TextLook.White, EditorPaint.Text(0.2f, 0.2f, 0.2f, 14f, EditorPart.Field, false, false));
            Assert.Equal(TextLook.Faint, EditorPaint.Text(0.2f, 0.2f, 0.2f, 14f, EditorPart.Field, true, false));
            Assert.Equal(TextLook.Body, EditorPaint.Text(0.2f, 0.2f, 0.2f, 14f, EditorPart.None, false, false));
            Assert.Equal(TextLook.Dim, EditorPaint.Text(0.54f, 0.58f, 0.6f, 14f, EditorPart.None, false, false));
            Assert.Equal(TextLook.Ink, EditorPaint.Text(1f, 1f, 1f, 14f, EditorPart.Button, false, true));
        }

        [Fact]
        public void Warnings_keep_a_colour()
        {
            Assert.Equal(TextLook.Red, EditorPaint.Text(0.86f, 0.2f, 0.27f, 14f, EditorPart.None, false, false));
            Assert.Equal(TextLook.Amber, EditorPaint.Text(1f, 0.85f, 0f, 12f, EditorPart.None, false, false));
            Assert.Equal(TextLook.White, EditorPaint.Text(0.49f, 0.68f, 0.49f, 18f, EditorPart.None, false, false));
        }

        [Theory]
        [InlineData(24f, false, 18f)]
        [InlineData(24f, true, 16f)]
        [InlineData(14f, false, 15f)]
        [InlineData(10f, false, 14f)]
        public void Sizes_come_down_to_four(float was, bool onButton, float size) =>
            Assert.Equal(size, EditorPaint.Size(was, onButton ? EditorPart.Button : EditorPart.None));

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        [InlineData(6)]
        [InlineData(7)]
        [InlineData(20)]
        public void Any_number_of_maps_fits_its_box(int count)
        {
            (int perRow, float w, float h) = EditorPaint.Tiles(count, 420f, 200f, 6f, 1f);
            int rows = (count + perRow - 1) / perRow;
            Assert.True(w > 30f);
            Assert.True(perRow * w + (perRow - 1) * 6f <= 420.01f);
            Assert.True(rows * h + (rows - 1) * 6f <= 200.01f);
        }

        [Theory]
        [InlineData(15f, 26f, 0f)] // a field of the game holds a line
        [InlineData(15f, 13f, 6f)] // but not the strip inside it that used to cut the text
        [InlineData(16f, 24f, 1f)]
        public void A_line_sticks_out_of_a_low_box_by_what_it_lacks(float size, float box, float room) =>
            Assert.Equal(room, EditorPaint.LineRoom(size, box));

        [Fact]
        public void Six_maps_stand_in_two_rows() => Assert.Equal(3, EditorPaint.Tiles(6, 420f, 200f, 6f, 1f).perRow);
    }
}
