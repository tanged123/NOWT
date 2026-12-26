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
        [InlineData((int)PilotSkill.Rookie, "Rookie · 5.6 G")]
        [InlineData((int)PilotSkill.Experienced, "Experienced · 7 G")]
        [InlineData((int)PilotSkill.Veteran, "Veteran · 8.4 G")]
        [InlineData((int)PilotSkill.Ace, "Ace · 9.8 G")]
        [InlineData((int)PilotSkill.ByRank, "Grows with rank")]
        public void TextNamesTheLevelAndItsSteadyG(int pick, string text) => Assert.Equal(text, PilotSkills.Text((PilotSkill)pick));

        [Theory]
        [InlineData((int)PilotSkill.Rookie, 9f, 5f)]
        [InlineData((int)PilotSkill.Experienced, 9f, 10f)]
        [InlineData((int)PilotSkill.Veteran, 9f, 40f)]
        [InlineData((int)PilotSkill.Ace, 9f, float.PositiveInfinity)]
        [InlineData((int)PilotSkill.Ace, 12f, 12.7f)]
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
