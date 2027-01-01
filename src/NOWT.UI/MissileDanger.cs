using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The colour of a missile coming at you, the same on the arcs around the aircraft and on the missile radar: HUD green
    /// far away, the game's warning yellow at about 4 km, its alert red from 1 km (MissileArcMath). Colour only ever says
    /// how close the danger is; letters say what sort of missile it is.
    /// </summary>
    internal static class MissileDanger
    {
        public static Color Colour(float distance)
        {
            MissileArcMath.Danger(MissileArcMath.Closeness(distance), out float warning, out float alert);
            return Color.Lerp(Color.Lerp(HudB.Ink, Ui.HudWarning, warning), Ui.HudAlert, alert);
        }

        /// <summary>A dark backing in the colour's own hue, for text in it.</summary>
        public static Color Backing(Color c) => new Color(c.r * 0.25f, c.g * 0.25f, c.b * 0.25f, 0.55f);
    }
}
