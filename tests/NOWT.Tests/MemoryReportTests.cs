using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class MemoryReportTests
    {
        private const ulong GiB = 1024UL * 1024 * 1024;

        [Fact]
        public void Line_GivesTheGameAndTheWholePc() => Assert.Equal(
            "Memory: game 25.0 GiB; whole PC 70.0 of 72.0 GiB, 2.0 left; RAM 1.0 of 32.0 GiB free.",
            new MemoryReport(25 * GiB, 72 * GiB, 2 * GiB, 32 * GiB, 1 * GiB).Line);

        [Theory]
        [InlineData(1, true)]
        [InlineData(2, true)]
        [InlineData(3, false)]
        [InlineData(40, false)]
        public void Low_GoesByWhatIsLeft(ulong left, bool low) =>
            Assert.Equal(low, new MemoryReport(25 * GiB, 72 * GiB, left * GiB, 32 * GiB, 20 * GiB).Low);

        [Fact]
        public void Low_NeedsAReading() => Assert.False(default(MemoryReport).Low);
    }
}
