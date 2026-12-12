namespace NOWT
{
    /// <summary>
    /// Where the missile and target cameras sit (docs/hud-layout.md, zone TC Cameras): an equal pair across the top
    /// centre, the missile camera on the left. One camera alone is centred. Game-free so it can be unit tested
    /// (tests/NOWT.Tests/CameraPairTests.cs). Reference pixels.
    /// </summary>
    internal static class CameraPair
    {
        public const float W = 396f, H = 236f; // each panel, frame included
        public const float Gap = 16f;          // between the two panels
        public const float Top = 32f;          // screen margin

        /// <summary>
        /// Centre of a panel, in reference px right of the screen centre. <paramref name="left"/>: the left slot
        /// (missile camera). <paramref name="otherShowing"/>: whether the other camera is open too.
        /// </summary>
        public static float CentreX(bool left, bool otherShowing) =>
            otherShowing ? (left ? -1f : 1f) * (W + Gap) / 2f : 0f;
    }
}
