using Xunit;
using static NOWT.RadioCalls;

namespace NOWT.Tests
{
    public class RadioCallsTests
    {
        private static bool Say(RadioCalls r, Kind kind, float now, uint contact = 0, RadioCallLevel level = RadioCallLevel.Low)
        {
            if (!r.Allow(level, kind, contact, now)) return false;
            r.Said(kind, contact, now);
            return true;
        }

        [Theory]
        [InlineData("MissileThreat", 100)]
        [InlineData("CriticalThreat", 75)]
        [InlineData("FriendlyPilotEvent", 40)]
        [InlineData("RtbFuel", 55)]
        [InlineData("TowerFinal", 60)]
        [InlineData("SomethingNew", 5)]
        [InlineData(null, 5)]
        public void What_matters_always_goes_out(string type, int priority)
        {
            Assert.Equal(Kind.Always, Of(type, priority));
            var r = new RadioCalls();
            for (float now = 0f; now < 5f; now++) Assert.True(Say(r, Of(type, priority), now, 1, RadioCallLevel.Off));
        }

        [Fact]
        public void A_vector_you_asked_for_is_an_answer()
        {
            Assert.Equal(Kind.Contact, Of("VectorToTarget", 40));
            Assert.Equal(Kind.Always, Of("VectorToTarget", 60));
            Assert.Equal(Kind.Help, Of("NavalRequest", 90)); // a call for help isn't one, however pressing
        }

        [Fact]
        public void Routine_calls_leave_the_radio_quiet_in_between()
        {
            var r = new RadioCalls();
            Assert.True(Say(r, Kind.Chatter, 0f));
            Assert.False(Say(r, Kind.Contact, Quiet - 1f, 1));
            Assert.True(Say(r, Kind.Contact, Quiet, 1));
        }

        [Fact]
        public void A_contact_is_reported_once()
        {
            var r = new RadioCalls();
            Assert.True(Say(r, Kind.Contact, 0f, 8));
            Assert.False(Say(r, Kind.Contact, 300f, 8));
            Assert.True(Say(r, Kind.Contact, 300f, 13));
            Assert.True(Say(r, Kind.Contact, Remember, 8));
        }

        [Fact]
        public void A_busy_ten_minutes_gets_quiet()
        {
            // Every half second for ten minutes Overwatch tries a vector, a picture, chatter and a call for help.
            var r = new RadioCalls();
            int said = 0;
            for (int i = 0; i < 1200; i++)
                foreach (Kind k in new[] { Kind.Contact, Kind.Contact, Kind.Chatter, Kind.Help })
                    if (Say(r, k, i * 0.5f, (uint)(i % 7 + 1))) said++;
            Assert.InRange(said, 3, 10);
        }

        [Fact]
        public void Normal_changes_nothing_and_off_silences_routine_calls()
        {
            var r = new RadioCalls();
            for (float now = 0f; now < 5f; now++) Assert.True(Say(r, Kind.Contact, now, 1, RadioCallLevel.Normal));
            foreach (Kind k in new[] { Kind.Contact, Kind.Chatter, Kind.Help }) Assert.False(Say(r, k, 9999f, 2, RadioCallLevel.Off));
        }

        [Fact]
        public void A_new_mission_starts_over()
        {
            var r = new RadioCalls();
            Assert.True(Say(r, Kind.Contact, 900f, 8));
            Assert.True(Say(r, Kind.Contact, 5f, 8));
        }
    }
}
