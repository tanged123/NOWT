using System.Globalization;
using System.Text;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Remembers the last seconds of flight and, when the aircraft departs (its angle of attack shoots far past any
    /// stall), puts them into one log line: what was flying it, and how it got there. Pure logic, no Unity, so it can
    /// be unit tested.
    /// </summary>
    internal sealed class FlipRecorder
    {
        /// <summary>Angle of attack (deg) that counts as a flip, and the one it must come back under before the next.</summary>
        public const float FlipAoA = 45f, CalmAoA = 20f;
        /// <summary>Seconds between remembered moments, and how many are kept (3 s).</summary>
        public const float Step = 0.25f;
        public const int Kept = 12;

        /// <summary>One moment of flight. Stick: + = nose up.</summary>
        public struct Moment
        {
            public float Time, Speed, AoA, NoseUpRate, RollRate, Stick;
            /// <summary>Who had the stick: "keys", "mouse aim", "stall recovery".</summary>
            public string Pilot;
        }

        private readonly Moment[] ring = new Moment[Kept];
        private int count, next;
        private bool flipped;

        /// <summary>Forget everything (another aircraft, or not in forward flight).</summary>
        public void Reset() { count = next = 0; flipped = false; }

        /// <summary>One physics tick. Returns the story of the flip on the tick it happens, else null.</summary>
        public string Add(Moment m)
        {
            float a = m.AoA < 0f ? -m.AoA : m.AoA;
            if (flipped && a < CalmAoA) flipped = false;
            bool flip = !flipped && a > FlipAoA;
            if (flip || count == 0 || m.Time - ring[(next + Kept - 1) % Kept].Time >= Step - 1e-4f)
            {
                ring[next] = m;
                next = (next + 1) % Kept;
                if (count < Kept) count++;
            }
            if (!flip) return null;
            flipped = true;
            return Story(m.Time);
        }

        private string Story(float now)
        {
            var sb = new StringBuilder();
            string pilot = null;
            for (int i = 0; i < count; i++)
            {
                Moment m = ring[(next + Kept - count + i) % Kept];
                if (i > 0) sb.Append(" | ");
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0:0.0}s", m.Time - now);
                if (m.Pilot != pilot) sb.Append(' ').Append(pilot = m.Pilot);
                sb.AppendFormat(CultureInfo.InvariantCulture, " {0:0} km/h AoA {1:0} pitch {2:0}/s roll {3:0}/s stick {4:0.0}",
                    m.Speed * 3.6f, m.AoA, m.NoseUpRate, m.RollRate, m.Stick);
            }
            return sb.ToString();
        }
    }
}
