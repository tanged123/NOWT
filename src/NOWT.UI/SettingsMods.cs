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
    /// <summary>
    /// The Mods tab: every BepInEx plugin that has config options (what ConfigurationManager shows on F1)
    /// gets its own group, its options listed by section. Options are picked by type: bool a toggle, a range
    /// a slider, an enum or value list a selector, a key a key button, a colour the colour editor, anything
    /// else the cfg file can hold a text field. Staged until Apply like every other tab. Entries the mod
    /// hides from ConfigurationManager (Browsable = false) are left out; read-only ones are shown greyed.
    /// </summary>
    internal static partial class SettingsScreen
    {
        private static void BuildMods(List<Group> list)
        {
            var plugins = Chainloader.PluginInfos.Values
                .Where(p => p?.Instance is BaseUnityPlugin bp && bp.Config != null && bp.Config.Count > 0)
                .OrderBy(p => p.Metadata.GUID.StartsWith("nowt.", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(p => p.Metadata.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            // NOWT's hand-picked groups first; their options are left out of the cfg lists below
            if (nowtAim.Count > 0) AddGroup(list, "NOWT Mouse Aim", "From NOWT.MouseFlight.cfg", nowtAim.ToArray());
            if (nowtThrCam.Count > 0) AddGroup(list, "NOWT Throttle & Camera", "From NOWT.MouseFlight.cfg", nowtThrCam.ToArray());
            AddGroup(list, "NOWT HUD Layout", "From NOWT.Core.cfg",
                NowtSlider(NowtCfg.Core, "2. HUD Layout", "HUD Scale", HudLayoutMath.MinHudScale, HudLayoutMath.MaxHudScale, 0.05f, 2, "x", "HUD scale", "Size of the NOWT HUD. 1 = as designed."),
                NowtToggle(NowtCfg.Core, "2. HUD Layout", "Limit HUD Width", "Limit HUD width", "Ultrawide: keep the HUD in a centred area instead of spreading to the screen edges."),
                NowtSlider(NowtCfg.Core, "2. HUD Layout", "Max HUD Aspect", HudLayoutMath.RefAspect, 4f, 0.05f, 2, ":1", "Max HUD width", "Widest HUD shape when the width is limited: 1.78 = 16:9, 2.39 = 21:9, 3.56 = 32:9."));
            var shown = new HashSet<ConfigEntryBase>(list.SelectMany(g => g.Opts).Concat(nowtUi).OfType<CfgOpt>().Select(o => o.Entry));
            foreach (PluginInfo p in plugins)
            {
                try { ModGroup(list, p, shown); }
                catch (Exception e) { Plugin.Log.LogWarning($"Mods tab: {p.Metadata.Name}: {e.Message}"); }
            }
            if (list.Count == 0)
                AddGroup(list, "No mods", "", Note("No installed mod has options to change."));
        }

        private static void ModGroup(List<Group> list, PluginInfo p, HashSet<ConfigEntryBase> shown)
        {
            ConfigFile cfg = ((BaseUnityPlugin)p.Instance).Config;
            var entries = new List<(string section, int order, ConfigEntryBase e)>();
            foreach (ConfigDefinition d in cfg.Keys.ToList())
            {
                ConfigEntryBase e = cfg[d];
                if (e == null || shown.Contains(e) || Attr(e, "Browsable") is bool b && !b) continue;
                if (Attr(e, "CustomDrawer") != null && Attr(e, "HideSettingName") is bool hn && hn) continue; // a panel the mod draws on F1, not an option
                string section = Attr(e, "Category") as string;
                if (string.IsNullOrEmpty(section)) section = d.Section;
                int order = Attr(e, "Order") is int o ? o : 0;
                entries.Add((section, order, e));
            }
            bool ui = p.Metadata.GUID == Plugin.Guid;
            if (entries.Count == 0 && !ui) return;

            string name = p.Metadata.GUID == NowtCfg.MouseFlight ? "NOWT Flight Tuning"
                : p.Metadata.GUID.StartsWith("nowt.", StringComparison.OrdinalIgnoreCase) ? p.Metadata.Name.Replace('-', ' ') : p.Metadata.Name;
            var g = new Group { Label = name, Note = $"v{p.Metadata.Version} · saved to {p.Metadata.GUID}.cfg" };
            if (ui) g.Opts.AddRange(nowtUi); // Esc goes back (NOWT.Tweaks.cfg) sits with NOWT's menus
            var sections = entries.GroupBy(x => x.section).OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var s in sections)
            {
                if (sections.Count > 1) g.Opts.Add(new ActOpt { Label = s.Key, Kind = Kind.Heading });
                foreach (var x in s.OrderByDescending(x => x.order).ThenBy(x => x.e.Definition.Key, StringComparer.OrdinalIgnoreCase))
                {
                    Opt opt = CfgOption(x.e);
                    if (opt != null) g.Opts.Add(opt);
                }
            }
            string path = cfg.ConfigFilePath;
            g.Opts.Add(Btn("Config file", "Open the mod's cfg file to see or change everything by hand.", "OPEN FILE",
                () => Application.OpenURL("file:///" + path.Replace('\\', '/'))));
            list.Add(g);
        }

        /// <summary>A ConfigurationManagerAttributes field or property from the entry's tags, or null.</summary>
        private static object Attr(ConfigEntryBase e, string name)
        {
            object[] tags = e.Description?.Tags;
            if (tags == null) return null;
            foreach (object t in tags)
            {
                if (t == null || t.GetType().Name != "ConfigurationManagerAttributes") continue;
                Type ty = t.GetType();
                try
                {
                    var f = ty.GetField(name);
                    if (f != null) return f.GetValue(t);
                    var pr = ty.GetProperty(name);
                    if (pr != null) return pr.GetValue(t, null);
                }
                catch { /* ignore */ }
            }
            return null;
        }

        private static bool IsInt(Type t) => t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(byte)
                                            || t == typeof(uint) || t == typeof(ulong) || t == typeof(ushort) || t == typeof(sbyte);
        private static bool IsNumber(Type t) => IsInt(t) || t == typeof(float) || t == typeof(double) || t == typeof(decimal);

        private static Opt CfgOption(ConfigEntryBase e)
        {
            Type t = e.SettingType;
            string label = Attr(e, "DispName") as string;
            if (string.IsNullOrEmpty(label)) label = e.Definition.Key;
            string desc = (e.Description?.Description ?? "").Trim();
            Func<bool> enabled = Attr(e, "ReadOnly") is bool ro && ro ? () => false : (Func<bool>)null;
            AcceptableValueBase acc = e.Description?.AcceptableValues;

            if (t == typeof(bool))
                return new CfgOpt { Entry = e, Label = label, Desc = desc, Kind = Kind.Toggle, Enabled = enabled };

            // a list of values, or an enum: a selector
            Array values = null;
            if (acc != null && acc.GetType().IsGenericType && acc.GetType().GetGenericTypeDefinition() == typeof(AcceptableValueList<>))
                values = acc.GetType().GetProperty("AcceptableValues")?.GetValue(acc, null) as Array;
            else if (t.IsEnum && !t.IsDefined(typeof(FlagsAttribute), false))
                values = Enum.GetValues(t);
            if (values != null && values.Length > 0)
            {
                object[] vals = values.Cast<object>().ToArray();
                int Index(object v) => Math.Max(0, Array.FindIndex(vals, x => Equals(x, v)));
                return new FuncOpt
                {
                    Get = () => Index(e.BoxedValue), Set = v => e.BoxedValue = vals[(int)v], Def = Index(e.DefaultValue),
                    Options = vals.Select(v => v is Enum ? Pretty(v.ToString()) : Convert.ToString(v)).ToArray(),
                    Label = label, Desc = desc, Kind = Kind.Select, Enabled = enabled,
                };
            }

            // a number with a range: a slider
            if (IsNumber(t) && acc != null && acc.GetType().IsGenericType && acc.GetType().GetGenericTypeDefinition() == typeof(AcceptableValueRange<>))
            {
                float min = Convert.ToSingle(acc.GetType().GetProperty("MinValue").GetValue(acc, null));
                float max = Convert.ToSingle(acc.GetType().GetProperty("MaxValue").GetValue(acc, null));
                if (max > min)
                {
                    bool whole = IsInt(t);
                    float step = whole ? Mathf.Max(1f, Mathf.Round((max - min) / 200f)) : NiceStep((max - min) / 100f);
                    int dec = whole ? 0 : Mathf.Clamp(Mathf.CeilToInt(-Mathf.Log10(step)), 0, 4);
                    return new FuncOpt
                    {
                        Get = () => Convert.ToSingle(e.BoxedValue), Set = v => e.BoxedValue = Convert.ChangeType(whole ? Mathf.Round(Convert.ToSingle(v)) : Convert.ToSingle(v), t),
                        Def = Convert.ToSingle(e.DefaultValue), Min = min, Max = max, Step = step, Dec = dec,
                        Label = label, Desc = desc, Kind = Kind.Slider, Enabled = enabled,
                    };
                }
            }

            // a key
            if (t == typeof(KeyboardShortcut) || t == typeof(KeyCode))
                return new FuncOpt { Get = () => e.BoxedValue, Set = v => e.BoxedValue = v, Def = e.DefaultValue, Label = label, Desc = desc, Kind = Kind.Key, Enabled = enabled };

            // a colour
            if (t == typeof(Color))
                return new FuncOpt { Get = () => e.BoxedValue, Set = v => e.BoxedValue = v, Def = e.DefaultValue, Label = label, Desc = desc, Kind = Kind.Color, Enabled = enabled };

            // anything the cfg file can write as text: a text field
            if (TomlTypeConverter.CanConvert(t))
            {
                string Str(object v) { try { return TomlTypeConverter.ConvertToString(v, t); } catch { return Convert.ToString(v); } }
                var o = new FuncOpt
                {
                    Get = () => Str(e.BoxedValue), Set = v => e.BoxedValue = TomlTypeConverter.ConvertToValue((string)v, t), Def = Str(e.DefaultValue),
                    Label = label, Desc = desc, Kind = Kind.Text, Enabled = enabled, AllowEmpty = t == typeof(string),
                };
                o.Commit = s =>
                {
                    try { TomlTypeConverter.ConvertToValue(s, t); }
                    catch { Say($"NOT A VALID VALUE FOR {label.ToUpperInvariant()}"); return; }
                    Stage(o, s);
                    Changed();
                };
                return o;
            }

            return Note($"{label}: this option can only be changed in the cfg file.");
        }

        private static float NiceStep(float raw)
        {
            if (raw <= 0) return 0.01f;
            float p = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(raw)));
            float m = raw / p;
            return (m < 2f ? 1f : m < 5f ? 2f : 5f) * p;
        }

        private static string Pretty(string s) => System.Text.RegularExpressions.Regex.Replace(s.Replace('_', ' '), "(?<=[a-z])(?=[A-Z])", " ");

        // ---------- keys ----------

        /// <summary>A key option's text: a KeyboardShortcut or KeyCode.</summary>
        private static string CfgKeyText(object v)
        {
            if (v is KeyCode k) return k == KeyCode.None ? null : KeyCapture.Name(k);
            if (v is KeyboardShortcut ks)
            {
                if (ks.MainKey == KeyCode.None) return null;
                return string.Join(" + ", ks.Modifiers.Select(m => KeyCapture.Name(m)).Concat(new[] { KeyCapture.Name(ks.MainKey) }));
            }
            return null;
        }

        private static object CfgKeyValue(Opt o, KeyCode k, ModifierKeyFlags m)
        {
            if (o.Read() is KeyCode) return k;
            var mods = new List<KeyCode>();
            if ((m & (ModifierKeyFlags.LeftControl | ModifierKeyFlags.RightControl)) != 0) mods.Add(KeyCode.LeftControl);
            if ((m & (ModifierKeyFlags.LeftAlt | ModifierKeyFlags.RightAlt)) != 0) mods.Add(KeyCode.LeftAlt);
            if ((m & (ModifierKeyFlags.LeftShift | ModifierKeyFlags.RightShift)) != 0) mods.Add(KeyCode.LeftShift);
            return new KeyboardShortcut(k, mods.ToArray());
        }
    }
}
