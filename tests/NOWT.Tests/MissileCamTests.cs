using NOWT.UI;
using Xunit;

namespace NOWT.Tests
{
    public class MissileCamTrackerTests
    {
        private static MissileCamTracker Tracker() => new MissileCamTracker { LingerSeconds = 2f };

        [Fact]
        public void NoMissiles_PanelStaysClosed()
        {
            var t = Tracker();
            t.Update(new long[0], 0f, nextPressed: false, followNew: true);
            Assert.Null(t.Selected);
            t.Update(new long[0], 1f, nextPressed: true, followNew: true);
            Assert.Null(t.Selected);
        }

        [Fact]
        public void NewLaunch_IsShownAtOnce()
        {
            var t = Tracker();
            t.Update(new long[0], 0f, false, true);
            t.Update(new long[] { 5 }, 1f, false, true);
            Assert.Equal(5, t.Selected);
            t.Update(new long[] { 5, 9 }, 2f, false, true);
            Assert.Equal(9, t.Selected);
        }

        [Fact]
        public void SeveralLaunchesTogether_ShowTheNewest()
        {
            var t = Tracker();
            t.Update(new long[] { 3, 4, 7 }, 0f, false, true);
            Assert.Equal(7, t.Selected);
        }

        [Fact]
        public void FollowNewOff_WaitsForTheKey()
        {
            var t = Tracker();
            t.Update(new long[] { 3, 4 }, 0f, false, followNew: false);
            Assert.Null(t.Selected);
            t.Update(new long[] { 3, 4 }, 0.1f, true, false);
            Assert.Equal(3, t.Selected);
        }

        [Fact]
        public void Key_StepsInLaunchOrder_ThenCloses_ThenReopens()
        {
            var t = Tracker();
            long[] live = { 2, 5, 8 };
            t.Update(live, 0f, false, false);
            t.Update(live, 0f, true, false);
            Assert.Equal(2, t.Selected);
            t.Update(live, 0f, true, false);
            Assert.Equal(5, t.Selected);
            t.Update(live, 0f, true, false);
            Assert.Equal(8, t.Selected);
            t.Update(live, 0f, true, false);
            Assert.Null(t.Selected);
            t.Update(live, 0f, true, false);
            Assert.Equal(2, t.Selected);
        }

        [Fact]
        public void LostMissile_HoldsThenMovesToTheNext()
        {
            var t = Tracker();
            t.Update(new long[] { 2, 5, 8 }, 0f, false, false);
            t.Update(new long[] { 2, 5, 8 }, 0f, true, false);
            t.Update(new long[] { 2, 5, 8 }, 0f, true, false); // on 5
            t.Update(new long[] { 2, 8 }, 10f, false, false); // 5 hit
            Assert.Equal(5, t.Selected);
            Assert.True(t.Lingering);
            t.Update(new long[] { 2, 8 }, 11.9f, false, false);
            Assert.Equal(5, t.Selected);
            t.Update(new long[] { 2, 8 }, 12f, false, false);
            Assert.Equal(8, t.Selected);
            Assert.False(t.Lingering);
        }

        [Fact]
        public void LostLastMissile_WrapsToTheFirst()
        {
            var t = Tracker();
            t.Update(new long[] { 2, 8 }, 0f, false, true); // follows 8
            t.Update(new long[] { 2 }, 1f, false, true);
            t.Update(new long[] { 2 }, 3f, false, true);
            Assert.Equal(2, t.Selected);
        }

        [Fact]
        public void LostAndNoneLeft_Closes()
        {
            var t = Tracker();
            t.Update(new long[] { 4 }, 0f, false, true);
            t.Update(new long[0], 1f, false, true);
            Assert.True(t.Lingering);
            t.Update(new long[0], 3f, false, true);
            Assert.Null(t.Selected);
            Assert.False(t.Lingering);
        }

        [Fact]
        public void NewLaunch_EndsTheHold()
        {
            var t = Tracker();
            t.Update(new long[] { 4 }, 0f, false, true);
            t.Update(new long[0], 1f, false, true);
            t.Update(new long[] { 6 }, 1.5f, false, true);
            Assert.Equal(6, t.Selected);
            Assert.False(t.Lingering);
        }

        [Fact]
        public void Key_EndsTheHoldEarly()
        {
            var t = Tracker();
            t.Update(new long[] { 4, 6 }, 0f, false, false);
            t.Update(new long[] { 4, 6 }, 0f, true, false); // on 4
            t.Update(new long[] { 6 }, 1f, false, false);
            Assert.True(t.Lingering);
            t.Update(new long[] { 6 }, 1.1f, true, false);
            Assert.Equal(6, t.Selected);
        }

        [Fact]
        public void ClosedByKey_ReopensOnTheNextLaunch()
        {
            var t = Tracker();
            t.Update(new long[] { 4 }, 0f, false, true);
            t.Update(new long[] { 4 }, 0f, true, true);
            Assert.Null(t.Selected);
            t.Update(new long[] { 4 }, 1f, false, true);
            Assert.Null(t.Selected); // stays closed for missiles already seen
            t.Update(new long[] { 4, 7 }, 2f, false, true);
            Assert.Equal(7, t.Selected);
        }

        [Fact]
        public void Reset_TreatsMissilesInFlightAsNew()
        {
            var t = Tracker();
            t.Update(new long[] { 4 }, 0f, false, true);
            t.Reset();
            Assert.Null(t.Selected);
            t.Update(new long[] { 4 }, 1f, false, true);
            Assert.Equal(4, t.Selected);
        }
    }

    public class MissileCamMathTests
    {
        [Fact]
        public void PointInsideThePicture_StaysPut()
        {
            Assert.True(MissileCamMath.PlaceMarker(0.3f, 0.7f, 100f, 0.05f, out float u, out float v));
            Assert.Equal(0.3f, u, 5);
            Assert.Equal(0.7f, v, 5);
        }

        [Fact]
        public void PointOffTheRight_IsPushedToTheRightEdge()
        {
            Assert.False(MissileCamMath.PlaceMarker(1.5f, 0.5f, 100f, 0.05f, out float u, out float v));
            Assert.Equal(0.95f, u, 5);
            Assert.Equal(0.5f, v, 5);
        }

        [Fact]
        public void PointOffACorner_KeepsItsDirection()
        {
            Assert.False(MissileCamMath.PlaceMarker(1.5f, 1.0f, 100f, 0f, out float u, out float v));
            Assert.Equal(1.0f, u, 5);   // dx 1.0, dy 0.5: x hits the edge first
            Assert.Equal(0.75f, v, 5);
        }

        [Fact]
        public void PointBehind_IsMirroredToTheEdge()
        {
            // Behind and up-right projects down-left through the centre.
            Assert.False(MissileCamMath.PlaceMarker(0.6f, 0.5f, -10f, 0f, out float u, out float v));
            Assert.Equal(0f, u, 5);
            Assert.Equal(0.5f, v, 5);
        }

        [Fact]
        public void PointDeadBehind_GoesToTheBottomEdge()
        {
            Assert.False(MissileCamMath.PlaceMarker(0.5f, 0.5f, -10f, 0.1f, out float u, out float v));
            Assert.Equal(0.5f, u, 5);
            Assert.Equal(0.1f, v, 5);
        }

        [Fact]
        public void TimeToGo_RangeOverClosingSpeed()
        {
            Assert.Equal(4f, MissileCamMath.TimeToGo(2000f, 500f), 5);
            Assert.Equal(-1f, MissileCamMath.TimeToGo(2000f, 0f));
            Assert.Equal(-1f, MissileCamMath.TimeToGo(2000f, -50f)); // opening
            Assert.Equal(-1f, MissileCamMath.TimeToGo(-1f, 500f));   // no target
        }

        [Theory]
        [InlineData(-1f, "--")]
        [InlineData(4.24f, "4.2 s")]
        [InlineData(9.96f, "10 s")]
        [InlineData(12.4f, "12 s")]
        public void FormatTime(float s, string expected) => Assert.Equal(expected, MissileCamMath.FormatTime(s));

        [Theory]
        [InlineData(-1f, "--")]
        [InlineData(840f, "0.8")]
        [InlineData(9980f, "10")]
        [InlineData(12400f, "12")]
        public void FormatKm(float m, string expected) => Assert.Equal(expected, MissileCamMath.FormatKm(m));

        [Fact]
        public void MfdBlock_PutsEachLineOnAGreyBox()
        {
            Assert.Equal("<mark=#7F7F7FCC><mspace=0.6em>RNG 4.2km</mspace></mark>\n<mark=#7F7F7FCC><mspace=0.6em>SPD 2534km/h</mspace></mark>",
                MissileCamMath.MfdBlock("RNG 4.2km", "SPD 2534km/h"));
        }

        [Fact]
        public void MfdBlock_LeavesOutEmptyLines()
        {
            Assert.Equal("<mark=#7F7F7FCC><mspace=0.6em>A</mspace></mark>", MissileCamMath.MfdBlock("", "A", null));
            Assert.Equal("", MissileCamMath.MfdBlock());
        }

        [Fact]
        public void FormatIndex_OnlyWithSeveralMissiles()
        {
            Assert.Equal("", MissileCamMath.FormatIndex(0, 1));
            Assert.Equal("2/3", MissileCamMath.FormatIndex(1, 3));
            Assert.Equal("", MissileCamMath.FormatIndex(3, 3));
        }
    }
}
