using System;

namespace NOWT
{
    /// <summary>What the player picks: a fixed level, or one that grows with their rank.</summary>
    internal enum PilotSkill { Rookie, Experienced, Veteran, Ace, ByRank }

    /// <summary>
    /// How well a pilot of each level stands up to G. Experienced is the game's own pilot. No game or Unity types.
    ///
    /// In the game's G model the pilot's blood pressure holds up to <see cref="GameSteadyG"/> and falls above that, faster
    /// the harder the pull. A level divides the G the pilot feels, which moves that limit and stretches or shortens the
    /// time to a blackout: at a steady 9 G about 5 s for a rookie, 10 s for an experienced pilot, 40 s for a veteran,
    /// and never for an ace. How long a blackout lasts is the same for all.
    /// </summary>
    internal static class PilotSkills
    {
        /// <summary>The G the game's pilot can hold for ever (its 0.28 pump rate over 0.04 a G).</summary>
        public const float GameSteadyG = 7f;

        /// <summary>The game's own pilot, and what a fresh install has.</summary>
        public const PilotSkill Default = PilotSkill.Experienced;

        /// <summary>How many times the G the game's own pilot takes.</summary>
        public static float Tolerance(PilotSkill level)
        {
            switch (level)
            {
                case PilotSkill.Rookie: return 0.8f;
                case PilotSkill.Veteran: return 1.2f;
                case PilotSkill.Ace: return 1.4f;
                default: return 1f;
            }
        }

        /// <summary>The level a pick comes to at this rank. The four levels share the ranks from 0 to the top one evenly.</summary>
        public static PilotSkill Level(PilotSkill pick, int rank, int topRank)
        {
            if (pick != PilotSkill.ByRank) return pick;
            int top = Math.Max(1, topRank), at = Math.Max(0, Math.Min(top, rank));
            return (PilotSkill)(at * 4 / (top + 1));
        }

        /// <summary>"Veteran · 8.4 G": a level with the G it holds for ever, or "Grows with rank".</summary>
        public static string Text(PilotSkill pick) =>
            pick == PilotSkill.ByRank ? "Grows with rank"
                : $"{pick} · {(GameSteadyG * Tolerance(pick)).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} G";
    }
}
