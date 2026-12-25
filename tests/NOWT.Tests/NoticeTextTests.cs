using Xunit;

namespace NOWT.Tests
{
    public class NoticeTextTests
    {
        [Theory]
        [InlineData(null, "")]
        [InlineData("  ", "")]
        [InlineData("Ok", "OK")]
        [InlineData("<b>Open\nAgreement</b> ", "OPEN AGREEMENT")]
        public void PlainIsOneLineOfCapitals(string text, string expected) => Assert.Equal(expected, NoticeText.Plain(text));

        [Fact]
        public void AGivenTitleKeepsEveryTextInTheBody()
        {
            NoticeText.Split(new[] { "No reserve J-36 Yulongs currently available.", "", "Second" }, "REQUISITION", out string title, out string body);
            Assert.Equal("REQUISITION", title);
            Assert.Equal("No reserve J-36 Yulongs currently available.\n\nSecond", body);
        }

        [Fact]
        public void TheFirstOfSeveralTextsIsTheTitle()
        {
            NoticeText.Split(new[] { "Upload failed", "Steam said no" }, null, out string title, out string body);
            Assert.Equal("UPLOAD FAILED", title);
            Assert.Equal("Steam said no", body);
        }

        [Fact]
        public void ALoneTextStaysTheBody()
        {
            NoticeText.Split(new[] { null, "Steam said no" }, null, out string title, out string body);
            Assert.Equal("NOTICE", title);
            Assert.Equal("Steam said no", body);
        }

        [Theory]
        [InlineData("Press <sprite name=\"A\"> now", true)]
        [InlineData("Press <color=#fff>A</color> now", false)]
        [InlineData(null, false)]
        public void FindsPictures(string text, bool expected) => Assert.Equal(expected, NoticeText.HasPictures(text));
    }
}
