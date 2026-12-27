using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace NOWT.Tests
{
    public class RingMarksTests
    {
        private static List<RingMarks.Name> Names(params (string label, float bearing)[] radars)
        {
            var names = new List<RingMarks.Name>();
            foreach ((string label, float bearing) in radars) RingMarks.Add(names, label, bearing);
            return names;
        }

        [Fact]
        public void Radars_far_apart_keep_their_names()
        {
            List<RingMarks.Name> n = Names(("SHP", 0f), ("GND", 31f), ("RDR", 180f));
            Assert.Equal(new[] { "SHP", "GND", "RDR" }, n.Select(x => x.Text));
            Assert.Equal(new[] { 0, 1, 2 }, n.Select(x => x.First));
        }

        [Fact]
        public void The_same_kind_the_same_way_is_counted()
        {
            RingMarks.Name n = Assert.Single(Names(("SHP", 130f), ("SHP", 135f), ("SHP", 120f)));
            Assert.Equal("SHP x3", n.Text);
            Assert.Equal(130f, n.Bearing);
        }

        [Fact]
        public void Two_kinds_get_a_line_each() => Assert.Equal("SAM\nSHP x2", Assert.Single(Names(("SAM", 10f), ("SHP", 12f), ("SHP", 5f))).Text);

        [Fact]
        public void More_kinds_are_only_counted() =>
            Assert.Equal("SAM\n+3", Assert.Single(Names(("SAM", 10f), ("SHP", 12f), ("GND", 5f), ("SHP", 8f))).Text);

        [Fact]
        public void It_joins_across_the_nose() => Assert.Equal("GND x2", Assert.Single(Names(("GND", 355f), ("GND", -350f))).Text);

        [Fact]
        public void It_joins_the_nearest_name()
        {
            List<RingMarks.Name> n = Names(("SAM", 0f), ("SHP", 40f), ("SHP", 25f));
            Assert.Equal(new[] { "SAM", "SHP x2" }, n.Select(x => x.Text));
        }

        [Theory]
        [InlineData(20000f, 0f)]
        [InlineData(15000f, 0f)]
        [InlineData(8250f, 0.5f)]
        [InlineData(1500f, 1f)]
        [InlineData(100f, 1f)]
        public void A_missile_is_more_urgent_the_nearer_it_is(float distance, float expected) => Assert.Equal(expected, RingMarks.Urgency(distance), 3);

        [Fact]
        public void A_wide_name_stands_further_in_at_the_side_than_at_the_top() =>
            Assert.True(RingMarks.Inset("SHP x2", 1f, 0f) > RingMarks.Inset("SHP x2", 0f, 1f));
    }
}
