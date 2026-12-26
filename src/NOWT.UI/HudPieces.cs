using System.Collections.Generic;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>The HUD's pieces that marker labels make room for. A piece adds itself when it is built.</summary>
    internal static class HudPieces
    {
        private static readonly List<RectTransform> pieces = new List<RectTransform>();
        private static readonly Vector3[] corners = new Vector3[4];

        public static void Add(RectTransform piece) => pieces.Add(piece);

        /// <summary>Where those that show are now, in board pixels from the canvas's top left corner.</summary>
        public static void Showing(List<ScreenRect> into, Vector2 corner, float scale)
        {
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                RectTransform rt = pieces[i];
                if (rt == null) { pieces.RemoveAt(i); continue; }
                if (!rt.gameObject.activeInHierarchy) continue;
                rt.GetWorldCorners(corners);
                into.Add(new ScreenRect((corners[0].x - corner.x) / scale, (corners[2].x - corner.x) / scale,
                    (corner.y - corners[2].y) / scale, (corner.y - corners[0].y) / scale));
            }
        }
    }
}
