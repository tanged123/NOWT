using System.Collections.Generic;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class LabelRoomTests
    {
        private static readonly ScreenRect Weapons = new ScreenRect(500f, 1400f, 975f, 1001f);
        private static readonly ScreenRect Heading = new ScreenRect(760f, 1160f, 1014f, 1074f);

        private static ScreenRect Place(ScreenRect label, List<ScreenRect> taken)
        {
            LabelRoom.Move(label, taken, 1920f, 1080f, out float dx, out float dy);
            ScreenRect at = label.Moved(dx, dy);
            taken.Add(at);
            return at;
        }

        [Fact]
        public void Move_LeavesAClearLabelAlone()
        {
            LabelRoom.Move(new ScreenRect(600f, 900f, 500f, 520f), new List<ScreenRect> { Weapons }, 1920f, 1080f, out float dx, out float dy);
            Assert.Equal(0f, dx);
            Assert.Equal(0f, dy);
        }

        [Fact]
        public void Move_GoesOverTheWeaponLine()
        {
            ScreenRect at = Place(new ScreenRect(600f, 900f, 970f, 990f), new List<ScreenRect> { Weapons, Heading });
            Assert.Equal(600f, at.Left);
            Assert.Equal(Weapons.Top - LabelRoom.Gap, at.Bottom, 3);
        }

        [Fact]
        public void Move_KeepsLabelsAtTheSamePlaceApart()
        {
            var taken = new List<ScreenRect> { Weapons, Heading };
            for (int i = 0; i < 3; i++) Place(new ScreenRect(700f + 40f * i, 1100f + 40f * i, 1050f, 1070f), taken);
            for (int a = 0; a < taken.Count; a++)
                for (int b = a + 1; b < taken.Count; b++)
                    Assert.False(taken[a].Touches(taken[b], 0f), $"{a} is over {b}");
        }

        [Fact]
        public void Move_AMovedLabelStaysWhereItIs() // the game doesn't place its labels anew every frame with every mod
        {
            var taken = new List<ScreenRect> { Weapons };
            ScreenRect at = Place(new ScreenRect(600f, 900f, 970f, 990f), taken);
            LabelRoom.Move(at, new List<ScreenRect> { Weapons }, 1920f, 1080f, out float dx, out float dy);
            Assert.Equal(0f, dx);
            Assert.Equal(0f, dy);
        }

        [Fact]
        public void Move_StaysOnTheScreen()
        {
            // under a piece at the top edge: up would leave the screen
            ScreenRect at = Place(new ScreenRect(100f, 300f, 5f, 25f), new List<ScreenRect> { new ScreenRect(0f, 1920f, 0f, 60f) });
            Assert.Equal(64f, at.Top, 3);
        }

        [Fact]
        public void Move_GoesBothWaysWhenOneIsNotEnough()
        {
            // boxed in: a wall above and below its column, and one beside it
            var taken = new List<ScreenRect> { new ScreenRect(0f, 400f, 0f, 1080f), new ScreenRect(400f, 1920f, 480f, 600f) };
            ScreenRect at = Place(new ScreenRect(300f, 420f, 500f, 520f), taken);
            Assert.True(at.Left >= 400f);
            Assert.True(at.Bottom <= 480f || at.Top >= 600f);
        }

        [Fact]
        public void Move_GivesUpWhereThereIsNoRoom()
        {
            LabelRoom.Move(new ScreenRect(100f, 300f, 500f, 520f), new List<ScreenRect> { new ScreenRect(0f, 1920f, 0f, 1080f) }, 1920f, 1080f, out float dx, out float dy);
            Assert.Equal(0f, dx);
            Assert.Equal(0f, dy);
        }

        [Fact]
        public void Join_MakesARowOnePiece()
        {
            // the last one closes the gap between the first two
            var boxes = new List<ScreenRect> { new ScreenRect(0f, 5f, 0f, 5f), new ScreenRect(0f, 15f, 100f, 115f), new ScreenRect(40f, 55f, 100f, 115f), new ScreenRect(20f, 35f, 100f, 115f) };
            LabelRoom.Join(boxes, 1, 8f);
            Assert.Equal(2, boxes.Count);
            Assert.Equal(5f, boxes[0].Right);
            Assert.Equal(0f, boxes[1].Left);
            Assert.Equal(55f, boxes[1].Right);
        }

        [Fact]
        public void Join_LeavesBoxesApartAndThoseBeforeTheStart()
        {
            var boxes = new List<ScreenRect> { new ScreenRect(0f, 15f, 0f, 15f), new ScreenRect(0f, 15f, 0f, 15f), new ScreenRect(30f, 45f, 0f, 15f) };
            LabelRoom.Join(boxes, 1, 8f);
            Assert.Equal(3, boxes.Count);
        }
    }
}
