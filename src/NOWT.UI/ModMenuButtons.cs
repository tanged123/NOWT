using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Buttons other mods add to the game's main menu (NO Aces High's ACES, for example), so NOWT's own main
    /// menu can offer them too instead of hiding them behind "Classic Menu".
    ///
    /// The game's buttons are the ones under the main menu's button column when MainMenu wakes; any button
    /// that appears there later was added by a mod. They are listed (name and label) while the game's menu is
    /// still up, and a pick is carried out back on the game's menu by clicking that same button, so the mod
    /// runs its own code exactly as it would from the classic menu.
    /// </summary>
    internal static class ModMenuButtons
    {
        internal sealed class Entry
        {
            public string Name, Label;
        }

        private static readonly AccessTools.FieldRef<MainMenu, Button> MissionsButton =
            AccessTools.FieldRefAccess<MainMenu, Button>("missionsButton");

        private static readonly HashSet<int> gameButtons = new HashSet<int>();
        private static readonly List<Entry> found = new List<Entry>();
        private static bool loggedFound, loggedNoSnapshot;
        private static int snapshotMenu; // instance id of the MainMenu whose buttons gameButtons holds; 0 = none

        /// <summary>The mod buttons last seen on the game's main menu.</summary>
        public static IReadOnlyList<Entry> Found => found;

        /// <summary>Remembers which buttons the game's own menu has (MainMenu.Awake).</summary>
        internal static void SnapshotGameButtons(MainMenu menu)
        {
            gameButtons.Clear();
            snapshotMenu = 0;
            Transform column = Column(menu);
            if (column == null) return;
            snapshotMenu = menu.GetInstanceID();
            foreach (Button b in column.GetComponentsInChildren<Button>(includeInactive: true))
                gameButtons.Add(b.GetInstanceID());
        }

        /// <summary>Lists the buttons mods have added since. Call while the game's main menu is up.</summary>
        internal static void Collect()
        {
            found.Clear();
            var menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
            Transform column = Column(menu);
            if (column == null) return;
            // Without the game's own buttons noted at this menu's Awake (NOWT loaded after it), every button
            // would look mod-added: offer none rather than duplicates of the game's own.
            if (menu.GetInstanceID() != snapshotMenu)
            {
                if (!loggedNoSnapshot)
                {
                    loggedNoSnapshot = true;
                    Plugin.Log.LogInfo("Main menu: the game's buttons weren't noted when its menu opened; other mods' buttons stay on Classic Menu this time.");
                }
                return;
            }
            for (int i = 0; i < column.childCount; i++)
            {
                Transform c = column.GetChild(i);
                Button b = c.GetComponent<Button>();
                if (b == null || gameButtons.Contains(b.GetInstanceID()) || !c.gameObject.activeSelf) continue;
                string label = Label(c);
                if (string.IsNullOrEmpty(label)) continue;
                found.Add(new Entry { Name = c.name, Label = label });
            }
            if (found.Count > 0 && !loggedFound)
            {
                loggedFound = true;
                var names = new List<string>();
                foreach (Entry e in found) names.Add($"{e.Label} ({e.Name})");
                Plugin.Log.LogInfo("Main menu: buttons from other mods, offered in NOWT's menu too: " + string.Join(", ", names));
            }
        }

        /// <summary>Clicks the named mod button on the game's main menu. False if it isn't there.</summary>
        internal static bool Click(string name)
        {
            var menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
            Transform column = Column(menu);
            Transform c = column != null ? column.Find(name) : null;
            Button b = c != null ? c.GetComponent<Button>() : null;
            if (b == null || !b.interactable)
            {
                Plugin.Log.LogWarning($"Main menu: the mod button '{name}' is gone; staying on the game's menu.");
                return false;
            }
            try { b.onClick.Invoke(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Main menu: the mod button '{name}' failed: {e.Message}"); }
            return true;
        }

        private static Transform Column(MainMenu menu)
        {
            if (menu == null) return null;
            Button missions = MissionsButton(menu);
            return missions != null ? missions.transform.parent : null;
        }

        private static string Label(Transform button)
        {
            TMP_Text tmp = button.GetComponentInChildren<TMP_Text>(includeInactive: true);
            if (tmp != null && !string.IsNullOrWhiteSpace(tmp.text)) return tmp.text.Trim();
            Text legacy = button.GetComponentInChildren<Text>(includeInactive: true);
            return legacy != null ? legacy.text?.Trim() : null;
        }
    }
}
