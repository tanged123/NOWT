using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Rewired;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>One key or mouse button bound to a row.</summary>
    internal sealed class BindSlot
    {
        public KeyCode Key;                // None for elements we can't express as a KeyCode (mouse wheel, axes)
        public ModifierKeyFlags Mods;
        public string Text;
        public ActionElementMap Aem;       // game binds
        public ControllerMap Map;
        public bool Editable = true;

        /// <summary>Identity for conflict checks ("" = nothing bound).</summary>
        public string Id => Key != KeyCode.None ? (int)Key + "+" + (int)Mods : (Aem != null ? "el:" + Aem.elementIdentifierName : "");
    }

    /// <summary>A NOWT key setting in any NOWT module, read and written through BepInEx (no hard reference).</summary>
    internal sealed class NowtKey
    {
        public ConfigEntryBase Entry;
        public bool Shortcut; // KeyboardShortcut (main key + modifiers) rather than a plain KeyCode
        public bool Text;     // a text bind (InputBind): a key, a mouse button or a wheel direction

        public static NowtKey Find(string guid, string section, string key) => Of(NowtCfg.Find(guid, section, key));

        /// <summary>Any mod's key setting (ours or another mod's), or null if it isn't a key.</summary>
        public static NowtKey Of(ConfigEntryBase e)
        {
            if (e == null) return null;
            if (e.SettingType == typeof(KeyCode)) return new NowtKey { Entry = e };
            if (e.SettingType == typeof(KeyboardShortcut)) return new NowtKey { Entry = e, Shortcut = true };
            if (e.SettingType == typeof(string)) return new NowtKey { Entry = e, Text = true };
            return null;
        }

        public KeyCode Read(object v, out ModifierKeyFlags mods)
        {
            mods = ModifierKeyFlags.None;
            if (Text) return InputBind.Parse(v as string);
            if (!Shortcut) return (KeyCode)v;
            var s = (KeyboardShortcut)v;
            foreach (KeyCode m in s.Modifiers)
            {
                if (m == KeyCode.LeftControl || m == KeyCode.RightControl) mods |= ModifierKeyFlags.LeftControl;
                else if (m == KeyCode.LeftAlt || m == KeyCode.RightAlt) mods |= ModifierKeyFlags.LeftAlt;
                else if (m == KeyCode.LeftShift || m == KeyCode.RightShift) mods |= ModifierKeyFlags.LeftShift;
            }
            return s.MainKey;
        }

        public object Make(KeyCode k, ModifierKeyFlags mods)
        {
            if (Text) return InputBind.Text(k);
            if (!Shortcut) return k;
            var m = new List<KeyCode>();
            if ((mods & ModifierKeyFlags.LeftControl) != 0) m.Add(KeyCode.LeftControl);
            if ((mods & ModifierKeyFlags.LeftAlt) != 0) m.Add(KeyCode.LeftAlt);
            if ((mods & ModifierKeyFlags.LeftShift) != 0) m.Add(KeyCode.LeftShift);
            return k == KeyCode.None ? KeyboardShortcut.Empty : new KeyboardShortcut(k, m.ToArray());
        }
    }

    /// <summary>Finds other NOWT modules' settings. Null when that module isn't installed.</summary>
    internal static class NowtCfg
    {
        public const string MouseFlight = "nowt.mouseflight", Tweaks = "nowt.tweaks", Core = NowtCore.Guid;

        public static ConfigEntryBase Find(string guid, string section, string key)
        {
            ConfigFile file = guid == Plugin.Guid ? Plugin.Instance?.Config
                : Chainloader.PluginInfos.TryGetValue(guid, out PluginInfo info) ? (info.Instance as BaseUnityPlugin)?.Config : null;
            if (file == null) return null;
            var def = new ConfigDefinition(section, key);
            return file.ContainsKey(def) ? file[def] : null;
        }
    }

    /// <summary>A row on the key bindings page: one game action (one side of an axis) or one NOWT key.</summary>
    internal sealed class BindRow
    {
        public string Label, Group, Ctx = "fly";
        public bool Hold;
        public BindRow SharesWith;

        // game
        public InputAction Action;
        public Pole Pole;
        // a key held in a mod's cfg: NOWT's own, or another mod's (Mod = its name)
        public NowtKey Nowt;
        public string Mod;
        public bool IsNowt => Nowt != null;       // a cfg key: one key, staged and written on Apply
        public bool IsOurs => Nowt != null && Mod == null;

        public List<BindSlot> Slots = new List<BindSlot>();
    }

    /// <summary>
    /// The binding data behind the key bindings page. Game binds are the player's Rewired keyboard and mouse
    /// maps, edited in place (a snapshot taken before the first edit puts them back on Discard; Save writes
    /// them with the game's own user data store). NOWT keys are staged and written to their cfg on Apply.
    /// </summary>
    internal static class BindModel
    {
        public static readonly string[] Groups =
            { "Flight", "Weapons & Targeting", "Aircraft Systems", "Camera", "Gameplay & Chat", "Mission Editor", "Debug", "NOWT", OtherMods };
        public const string OtherMods = "Other mods";
        public static readonly string[] GroupNotes =
            { "Stick, rudder and throttle", "Fire, lock and countermeasures", "Gear, radar, lights and engine", "Views and the free camera",
              "Map, pause, chat and votes", "Only in the mission editor", "Developer overlays", "Keys added by the mod",
              "Keys of other installed mods (read straight from the keyboard)" };

        // (Rewired action name, pole) -> label, group, flags (h hold, f free camera, c chat box, e editor)
        private static readonly Dictionary<string, (string label, int group, string flags)> Known = new Dictionary<string, (string, int, string)>
        {
            { "Pitch-", ("Pitch down", 0, "") }, { "Pitch+", ("Pitch up", 0, "") }, { "Roll-", ("Roll left", 0, "") }, { "Roll+", ("Roll right", 0, "") },
            { "Yaw-", ("Yaw left", 0, "") }, { "Yaw+", ("Yaw right", 0, "") }, { "Throttle+", ("Throttle up", 0, "h") }, { "Throttle-", ("Throttle down", 0, "h") },
            { "Brake+", ("Brake", 0, "h") }, { "Brake-", ("Brake (negative)", 0, "h") }, { "Axis Modifier+", ("Axis modifier", 0, "h") },
            { "Fire+", ("Fire", 1, "h") }, { "Select+", ("Target select", 1, "") }, { "Cancel+", ("Target cancel", 1, "") },
            { "Next Weapon+", ("Next weapon", 1, "") }, { "Previous Weapon+", ("Previous weapon", 1, "") }, { "Link Guns+", ("Link guns", 1, "") },
            { "Weapon Wheel+", ("Open weapon wheel", 1, "") }, { "Countermeasures+", ("Countermeasures", 1, "") },
            { "Next Countermeasure+", ("Next countermeasure", 1, "") }, { "Turret Control+", ("Toggle turret control", 1, "") },
            { "Gear+", ("Toggle gear", 2, "") }, { "Flight Assist+", ("Toggle flight assist", 2, "") }, { "Radar+", ("Toggle radar", 2, "") },
            { "Night Vis+", ("Toggle night vision", 2, "") }, { "Nav Lights+", ("Toggle navigation lights", 2, "") },
            { "Toggle Engine+", ("Toggle engine", 2, "") }, { "Eject+", ("Eject", 2, "") }, { "Radial Menu+", ("Open radial menu", 2, "") },
            { "Switch View+", ("Switch view", 3, "") }, { "Center+", ("Center view", 3, "") }, { "Tilt View+", ("Look up", 3, "") },
            { "Tilt View-", ("Look down", 3, "") }, { "Pan View-", ("Look left", 3, "") }, { "Pan View+", ("Look right", 3, "") },
            { "FOV+", ("Field of view +", 3, "") }, { "FOV-", ("Field of view −", 3, "") }, { "Free Look+", ("Free look", 3, "h") },
            { "Zoom View+", ("Zoom view +", 3, "") }, { "Zoom View-", ("Zoom view −", 3, "") }, { "Cycle Look At+", ("Look at target", 3, "") },
            { "Spectate Next Aircraft+", ("Look at enemy aircraft", 3, "") }, { "Change Spectate Faction+", ("Jump to enemy aircraft", 3, "") },
            { "Jump Map+", ("Camera jump", 3, "") }, { "Move Longitudinal+", ("Free camera forward", 3, "f") }, { "Move Longitudinal-", ("Free camera back", 3, "f") },
            { "Move Lateral-", ("Free camera left", 3, "f") }, { "Move Lateral+", ("Free camera right", 3, "f") },
            { "Move Vertical+", ("Free camera up", 3, "f") }, { "Move Vertical-", ("Free camera down", 3, "f") },
            { "Pause+", ("Pause", 4, "") }, { "Map+", ("Toggle map", 4, "") }, { "Slow Motion+", ("Toggle slow motion", 4, "") },
            { "Open Chat+", ("Open chat", 4, "") }, { "Submit Chat+", ("Submit chat", 4, "c") }, { "Cancel Chat+", ("Cancel chat", 4, "c") },
            { "VoteKickYes+", ("Vote kick: yes", 4, "") }, { "VoteKickNo+", ("Vote kick: no", 4, "") },
            { "Move Map Horizontal-", ("Pan map left", 4, "") }, { "Move Map Horizontal+", ("Pan map right", 4, "") },
            { "Move Map Vertical+", ("Pan map up", 4, "") }, { "Move Map Vertical-", ("Pan map down", 4, "") },
            { "Custom Axis 1+", ("Custom axis 1 +", 4, "") }, { "Custom Axis 1-", ("Custom axis 1 −", 4, "") },
            { "FocusUnit+", ("Focus unit", 5, "e") }, { "DeleteUnit+", ("Delete unit", 5, "e") }, { "SelectUnitMode+", ("Select mode", 5, "e") },
            { "TranslateUnitMode+", ("Move mode", 5, "e") }, { "RotateUnitMode+", ("Rotate mode", 5, "e") }, { "ToggleLeftPanel+", ("Toggle left panel", 5, "e") },
            { "MissionDebug+", ("Mission debug menu", 6, "") }, { "GraphDebug+", ("Debug graphs", 6, "") }, { "PerfDebug+", ("Performance numbers", 6, "") },
        };

        // Driven by mouse movement or a stick; not keys.
        private static readonly HashSet<string> Hidden = new HashSet<string> { "Radial Menu Horizontal", "Radial Menu Vertical" };

        public static readonly List<BindRow> Rows = new List<BindRow>();
        private static Player player;

        // staged NOWT keys (row -> value for its entry)
        public static readonly Dictionary<BindRow, object> Staged = new Dictionary<BindRow, object>();
        // game maps touched since the last Save/Discard, with what they held before
        private static readonly Dictionary<ControllerMap, List<ElementAssignment>> snapshot = new Dictionary<ControllerMap, List<ElementAssignment>>();
        // conflicts the player chose to keep
        public static readonly HashSet<string> KeepBoth = new HashSet<string>();

        public static bool GameDirty => snapshot.Count > 0;
        public static bool Dirty => GameDirty || Staged.Count > 0;

        // ---------- building ----------

        public static void Build()
        {
            Rows.Clear();
            player = ReInput.isReady ? ReInput.players.GetPlayer(0) : null;
            if (player != null)
            {
                var extra = new List<BindRow>();
                foreach (InputAction a in ReInput.mapping.Actions)
                {
                    if (a == null || !a.userAssignable || Hidden.Contains(a.name)) continue;
                    foreach (Pole p in a.type == InputActionType.Axis ? new[] { Pole.Positive, Pole.Negative } : new[] { Pole.Positive })
                    {
                        var row = new BindRow { Action = a, Pole = p };
                        if (Known.TryGetValue(a.name + (p == Pole.Positive ? "+" : "-"), out var k))
                        {
                            row.Label = k.label;
                            row.Group = Groups[k.group];
                            row.Hold = k.flags.Contains("h");
                            row.Ctx = k.flags.Contains("f") ? "free" : k.flags.Contains("c") ? "chat" : k.flags.Contains("e") ? "edit" : "fly";
                            Rows.Add(row);
                        }
                        else
                        {
                            // an action this build doesn't know (game update): show it under its own category name
                            string label = a.type == InputActionType.Axis
                                ? (p == Pole.Positive ? a.positiveDescriptiveName : a.negativeDescriptiveName)
                                : a.descriptiveName;
                            if (string.IsNullOrEmpty(label)) label = (string.IsNullOrEmpty(a.descriptiveName) ? a.name : a.descriptiveName) + (a.type == InputActionType.Axis ? (p == Pole.Positive ? " +" : " −") : "");
                            row.Label = label;
                            row.Group = GroupFor(a);
                            extra.Add(row);
                        }
                    }
                }
                Rows.AddRange(extra);
            }

            AddNowt(NowtCfg.MouseFlight, "1. General", "Toggle Key", "Mouse aim on / off", false);
            AddNowt(NowtCfg.MouseFlight, "2. Mouse", "Free Look Key", "Free look", true);
            AddNowt(NowtCfg.MouseFlight, "2. Mouse", "Zoom Key", "Zoom", true);
            BindRow ab = AddNowt(NowtCfg.MouseFlight, "7. Throttle", "Afterburner Key", "Afterburner", true);
            if (ab != null) ab.SharesWith = Rows.FirstOrDefault(r => r.Action != null && r.Action.name == "Throttle" && r.Pole == Pole.Positive);
            AddNowt(NowtCfg.MouseFlight, "7. Throttle", "Throttle Up", "Throttle up (stepped)", false);
            AddNowt(NowtCfg.MouseFlight, "7. Throttle", "Throttle Down", "Throttle down (stepped)", false);
            AddNowt(NowtCfg.Tweaks, "2. Weapons", "Multi Lock Key", "Add a lock (hold with Target select)", true);
            AddNowt(NowtCfg.Tweaks, "6. Countermeasures", "Flares And ECM Key", "Flares and ECM together", true);
            AddNowt(NowtCfg.Tweaks, "6. Countermeasures", "Flares And ECM Toggle Key", "Countermeasures key fires both", false);
            AddNowt(Plugin.Guid, "1. HUD", "Objective Markers Key", "Objective markers", false);
            AddNowt(Plugin.Guid, "1. HUD", "Hide HUD Key", "Hide / show the whole HUD", false);
            AddNowt(Plugin.Guid, "1. HUD", "Minimap Zoom Key", "Minimap zoom", false);
            foreach (var (key, label) in new[] { ("Watch Next Aircraft Key", "Watch the next aircraft"), ("Watch Previous Aircraft Key", "Watch the previous aircraft") })
            {
                BindRow watch = AddNowt(Plugin.Guid, "1. HUD", key, label, false);
                if (watch != null) watch.Ctx = "spectate"; // only without an aircraft of your own: no clash with the flying keys
            }
            AddNowt(Plugin.Guid, "1. HUD", "HUD Debug Dump Key", "HUD debug dump", false);
            AddNowt(NowtCfg.MouseFlight, "6. Advanced", "Telemetry Key", "Record flight telemetry", false);
            AddNowt(NowtCfg.MouseFlight, "6. Advanced", "Debug Overlay Key", "Flight debug overlay", false);

            // other mods' keys (ModCompat), so their clashes with ours and the game's show and can be fixed here
            foreach (var (mod, entry) in ModCompat.OtherModKeys())
            {
                NowtKey k = NowtKey.Of(entry);
                if (k != null) Rows.Add(new BindRow { Nowt = k, Mod = mod, Label = $"{mod}: {Pretty(entry.Definition.Key)}", Group = OtherMods });
            }

            Refresh();
        }

        /// <summary>"Program2Key" -> "Program 2", "ToggleHUDKey" -> "Toggle HUD": a cfg key name made readable.</summary>
        private static string Pretty(string key)
        {
            string s = key ?? "";
            if (s.EndsWith("Key") && s.Length > 3) s = s.Substring(0, s.Length - 3);
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i], p = i > 0 ? s[i - 1] : ' ';
                bool upperStart = char.IsUpper(c) && i > 0 && (char.IsLower(p) || (i + 1 < s.Length && char.IsLower(s[i + 1]) && char.IsUpper(p)));
                bool digitStart = char.IsDigit(c) && i > 0 && !char.IsDigit(p);
                if ((upperStart || digitStart) && p != ' ' && p != '_') sb.Append(' ');
                sb.Append(c == '_' ? ' ' : c);
            }
            return sb.ToString().Trim();
        }

        private static string GroupFor(InputAction a)
        {
            string cat = ReInput.mapping.GetActionCategory(a.categoryId)?.name ?? "";
            if (cat.IndexOf("Camera", StringComparison.OrdinalIgnoreCase) >= 0) return "Camera";
            if (cat.IndexOf("Editor", StringComparison.OrdinalIgnoreCase) >= 0) return "Mission Editor";
            if (cat.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0) return "Debug";
            if (cat.IndexOf("Flight", StringComparison.OrdinalIgnoreCase) >= 0) return "Flight";
            return "Gameplay & Chat";
        }

        private static BindRow AddNowt(string guid, string section, string key, string label, bool hold)
        {
            NowtKey k = NowtKey.Find(guid, section, key);
            if (k == null) return null;
            var row = new BindRow { Nowt = k, Label = label, Group = "NOWT", Hold = hold };
            Rows.Add(row);
            return row;
        }

        // ---------- reading ----------

        /// <summary>Re-read every row's keys.</summary>
        public static void Refresh()
        {
            foreach (BindRow r in Rows) Read(r);
            ComputeClashes();
        }

        private static void Read(BindRow r)
        {
            r.Slots.Clear();
            if (r.IsNowt)
            {
                object v = Staged.TryGetValue(r, out object s) ? s : r.Nowt.Entry.BoxedValue;
                KeyCode k = r.Nowt.Read(v, out ModifierKeyFlags mods);
                if (k != KeyCode.None) r.Slots.Add(new BindSlot { Key = k, Mods = mods, Text = KeyCapture.Name(k, mods) });
                return;
            }
            if (player == null) return;
            foreach (ControllerType ct in new[] { ControllerType.Keyboard, ControllerType.Mouse })
            {
                foreach (ControllerMap map in player.controllers.maps.GetAllMaps(ct))
                {
                    if (!map.enabled) continue;
                    foreach (ActionElementMap aem in map.AllMaps)
                    {
                        if (aem.actionId != r.Action.id || !Matches(r, aem)) continue;
                        var slot = new BindSlot { Aem = aem, Map = map };
                        if (ct == ControllerType.Keyboard)
                        {
                            slot.Key = aem.keyCode;
                            slot.Mods = KeyCapture.Flags(aem);
                            slot.Text = KeyCapture.Name(slot.Key, slot.Mods);
                        }
                        else
                        {
                            slot.Key = aem.elementType == ControllerElementType.Button ? KeyCapture.MouseKey(aem.elementIdentifierName) : WheelKey(aem);
                            slot.Text = slot.Key != KeyCode.None ? KeyCapture.Name(slot.Key) : MouseAxisName(aem);
                        }
                        r.Slots.Add(slot);
                    }
                }
            }
        }

        private static bool Matches(BindRow r, ActionElementMap aem)
        {
            if (r.Action.type != InputActionType.Axis) return true;
            if (aem.elementType == ControllerElementType.Axis && aem.axisRange == AxisRange.Full)
                return r.Pole == Pole.Positive; // a full axis covers both sides: list it once
            return aem.axisContribution == r.Pole;
        }

        private static bool IsWheelElement(string name) => name != null && name.IndexOf("wheel", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>One direction of the mouse wheel as InputBind.WheelUp / WheelDown; None for anything else (a full axis, mouse movement).</summary>
        private static KeyCode WheelKey(ActionElementMap aem)
        {
            if (aem.elementType != ControllerElementType.Axis || !IsWheelElement(aem.elementIdentifierName)) return KeyCode.None;
            bool up = aem.axisRange == AxisRange.Positive ? !aem.invert : aem.axisRange == AxisRange.Negative ? aem.invert : false;
            bool down = aem.axisRange == AxisRange.Negative ? !aem.invert : aem.axisRange == AxisRange.Positive ? aem.invert : false;
            return up ? InputBind.WheelUp : down ? InputBind.WheelDown : KeyCode.None;
        }

        private static int WheelElementId()
        {
            foreach (ControllerElementIdentifier e in ReInput.controllers.Mouse.ElementIdentifiers)
                if (e.elementType == ControllerElementType.Axis && IsWheelElement(e.name)) return e.id;
            return -1;
        }

        private static string MouseAxisName(ActionElementMap aem)
        {
            string n = (aem.elementIdentifierName ?? "MOUSE").ToUpperInvariant();
            if (aem.axisRange == AxisRange.Positive) n += " +";
            else if (aem.axisRange == AxisRange.Negative) n += " −";
            return n;
        }

        // ---------- conflicts ----------

        private static readonly Dictionary<BindSlot, List<BindRow>> clashCache = new Dictionary<BindSlot, List<BindRow>>();
        private static readonly List<BindRow> none = new List<BindRow>();
        public static int ClashTotal { get; private set; }

        /// <summary>Work out every clash again (after any change).</summary>
        public static void ComputeClashes()
        {
            clashCache.Clear();
            var seen = new HashSet<string>();
            foreach (BindRow r in Rows)
                foreach (BindSlot s in r.Slots)
                {
                    List<BindRow> c = ClashesRaw(r, s);
                    if (c.Count == 0) continue;
                    clashCache[s] = c;
                    foreach (BindRow o in c) seen.Add(PairKey(r, o, s.Id));
                }
            ClashTotal = seen.Count;
        }

        /// <summary>Rows that share this slot's key in the same situation (from the last ComputeClashes).</summary>
        public static List<BindRow> Clashes(BindRow r, BindSlot s) => s != null && clashCache.TryGetValue(s, out List<BindRow> c) ? c : none;

        private static List<BindRow> ClashesRaw(BindRow r, BindSlot s)
        {
            var list = new List<BindRow>();
            if (s == null || s.Id == "") return list;
            foreach (BindRow o in Rows)
            {
                if (o == r || o.Ctx != r.Ctx || o.SharesWith == r || r.SharesWith == o) continue;
                if (KeepBoth.Contains(PairKey(r, o, s.Id))) continue;
                foreach (BindSlot os in o.Slots)
                    if (os.Id == s.Id) { list.Add(o); break; }
            }
            return list;
        }

        public static string PairKey(BindRow a, BindRow b, string id)
        {
            string x = a.Label + "|" + a.Group, y = b.Label + "|" + b.Group;
            return (string.CompareOrdinal(x, y) < 0 ? x + "#" + y : y + "#" + x) + "#" + id;
        }

        public static bool HasClash(BindRow r) => r.Slots.Any(s => Clashes(r, s).Count > 0);

        // ---------- editing ----------

        /// <summary>Set slot i (0 primary, 1 secondary) of a row to a key or mouse button.</summary>
        public static bool Assign(BindRow r, int i, KeyCode key, ModifierKeyFlags mods, out string error)
        {
            error = null;
            if (r.IsNowt)
            {
                if (i != 0) { error = "NOWT keys take one key."; return false; }
                if (!r.Nowt.Shortcut) mods = ModifierKeyFlags.None;
                Staged[r] = r.Nowt.Make(key, mods);
                Read(r);
                return true;
            }
            bool wheel = InputBind.IsWheel(key);
            bool mouse = wheel || KeyCapture.IsMouse(key);
            ControllerType ct = mouse ? ControllerType.Mouse : ControllerType.Keyboard;
            BindSlot old = i < r.Slots.Count ? r.Slots[i] : null;
            ControllerMap map = old?.Map != null && old.Map.controllerType == ct ? old.Map : MapFor(ct, r.Action);
            if (map == null) { error = mouse ? "This action has no mouse map to put a button in; use a key." : "No keyboard map holds this action."; return false; }

            if (old != null && old.Map != map) { Snap(old.Map); old.Map.DeleteElementMap(old.Aem.id); old = null; }
            Snap(map);
            int id = old?.Aem?.id ?? -1;
            ElementAssignment ea;
            if (wheel)
            {
                // one direction of the wheel axis, as a button (or one side of an axis action)
                int el = WheelElementId();
                if (el < 0) { error = "The mouse wheel isn't available to bind."; return false; }
                AxisRange range = key == InputBind.WheelUp ? AxisRange.Positive : AxisRange.Negative;
                ea = id >= 0 ? ElementAssignment.SplitAxisAssignment(el, range, r.Action.id, r.Pole, id) : ElementAssignment.SplitAxisAssignment(el, range, r.Action.id, r.Pole);
            }
            else if (mouse)
            {
                int el = MouseElementId(key);
                if (el < 0) { error = "Unknown mouse button."; return false; }
                ea = id >= 0 ? ElementAssignment.ButtonAssignment(el, r.Action.id, r.Pole, id) : ElementAssignment.ButtonAssignment(el, r.Action.id, r.Pole);
            }
            else
            {
                ea = id >= 0 ? ElementAssignment.KeyboardKeyAssignment(key, mods, r.Action.id, r.Pole, id) : ElementAssignment.KeyboardKeyAssignment(key, mods, r.Action.id, r.Pole);
            }
            bool ok = id >= 0 ? map.ReplaceOrCreateElementMap(ea) : map.CreateElementMap(ea);
            if (!ok) error = "The game refused this bind.";
            Read(r);
            return ok;
        }

        /// <summary>Remove every key from a row.</summary>
        public static void Clear(BindRow r)
        {
            if (r.IsNowt) { Staged[r] = r.Nowt.Make(KeyCode.None, ModifierKeyFlags.None); Read(r); return; }
            foreach (BindSlot s in r.Slots.ToList()) Remove(s);
            Read(r);
        }

        /// <summary>Remove one key (a slot) from a row.</summary>
        public static void ClearSlot(BindRow r, BindSlot s)
        {
            if (r.IsNowt) { Clear(r); return; }
            Remove(s);
            Read(r);
        }

        private static void Remove(BindSlot s)
        {
            if (s.Map == null || s.Aem == null) return;
            Snap(s.Map);
            s.Map.DeleteElementMap(s.Aem.id);
        }

        /// <summary>Put a row back to the game's (or NOWT's) default keys.</summary>
        public static void ResetRow(BindRow r)
        {
            if (r.IsNowt)
            {
                Staged[r] = r.Nowt.Entry.DefaultValue;
                Read(r);
                return;
            }
            foreach (BindSlot s in r.Slots.ToList()) Remove(s);
            foreach (ControllerType ct in new[] { ControllerType.Keyboard, ControllerType.Mouse })
            {
                foreach (ControllerMap map in player.controllers.maps.GetAllMaps(ct))
                {
                    ControllerMap def = ct == ControllerType.Keyboard
                        ? (ControllerMap)ReInput.mapping.GetKeyboardMapInstance(map.categoryId, map.layoutId)
                        : ReInput.mapping.GetMouseMapInstance(map.categoryId, map.layoutId);
                    if (def == null) continue;
                    foreach (ActionElementMap aem in def.AllMaps)
                    {
                        if (aem.actionId != r.Action.id || !Matches(r, aem)) continue;
                        Snap(map);
                        map.CreateElementMap(Assignment(ct, aem));
                    }
                }
            }
            Read(r);
        }

        public static string DefaultText(BindRow r)
        {
            if (r.IsNowt)
            {
                KeyCode k = r.Nowt.Read(r.Nowt.Entry.DefaultValue, out ModifierKeyFlags m);
                return k == KeyCode.None ? "NONE" : KeyCapture.Name(k, m);
            }
            var names = new List<string>();
            if (player == null) return "NONE";
            foreach (ControllerMap map in player.controllers.maps.GetAllMaps(ControllerType.Keyboard))
            {
                ControllerMap def = ReInput.mapping.GetKeyboardMapInstance(map.categoryId, map.layoutId);
                if (def == null) continue;
                foreach (ActionElementMap aem in def.AllMaps)
                    if (aem.actionId == r.Action.id && Matches(r, aem)) names.Add(KeyCapture.Name(aem.keyCode, KeyCapture.Flags(aem)));
            }
            return names.Count == 0 ? "NONE" : string.Join(", ", names.Distinct());
        }

        private static ElementAssignment Assignment(ControllerType ct, ActionElementMap a) =>
            ElementAssignment.CompleteAssignment(ct, a.elementType, a.elementIdentifierId, a.axisRange,
                a.keyCode, KeyCapture.Flags(a), a.actionId, a.axisContribution, a.invert);

        /// <summary>The map a new bind for this action goes in: one that already has it, or its category's, or the first.</summary>
        private static ControllerMap MapFor(ControllerType ct, InputAction a)
        {
            List<ControllerMap> maps = player.controllers.maps.GetAllMaps(ct).Where(m => m.enabled).ToList();
            ControllerMap m1 = maps.FirstOrDefault(m => m.AllMaps.Any(x => x.actionId == a.id));
            if (m1 != null) return m1;
            var sameCat = new HashSet<int>(ReInput.mapping.Actions.Where(x => x.categoryId == a.categoryId).Select(x => x.id));
            return maps.FirstOrDefault(m => m.AllMaps.Any(x => sameCat.Contains(x.actionId))) ?? maps.FirstOrDefault();
        }

        private static int MouseElementId(KeyCode k)
        {
            string name = KeyCapture.MouseElementName(k);
            foreach (ControllerElementIdentifier e in ReInput.controllers.Mouse.ElementIdentifiers)
                if (e.name == name) return e.id;
            return -1;
        }

        private static void Snap(ControllerMap map)
        {
            if (map == null || snapshot.ContainsKey(map)) return;
            snapshot[map] = map.AllMaps.Select(a => Assignment(map.controllerType, a)).ToList();
        }

        // ---------- saving ----------

        /// <summary>Write NOWT keys to their cfg and the game's binds to its save.</summary>
        public static void Apply()
        {
            foreach (var kv in Staged) kv.Key.Nowt.Entry.BoxedValue = kv.Value;
            Staged.Clear();
            if (GameDirty)
            {
                try { ReInput.userDataStore?.Save(); }
                catch (Exception e) { Plugin.Log.LogError($"Saving key bindings failed: {e}"); }
                Plugin.Log.LogInfo("Key bindings saved.");
            }
            snapshot.Clear();
            Refresh();
        }

        /// <summary>Drop every unsaved change: NOWT keys unstaged, touched game maps put back as they were.</summary>
        public static void Discard()
        {
            Staged.Clear();
            foreach (var kv in snapshot)
            {
                try
                {
                    kv.Key.ClearElementMaps();
                    foreach (ElementAssignment ea in kv.Value) kv.Key.CreateElementMap(ea);
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Restoring a key map failed: {e.Message}"); }
            }
            snapshot.Clear();
            Refresh();
        }
    }
}
