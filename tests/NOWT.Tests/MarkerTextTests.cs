using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class MarkerTextTests
    {
        [Theory]
        [InlineData("Capture Airstrip", "Capture Airstrip")]
        [InlineData("Ships: Kirov", "Ships: Kirov")] // short enough as it is
        [InlineData("Ships: battleship row 2", "battleship row 2")]
        [InlineData("Bombing range: buildings, armour, guns", "Bombing range")]
        [InlineData("Carrier review (friendly, land here)", "Carrier review")]
        [InlineData("Ships: Japanese escort group", "Japanese escort g…")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void ForMap_KeepsTheTellingPart(string name, string shown) => Assert.Equal(shown, MarkerText.ForMap(name));

        [Theory]
        [InlineData(100f, 300f, 0f)]    // whole already
        [InlineData(900f, 1100f, -110f)] // off the right edge
        [InlineData(-50f, 150f, 60f)]   // off the left edge
        [InlineData(-50f, 1200f, 60f)]  // too wide: from the left edge
        public void ShiftOnScreen_BringsTheLabelBack(float left, float right, float shift) =>
            Assert.Equal(shift, MarkerText.ShiftOnScreen(left, right, 1000f, 10f));
    }
}
