using Xunit;

namespace NOWT.Tests
{
    public class TowerRepeatsTests
    {
        private const string Hold = "Hold position.", Launch = "Cleared for launch.", WaveOff = "Wave off.";

        private static bool Say(TowerRepeats t, string text, float now, int aircraft = 1, bool urgent = false)
        {
            if (!t.Allow(aircraft, text, now, urgent)) return false;
            t.Said(aircraft, text, now, urgent);
            return true;
        }

        [Fact]
        public void The_same_line_in_a_row_is_said_once()
        {
            var t = new TowerRepeats();
            Assert.True(Say(t, Hold, 0f));
            for (float now = 4f; now < 400f; now += 4f) Assert.False(Say(t, Hold, now));
        }

        [Fact]
        public void Two_lines_taking_turns_stop()
        {
            var t = new TowerRepeats();
            Assert.True(Say(t, Hold, 0f));
            Assert.True(Say(t, Launch, 5f));
            Assert.False(Say(t, Hold, 10f));
            Assert.False(Say(t, Launch, 15f));
            Assert.True(Say(t, Hold, TowerRepeats.Window));
        }

        [Fact]
        public void A_refused_line_does_not_extend_the_wait()
        {
            var t = new TowerRepeats();
            t.Said(1, Hold, 0f, false);
            Assert.True(t.Allow(1, Launch, 5f, false));
            Assert.True(t.Allow(1, Launch, 6f, false)); // allowed, but it never went out
        }

        [Fact]
        public void Another_aircraft_starts_over()
        {
            var t = new TowerRepeats();
            Assert.True(Say(t, Hold, 0f));
            Assert.True(Say(t, Hold, 5f, aircraft: 2));
        }

        [Fact]
        public void An_urgent_call_always_goes_out_and_starts_over()
        {
            var t = new TowerRepeats();
            Assert.True(Say(t, Launch, 0f));
            Assert.True(Say(t, WaveOff, 5f, urgent: true));
            Assert.True(Say(t, WaveOff, 7f, urgent: true));
            Assert.True(Say(t, Launch, 9f));
        }

        [Fact]
        public void A_restarted_mission_clock_does_not_silence_the_tower()
        {
            var t = new TowerRepeats();
            Assert.True(Say(t, Hold, 500f));
            Assert.True(Say(t, Launch, 505f));
            Assert.True(Say(t, Hold, 3f));
        }
    }
}
