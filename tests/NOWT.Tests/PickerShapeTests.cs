using Xunit;

namespace NOWT.Tests
{
    public class PickerShapeTests
    {
        private const float RoomW = 1600f, RoomH = 1380f;

        [Fact]
        public void A_drone_with_few_weapons_gets_a_lower_panel_than_a_bomb_truck()
        {
            PickerShape drone = PickerShape.Of(RoomW, RoomH, 3, 4, 3), truck = PickerShape.Of(RoomW, RoomH, 6, 7, 35);
            Assert.True(drone.H < truck.H);
            Assert.False(drone.Search);
            Assert.True(truck.Search);
        }

        [Fact]
        public void The_largest_takes_little_more_than_half_the_height_of_the_screen()
        {
            const float screen = 1080f / 0.7f;
            Assert.True(PickerShape.Of(RoomW, RoomH, 20, 20, 90).H < screen * 0.55f);
        }

        [Theory]
        [InlineData(RoomW, RoomH, 4, 5, 35)]
        [InlineData(PickerShape.Widest, PickerShape.NeedH, 9, 12, 60)]
        [InlineData(PickerShape.Widest, PickerShape.NeedH, 0, 1, 1)]
        public void It_stays_in_its_room_and_everything_has_a_place(float roomW, float roomH, int cards, int stations, int longest)
        {
            PickerShape s = PickerShape.Of(roomW, roomH, cards, stations, longest);
            Assert.True(s.W <= roomW && s.H <= roomH);
            float tall = s.H - PickerShape.Top - PickerShape.Between - PickerShape.FootH;
            float forStations = tall - 2 * PickerShape.LabelH - 2 * PickerShape.Between - s.CardsH - s.OutlineH;
            Assert.True(forStations >= System.Math.Min(3, stations) * PickerShape.StationPitch - PickerShape.StationGap - 0.01f);
            float forRows = tall - (s.Search ? PickerShape.SearchRow : 0f) - PickerShape.HeadH - PickerShape.Between - PickerShape.InfoH;
            Assert.True(forRows >= 2 * PickerShape.RowH);
        }
    }
}
