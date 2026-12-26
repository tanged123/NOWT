using Xunit;

namespace NOWT.Tests
{
    public class TraceTests
    {
        private static float[] Heights(Trace t)
        {
            var into = new float[t.Room];
            int n = t.Heights(into);
            System.Array.Resize(ref into, n);
            return into;
        }

        [Fact]
        public void Fills_the_height_oldest_first()
        {
            var t = new Trace(4, 1f);
            foreach (float v in new[] { 10f, 20f, 30f }) t.Add(v);
            Assert.Equal(new[] { 0f, 0.5f, 1f }, Heights(t));
        }

        [Fact]
        public void The_oldest_fall_out()
        {
            var t = new Trace(3, 1f);
            foreach (float v in new[] { 999f, 10f, 20f, 30f }) t.Add(v);
            Assert.Equal(3, t.Count);
            Assert.Equal(new[] { 0f, 0.5f, 1f }, Heights(t));
        }

        [Fact]
        public void A_small_wobble_stays_small()
        {
            var t = new Trace(4, 100f);
            t.Add(500f);
            t.Add(501f);
            float[] h = Heights(t);
            Assert.InRange(h[0], 0.49f, 0.5f);
            Assert.InRange(h[1], 0.5f, 0.51f);
        }

        [Fact]
        public void From_zero_keeps_zero_at_the_bottom_but_shows_what_is_below_it()
        {
            var t = new Trace(4, 5f, fromZero: true);
            t.Add(1f);
            Assert.Equal(new[] { 0.2f }, Heights(t));
            t.Add(-5f);
            Assert.Equal(0f, Heights(t)[1]);
        }

        [Fact]
        public void Skips_what_is_no_number_and_can_be_cleared()
        {
            var t = new Trace(4, 1f);
            t.Add(float.NaN);
            t.Add(float.PositiveInfinity);
            Assert.Empty(Heights(t));
            t.Add(3f);
            t.Clear();
            Assert.Empty(Heights(t));
        }
    }
}
