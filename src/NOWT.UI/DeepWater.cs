using System;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Where ships and submarines can be put. Most of the sea on the game's maps has no floor at all, only the shallows
    /// near land do, so water is deep wherever nothing solid stands at or above that depth.
    /// </summary>
    internal static class DeepWater
    {
        private const float Depth = 35f, Highest = 8000f, Step = 1000f; // m

        public static bool At(Vector3 p)
        {
            p.y = Datum.LocalSeaY;
            return !Physics.Linecast(p + Vector3.up * Highest, p + Vector3.down * Depth, PhysicsLayers.StaticsMask);
        }

        /// <summary>The usable place nearest to one, within reach (m). The place it gives is at sea level.</summary>
        public static bool Find(Vector3 near, float reach, Func<Vector3, bool> usable, out Vector3 at)
        {
            near.y = Datum.LocalSeaY;
            bool found = PlaceSearch.Find(reach, Step, (x, z) => usable(near + new Vector3(x, 0f, z)), out float dx, out float dz);
            at = near + new Vector3(dx, 0f, dz);
            return found;
        }

        /// <summary>Deep there and all around, this far out (m).</summary>
        public static bool Around(Vector3 p, float room)
        {
            if (!At(p)) return false;
            for (int i = 0; i < 8; i++)
                if (!At(p + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * room)) return false;
            return true;
        }
    }
}
