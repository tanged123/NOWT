using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    /// <summary>
    /// Places boxes on a cargo bay's floor exactly as the game does (its RectPacker, game-free): each box goes into the
    /// free rectangle it leaves the least room in, at the corner nearest the origin, never turned and never moved later.
    /// So where a load ends up depends only on the order it is put in.
    /// </summary>
    internal sealed class CargoFloor
    {
        private const float Eps = 0.001f; // the game's own tolerance

        private struct Box
        {
            public float x, y, w, h;
            public float Right => x + w;
            public float Top => y + h;
        }

        private readonly float width, length;
        private readonly List<Box> free = new List<Box>();
        private readonly List<Box> split = new List<Box>(4);

        /// <summary>How far along the bay the load reaches.</summary>
        public float Used { get; private set; }

        /// <summary>Work done since this was made, for a search that must end after a set effort.</summary>
        public long Steps { get; private set; }

        public CargoFloor(float width, float length)
        {
            this.width = width;
            this.length = length;
            Clear();
        }

        public void Clear()
        {
            free.Clear();
            free.Add(new Box { w = width, h = length });
            Used = 0f;
        }

        /// <summary>The largest single free rectangle, in square metres.</summary>
        public float LargestFree => free.Count == 0 ? 0f : free.Max(f => f.w * f.h);

        /// <summary>Puts a box in and says where. False, and nothing changes, if there is no room.</summary>
        public bool Add(float w, float h, out float x, out float y)
        {
            int best = -1;
            float bestShort = float.MaxValue, bestLong = float.MaxValue;
            for (int i = 0; i < free.Count; i++)
            {
                Box f = free[i];
                if (f.w < w - Eps || f.h < h - Eps) continue;
                float a = f.w - w, b = f.h - h;
                float s = Math.Min(a, b), l = Math.Max(a, b);
                if (s < bestShort - Eps || (Math.Abs(s - bestShort) < Eps && l < bestLong - Eps))
                {
                    best = i; bestShort = s; bestLong = l;
                }
            }
            x = y = 0f;
            Steps += free.Count;
            if (best < 0) return false;
            var placed = new Box { x = x = free[best].x, y = y = free[best].y, w = w, h = h };
            Used = Math.Max(Used, placed.Top);

            // The order of the free list decides ties, so it is kept as the game keeps it.
            int n = free.Count;
            for (int i = 0; i < n; i++)
            {
                if (!Split(free[i], placed)) continue;
                free.AddRange(split);
                free.RemoveAt(i--);
                n--;
            }
            Prune();
            return true;
        }

        private bool Split(Box f, Box p)
        {
            split.Clear();
            if (!(f.x < p.Right - Eps && f.Right > p.x + Eps && f.y < p.Top - Eps && f.Top > p.y + Eps)) return false;
            if (p.x > f.x + Eps && p.x < f.Right - Eps) split.Add(new Box { x = f.x, y = f.y, w = p.x - f.x, h = f.h });
            if (p.Right < f.Right - Eps) split.Add(new Box { x = p.Right, y = f.y, w = f.Right - p.Right, h = f.h });
            if (p.y > f.y + Eps && p.y < f.Top - Eps) split.Add(new Box { x = f.x, y = f.y, w = f.w, h = p.y - f.y });
            if (p.Top < f.Top - Eps) split.Add(new Box { x = f.x, y = p.Top, w = f.w, h = f.Top - p.Top });
            return true;
        }

        private void Prune()
        {
            for (int i = 0; i < free.Count; i++)
            {
                Steps += free.Count - i;
                for (int j = i + 1; j < free.Count; j++)
                {
                    if (Inside(free[i], free[j])) { free.RemoveAt(i--); break; }
                    if (Inside(free[j], free[i])) free.RemoveAt(j--);
                }
            }
        }

        private static bool Inside(Box a, Box b) =>
            a.x >= b.x - Eps && a.Right <= b.Right + Eps && a.y >= b.y - Eps && a.Top <= b.Top + Eps;
    }

    /// <summary>
    /// Finds the order to load units in so that they take up as little of the bay's length as possible, which leaves
    /// one open stretch of floor for more. The game offers no other way to move cargo: it can't turn a unit or put it
    /// at a chosen spot.
    /// </summary>
    internal static class CargoOrder
    {
        private const long Effort = 500000; // packing steps, so that a click never waits long (about 0.05 s at most)

        /// <summary>
        /// The best order found, as indexes into the units given, or null if no order found fits them all. The same
        /// load always gives the same answer. The order they came in is kept unless another is really better.
        /// </summary>
        public static int[] Best(float bayWidth, float bayLength, IReadOnlyList<(float width, float length)> units)
        {
            int n = units.Count;
            float shortest = Shortest(bayWidth, units);
            if (shortest > bayLength + 0.01f || units.Any(u => u.width > bayWidth + 0.01f)) return null;
            var floor = new CargoFloor(bayWidth, bayLength);
            int[] order = Enumerable.Range(0, n).ToArray();
            int[] best = order;
            Result bestResult = Try(floor, units, order);

            // Orders that pack well by themselves: largest first, by several meanings of large.
            var starts = new Func<(float width, float length), float>[]
            {
                u => u.width * u.length, u => u.length, u => u.width, u => Math.Max(u.width, u.length), u => u.width + u.length,
            };
            foreach (Func<(float width, float length), float> size in starts)
                Keep(order.OrderByDescending(i => size(units[i])).ThenByDescending(i => units[i].width * units[i].length).ToArray());

            // Then small changes to the best one, kept when they are no worse.
            var random = new Random(1);
            int[] current = best;
            Result currentResult = bestResult;
            while (n > 1 && floor.Steps < Effort && !(bestResult.Fits(n) && bestResult.used <= shortest + 0.01f))
            {
                int from = random.Next(n), to = random.Next(n);
                if (Same(units[current[from]], units[current[to]]))
                {
                    if (units.All(u => Same(u, units[0]))) break;
                    continue;
                }
                List<int> next = current.ToList();
                int moved = next[from];
                if (random.Next(2) == 0) { next[from] = next[to]; next[to] = moved; }
                else { next.RemoveAt(from); next.Insert(to, moved); }
                int[] tried = next.ToArray();
                Result r = Try(floor, units, tried);
                if (currentResult.BetterThan(r)) continue;
                current = tried;
                currentResult = r;
                if (r.BetterThan(bestResult)) { best = tried; bestResult = r; }
            }
            return bestResult.Fits(n) ? best : null;

            void Keep(int[] candidate)
            {
                Result r = Try(floor, units, candidate);
                if (!r.BetterThan(bestResult)) return;
                best = candidate;
                bestResult = r;
            }
        }

        /// <summary>No order can use less of the bay's length than this.</summary>
        private static float Shortest(float bayWidth, IReadOnlyList<(float width, float length)> units) =>
            units.Count == 0 ? 0f : Math.Max(units.Max(u => u.length), units.Sum(u => u.width * u.length) / bayWidth);

        private static bool Same((float width, float length) a, (float width, float length) b) => a.width == b.width && a.length == b.length;

        private struct Result
        {
            public int placed;
            public float area, used, open;

            public bool Fits(int count) => placed == count;

            /// <summary>More floor covered (all units in, at best), then a shorter load, then a larger open floor.</summary>
            public bool BetterThan(Result o)
            {
                if (placed != o.placed || Math.Abs(area - o.area) > 0.01f) return Math.Abs(area - o.area) > 0.01f ? area > o.area : placed > o.placed;
                if (Math.Abs(used - o.used) > 0.01f) return used < o.used;
                return open > o.open + 0.01f;
            }
        }

        private static Result Try(CargoFloor floor, IReadOnlyList<(float width, float length)> units, int[] order)
        {
            floor.Clear();
            var r = new Result();
            foreach (int i in order)
            {
                if (!floor.Add(units[i].width, units[i].length, out _, out _)) continue; // a later one may still fit
                r.placed++;
                r.area += units[i].width * units[i].length;
            }
            r.used = floor.Used;
            r.open = floor.LargestFree;
            return r;
        }
    }
}
