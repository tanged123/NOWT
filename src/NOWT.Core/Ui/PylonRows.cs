using System.Collections.Generic;

namespace NOWT
{
    /// <summary>A row of the encyclopedia's stations: one hardpoint set, or a left and right pair set together.</summary>
    internal struct PylonRow
    {
        public int first, second; // second is -1 for a single set
        public bool Pair => second >= 0;
    }

    /// <summary>
    /// Which hardpoint sets share a row, by the hangar's rule: a set that mirrors the one before it is set together with
    /// it for as long as both carry the same weapon and the player hasn't split them. No game or Unity types.
    /// </summary>
    internal static class PylonRows
    {
        /// <param name="mirrors">Per set: it mirrors the one before it.</param>
        /// <param name="fitted">Per set: its weapon, "" for none.</param>
        /// <param name="split">First sets of the pairs the player has split.</param>
        public static List<PylonRow> Build(IReadOnlyList<bool> mirrors, IReadOnlyList<string> fitted, ICollection<int> split)
        {
            var rows = new List<PylonRow>();
            for (int i = 0; i < mirrors.Count; i++)
            {
                bool pair = i + 1 < mirrors.Count && mirrors[i + 1] && fitted[i] == fitted[i + 1] && !split.Contains(i);
                rows.Add(new PylonRow { first = i, second = pair ? i + 1 : -1 });
                if (pair) i++;
            }
            return rows;
        }
    }
}
