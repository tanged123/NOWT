using System;
using System.Collections.Generic;
using System.Linq;
using Rewired;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// "Press a key" for the settings screens: waits for the mouse to be let go, then takes the next key or
    /// mouse button. A non-modifier key is taken with the Ctrl / Alt / Shift held with it; a modifier pressed
    /// and let go on its own is taken by itself (so Left Shift alone can be bound). Esc cancels.
    /// The left mouse button is only taken when the pointer is on the control being bound (click it again);
    /// a left click anywhere else cancels, so clicking away works as expected.
    /// </summary>
    internal static class KeyCapture
    {
        private static readonly KeyCode[] Keys = ((KeyCode[])Enum.GetValues(typeof(KeyCode)))
            .Where(k => k != KeyCode.None && k < KeyCode.Mouse0).Distinct().ToArray();
        private static readonly KeyCode[] Mods =
            { KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.LeftShift, KeyCode.RightShift };

        private static Action<KeyCode, ModifierKeyFlags> done;
        private static Func<bool> pointerOnTarget;
        private static bool armed, allowMods, allowWheel;
        private static KeyCode heldMod;
        private static bool otherWhileMod;

        public static bool Active => done != null;
        public static object Target { get; private set; }

        /// <summary>Start listening. target: what is being bound (for the screen to highlight). wheel: a wheel
        /// notch is taken too, as InputBind.WheelUp / WheelDown.</summary>
        public static void Begin(object target, bool modifiers, Func<bool> onTarget, Action<KeyCode, ModifierKeyFlags> onDone, bool wheel = false)
        {
            Target = target;
            done = onDone;
            pointerOnTarget = onTarget;
            allowMods = modifiers;
            allowWheel = wheel;
            armed = false;
            heldMod = KeyCode.None;
            otherWhileMod = false;
        }

        public static void Cancel()
        {
            done = null;
            Target = null;
        }

        /// <summary>Once per frame while a screen is open. True if this frame's input was used (the screen should ignore it).</summary>
        public static bool Tick()
        {
            if (done == null) return false;
            if (!armed)
            {
                for (int b = 0; b < 7; b++) if (Input.GetMouseButton(b)) return true;
                armed = true; // the click that started it is over
                return true;
            }
            if (Input.GetKeyDown(KeyCode.Escape)) { Cancel(); return true; }
            if (allowWheel)
            {
                float y = Input.mouseScrollDelta.y;
                if (y > 0.01f) { Finish(InputBind.WheelUp, ModifierKeyFlags.None); return true; }
                if (y < -0.01f) { Finish(InputBind.WheelDown, ModifierKeyFlags.None); return true; }
            }

            for (int b = 0; b < 7; b++)
            {
                if (!Input.GetMouseButtonDown(b)) continue;
                if (b == 0 && (pointerOnTarget == null || !pointerOnTarget())) { Cancel(); return false; } // let the click through
                Finish(KeyCode.Mouse0 + b, ModifierKeyFlags.None);
                return true;
            }

            foreach (KeyCode m in Mods)
            {
                if (Input.GetKeyDown(m)) { heldMod = m; otherWhileMod = false; }
                if (Input.GetKeyUp(m) && m == heldMod)
                {
                    heldMod = KeyCode.None;
                    if (!otherWhileMod) { Finish(m, ModifierKeyFlags.None); return true; }
                }
            }
            foreach (KeyCode k in Keys)
            {
                if (Array.IndexOf(Mods, k) >= 0 || !Input.GetKeyDown(k)) continue;
                otherWhileMod = true;
                Finish(k, allowMods ? HeldMods() : ModifierKeyFlags.None);
                return true;
            }
            return true;
        }

        private static void Finish(KeyCode k, ModifierKeyFlags mods)
        {
            var d = done;
            Cancel();
            d(k, mods);
        }

        private static ModifierKeyFlags HeldMods()
        {
            var f = ModifierKeyFlags.None;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) f |= ModifierKeyFlags.LeftControl;
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) f |= ModifierKeyFlags.LeftAlt;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) f |= ModifierKeyFlags.LeftShift;
            return f;
        }

        // ---------- names ----------

        private static readonly Dictionary<KeyCode, string> Names = new Dictionary<KeyCode, string>
        {
            { KeyCode.LeftShift, "L SHIFT" }, { KeyCode.RightShift, "R SHIFT" }, { KeyCode.LeftControl, "L CTRL" }, { KeyCode.RightControl, "R CTRL" },
            { KeyCode.LeftAlt, "L ALT" }, { KeyCode.RightAlt, "R ALT" }, { KeyCode.Return, "ENTER" }, { KeyCode.KeypadEnter, "NUM ENTER" },
            { KeyCode.Escape, "ESC" }, { KeyCode.Backspace, "BACKSPACE" }, { KeyCode.PageUp, "PAGE UP" }, { KeyCode.PageDown, "PAGE DOWN" },
            { KeyCode.UpArrow, "UP" }, { KeyCode.DownArrow, "DOWN" }, { KeyCode.LeftArrow, "LEFT" }, { KeyCode.RightArrow, "RIGHT" },
            { KeyCode.Mouse0, "LMB" }, { KeyCode.Mouse1, "RMB" }, { KeyCode.Mouse2, "MMB" }, { KeyCode.Mouse3, "MOUSE 4" },
            { KeyCode.Mouse4, "MOUSE 5" }, { KeyCode.Mouse5, "MOUSE 6" }, { KeyCode.Mouse6, "MOUSE 7" }, { KeyCode.CapsLock, "CAPS LOCK" },
            { KeyCode.LeftBracket, "[" }, { KeyCode.RightBracket, "]" }, { KeyCode.BackQuote, "`" }, { KeyCode.Backslash, "\\" },
            { KeyCode.KeypadPlus, "NUM +" }, { KeyCode.KeypadMinus, "NUM -" }, { KeyCode.KeypadMultiply, "NUM *" }, { KeyCode.KeypadDivide, "NUM /" },
            { KeyCode.KeypadPeriod, "NUM ." }, { InputBind.WheelUp, "WHEEL UP" }, { InputBind.WheelDown, "WHEEL DOWN" },
        };

        public static string Name(KeyCode k, ModifierKeyFlags mods = ModifierKeyFlags.None)
        {
            if (k == KeyCode.None) return "";
            string s;
            if (!Names.TryGetValue(k, out s))
            {
                string n = k.ToString();
                if (n.StartsWith("Alpha")) s = n.Substring(5);
                else if (n.StartsWith("Keypad")) s = "NUM " + n.Substring(6).ToUpperInvariant();
                else s = System.Text.RegularExpressions.Regex.Replace(n, "(?<=[a-z])(?=[A-Z0-9])", " ").ToUpperInvariant();
            }
            string pre = "";
            if ((mods & (ModifierKeyFlags.LeftControl | ModifierKeyFlags.RightControl)) != 0) pre += "CTRL + ";
            if ((mods & (ModifierKeyFlags.LeftAlt | ModifierKeyFlags.RightAlt)) != 0) pre += "ALT + ";
            if ((mods & (ModifierKeyFlags.LeftShift | ModifierKeyFlags.RightShift)) != 0) pre += "SHIFT + ";
            return pre + s;
        }

        /// <summary>Rewired's mouse button element name ↔ Unity KeyCode (Mouse0..6).</summary>
        public static KeyCode MouseKey(string rewiredName)
        {
            switch (rewiredName)
            {
                case "Left Mouse Button": return KeyCode.Mouse0;
                case "Right Mouse Button": return KeyCode.Mouse1;
                case "Mouse Button 3": return KeyCode.Mouse2;
                case "Mouse Button 4": return KeyCode.Mouse3;
                case "Mouse Button 5": return KeyCode.Mouse4;
                case "Mouse Button 6": return KeyCode.Mouse5;
                case "Mouse Button 7": return KeyCode.Mouse6;
                default: return KeyCode.None;
            }
        }

        public static string MouseElementName(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.Mouse0: return "Left Mouse Button";
                case KeyCode.Mouse1: return "Right Mouse Button";
                case KeyCode.Mouse2: return "Mouse Button 3";
                case KeyCode.Mouse3: return "Mouse Button 4";
                case KeyCode.Mouse4: return "Mouse Button 5";
                case KeyCode.Mouse5: return "Mouse Button 6";
                case KeyCode.Mouse6: return "Mouse Button 7";
                default: return null;
            }
        }

        public static bool IsMouse(KeyCode k) => k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6;

        public static ModifierKeyFlags Flags(ActionElementMap aem)
        {
            var f = ModifierKeyFlags.None;
            foreach (ModifierKey m in new[] { aem.modifierKey1, aem.modifierKey2, aem.modifierKey3 })
            {
                if (m == ModifierKey.Control) f |= ModifierKeyFlags.LeftControl;
                else if (m == ModifierKey.Alt) f |= ModifierKeyFlags.LeftAlt;
                else if (m == ModifierKey.Shift) f |= ModifierKeyFlags.LeftShift;
                else if (m == ModifierKey.Command) f |= ModifierKeyFlags.LeftCommand;
            }
            return f;
        }
    }
}
