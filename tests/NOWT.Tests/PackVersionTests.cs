using NOWT.Core.Ui;
using Xunit;

namespace NOWT.Tests
{
    public class PackVersionTests
    {
        [Theory]
        [InlineData("1.0.0")]
        [InlineData("1.0.0\n")]
        [InlineData("  1.0.0 \r\n")]
        [InlineData("\uFEFF1.0.0\r\n")]
        [InlineData("1.0.0\nanything else")]
        public void Reads_the_version_on_the_first_line(string text) => Assert.Equal("1.0.0", PackVersion.Parse(text));

        [Fact]
        public void Keeps_a_pre_release_name() => Assert.Equal("1.1.0-beta.2", PackVersion.Parse("1.1.0-beta.2"));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \r\n")]
        [InlineData("\n1.0.0")]
        [InlineData("<size=90>1.0.0")]
        [InlineData("1.0.0 1.0.0")]
        [InlineData("1.0.0.0.0.0.0.0.0.0.0.0")]
        public void Shows_nothing_for_anything_else(string text) => Assert.Null(PackVersion.Parse(text));
    }
}
