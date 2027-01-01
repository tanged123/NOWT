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
            Assert.Equal("SHP\nx3", n.Text);
            Assert.Equal(130f, n.Bearing);
        }

        [Fact]
        public void Two_kinds_are_both_named() => Assert.Equal("SAM SHP x2", Assert.Single(Names(("SAM", 10f), ("SHP", 12f), ("SHP", 5f))).Text);

        [Fact]
        public void More_kinds_are_only_counted() =>
            Assert.Equal("SAM +3", Assert.Single(Names(("SAM", 10f), ("SHP", 12f), ("GND", 5f), ("SHP", 8f))).Text);

        [Fact]
        public void It_joins_across_the_nose() => Assert.Equal("GND x2", Assert.Single(Names(("GND", 355f), ("GND", -350f))).Text);

        [Fact]
        public void It_joins_the_nearest_name()
        {
            List<RingMarks.Name> n = Names(("SAM", 0f), ("SHP", 40f), ("SHP", 25f));
            Assert.Equal(new[] { "SAM", "SHP\nx2" }, n.Select(x => x.Text));
        }

        [Theory]
        [InlineData(20000f, 0f)]
        [InlineData(15000f, 0f)]
        [InlineData(8250f, 0.5f)]
        [InlineData(1500f, 1f)]
        [InlineData(100f, 1f)]
        public void A_missile_is_more_urgent_the_nearer_it_is(float distance, float expected) => Assert.Equal(expected, RingMarks.Urgency(distance), 3);

        private static List<RingMarks.Name> Placed(float radius, params (string label, float bearing)[] radars)
        {
            List<RingMarks.Name> names = Names(radars);
            RingMarks.Place(names, radius);
            return names;
        }

        [Fact]
        public void Two_lines_only_at_the_sides()
        {
            Assert.Equal("SAM SHP", Assert.Single(Names(("SAM", 180f), ("SHP", 175f))).Text);
            Assert.Equal("SHP x2", Assert.Single(Names(("SHP", 180f), ("SHP", 175f))).Text);
            Assert.Equal("SHP\nx2", Assert.Single(Names(("SHP", 270f), ("SHP", 265f))).Text);
            Assert.Equal("SAM\nSHP", Assert.Single(Names(("SAM", 90f), ("SHP", 95f))).Text);
        }

        [Theory]
        [InlineData(64f)]
        [InlineData(92f)]
        public void No_name_lies_over_another_or_over_the_ring(float radius)
        {
            for (int turn = 0; turn < 360; turn += 5)
            {
                var radars = Enumerable.Range(0, 24).Select(i => (i % 3 == 0 ? "AH-64" : i % 3 == 1 ? "SHP" : "S-400", (float)(turn + i * 47 % 360))).ToArray();
                List<RingMarks.Name> n = Placed(radius, radars);
                Assert.Equal(24, n.Sum(x => x.Radars));
                Assert.All(n, x => Assert.True(System.Math.Sqrt(x.X * x.X + x.Y * x.Y) < radius));
                for (int i = 0; i < n.Count; i++)
                    for (int j = i + 1; j < n.Count; j++) Assert.False(n[i].Overlaps(n[j]));
            }
        }

        [Fact]
        public void On_a_small_ring_close_names_become_one_at_the_more_dangerous_place()
        {
            var two = new[] { ("AH-64", 165f), ("S-400", 197f) };
            RingMarks.Name n = Assert.Single(Placed(64f, two));
            Assert.Equal("AH-64 S-400", n.Text);
            Assert.Equal(165f, n.Bearing);
            Assert.Equal(0, n.First);
            Assert.Equal(2, Placed(200f, two).Count);
        }
    }
}
