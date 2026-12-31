namespace NOWT
{
    /// <summary>
    /// The width the menus are laid out for (<see cref="WideLayout.Width"/>), following the screen while the game runs:
    /// the game may start in one resolution and switch to another, or the player changes it. A menu that is open is built
    /// again for each new width, so while a window is dragged larger the width waits until the size stays put.
    /// No game or Unity types.
    /// </summary>
    internal sealed class LayoutWidth
    {
        /// <summary>Seconds a new size has to last.</summary>
        public const float Settle = 0.4f;

        /// <summary>In canvas units; 0 until the first size is known.</summary>
        public float Current { get; private set; }

        private float next, since;

        /// <summary>Takes the screen's size now. True when the width has changed; the first size counts at once.</summary>
        public bool Follow(int screenW, int screenH, float time)
        {
            if (Current > 0f && (screenW <= 0 || screenH <= 0)) return false; // minimized
            float w = WideLayout.Width(screenW, screenH);
            if (w != next)
            {
                next = w;
                since = time;
            }
            if (w == Current || Current > 0f && time - since < Settle) return false;
            Current = w;
            return true;
        }
    }
}
