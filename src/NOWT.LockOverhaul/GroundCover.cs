using UnityEngine;

namespace NOWT.LockOverhaul
{
    /// <summary>
    /// Locks on low targets: the ground behind them hides them, so they take longer to lock.
    /// Heat: unless you are behind them where the engine's heat stands out; low and head-on can't lock at all.
    /// Radar: unless they fly toward or away from you (Doppler); low and beaming / hovering can't lock at all.
    ///   lowness    - 0 at "Ground Cover Height" above the ground, 1 at a fifth of it (or lower);
    ///   background - 1 with the ground behind the target (you look level or down at it), 0.4 against the sky;
    ///   tail       - 1 straight behind the target, 0 side-on or ahead.
    /// </summary>
    internal static class GroundCover
    {
        /// <summary>Heat seeker: lock time multiplier (1 = normal) and whether the lock can't complete at all.</summary>
        public static float Multiplier(Unit target, Vector3 origin, out bool blocked)
        {
            blocked = false;
            float clutter = Clutter(target, origin, out Vector3 los);
            if (clutter <= 0f) return 1f;
            float tail = Mathf.Clamp01(Vector3.Dot(target.transform.forward, los)); // engine heat from behind
            return Hardness(clutter, tail, out blocked);
        }

        /// <summary>
        /// Radar: a low target against the ground stands out only by its Doppler shift, i.e. by flying toward or
        /// away from you. Flying across your line of sight (beaming / notching) or hovering hides it in the clutter.
        /// </summary>
        public static float RadarMultiplier(Unit target, Vector3 origin, out bool blocked)
        {
            blocked = false;
            float clutter = Clutter(target, origin, out Vector3 los);
            if (clutter <= 0f) return 1f;
            Vector3 v = target.rb != null ? target.rb.velocity : Vector3.zero;
            float speed = v.magnitude;
            float radial = speed > 0.1f ? Mathf.Abs(Vector3.Dot(v / speed, los)) * Mathf.Clamp01(speed / 50f) : 0f;
            return Hardness(clutter, radial, out blocked);
        }

        /// <summary>1 + extra lock time; "aspect" 1 = the easy way to see it (tail / straight at you), 0 = the hard way.</summary>
        private static float Hardness(float clutter, float aspect, out bool blocked)
        {
            float strength = Plugin.Cfg.GroundCoverStrength.Value;
            blocked = strength * clutter * (1f - aspect) > 0.85f;
            return 1f + strength * clutter * (0.3f + 2.7f * (1f - aspect));
        }

        /// <summary>0..1: how low the target is times how much ground is behind it. Also the unit line of sight.</summary>
        private static float Clutter(Unit target, Vector3 origin, out Vector3 los)
        {
            los = Vector3.forward;
            if (target == null || Plugin.Cfg.GroundCoverStrength.Value <= 0f) return 0f;

            float h = Mathf.Max(Plugin.Cfg.GroundCoverHeight.Value, 1f);
            float lowness = 1f - Mathf.Clamp01((target.radarAlt - h * 0.2f) / (h * 0.8f));
            if (lowness <= 0f) return 0f;

            Vector3 d = target.transform.position - origin;
            float dist = d.magnitude;
            if (dist < 1f) return 0f;
            los = d / dist;
            float lookDownDeg = Mathf.Asin(Mathf.Clamp(-los.y, -1f, 1f)) * Mathf.Rad2Deg; // + = target below us
            float background = Mathf.Lerp(0.4f, 1f, Mathf.Clamp01((lookDownDeg + 3f) / 3f)); // above ~3 deg up: sky

            return lowness * background;
        }
    }
}
