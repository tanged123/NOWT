using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// How wide the band of a watched unit is, and where its columns are: only as wide as what the unit has to show, so
    /// that a truck or a pilot under a parachute doesn't get a fighter's band with empty columns. From the left: the
    /// damage picture, the single readings, a pair over each other, the target over what it is doing, the weapons.
    /// Always equally high. In the HUD canvas's units, y down from the band's top. No game or Unity types.
    /// </summary>
    internal sealed class WatchShape
    {
        public const float Pad = 20f, Ring = 196f, RingX = 10f, Gap = 28f;
        public const float NameY = 10f, NameH = 32f, WhoY = 41f, WhoH = 24f; // the name, and the line that says who that is
        public const float RowA = 74f, RowB = 130f, HintY = 188f, H = 228f;  // the readings, the second of a pair, the keys
        public const float PairW = 108f, AimW = 290f, GunW = 268f, GunY = 14f;

        /// <summary>The most a name may widen the band to; what is longer than that is cut.</summary>
        public const float HeadMax = 900f;

        public float W { get; private set; }
        /// <summary>Where the texts begin.</summary>
        public float X0 { get; private set; }
        public float PairX { get; private set; }
        public float AimX { get; private set; }
        /// <summary>Wider than <see cref="AimW"/> when the name or the keys need more room than the readings.</summary>
        public float AimWidth { get; private set; }
        /// <summary>Where the name and the line under it must end.</summary>
        public float HeadEnd { get; private set; }
        /// <summary>0 without weapons to show.</summary>
        public float GunX { get; private set; }

        private readonly List<float> singles = new List<float>();

        /// <summary>Where a single reading begins.</summary>
        public float SingleX(int i) => singles[i];

        /// <summary>
        /// ring: it has a damage picture. readings: the widths of the single ones. pair, aim, guns: it has those columns.
        /// head and keys: the widths of the name (or the line under it) and of the row of keys.
        /// </summary>
        public static WatchShape Of(bool ring, IReadOnlyList<float> readings, bool pair, bool aim, bool guns, float head, float keys)
        {
            var s = new WatchShape { X0 = ring ? RingX + Ring + 18f : Pad };
            float x = s.X0;
            foreach (float w in readings) { s.singles.Add(x); x += w + Gap; }
            s.PairX = x;
            if (pair) x += PairW + Gap;
            s.AimX = x;
            if (aim) x += AimW + Gap;
            float side = guns ? Gap + GunW : 0f;
            s.HeadEnd = Math.Max(x - Gap, s.X0 + Math.Max(Math.Min(head, HeadMax), keys - side));
            if (aim) s.AimWidth = s.HeadEnd - s.AimX;
            if (guns) s.GunX = s.HeadEnd + Gap;
            s.W = s.HeadEnd + side + Pad;
            return s;
        }
    }
}
