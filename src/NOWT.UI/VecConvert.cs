using UnityEngine;
using static NOWT.GunLeadMath;

namespace NOWT.UI
{
    /// <summary>Unity vectors to and from the game-free maths' double vectors (GunLeadMath.Vec).</summary>
    internal static class VecConvert
    {
        public static Vec V(Vector3 v) => new Vec(v.x, v.y, v.z);
        public static Vector3 U(Vec v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
    }
}
