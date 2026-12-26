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
    /// time to a blackout: at a steady 9 G about 5 s for a rookie, 10 s for an experienced pilot, 49 s for a veteran,
    /// and never for an ace. How long a blackout lasts is the same for all.
    /// </summary>
    internal static class PilotSkills
    {
        /// <summary>The G the game's pilot can hold for ever (its 0.28 pump rate over 0.04 a G).</summary>
        public const float GameSteadyG = 7f;

        /// <summary>The game's own pilot, and what a fresh install has.</summary>
        public const PilotSkill Default = PilotSkill.Experienced;

        /// <summary>
        /// The G a level can hold for ever. The jets set the scale: ordinary fighters pull 9 G and most superplanes 10.5 or less,
        /// so an ace can use all of those, but not for long the 13 G that a few can pull.
        /// </summary>
        public static float SteadyG(PilotSkill level)
        {
            switch (level)
            {
                case PilotSkill.Rookie: return 5.5f;
                case PilotSkill.Veteran: return 8.5f;
                case PilotSkill.Ace: return 10.5f;
                default: return GameSteadyG;
            }
        }

        /// <summary>How many times the G the game's own pilot takes.</summary>
        public static float Tolerance(PilotSkill level) => SteadyG(level) / GameSteadyG;

        /// <summary>The level a pick comes to at this rank. The four levels share the ranks from 0 to the top one evenly.</summary>
        public static PilotSkill Level(PilotSkill pick, int rank, int topRank)
        {
            if (pick != PilotSkill.ByRank) return pick;
            int top = Math.Max(1, topRank), at = Math.Max(0, Math.Min(top, rank));
            return (PilotSkill)(at * 4 / (top + 1));
        }

        /// <summary>"Veteran", or "Grows with rank".</summary>
        public static string Name(PilotSkill pick) => pick == PilotSkill.ByRank ? "Grows with rank" : pick.ToString();

        /// <summary>One line on what the pick means.</summary>
        public static string Note(PilotSkill pick) =>
            pick == PilotSkill.ByRank ? "Rookie at first, ace near the top rank"
                : $"Can hold {Number(pick)} G without blacking out (vanilla{(pick == Default ? "" : " " + Number(Default))})";

        /// <summary>"Veteran, holds 8.5 G".</summary>
        public static string Short(PilotSkill level) => $"{Name(level)}, holds {Number(level)} G";

        private static string Number(PilotSkill level) => SteadyG(level).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
    }
}
