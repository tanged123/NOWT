using System.Collections.Generic;

namespace NOWT.UI
{
    /// <summary>
    /// Which of your missiles the missile camera panel shows (game-free, unit tested).
    ///
    /// Missiles are known by id only (the game's persistent unit id). Each frame the panel passes the ids of your
    /// missiles still in flight, and the tracker decides which one to show:
    /// - A new launch is shown at once when <c>followNew</c> is on (the newest one if several appear together).
    /// - The next-missile key steps to the next missile in launch order. After the last one the panel closes,
    ///   and the next press opens it again on the first missile.
    /// - When the shown missile hits or is gone, the panel holds on its last picture for <see cref="LingerSeconds"/>,
    ///   then moves on to the next missile in flight (wrapping to the first), or closes if none is left.
    ///   A new launch or a key press ends the hold early.
    /// </summary>
    internal sealed class MissileCamTracker
    {
        /// <summary>Seconds the panel holds on a missile that hit or is gone.</summary>
        public float LingerSeconds = 2f;

        /// <summary>The missile to show, or null when the panel is closed. While <see cref="Lingering"/> it is no longer in flight.</summary>
        public long? Selected { get; private set; }

        /// <summary>True while holding on the last picture of a missile that hit or is gone.</summary>
        public bool Lingering => lostAt >= 0f;

        private readonly HashSet<long> seen = new HashSet<long>();
        private readonly List<long> fresh = new List<long>();
        private float lostAt = -1f;

        /// <summary>Forget everything (new aircraft, new mission). Missiles already in flight count as new on the next update.</summary>
        public void Reset()
        {
            seen.Clear();
            Selected = null;
            lostAt = -1f;
        }

        /// <summary>
        /// Advance one frame. <paramref name="live"/> holds the ids of your missiles in flight, in launch order
        /// (ascending id); <paramref name="now"/> is a clock in seconds.
        /// </summary>
        public void Update(IReadOnlyList<long> live, float now, bool nextPressed, bool followNew)
        {
            fresh.Clear();
            for (int i = 0; i < live.Count; i++)
                if (!seen.Contains(live[i])) fresh.Add(live[i]);
            seen.Clear();
            for (int i = 0; i < live.Count; i++) seen.Add(live[i]);

            if (Selected.HasValue && !Lingering && !Contains(live, Selected.Value)) lostAt = now;

            if (followNew && fresh.Count > 0)
            {
                Select(Max(fresh));
                return;
            }

            if (nextPressed)
            {
                if (Lingering) Select(After(live, Selected.Value, wrap: true));
                else if (!Selected.HasValue) Select(live.Count > 0 ? live[0] : (long?)null);
                else Select(After(live, Selected.Value, wrap: false));
                return;
            }

            if (Lingering && now - lostAt >= LingerSeconds) Select(After(live, Selected.Value, wrap: true));
        }

        private void Select(long? id)
        {
            Selected = id;
            lostAt = -1f;
        }

        /// <summary>The first id after <paramref name="id"/> in launch order; with wrap, the first id if none comes after.</summary>
        private static long? After(IReadOnlyList<long> live, long id, bool wrap)
        {
            for (int i = 0; i < live.Count; i++)
                if (live[i] > id) return live[i];
            return wrap && live.Count > 0 ? live[0] : (long?)null;
        }

        private static bool Contains(IReadOnlyList<long> live, long id)
        {
            for (int i = 0; i < live.Count; i++)
                if (live[i] == id) return true;
            return false;
        }

        private static long Max(List<long> ids)
        {
            long max = ids[0];
            for (int i = 1; i < ids.Count; i++)
                if (ids[i] > max) max = ids[i];
            return max;
        }
    }

    /// <summary>Overlay maths and readouts for the camera panels (game-free, unit tested).</summary>
    internal static class MissileCamMath
    {
        /// <summary>
        /// Place a marker for a point seen by the missile camera. Takes the point's viewport position
        /// (x, y in 0..1 across the picture, z = distance in front of the camera) and returns where to draw the
        /// marker, in 0..1. A point inside the picture (by more than <paramref name="margin"/>) stays where it is
        /// and the result is true. A point outside it, or behind the camera, is pushed along the line from the
        /// centre to the picture's edge (kept <paramref name="margin"/> in) and the result is false.
        /// </summary>
        public static bool PlaceMarker(float x, float y, float z, float margin, out float u, out float v)
        {
            float dx = x - 0.5f, dy = y - 0.5f;
            bool behind = z <= 0f;
            if (behind) { dx = -dx; dy = -dy; } // a point behind projects mirrored through the centre
            float half = 0.5f - margin;
            if (half <= 0f) { u = v = 0.5f; return false; }
            float reach = System.Math.Max(System.Math.Abs(dx), System.Math.Abs(dy)) / half;
            if (!behind && reach <= 1f)
            {
                u = x; v = y;
                return true;
            }
            if (reach < 1e-6f) { dx = 0f; dy = -half; reach = 1f; } // dead behind: show it at the bottom edge
            u = 0.5f + dx / reach;
            v = 0.5f + dy / reach;
            return false;
        }

        /// <summary>
        /// Seconds until the missile reaches its target at the current closing speed (metres per second, positive
        /// when closing), or -1 when it is not closing or the range is unknown.
        /// </summary>
        public static float TimeToGo(float rangeMetres, float closingSpeed)
        {
            if (rangeMetres < 0f || closingSpeed < 1f) return -1f;
            return rangeMetres / closingSpeed;
        }

        /// <summary>"4.2 s" under 10 s, "12 s" above, "--" when unknown.</summary>
        public static string FormatTime(float seconds)
        {
            if (seconds < 0f) return "--";
            return (System.Math.Round(seconds, 1) < 10.0 ? seconds.ToString("0.0", Invariant) : seconds.ToString("0", Invariant)) + " s";
        }

        /// <summary>"0.8" or "12" km (one decimal under 10 km, as on the target camera), "--" when unknown.</summary>
        public static string FormatKm(float metres)
        {
            if (metres < 0f) return "--";
            float km = metres / 1000f;
            return System.Math.Round(km, 1) >= 10.0 ? km.ToString("0", Invariant) : km.ToString("0.0", Invariant);
        }

        /// <summary>"2/3" when more than one missile is in flight, otherwise empty.</summary>
        public static string FormatIndex(int index, int count)
        {
            if (count <= 1 || index < 0 || index >= count) return "";
            return (index + 1) + "/" + count;
        }

        /// <summary>Grey of the cockpit screen's text boxes (TextMeshPro mark colour, RRGGBBAA).</summary>
        public const string MfdBoxColour = "#7F7F7FCC";

        /// <summary>
        /// Lines of cockpit-screen text for the MFD look (TextMeshPro rich text): each line on its own grey box,
        /// in fixed-width characters like the game's target camera screen. Empty lines are left out.
        /// </summary>
        public static string MfdBlock(params string[] lines)
        {
            var sb = new System.Text.StringBuilder();
            foreach (string line in lines)
            {
                if (string.IsNullOrEmpty(line)) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append("<mark=").Append(MfdBoxColour).Append("><mspace=0.6em>").Append(line).Append("</mspace></mark>");
            }
            return sb.ToString();
        }

        private static readonly System.Globalization.CultureInfo Invariant = System.Globalization.CultureInfo.InvariantCulture;
    }
}
