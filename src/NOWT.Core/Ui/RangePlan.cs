using System;

namespace NOWT
{
    /// <summary>
    /// The rules of the Modpack Test Range missions (game-free, unit tested): which area a unit belongs to, when an area
    /// is cleared away and brought back, and when a destroyed target returns. The mission file gives every unit a name
    /// like "TR_land_15_MBT": the prefix, the area, then anything.
    /// </summary>
    internal static class RangePlan
    {
        /// <summary>The range on Ignus Archipelago. The ones on other maps have the map's name after it.</summary>
        public const string MissionName = "Modpack Test Range";
        private const string KaizenMission = MissionName + " Kaizen";

        public const string HomeArea = "home"; // the carriers you start from: never cleared away
        public const string LiveArea = "live"; // the site meant to shoot back: keeps its ammunition
        public const float RespawnSeconds = 30f;

        /// <summary>The height of every start in the air (m).</summary>
        public const float AirStartHeight = 3000f;

        private const string Prefix = "TR_";

        /// <summary>Whether a mission is one of the ranges, so that it gets their menu and the start in the air.</summary>
        public static bool IsRange(string mission) =>
            mission != null && (mission == MissionName || mission.StartsWith(MissionName + " ", StringComparison.Ordinal));

        /// <summary>
        /// Where a range's start in the air is (m from the map's middle) and where it heads (degrees): among the targets, far
        /// from the site that shoots back, and towards the bombing range.
        /// </summary>
        public static (float x, float z, float heading) AirStart(string mission) => mission == KaizenMission
            ? (4000f, 18000f, 242f)  // north of the airport: well clear of the space elevator, which is 2,400 m high
            : (45000f, 0f, 160f);    // the targets on Ignus are all on the map's eastern half

        /// <summary>The area in a unit's name, or null when the unit isn't one of the range's.</summary>
        public static string AreaOf(string uniqueName)
        {
            if (uniqueName == null || !uniqueName.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            int end = uniqueName.IndexOf('_', Prefix.Length);
            return end > Prefix.Length ? uniqueName.Substring(Prefix.Length, end - Prefix.Length) : null;
        }

        /// <summary>
        /// Where dogfight opponent number i of n flies in from, sideways of the line to you (m): spread evenly about it.
        /// </summary>
        public static float SideOffset(int i, int n, float spacing) => (i - (n - 1) * 0.5f) * spacing;

        /// <summary>Opponents side by side; more than this come in rows.</summary>
        public const int RowOf = 8;

        /// <summary>
        /// Where dogfight opponent number i of n flies in from, sideways and behind the first row (m): rows of up to
        /// <see cref="RowOf"/>, each spread evenly about the line to you.
        /// </summary>
        public static (float side, float behind) Slot(int i, int n, float spacing)
        {
            int row = i / RowOf;
            return (SideOffset(i % RowOf, Math.Min(RowOf, n - row * RowOf), spacing), row * 2f * spacing);
        }

        /// <summary>How fast an opponent flies in (m/s): well inside what it can do, and no faster than a jet's cruise.</summary>
        public static float EntrySpeed(float maxSpeed) => maxSpeed <= 0f ? 150f : Math.Max(50f, Math.Min(250f, maxSpeed * 0.6f));

        /// <summary>How far ahead of you it starts (m): slow ones nearer, or you would wait minutes for them.</summary>
        public static float EntryDistance(float entrySpeed) => entrySpeed < 120f ? 6000f : 12000f;

        /// <summary>
        /// The height it starts at (m above the sea): yours, but clear of the ground below, and for a helicopter low
        /// enough to fly.
        /// </summary>
        public static float EntryHeight(float yours, float ground, bool helicopter) => helicopter
            ? Math.Max(ground + 200f, Math.Min(ground + 1000f, yours))
            : Math.Max(yours, Math.Max(2500f, ground + 1000f));
    }

    /// <summary>
    /// One target area, there only while somebody is near enough to use it, so the whole range never runs at once.
    /// </summary>
    internal sealed class RangeArea
    {
        public enum Change { None, Clear, Return }

        public const float ReturnWithin = 18000f; // m; the mission's own triggers are at 14 to 18 km
        public const float ClearBeyond = 30000f;
        public const float ClearAfter = 20f;      // s beyond it, so flying along the edge doesn't switch it back and forth

        private float farSince = -1f;

        /// <param name="cleared">Nothing is there yet: the first time somebody comes near counts as a return.</param>
        public RangeArea(bool cleared = false) => Cleared = cleared;

        public bool Cleared { get; private set; }

        /// <summary>What to do now. distance is yours to the area's middle (m), null while you aren't flying (nothing changes).</summary>
        public Change Step(float? distance, float now)
        {
            if (!(distance is float d)) { farSince = -1f; return Change.None; }
            if (Cleared)
            {
                if (d > ReturnWithin) return Change.None;
                Cleared = false;
                return Change.Return;
            }
            if (d <= ClearBeyond) { farSince = -1f; return Change.None; }
            if (farSince < 0f) farSince = now;
            if (now - farSince < ClearAfter) return Change.None;
            farSince = -1f;
            Cleared = true;
            return Change.Clear;
        }
    }

    /// <summary>When one destroyed target comes back.</summary>
    internal sealed class RangeRespawn
    {
        private float deadSince = -1f;
        private bool atOnce;

        /// <summary>Bring it back without the wait, and even with respawning off (reset, or its area returns).</summary>
        public void AtOnce() => atOnce = true;

        public bool Due(bool alive, bool respawning, float now)
        {
            if (alive) { deadSince = -1f; atOnce = false; return false; }
            if (deadSince < 0f) deadSince = now;
            return atOnce || respawning && now - deadSince >= RangePlan.RespawnSeconds;
        }
    }
}
