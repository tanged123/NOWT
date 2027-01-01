using System;

namespace NOWT
{
    /// <summary>
    /// When the back-seater may speak while somebody else has the radio. Danger can't wait, unless an ace or a story is
    /// talking. Anything else is kept until the radio is free, for as long as it still makes sense; meanwhile nobody else
    /// starts, so that its turn comes (game-free, unit tested). Events go by WSO Yappinator's names for them.
    /// </summary>
    internal sealed class WsoTurn
    {
        public enum Answer { Speak, Keep, Drop }

        /// <summary>How long a remark about something that just happened still fits (s).</summary>
        public const float Soon = 2f;

        /// <summary>The same for one that fits at any time, such as the greeting after a spawn (s).</summary>
        public const float Later = 12f;

        private static readonly string[] danger =
        {
            "Death", "Eject", "engineLost", "onGLOC", "partDetach", "engineDamage", "takeDamage", "noFlares",
            "RwrOn", "RwrOnFox1", "RwrOnFox2", "RwrOnFox3", "radarPingLocked"
        };

        private static readonly string[] patient =
        {
            "Spawn", "Disembark", "onSortieSuccess", "Touchdown", "Rearm", "fuelLow", "OutcomeVictory", "OutcomeDefeat",
            "Escalation", "EscalationTactical", "EscalationStrategic", "FirstNuke", "FirstNukeFriendly", "FirstNukeHostile"
        };

        private string kept;
        private float until;

        /// <summary>A line is wanted.</summary>
        /// <param name="lead">An ace or a mission's story has the radio.</param>
        /// <param name="others">Somebody else on the radio is talking.</param>
        public Answer Ask(string what, bool lead, bool others, float now)
        {
            if (!lead && (!others || Is(danger, what)))
            {
                kept = null; // what is said now makes an older remark stale
                return Answer.Speak;
            }
            if (what == "Idle") return Answer.Drop; // the mod asks for these again and again
            if (Waiting(now) && Is(patient, kept) && !Is(patient, what) && !Is(danger, what)) return Answer.Drop;
            kept = what;
            until = now + (Is(patient, what) ? Later : Soon);
            return Answer.Keep;
        }

        /// <summary>A line is kept: nobody else may start one.</summary>
        public bool Waiting(float now)
        {
            if (kept != null && now > until) kept = null;
            return kept != null;
        }

        /// <summary>The kept line, once, when the radio is free; otherwise null.</summary>
        public string Take(bool busy, float now)
        {
            if (busy || !Waiting(now)) return null;
            string what = kept;
            kept = null;
            return what;
        }

        /// <summary>Forget the kept line: the flight is over.</summary>
        public void Clear() => kept = null;

        private static bool Is(string[] names, string what) => Array.IndexOf(names, what) >= 0;
    }
}
