using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// Many modded aircraft are made from a copy of another one and still carry its damage picture; some mods only change
    /// it in their pilot's own cockpit. No game or Unity types.
    /// </summary>
    internal static class BorrowedPictures
    {
        /// <summary>
        /// Whose picture an aircraft carries: the place of its owner in the list, or -1 when the picture is its own or it
        /// has none. A picture that several share belongs to the game's own aircraft, or else to the first of them,
        /// because a copy comes after what it was copied from.
        /// </summary>
        /// <param name="pictures">One for each aircraft, compared as objects; null where there is none.</param>
        /// <param name="modded">Whether each aircraft comes from a mod.</param>
        public static int OwnerOf(int which, IReadOnlyList<object> pictures, IReadOnlyList<bool> modded)
        {
            object picture = pictures[which];
            if (picture == null || !modded[which]) return -1;
            int first = -1;
            for (int i = 0; i < pictures.Count; i++)
            {
                if (!ReferenceEquals(pictures[i], picture)) continue;
                if (!modded[i]) return i;
                if (first < 0) first = i;
            }
            return first == which ? -1 : first;
        }
    }
}
