using System;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// A NOWT bind that can also be a mouse wheel direction, which a KeyCode can't hold. Saved as text in
    /// the cfg: "WheelUp", "WheelDown", a KeyCode name ("PageUp", "Mouse3") or "None". In memory the wheel
    /// directions are two KeyCode values Unity doesn't use, so the settings screen can treat them like keys.
    /// </summary>
    internal static class InputBind
    {
        public const KeyCode WheelUp = (KeyCode)100001, WheelDown = (KeyCode)100002;
        public const string WheelUpText = "WheelUp", WheelDownText = "WheelDown", NoneText = "None";

        public static bool IsWheel(KeyCode k) => k == WheelUp || k == WheelDown;

        public static KeyCode Parse(string s)
        {
            s = (s ?? "").Trim();
            if (s.Equals(WheelUpText, StringComparison.OrdinalIgnoreCase)) return WheelUp;
            if (s.Equals(WheelDownText, StringComparison.OrdinalIgnoreCase)) return WheelDown;
            if (s.Length == 0) return KeyCode.None;
            try { return (KeyCode)Enum.Parse(typeof(KeyCode), s, true); }
            catch { return KeyCode.None; }
        }

        public static string Text(KeyCode k) => k == WheelUp ? WheelUpText : k == WheelDown ? WheelDownText : k.ToString();
    }
}
