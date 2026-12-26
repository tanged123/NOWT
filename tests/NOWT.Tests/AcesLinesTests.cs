using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace NOWT.Tests
{
    public class AcesLinesTests
    {
        [Fact]
        public void Parse_ReadsRowsAndSkipsTheRest()
        {
            List<ExtraLines.Line> lines = ExtraLines.Parse(new[]
            {
                "# side, event, line", "PALA\tintro\tFor the hills.", "-\tawacs\tAWACS: {squadron} inbound.", "-\tbreak\tSpread out!\tgroup", "", "BDF\tintro", "BDF\t\tNo event.",
            });
            Assert.Equal(new[] { "For the hills.", "AWACS: {squadron} inbound.", "Spread out!" }, lines.Select(l => l.Text));
            Assert.Equal(new[] { false, false, true }, lines.Select(l => l.ToOthers));
            Assert.Equal(new[] { "awacs", "break" }, lines.Where(l => l.For("BDF")).Select(l => l.Event));
            Assert.Equal(3, lines.Count(l => l.For("PALA")));
        }

        private static List<string> Of(FreshLines fresh, params string[] pool) => fresh.Of("intro", pool, l => l, l => !l.StartsWith("?"));

        [Fact]
        public void Of_RestsTheLatestHalf()
        {
            var fresh = new FreshLines();
            Assert.Equal(new[] { "a", "b", "c", "d" }, Of(fresh, "a", "b", "c", "d"));
            fresh.Said("intro", "a");
            fresh.Said("break", "d");
            Assert.Equal(new[] { "b", "c", "d" }, Of(fresh, "a", "b", "c", "d"));
            fresh.Said("intro", "b");
            fresh.Said("intro", "c");
            Assert.Equal(new[] { "a", "d" }, Of(fresh, "a", "b", "c", "d"));
            fresh.Said("intro", "a");
            Assert.Equal(new[] { "b", "d" }, Of(fresh, "a", "b", "c", "d"));
        }

        [Fact]
        public void Of_NeverLeavesOnlyLinesThatMayNotFit()
        {
            var fresh = new FreshLines();
            fresh.Said("intro", "a");
            Assert.Equal(new[] { "a", "?b", "?c" }, Of(fresh, "a", "?b", "?c"));
            Assert.Equal(new[] { "a" }, Of(fresh, "a"));
        }

        [Fact]
        public void Of_CountsOnlyThisPoolsLines()
        {
            var fresh = new FreshLines();
            foreach (string line in new[] { "a", "x", "y", "z" }) fresh.Said("intro", line);
            Assert.Equal(new[] { "b" }, Of(fresh, "a", "b"));
        }
    }
}
