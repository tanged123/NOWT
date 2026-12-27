using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>A unit as a cargo bay sees it: its key in the game, its size (m) and its weight (kg).</summary>
    internal readonly struct CargoPiece : IEquatable<CargoPiece>
    {
        public readonly string Key;
        public readonly float Width, Length, Height, Mass;

        public CargoPiece(string key, float width, float length, float height, float mass)
        {
            Key = key; Width = width; Length = length; Height = height; Mass = mass;
        }

        public bool Equals(CargoPiece o) => Key == o.Key;
        public override bool Equals(object o) => o is CargoPiece p && Equals(p);
        public override int GetHashCode() => Key?.GetHashCode() ?? 0;
    }

    /// <summary>What became of a unit that was to go into a bay.</summary>
    internal enum CargoFit
    {
        /// <summary>It fits beside what is there.</summary>
        Fits,
        /// <summary>It fits once the rest is loaded in another order.</summary>
        FitsRearranged,
        TooHeavy,
        /// <summary>Too tall, wide or long for this bay even when it is empty.</summary>
        TooBig,
        NoRoom,
    }

    /// <summary>
    /// The load of one cargo bay under the game's rules, without the game: a list of units in loading order, where the
    /// packer puts each (<see cref="CargoFloor"/>), and the weight limit. For loading a transport nobody sits in; the
    /// hangar asks the game's own bay instead.
    /// </summary>
    internal sealed class CargoBay
    {
        /// <summary>The most units the game keeps in one load (Loadout.MAX_CARGO_UNITS).</summary>
        public const int MaxUnits = 64;

        public readonly float Width, Length, Height, MassLimit;

        private readonly List<CargoPiece> load = new List<CargoPiece>();
        private readonly List<(float x, float y)> places = new List<(float x, float y)>();
        private readonly Dictionary<(float, float), int[]> orders = new Dictionary<(float, float), int[]>(); // for one more of this size

        public CargoBay(float width, float length, float height, float massLimit)
        {
            Width = width; Length = length; Height = height; MassLimit = massLimit;
        }

        /// <summary>The units in loading order.</summary>
        public IReadOnlyList<CargoPiece> Load => load;

        public float Mass { get; private set; }

        /// <summary>
        /// Where a unit's near left corner is on the floor. The game moves the whole load to the middle of the bay, and
        /// so does this.
        /// </summary>
        public (float x, float y) Place(int i) => (places[i].x + shiftX, places[i].y + shiftY);

        private float shiftX, shiftY;

        /// <summary>
        /// Whether one more of this unit goes in. Looking for another order takes a while (up to about 0.05 s), so
        /// the answer is kept until the load changes.
        /// </summary>
        public CargoFit Check(CargoPiece unit) => Check(unit, out _);

        /// <summary>True when <see cref="Check(CargoPiece)"/> can answer without a search.</summary>
        public bool IsQuick(CargoPiece unit) => QuickCheck(unit) != null || orders.ContainsKey((unit.Width, unit.Length));

        /// <summary>Loads one more unit, in another order if that makes the room.</summary>
        public CargoFit Add(CargoPiece unit)
        {
            CargoFit fit = Check(unit, out int[] order);
            if (fit != CargoFit.Fits && fit != CargoFit.FitsRearranged) return fit;
            var with = new List<CargoPiece>(load) { unit };
            Set(order == null ? with : InOrder(with, order));
            return fit;
        }

        /// <summary>Loads as many of this unit as go in, and says how many did.</summary>
        public int Fill(CargoPiece unit)
        {
            int n = 0;
            while (n < MaxUnits)
            {
                CargoFit fit = Add(unit);
                if (fit != CargoFit.Fits && fit != CargoFit.FitsRearranged) break;
                n++;
            }
            return n;
        }

        /// <summary>Takes the last loaded unit of this key out. The rest is loaded again and keeps its order if it can.</summary>
        public bool Remove(string key)
        {
            int last = load.FindLastIndex(u => u.Key == key);
            if (last < 0) return false;
            var keep = new List<CargoPiece>(load);
            keep.RemoveAt(last);
            if (Pack(keep, null))
            {
                Set(keep);
                return true;
            }
            // Without that unit the others fall into places that don't hold them all.
            int[] order = CargoOrder.Best(Width, Length, Sizes(keep));
            if (order == null) return false;
            Set(InOrder(keep, order));
            return true;
        }

        /// <summary>Packs the load into as little of the bay's length as it can. False when it was already that tight.</summary>
        public bool Arrange()
        {
            int[] order = load.Count == 0 ? null : CargoOrder.Best(Width, Length, Sizes(load));
            if (order == null) return false;
            List<CargoPiece> after = InOrder(load, order);
            bool same = true;
            for (int i = 0; i < load.Count && same; i++) same = load[i].Equals(after[i]);
            if (same) return false;
            Set(after);
            return true;
        }

        public void Clear() => Set(new List<CargoPiece>());

        /// <summary>
        /// Takes over a load as it is saved, in its order. A unit that has no room is left out, as the game does when it
        /// loads the bay.
        /// </summary>
        public void Take(IEnumerable<CargoPiece> units)
        {
            var taken = new List<CargoPiece>();
            var floor = new CargoFloor(Width, Length);
            float mass = 0f;
            foreach (CargoPiece u in units)
            {
                if (taken.Count >= MaxUnits || u.Height > Height || u.Mass > MassLimit - mass || !floor.Add(u.Width, u.Length, out _, out _)) continue;
                mass += u.Mass;
                taken.Add(u);
            }
            Set(taken);
        }

        /// <summary>The answer when it needs no search, or null.</summary>
        private CargoFit? QuickCheck(CargoPiece unit)
        {
            if (unit.Height > Height || unit.Width > Width || unit.Length > Length || unit.Mass > MassLimit) return CargoFit.TooBig;
            if (unit.Mass > MassLimit - Mass) return CargoFit.TooHeavy;
            if (load.Count >= MaxUnits) return CargoFit.NoRoom;
            if (Pack(new List<CargoPiece>(load) { unit }, null)) return CargoFit.Fits;
            float area = unit.Width * unit.Length;
            foreach (CargoPiece u in load) area += u.Width * u.Length;
            return area > Width * Length ? CargoFit.NoRoom : (CargoFit?)null;
        }

        private CargoFit Check(CargoPiece unit, out int[] order)
        {
            order = null;
            CargoFit? quick = QuickCheck(unit);
            if (quick != null) return quick.Value;
            var size = (unit.Width, unit.Length);
            if (!orders.TryGetValue(size, out order))
                orders[size] = order = CargoOrder.Best(Width, Length, Sizes(new List<CargoPiece>(load) { unit }));
            return order == null ? CargoFit.NoRoom : CargoFit.FitsRearranged;
        }

        /// <summary>Loads the units in this order into an empty bay. False when one has no room.</summary>
        private bool Pack(List<CargoPiece> units, List<(float x, float y)> to)
        {
            var floor = new CargoFloor(Width, Length);
            foreach (CargoPiece u in units)
            {
                if (!floor.Add(u.Width, u.Length, out float x, out float y)) return false;
                to?.Add((x, y));
            }
            return true;
        }

        private void Set(List<CargoPiece> units)
        {
            load.Clear();
            load.AddRange(units);
            orders.Clear();
            places.Clear();
            Pack(load, places);
            Mass = 0f;
            float right = 0f, top = 0f;
            for (int i = 0; i < load.Count; i++)
            {
                Mass += load[i].Mass;
                right = Math.Max(right, places[i].x + load[i].Width);
                top = Math.Max(top, places[i].y + load[i].Length);
            }
            shiftX = (Width - right) / 2f;
            shiftY = (Length - top) / 2f;
        }

        private static List<(float width, float length)> Sizes(List<CargoPiece> units) => units.ConvertAll(u => (u.Width, u.Length));

        private static List<CargoPiece> InOrder(List<CargoPiece> units, int[] order)
        {
            var sorted = new List<CargoPiece>(order.Length);
            foreach (int i in order) sorted.Add(units[i]);
            return sorted;
        }
    }
}
