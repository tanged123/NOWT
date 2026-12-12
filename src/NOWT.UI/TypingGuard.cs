using NuclearOption.MissionEditorScripts;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// While a NOWT text field has the cursor (settings search, Mods text options, missions / workshop search),
    /// the game's keyboard binds are off, so typing a letter that is also a bind (V for Switch View) doesn't
    /// act on the aircraft behind the menu. The text field reads the keys itself, so typing still works.
    /// Only NOWT's own fields: the game's chat box handles its own keys. Also sets the game's
    /// InputFieldChecker flag, which some of its cameras and menus already respect.
    /// </summary>
    internal static class TypingGuard
    {
        private static bool blocking, wasEnabled;

        public static void LateUpdate()
        {
            bool typing = NowtFieldFocused();
            if (typing == blocking) { if (typing) InputFieldChecker.InsideInputField = true; return; }
            Keyboard kb = ReInput.isReady ? ReInput.controllers.Keyboard : null;
            if (typing)
            {
                if (kb != null) { wasEnabled = kb.enabled; kb.enabled = false; }
                InputFieldChecker.InsideInputField = true;
            }
            else
            {
                if (kb != null && wasEnabled) kb.enabled = true;
                InputFieldChecker.InsideInputField = false;
            }
            blocking = typing;
        }

        private static bool NowtFieldFocused()
        {
            GameObject go = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (go == null || !go.activeInHierarchy || !go.transform.root.name.StartsWith("NOWT.")) return false;
            if (go.TryGetComponent(out TMP_InputField tmp)) return tmp.isFocused;
            return go.TryGetComponent(out InputField f) && f.isFocused;
        }
    }
}
