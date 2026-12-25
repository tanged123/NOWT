using System;

namespace NOWT
{
    /// <summary>
    /// Where the HUD's left column (<see cref="LeftColumn"/>) goes beside the game's full-screen map. The map stands in
    /// the middle with a row of buttons on each side, and a button opens a panel on its side of the screen. In board
    /// pixels from the left edge of the HUD area; no Unity types, so it is unit tested.
    /// </summary>
    internal readonly struct MapSide
    {
        /// <summary>Smaller than this the column isn't readable any more.</summary>
        public const float MinScale = 0.75f;

        private const float Gap = 8f, Needs = LeftColumn.X + LeftColumn.W + Gap;

        /// <summary>False when neither side has room: the column stays hidden.</summary>
        public readonly bool Fits;
        /// <summary>How far right the column's layer moves, and its size (1 = as in flight).</summary>
        public readonly float Shift, Scale;
        /// <summary>Widest a line may be, in the column's own pixels.</summary>
        public readonly float Room;

        private MapSide(float shift, float scale, float room)
        {
            Fits = true;
            Shift = shift;
            Scale = scale;
            Room = room;
        }

        /// <summary>
        /// The place for the column: its usual corner if the free strip there is wide enough, else the top right corner,
        /// else the corner that can hold it at a smaller size, the usual one first.
        /// </summary>
        /// <param name="width">Width of the HUD area.</param>
        /// <param name="left">Where the map's things start on the left (its buttons, or the panel open there).</param>
        /// <param name="right">Where they end on the right.</param>
        public static MapSide Place(float width, float left, float right)
        {
            float l = left / Needs, r = (width - right) / Needs;
            if (l >= 1f) return new MapSide(0f, 1f, left - LeftColumn.X - Gap);
            if (r >= 1f) return Right(width, 1f);
            if (l >= MinScale) return new MapSide(0f, l, LeftColumn.W);
            return r >= MinScale ? Right(width, r) : default;
        }

        /// <summary>As far from the right edge as it otherwise is from the left one.</summary>
        private static MapSide Right(float width, float scale) =>
            new MapSide(width - (2f * LeftColumn.X + LeftColumn.W) * scale, scale, LeftColumn.W);
    }
}
