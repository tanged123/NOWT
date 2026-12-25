namespace NOWT
{
    /// <summary>
    /// How full the PC's memory is, in bytes (no Unity types, so it is unit tested). Windows promises programs memory up
    /// to a limit, RAM and page file together. At the limit the next request fails whoever makes it, and the game
    /// crashes with a graphics device error, even with free video memory.
    /// </summary>
    internal readonly struct MemoryReport
    {
        private const double GiB = 1024.0 * 1024.0 * 1024.0;

        /// <summary>With less than this left the game may crash any moment.</summary>
        private const double LowGiB = 3.0;

        private readonly ulong game, limit, left, ram, ramFree;

        public MemoryReport(ulong game, ulong limit, ulong left, ulong ram, ulong ramFree)
        {
            this.game = game;
            this.limit = limit;
            this.left = left;
            this.ram = ram;
            this.ramFree = ramFree;
        }

        public bool Low => limit > 0 && left / GiB < LowGiB;

        /// <summary>The line for the log.</summary>
        public string Line => FormattableString(
            $"Memory: game {game / GiB:F1} GiB; whole PC {(limit - left) / GiB:F1} of {limit / GiB:F1} GiB, {left / GiB:F1} left; RAM {ramFree / GiB:F1} of {ram / GiB:F1} GiB free.");

        /// <summary>The warning for the screen.</summary>
        public string Warning => FormattableString($"PC memory almost full, {left / GiB:F1} GB left: the game may crash. Close other programs.");

        private static string FormattableString(System.FormattableString text) => System.FormattableString.Invariant(text);
    }
}
