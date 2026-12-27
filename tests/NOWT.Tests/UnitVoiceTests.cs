using System;
using System.Linq;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class UnitVoiceTests
    {
        [Theory]
        [InlineData("Viper 1-1")]
        [InlineData("Hawg 4-1")]
        [InlineData("Anvil 2")]
        public void AUnit_AlwaysSoundsTheSameAndLikeAPerson(string callsign)
        {
            Assert.Equal(UnitVoice.Pitch(callsign), UnitVoice.Pitch(callsign));
            Assert.InRange(UnitVoice.Pitch(callsign), 0.9f, 1.1f);
        }

        [Theory]
        [InlineData("Viper")]
        [InlineData("Hawg")]
        [InlineData("Mustang")]
        [InlineData("Arrow")]
        public void Neighbours_AreClearlyApart(string word)
        {
            // Heard in the game: Viper 1-1 and 2-1, whose recordings are nearly the same voice.
            Assert.True(Apart($"{word} 1-1", $"{word} 2-1") > 0.13f);
            for (int flight = 1; flight <= 8; flight++)
            {
                Assert.True(Apart($"{word} {flight}-1", $"{word} {flight + 1}-1") > 0.07f);
                Assert.True(Apart($"{word} {flight}-1", $"{word} {flight}-2") > 0.07f);
            }
            Assert.Equal(4, Enumerable.Range(1, 4).Select(n => UnitVoice.Pitch($"{word} {n}-1")).Distinct().Count());
        }

        private static float Apart(string one, string other) => Math.Abs(UnitVoice.Pitch(one) - UnitVoice.Pitch(other));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Friendly unit")]
        [InlineData("Viper 1-1-1")]
        [InlineData("Viper 99999999999")]
        public void NoCallsign_LeavesTheRecordingAlone(string name) => Assert.Equal(1f, UnitVoice.Pitch(name));

        [Fact]
        public void AtPitch_KeepsTheSoundAndLeavesTheRecordingAlone()
        {
            const int rate = 24000;
            float[] tone = Enumerable.Range(0, rate).Select(i => (float)Math.Sin(2 * Math.PI * 200 * i / rate)).ToArray();
            float[] before = (float[])tone.Clone();
            float[] high = UnitVoice.AtPitch(tone, 1.07f);
            Assert.Equal(before, tone);
            Assert.Equal((int)(rate / 1.07f), high.Length);
            // 200 full waves still, in less time: a higher voice.
            int waves = Enumerable.Range(1, high.Length - 1).Count(i => high[i - 1] < 0f && high[i] >= 0f);
            Assert.InRange(waves, 198, 200);
            Assert.InRange(high.Max(), 0.99f, 1f);
        }

        [Fact]
        public void AtPitch_WithNothingToDo_GivesTheSameSamples()
        {
            var samples = new float[10];
            Assert.Same(samples, UnitVoice.AtPitch(samples, 1f));
            Assert.Null(UnitVoice.AtPitch(null, 1.07f));
        }
    }
}
