using NOWT;
using Xunit;
using static NOWT.WsoTurn;

namespace NOWT.Tests
{
    public class WsoTurnTests
    {
        private readonly WsoTurn turn = new WsoTurn();

        [Fact]
        public void OnAFreeRadio_TheLineStarts()
        {
            Assert.Equal(Answer.Speak, turn.Ask("Spawn", false, false, 0f));
            Assert.False(turn.Waiting(0f));
        }

        [Fact]
        public void TheGreeting_WaitsForItsTurn_AndComesOnce()
        {
            Assert.Equal(Answer.Keep, turn.Ask("Spawn", false, true, 0f));
            Assert.Null(turn.Take(true, 5f));
            Assert.True(turn.Waiting(5f));
            Assert.Equal("Spawn", turn.Take(false, 8f));
            Assert.Null(turn.Take(false, 8f));
            Assert.False(turn.Waiting(8f));
        }

        [Theory]
        [InlineData("fireFox2", Soon)]
        [InlineData("Spawn", Later)]
        public void AKeptLine_GoesStale(string what, float after)
        {
            turn.Ask(what, false, true, 0f);
            Assert.True(turn.Waiting(after - 0.1f));
            Assert.False(turn.Waiting(after + 0.1f));
            Assert.Null(turn.Take(false, after + 0.1f));
        }

        [Fact]
        public void Danger_DoesNotWaitForChatter_ButForAnAce()
        {
            Assert.Equal(Answer.Speak, turn.Ask("takeDamage", false, true, 0f));
            Assert.Equal(Answer.Keep, turn.Ask("takeDamage", true, true, 0f));
        }

        [Fact]
        public void ARemark_DoesNotPushOutTheGreeting_ButDangerDoes()
        {
            turn.Ask("Spawn", false, true, 0f);
            Assert.Equal(Answer.Drop, turn.Ask("GearUp", false, true, 1f));
            Assert.Equal(Answer.Speak, turn.Ask("RwrOnFox3", false, true, 2f));
            Assert.Null(turn.Take(false, 3f));
        }

        [Fact]
        public void IdleTalk_IsNeverKept()
        {
            Assert.Equal(Answer.Drop, turn.Ask("Idle", false, true, 0f));
            Assert.False(turn.Waiting(0f));
        }

        [Fact]
        public void AfterTheFlight_NothingIsKept()
        {
            turn.Ask("Spawn", false, true, 0f);
            turn.Clear();
            Assert.False(turn.Waiting(0f));
        }
    }
}
