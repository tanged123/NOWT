using System;

namespace NOWT
{
    /// <summary>Text helpers for the hangar screen (game-free, unit tested).</summary>
    internal static class HangarText
    {
        private static readonly char[] Space = { ' ' };

        /// <summary>
        /// The whole words two names share at their end, in the first name's spelling:
        /// "Left Fuselage Pylon" and "Right Fuselage Pylon" give "Fuselage Pylon". Words compare without case.
        /// Empty when the last words differ, or when either name is empty. Two equal names give the name itself.
        /// </summary>
        public static string SharedEnding(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return "";
            string[] wa = a.Trim().Split(Space, StringSplitOptions.RemoveEmptyEntries);
            string[] wb = b.Trim().Split(Space, StringSplitOptions.RemoveEmptyEntries);
            int n = 0;
            while (n < wa.Length && n < wb.Length
                   && string.Equals(wa[wa.Length - 1 - n], wb[wb.Length - 1 - n], StringComparison.OrdinalIgnoreCase))
                n++;
            return n == 0 ? "" : string.Join(" ", wa, wa.Length - n, n);
        }
    }
}
