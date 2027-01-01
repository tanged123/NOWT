namespace NOWT
{
    /// <summary>
    /// Lines that another plugin sends again and again while they hold (no Unity types, so it is unit tested). When it
    /// stops sending, because the player left the aircraft, the last ones are old and no longer show.
    /// </summary>
    internal sealed class FreshRows
    {
        /// <summary>Seconds after which lines that weren't sent again are gone.</summary>
        public const float KeepFor = 1f;

        private static readonly string[] None = new string[0];

        private string[] texts = None;
        private bool[] warns = new bool[0];
        private float sentAt;

        public void Set(string[] lines, bool[] warnings, float now)
        {
            texts = lines ?? None;
            warns = warnings ?? new bool[0];
            sentAt = now;
        }

        /// <summary>How many lines to show, at most max.</summary>
        public int Count(float now, int max) =>
            now - sentAt > KeepFor || now < sentAt ? 0 : texts.Length < max ? texts.Length : max;

        public string Text(int i) => texts[i] ?? "";

        public bool Warns(int i) => i < warns.Length && warns[i];
    }
}
