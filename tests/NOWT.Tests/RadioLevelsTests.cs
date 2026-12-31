using System;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class RadioLevelsTests
    {
        [Fact]
        public void AtTheModsOwnVolumes_AllVoicesAreEquallyLoud()
        {
            float Heard(float loudness, float volume, float level) => loudness + 20f * (float)Math.Log10(volume * level);

            Assert.Equal(-16.1f, Heard(RadioLevels.OverwatchLoudness, RadioLevels.OverwatchVolume, RadioLevels.Overwatch), 2);
            Assert.Equal(-16.1f, Heard(RadioLevels.AcesLoudness, RadioLevels.AcesVolume, RadioLevels.Aces), 2);
            Assert.Equal(-16.1f, Heard(RadioLevels.DirectorLoudness, RadioLevels.DirectorVolume, RadioLevels.Director), 2);
            Assert.Equal(-16.1f, Heard(RadioLevels.WsoLoudness, RadioLevels.WsoVolume, RadioLevels.Wso), 2);
        }

        [Fact]
        public void NoVoiceNeedsMoreThanFullVolume()
        {
            Assert.InRange(RadioLevels.Overwatch * RadioLevels.OverwatchVolume, 0f, 1.0001f);
            Assert.InRange(RadioLevels.Aces * RadioLevels.AcesVolume, 0f, 1f);
            Assert.InRange(RadioLevels.Director * RadioLevels.DirectorVolume, 0f, 1f);
            Assert.InRange(RadioLevels.Wso * RadioLevels.WsoVolume, 0f, 1f);
        }
    }
}
