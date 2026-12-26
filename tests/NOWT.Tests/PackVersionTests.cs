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
        public void Without_a_name_it_is_the_modpack(string text) => Assert.Equal("MODPACK 1.0.0", PackVersion.Label(text));

        [Theory]
        [InlineData("1.0.0\nIron Horizon", "IRON HORIZON 1.0.0")]
        [InlineData("1.0.0\r\n  Iron Horizon \r\n", "IRON HORIZON 1.0.0")]
        [InlineData("1.1.0-beta.2\nWings & Waves: Vol. 2!\nmore", "WINGS & WAVES: VOL. 2! 1.1.0-beta.2")]
        [InlineData("1.0.0\nabcdefghijklmnopqrstuvwx", "ABCDEFGHIJKLMNOPQRSTUVWX 1.0.0")]
        public void Shows_the_name_on_the_second_line(string text, string label) => Assert.Equal(label, PackVersion.Label(text));

        [Theory]
        [InlineData("1.0.0\n\nThird line")]
        [InlineData("1.0.0\n<size=90>Big")]
        [InlineData("1.0.0\nTab\there")]
        [InlineData("1.0.0\nabcdefghijklmnopqrstuvwxy")]
        public void Ignores_a_name_it_cannot_show(string text) => Assert.Equal("MODPACK 1.0.0", PackVersion.Label(text));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \r\n")]
        [InlineData("\n1.0.0")]
        [InlineData("\nIron Horizon")]
        [InlineData("<size=90>1.0.0")]
        [InlineData("1.0.0 1.0.0")]
        [InlineData("1.0.0.0.0.0.0.0.0.0.0.0")]
        public void Shows_nothing_without_a_plain_version(string text) => Assert.Null(PackVersion.Label(text));
    }
}
