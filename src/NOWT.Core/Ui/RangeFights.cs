using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    /// <summary>The test range's random dogfights, in the order its menu lists them.</summary>
    internal enum RangeFight { ModdedJet, Superplane, Mixed, Boss, Intercept, Anything, Submarine }

    /// <summary>What picking a random fight needs to know about one installed aircraft.</summary>
    internal sealed class RangePlane
    {
        public string key;
        public AircraftGroup group;
        public bool modded;
        public bool airToAir; // has weapons against aircraft

        public bool Fighter => airToAir && group == AircraftGroup.Fighters;
        public bool Superplane => airToAir && group == AircraftGroup.Superplanes;
    }

    /// <summary>
    /// Picks who flies in the test range's random fights (game-free, unit tested). It remembers what it picked and
    /// leaves the recent half of the choices out, so the same aircraft doesn't come up again and again.
    /// </summary>
    internal sealed class RangePicker
    {
        /// <summary>A leader never comes alone: at least this many fly in a boss or intercept fight.</summary>
        public const int WithEscorts = 3;

        /// <summary>No more types than this in one fight: each loads its own textures and weapons.</summary>
        public const int MostTypes = 8;

        private const int Remembered = 64;

        /// <summary>Every aircraft of the game itself, by key. All others come from mods.</summary>
        private static readonly HashSet<string> Vanilla = new HashSet<string>(
            ("COIN trainer VTOLTrainer1 AttackHelo1 UtilityHelo1 QuadVTOL1 CAS1 EW1 Fighter1 SmallFighter1 Multirole1 FastBomber1 "
            + "Darkreach CargoJet1 UCAV1 UFO").Split(' '), StringComparer.OrdinalIgnoreCase);

        private readonly Random random;
        private readonly List<string> recent = new List<string>(); // latest last

        public RangePicker(Random random) => this.random = random;

        public static bool IsModded(string key) => !Vanilla.Contains(key);

        /// <summary>Counts as just seen, for one the player chose by hand.</summary>
        public void Note(string key)
        {
            recent.Remove(key);
            recent.Add(key);
            if (recent.Count > Remembered) recent.RemoveAt(0);
        }

        /// <summary>One of the choices that hasn't come up lately; null with none to choose from.</summary>
        public T Fresh<T>(IEnumerable<T> choices, Func<T, string> keyOf) where T : class
        {
            List<T> all = choices.ToList();
            if (all.Count == 0) return null;
            var seen = new HashSet<string>(recent.Where(k => all.Any(c => keyOf(c) == k)).Reverse().Take(all.Count / 2));
            List<T> fresh = all.Where(c => !seen.Contains(keyOf(c))).ToList();
            T pick = fresh[random.Next(fresh.Count)];
            Note(keyOf(pick));
            return pick;
        }

        /// <summary>
        /// The aircraft of one fight, one entry for each opponent, its leader first. Empty when nothing suitable is
        /// installed. Without modded fighters the game's own fill in.
        /// </summary>
        public List<RangePlane> Fight(RangeFight kind, int count, IReadOnlyCollection<RangePlane> planes)
        {
            if (kind == RangeFight.Submarine) return Same(planes.Where(p => p.group == AircraftGroup.Subs).ToList(), count);
            planes = planes.Where(p => p.group != AircraftGroup.Subs).ToList(); // boats, though the game counts them as aircraft
            List<RangePlane> fighters = planes.Where(p => p.Fighter && p.modded).ToList();
            if (fighters.Count == 0) fighters = planes.Where(p => p.Fighter).ToList();
            List<RangePlane> superplanes = planes.Where(p => p.Superplane).ToList();
            switch (kind)
            {
                case RangeFight.ModdedJet: return Same(fighters, count);
                case RangeFight.Superplane: return Same(superplanes, count);
                case RangeFight.Mixed: return Different(fighters.Concat(superplanes).ToList(), Math.Max(count, 2));
                case RangeFight.Boss: return Led(superplanes, fighters, count);
                case RangeFight.Intercept:
                    return Led(planes.Where(p => p.group == AircraftGroup.Bombers || p.group == AircraftGroup.Superheavies || p.group == AircraftGroup.Support).ToList(), fighters, count);
                default: return Same(planes.ToList(), count);
            }
        }

        private List<RangePlane> Same(List<RangePlane> from, int count)
        {
            RangePlane p = Fresh(from, x => x.key);
            return p == null ? new List<RangePlane>() : Enumerable.Repeat(p, count).ToList();
        }

        private List<RangePlane> Different(List<RangePlane> from, int count)
        {
            var flight = new List<RangePlane>();
            while (flight.Count < Math.Min(count, MostTypes) && from.Count > 0)
            {
                RangePlane p = Fresh(from, x => x.key);
                flight.Add(p);
                from.Remove(p);
            }
            int types = flight.Count;
            while (types == MostTypes && flight.Count < count) flight.Add(flight[flight.Count - types]); // the same types again
            return flight;
        }

        private List<RangePlane> Led(List<RangePlane> leaders, List<RangePlane> escorts, int count)
        {
            List<RangePlane> flight = Same(leaders, 1);
            if (flight.Count > 0) flight.AddRange(Same(escorts, Math.Max(count, WithEscorts) - 1));
            return flight;
        }
    }
}
