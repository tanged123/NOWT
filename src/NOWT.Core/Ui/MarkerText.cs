using System;

namespace NOWT
{
    /// <summary>Fits long marker names to the HUD and the minimap (game-free, unit tested).</summary>
    internal static class MarkerText
    {
        /// <summary>The longest name that fits beside its distance on the minimap.</summary>
        public const int MapLength = 18;

        /// <summary>
        /// A marker's name on the minimap. A long one is cut to its telling part: without what is in brackets, and of
        /// "Ships: battleship row 2" or "Bombing range: buildings, guns" the kind only if it is more than one word.
        /// </summary>
        public static string ForMap(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length <= MapLength) return name;
            int bracket = name.IndexOf(" (", StringComparison.Ordinal);
            if (bracket > 0) name = name.Substring(0, bracket);
            int colon = name.IndexOf(": ", StringComparison.Ordinal);
            if (colon > 0)
            {
                string kind = name.Substring(0, colon);
                name = kind.IndexOf(' ') > 0 ? kind : name.Substring(colon + 2).Trim();
            }
            return name.Length <= MapLength ? name : name.Substring(0, MapLength - 1).TrimEnd() + "…";
        }

        /// <summary>
        /// How far sideways a label has to move to be whole on a screen this wide: 0 when it is. One too wide for the
        /// screen starts at its left edge.
        /// </summary>
        public static float ShiftOnScreen(float left, float right, float width, float margin)
        {
            float shift = right > width - margin ? width - margin - right : 0f;
            return left + shift < margin ? margin - left : shift;
        }
    }
}
