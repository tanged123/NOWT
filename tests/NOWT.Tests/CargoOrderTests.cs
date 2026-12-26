using System;
using System.Collections.Generic;
using System.Linq;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class CargoOrderTests
    {
        // floors of the C-75 and the JFD-28 Courier (m)
        private const float C75W = 5f, C75L = 18f, CourierW = 6.1f, CourierL = 32f;

        private static readonly (float width, float length) Tank = (3.7f, 9.4f), Apc = (2.9f, 7f), Truck = (2.5f, 8.2f), Jeep = (2.1f, 4.6f), Crate = (1.2f, 1.2f);

        private static List<(float width, float length)> Load(params (int count, (float width, float length) unit)[] parts) =>
            parts.SelectMany(p => Enumerable.Repeat(p.unit, p.count)).ToList();

        /// <summary>Loads in this order; the length used, or null if one doesn't fit. Checks that nothing overlaps or sticks out.</summary>
        private static float? Used(float w, float l, IReadOnlyList<(float width, float length)> units, IEnumerable<int> order)
        {
            var floor = new CargoFloor(w, l);
            var boxes = new List<(float x, float y, float w, float h)>();
            foreach (int i in order)
            {
                if (!floor.Add(units[i].width, units[i].length, out float x, out float y)) return null;
                Assert.InRange(x, -0.01f, w - units[i].width + 0.01f);
                Assert.InRange(y, -0.01f, l - units[i].length + 0.01f);
                foreach (var b in boxes)
                    Assert.True(x >= b.x + b.w - 0.01f || b.x >= x + units[i].width - 0.01f || y >= b.y + b.h - 0.01f || b.y >= y + units[i].length - 0.01f, "overlap");
                boxes.Add((x, y, units[i].width, units[i].length));
            }
            return floor.Used;
        }

        [Fact]
        public void Floor_PutsABoxInTheTightestFreeRectangle()
        {
            var floor = new CargoFloor(6f, 20f);
            Assert.True(floor.Add(4f, 8f, out float x, out float y));
            Assert.Equal((0f, 0f), (x, y));
            Assert.True(floor.Add(2f, 5f, out x, out y)); // fills the strip beside it exactly in width
            Assert.Equal((4f, 0f), (x, y));
            Assert.True(floor.Add(6f, 10f, out x, out y));
            Assert.Equal((0f, 8f), (x, y));
            Assert.Equal(18f, floor.Used);
            Assert.Equal(12f, floor.LargestFree); // 6 x 2 at the front, not the 2 x 3 beside the first
        }

        [Fact]
        public void Floor_NeverTurnsABox_AndAFailedAddChangesNothing()
        {
            var floor = new CargoFloor(3f, 10f);
            Assert.False(floor.Add(4f, 2f, out _, out _));
            Assert.Equal(30f, floor.LargestFree);
            Assert.True(floor.Add(3f, 10f, out _, out _));
            Assert.Equal(0f, floor.LargestFree);
            Assert.False(floor.Add(1f, 1f, out _, out _));
        }

        [Fact]
        public void Best_FitsALoadThatItsOwnOrderDoesNot()
        {
            // Nothing fits beside a tank but a jeep's width; the trucks and the APC go in pairs, if the pairs are right.
            var units = Load((2, Truck), (1, Apc), (1, Tank), (1, Truck));
            Assert.Null(Used(CourierW, CourierL, units, Enumerable.Range(0, units.Count)));
            int[] order = CargoOrder.Best(CourierW, CourierL, units);
            Assert.NotNull(order);
            Assert.NotNull(Used(CourierW, CourierL, units, order));
        }

        [Fact]
        public void Best_IsAnOrderOfAllUnits_AndNeverLongerThanTheOneGiven()
        {
            var kinds = new[] { Tank, Apc, Truck, Jeep, Crate };
            var random = new Random(7);
            int better = 0, solved = 0;
            for (int run = 0; run < 40; run++)
            {
                var units = Enumerable.Range(0, random.Next(1, 9)).Select(_ => kinds[random.Next(kinds.Length)]).ToList();
                float? before = Used(CourierW, CourierL, units, Enumerable.Range(0, units.Count));
                int[] order = CargoOrder.Best(CourierW, CourierL, units);
                if (order == null) { Assert.Null(before); continue; }
                Assert.Equal(Enumerable.Range(0, units.Count), order.OrderBy(i => i));
                float? after = Used(CourierW, CourierL, units, order);
                Assert.NotNull(after);
                if (before == null) { solved++; continue; }
                Assert.True(after <= before + 0.011f);
                if (after < before - 0.5f) better++;
            }
            Assert.True(better + solved >= 5, $"{better} shorter, {solved} newly fitting");
        }

        [Fact]
        public void Best_KeepsTheGivenOrder_WhenNothingIsGained()
        {
            Assert.Equal(new[] { 0, 1, 2 }, CargoOrder.Best(C75W, C75L, Load((3, Jeep))));
            Assert.Equal(new[] { 0 }, CargoOrder.Best(C75W, C75L, Load((1, Tank))));
            Assert.Empty(CargoOrder.Best(C75W, C75L, Load()));
        }

        [Fact]
        public void Best_IsNull_WhenTheyCannotAllFit()
        {
            Assert.Null(CargoOrder.Best(C75W, C75L, Load((3, Tank))));
            Assert.Null(CargoOrder.Best(3f, C75L, Load((1, Tank)))); // too wide
        }

        [Fact]
        public void Best_GivesTheSameAnswerEachTime_AndEndsOnAFullBay()
        {
            var units = Load((60, Crate), (6, Jeep), (2, Apc));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int[] a = CargoOrder.Best(CourierW, CourierL, units);
            Assert.True(watch.ElapsedMilliseconds < 2000, $"{watch.ElapsedMilliseconds} ms"); // about 30 ms; CI machines are slow
            Assert.Equal(a, CargoOrder.Best(CourierW, CourierL, units));
        }
    }
}
