using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// Which of the things other mods draw on the screen are only for looking at (HUD readouts, captions), so a menu can
    /// put them away, and which are there to be used (windows, buttons), so it must not.
    /// </summary>
    public static class OverlayRules
    {
        /// <summary>From this sorting order up, a canvas is a loading curtain or an error, not a part of a HUD.</summary>
        public const int CurtainOrder = 1000;

        // the calls of Unity's GUI and GUILayout that take a click, a key or a drag
        private static readonly HashSet<string> controls = new HashSet<string>
        {
            "Button", "RepeatButton", "Toggle", "Toolbar", "SelectionGrid", "TextField", "TextArea", "PasswordField",
            "HorizontalSlider", "VerticalSlider", "Slider", "HorizontalScrollbar", "VerticalScrollbar",
            "BeginScrollView", "Window", "ModalWindow", "DragWindow",
        };

        /// <summary>A call of this method means the drawing around it is there to be used.</summary>
        public static bool IsControl(string typeFullName, string method) => IsGui(typeFullName) && controls.Contains(method);

        /// <summary>One of the two classes plugins draw with from OnGUI.</summary>
        public static bool IsGui(string typeFullName) => typeFullName == "UnityEngine.GUI" || typeFullName == "UnityEngine.GUILayout";

        /// <summary>
        /// A canvas a menu puts away: drawn flat on the screen by another mod, below the loading curtains, with nothing
        /// on it that takes clicks.
        /// </summary>
        /// <param name="ours">It is NOWT's.</param>
        /// <param name="games">It has a script of the game on it.</param>
        /// <param name="clickable">It has a raycaster: something on it may be a button.</param>
        public static bool HidesCanvas(bool flat, bool ours, bool games, bool clickable, int order) =>
            flat && !ours && !games && !clickable && order < CurtainOrder;
    }
}
