using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    /// <summary>The groups of enemy ships the test range's menu can send, smallest first.</summary>
    internal enum NavalGroup { Boats, Pair, Strike, Fleet }

    /// <summary>What picking a naval group needs to know about one ship type.</summary>
    internal sealed class RangeShip
    {
        public string key;
        public int group; // its place in UnitGroups.Ships
    }

    /// <summary>
    /// Which ships make up a naval group and how they sail (game-free, unit tested). A group is a few types at most,
    /// because each type that hasn't been seen yet loads its model and textures.
    /// </summary>
    internal static class NavalGroups
    {
        private const int Battleships = 1, Cruisers = 2, Destroyers = 3, Frigates = 4, Boats = 5; // in UnitGroups.Ships

        private static readonly int[] Escorts = { Destroyers, Frigates };

        /// <summary>Each part of a group: how many ships of one type, and the classes that type may come from.</summary>
        private static (int count, int[] classes)[] Parts(NavalGroup kind)
        {
            switch (kind)
            {
                case NavalGroup.Boats: return new[] { (3, new[] { Boats }) };
                case NavalGroup.Pair: return new[] { (1, new[] { Destroyers }), (1, new[] { Frigates }) };
                case NavalGroup.Strike: return new[] { (1, new[] { Cruisers }), (3, Escorts) };
                default: return new[] { (1, new[] { Battleships }), (1, new[] { Cruisers }), (2, new[] { Destroyers }), (2, new[] { Frigates }) };
            }
        }

        public static int Size(NavalGroup kind) => Parts(kind).Sum(p => p.count);

        /// <summary>The ships of one group, its flagship first; empty if a class it needs isn't there.</summary>
        public static List<RangeShip> Pick(NavalGroup kind, IReadOnlyCollection<RangeShip> ships, RangePicker picker)
        {
            var group = new List<RangeShip>();
            foreach ((int count, int[] classes) in Parts(kind))
            {
                RangeShip s = picker.Fresh(ships.Where(x => classes.Contains(x.group)), x => x.key);
                if (s == null) return new List<RangeShip>();
                group.AddRange(Enumerable.Repeat(s, count));
            }
            return group;
        }

        /// <summary>
        /// Where ship number i sails, from the flagship at 0 (m): the others in pairs to its sides, each pair further back.
        /// </summary>
        public static void Station(int i, out float side, out float ahead)
        {
            int pair = (i + 1) / 2;
            side = i == 0 ? 0f : i % 2 == 1 ? -800f : 800f;
            ahead = -900f * pair;
        }
    }

    /// <summary>Looks for a usable place, nearest first (game-free, unit tested).</summary>
    internal static class PlaceSearch
    {
        private const int Directions = 16;

        /// <summary>
        /// Tries the middle, then rings around it <paramref name="step"/> apart out to <paramref name="reach"/> (m).
        /// x and z are from the middle.
        /// </summary>
        public static bool Find(float reach, float step, Func<float, float, bool> usable, out float x, out float z)
        {
            x = z = 0f;
            if (usable(0f, 0f)) return true;
            for (float r = step; r <= reach; r += step)
                for (int i = 0; i < Directions; i++)
                {
                    double a = 2 * Math.PI * i / Directions;
                    x = (float)(r * Math.Sin(a));
                    z = (float)(r * Math.Cos(a));
                    if (usable(x, z)) return true;
                }
            x = z = 0f;
            return false;
        }
    }
}
