using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The backing and the text sizes of what lies over the battle on a panel of its own: the unit bar
    /// (<see cref="SpectatorPanel"/>, <see cref="CommandControls"/>), the line of aces beside it and the radio captions'
    /// panels. All of it is Saira on a flat panel, by the look rule in SortieKit. Sizes are for a canvas 1080 high.
    /// </summary>
    internal static class BarLook
    {
        public static readonly Color Back = SortieKit.Panel;

        /// <summary>A unit's name and the figures.</summary>
        public const float Value = 22f;
        /// <summary>Words, weapons and buttons.</summary>
        public const float Text = 17f;
        /// <summary>What a figure is, keys, and who speaks.</summary>
        public const float Caption = 15f;
    }
}
