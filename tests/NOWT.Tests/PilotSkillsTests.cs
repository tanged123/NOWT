using System;
using Xunit;

namespace NOWT.Tests
{
    public class PilotSkillsTests
    {
        [Fact]
        public void TheDefaultIsTheGamesOwnPilot() => Assert.Equal(1f, PilotSkills.Tolerance(PilotSkills.Default));

        [Theory]
        [InlineData(7, new[] { 0, 0, 1, 1, 2, 2, 3, 3 })] // with the modpack's rank 7
        [InlineData(6, new[] { 0, 0, 1, 1, 2, 2, 3 })]
        [InlineData(5, new[] { 0, 0, 1, 2, 2, 3 })]
        public void RankGoesFromRookieToAce(int top, int[] levels)
        {
            for (int rank = 0; rank <= top; rank++)
                Assert.Equal((PilotSkill)levels[rank], PilotSkills.Level(PilotSkill.ByRank, rank, top));
        }

        [Theory]
        [InlineData(-1, 5, 0)]
        [InlineData(9, 5, 3)]
        [InlineData(0, 0, 0)]
        public void OddRanksStayWithinTheLevels(int rank, int top, int level) =>
            Assert.Equal((PilotSkill)level, PilotSkills.Level(PilotSkill.ByRank, rank, top));

        [Fact]
        public void AFixedPickIgnoresRank() => Assert.Equal(PilotSkill.Ace, PilotSkills.Level(PilotSkill.Ace, 0, 7));

        [Theory]
        [InlineData((int)PilotSkill.Experienced, "Can hold 7 G without blacking out (vanilla)")]
        [InlineData((int)PilotSkill.Ace, "Can hold 10.5 G without blacking out (vanilla 7)")]
        [InlineData((int)PilotSkill.ByRank, "Rookie at first, ace near the top rank")]
        public void TheNoteSaysWhatTheNumberMeans(int pick, string text) => Assert.Equal(text, PilotSkills.Note((PilotSkill)pick));

        [Fact]
        public void ShortNamesTheLevelAndItsG() => Assert.Equal("Veteran, holds 8.5 G", PilotSkills.Short(PilotSkill.Veteran));

        [Theory]
        [InlineData((int)PilotSkill.Rookie, 9f, 4.7f)]
        [InlineData((int)PilotSkill.Experienced, 9f, 10f)]
        [InlineData((int)PilotSkill.Veteran, 9f, 48.6f)]
        [InlineData((int)PilotSkill.Ace, 9f, float.PositiveInfinity)]
        [InlineData((int)PilotSkill.Ace, 10.4f, float.PositiveInfinity)] // the full pull of most superplanes
        [InlineData((int)PilotSkill.Experienced, 13f, 3.5f)]
        [InlineData((int)PilotSkill.Ace, 13f, 12f)] // a hard pull, not for ever
        public void TimeToBlackout(int level, float g, float seconds)
        {
            float time = BlackoutAfter(g / PilotSkills.Tolerance((PilotSkill)level));
            if (float.IsInfinity(seconds)) Assert.Equal(seconds, time);
            else Assert.InRange(time, seconds - 0.5f, seconds + 0.5f);
        }

        /// <summary>The game's GLOC.SimulateGLOC (0.35), at its 50 steps a second.</summary>
        private static float BlackoutAfter(float g)
        {
            const float dt = 0.02f;
            float pressure = 1f, stamina = 1f;
            for (int i = 1; i < 6000; i++)
            {
                float rate = 0.28f - g * 0.04f + (pressure < 0.55f ? stamina * 0.25f : 0f);
                stamina = Math.Clamp(stamina + (0.18f - g * 0.04f) * dt, 0f, 1f);
                pressure = Math.Clamp(pressure + rate * dt, 0f, 1f);
                if (pressure < 0.2f) return i * dt;
            }
            return float.PositiveInfinity;
        }
    }
}
