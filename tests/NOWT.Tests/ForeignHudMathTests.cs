using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class ForeignHudMathTests
    {
        [Fact]
        public void AcesHealthTop_DefaultPlacement()
        {
            // NO Aces High defaults: Y 0.04, scale 0.8, one row: 0.04 + 46 * 0.8 / 1080
            Assert.Equal(0.04f + 36.8f / 1080f, ForeignHudMath.AcesHealthTop(0.04f, 0.8f, 1), 5);
        }

        [Theory]
        [InlineData(0, "OURS")]
        [InlineData(1, "OURS")]
        [InlineData(3, "OURS x3")]
        public void AcesLabel_CountsSeveralSquadrons(int squadrons, string expected)
        {
            Assert.Equal(expected, ForeignHudMath.AcesLabel("OURS", squadrons));
        }

        [Theory]
        [InlineData("ACES INBOUND", "Aces inbound")]
        [InlineData("62%", "62%")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void Sentence_TakesTheCapitalsOff(string text, string expected) =>
            Assert.Equal(expected, ForeignHudMath.Sentence(text));

        [Fact]
        public void AcesHealthTop_GrowsPerRow()
        {
            float one = ForeignHudMath.AcesHealthTop(0.04f, 1f, 1);
            float two = ForeignHudMath.AcesHealthTop(0.04f, 1f, 2);
            Assert.Equal(22f / 1080f, two - one, 5);
            Assert.Equal(one, ForeignHudMath.AcesHealthTop(0.04f, 1f, 0), 5); // rows below 1 count as 1
        }

        [Fact]
        public void AcesThreatBottom_DefaultPlacement()
        {
            Assert.Equal(0.86f - 19f / 1080f, ForeignHudMath.AcesThreatBottom(0.86f, 1f), 5);
        }

        [Fact]
        public void BottomInset_ClearsThePieceWithAMargin()
        {
            float top = ForeignHudMath.AcesHealthTop(0.04f, 0.8f, 1);
            float inset = ForeignHudMath.BottomInset(top, 0.25f, 1080f);
            Assert.Equal(top * 1080f + ForeignHudMath.Margin, inset, 3);
            Assert.True(inset > 43f + 36f); // above the bars' top at 1080p
        }

        [Theory]
        [InlineData(0f)]      // nothing showing
        [InlineData(0.5f)]    // placed mid-screen: not in the bottom band
        [InlineData(float.NaN)]
        public void BottomInset_ZeroWhenNothingInTheBand(float top)
        {
            Assert.Equal(0f, ForeignHudMath.BottomInset(top, 0.25f, 1080f));
        }

        [Fact]
        public void BottomInset_ScalesWithTheCanvasHeight()
        {
            // 16:10 canvas is 1200 tall: the same screen fraction is more reference px
            Assert.Equal(0.1f * 1200f + ForeignHudMath.Margin, ForeignHudMath.BottomInset(0.1f, 0.25f, 1200f), 3);
        }

        [Fact]
        public void TopInset_ClearsThePieceWithAMargin()
        {
            float bottom = ForeignHudMath.AcesThreatBottom(0.86f, 1f);
            Assert.Equal((1f - bottom) * 1080f + ForeignHudMath.Margin, ForeignHudMath.TopInset(bottom, 0.3f, 1080f), 3);
        }

        [Theory]
        [InlineData(1f)]      // nothing showing
        [InlineData(0.4f)]    // placed low: not in the top band
        [InlineData(float.NaN)]
        public void TopInset_ZeroWhenNothingInTheBand(float bottom)
        {
            Assert.Equal(0f, ForeignHudMath.TopInset(bottom, 0.3f, 1080f));
        }
    
        [Fact]
        public void AcesIntro_CoversOnlyWhileTheCameraIsOnTheAces()
        {
            Assert.True(ForeignHudMath.AcesIntroCovers(true, true, true));
            Assert.False(ForeignHudMath.AcesIntroCovers(true, true, false)); // card fading in before the cut, or out after it
        }

        [Fact]
        public void AcesIntro_TitleCardOnlyOrIdle_DoesNotCover()
        {
            Assert.False(ForeignHudMath.AcesIntroCovers(true, false, false)); // card over normal flight
            Assert.False(ForeignHudMath.AcesIntroCovers(false, true, true)); // waiting or finished
        }

        [Fact]
        public void AcesThreatTop_IsHalfTheGaugeAboveItsCentre()
        {
            Assert.Equal(0.05f + 19f / 1080f, ForeignHudMath.AcesThreatTop(0.05f, 1f), 5);
            Assert.Equal(0.05f + 38f / 1080f, ForeignHudMath.AcesThreatTop(0.05f, 2f), 5);
        }

        [Fact]
        public void AcesThreatAtBottomRight_RaisesTheBottomPanels()
        {
            // Eddie's config: gauge centred at (0.94, 0.052), over the minimap.
            float top = ForeignHudMath.AcesThreatTop(0.0524f, 1f);
            float inset = ForeignHudMath.BottomInset(top, 0.25f, 1080f);
            Assert.True(inset > 0.0524f * 1080f + 19f, $"inset {inset} must clear the gauge's top");
        }

        [Theory]
        [InlineData("ACES INBOUND  \u00B7  AIST  4/4", "ACES INBOUND", "AIST", "4/4")]
        [InlineData("ACES ENGAGED  \u00B7  MISTER X  1/1", "ACES ENGAGED", "MISTER X", "1/1")]
        [InlineData("ACES ENGAGED  \u00B7  GREY WOLVES  3/12  \u00B7  +2 MORE", "ACES ENGAGED", "GREY WOLVES", "3/12 +2")]
        [InlineData("ACES ENGAGED  \u00B7  A \u00B7 B  2/4", "ACES ENGAGED", "A \u00B7 B", "2/4")]
        [InlineData("ACES ENGAGED", "ACES ENGAGED", "", "")]
        [InlineData("ACE THREAT  62%", "ACE THREAT", "", "62%")]
        [InlineData("ACE THREAT  \u00B7  QUIET", "ACE THREAT", "", "QUIET")]
        [InlineData("ACE THREAT  \u00B7  HIGH", "ACE THREAT", "", "HIGH")]
        [InlineData("ACE THREAT  \u00B7  HIGH  \u00B7  ACES MAY LAUNCH", "ACE THREAT", "ACES MAY LAUNCH", "HIGH")]
        [InlineData("ACES OFF THIS MISSION", "ACES OFF THIS MISSION", "", "")]
        [InlineData("SOMETHING \u00B7 ELSE", "SOMETHING \u00B7 ELSE", "", "")]
        [InlineData(null, "", "", "")]
        public void AcesThreatParts_SplitsTheReading(string text, string state, string detail, string reading)
        {
            ForeignHudMath.AcesThreatParts(text, out string s, out string d, out string r);
            Assert.Equal(state, s);
            Assert.Equal(detail, d);
            Assert.Equal(reading, r);
        }

        [Fact]
        public void AcesBar_OneAceSpansTheBlock()
        {
            ForeignHudMath.AcesBar(0, 1, 340f, 6f, out int row, out float x, out float w);
            Assert.Equal(0, row);
            Assert.Equal(0f, x, 3);
            Assert.Equal(340f, w, 3);
        }

        [Theory]
        [InlineData(4)]
        [InlineData(8)]
        [InlineData(16)]
        public void AcesBar_FillsEachRowInsideTheBlock(int count)
        {
            float right = 0f;
            for (int i = 0; i < count; i++)
            {
                ForeignHudMath.AcesBar(i, count, 340f, 6f, out int row, out float x, out float w);
                Assert.Equal(i / 8, row);
                Assert.True(w > 0f && x >= 0f && x + w <= 340.01f, $"bar {i}: x {x}, w {w}");
                right = System.Math.Max(right, x + w);
            }
            Assert.Equal(340f, right, 2);
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(1, 1)]
        [InlineData(8, 1)]
        [InlineData(9, 2)]
        [InlineData(16, 2)]
        public void AcesRows_WrapsAfterEight(int count, int rows) => Assert.Equal(rows, ForeignHudMath.AcesRows(count));
    }
}
