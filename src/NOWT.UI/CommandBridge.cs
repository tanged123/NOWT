using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The way to Theater Command's half of the unit bar, its class CommanderUnitBar: which units are selected, the orders
    /// they can get, and the click on one of them. NOWT draws all of it (<see cref="CommandControls"/>) and the mod does
    /// what the buttons say. Its licence keeps its code out of NOWT, so the methods are found by name. When they are
    /// missing or fail, the mod shows its own bar again.
    /// </summary>
    internal static class CommandBridge
    {
        private delegate bool ReadBar(List<Unit> units, List<object[]> rows, out Rect room);

        private static ReadBar read;
        private static Action<string, bool> press;
        private static Action<string> hold;
        private static Action<string, float> set;
        private static Action<bool, Rect> drawn;
        private static Func<Unit, string> nameOf;
        private static Func<Rect> freeRoom;
        private static bool looked, failed, isDrawn;

        /// <summary>How long the mod has taken to say what is selected, in milliseconds, all calls together.</summary>
        public static double ModMs { get; private set; }
        private static Rect drawnAt;
        private static readonly List<object[]> raw = new List<object[]>();

        /// <summary>The mod is there and takes part.</summary>
        public static bool Works => read != null && !failed;

        /// <summary>The part of the screen the mod's windows leave free, in pixels, y down; empty when it doesn't say.</summary>
        public static Rect FreeRoom()
        {
            if (freeRoom == null || failed) return default;
            try { return freeRoom(); }
            catch (Exception e) { Fail(e); return default; }
        }

        /// <summary>Finds the mod's methods, once.</summary>
        public static void Look()
        {
            if (looked) return;
            looked = true;
            Type bar = LoadedTypes.Find("GroundControlRts.CommanderUnitBar");
            if (bar == null) return; // not installed, or a version that only has its own bar
            press = Bind<Action<string, bool>>(bar, "Press");
            hold = Bind<Action<string>>(bar, "Hold");
            set = Bind<Action<string, float>>(bar, "Set");
            drawn = Bind<Action<bool, Rect>>(bar, "Drawn");
            read = Bind<ReadBar>(bar, "Read");
            if (press == null || hold == null || set == null || drawn == null || read == null)
            {
                read = null;
                Plugin.Log.LogWarning("Command bar: Theater Command's unit bar changed; it shows its own.");
                return;
            }
            freeRoom = Bind<Func<Rect>>(bar, "FreeRoom");
            Type feed = LoadedTypes.Find("GroundControlRts.CommandFeed");
            if (feed != null) nameOf = Bind<Func<Unit, string>>(feed, "NameOf");
            Plugin.Log.LogInfo("Command bar: NOWT shows the units selected in Theater Command's view.");
        }

        private static T Bind<T>(Type type, string method) where T : Delegate
        {
            MethodInfo m = AccessTools.Method(type, method);
            return m != null ? (T)Delegate.CreateDelegate(typeof(T), m, false) : null;
        }

        /// <summary>
        /// The selected units, the leading one first, and what the bar shows for them. room: the free part of the screen in
        /// pixels, y down. False when nothing is selected.
        /// </summary>
        public static bool Read(List<Unit> units, List<CommandRow> rows, out Rect room)
        {
            room = default;
            rows.Clear();
            if (!Works) return false;
            try
            {
                long begin = System.Diagnostics.Stopwatch.GetTimestamp();
                bool any = read(units, raw, out room);
                ModMs += (System.Diagnostics.Stopwatch.GetTimestamp() - begin) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (!any || units.Count == 0 || units[0] == null) return false;
                foreach (object[] r in raw)
                {
                    CommandRow row = CommandRow.From(r);
                    if (row != null) rows.Add(row);
                }
                return true;
            }
            catch (Exception e) { Fail(e); return false; }
        }

        public static void Press(string key, bool add) => Try(() => press(key, add));
        public static void Hold(string key) => Try(() => hold(key));
        public static void Set(string key, float value) => Try(() => set(key, value));

        /// <summary>
        /// Tells the mod whether NOWT draws the bar, so it leaves out its own, and which part of the screen is under it
        /// (pixels, y down), so that a click there isn't an order. Only when something changed.
        /// </summary>
        public static void Drawn(bool on, Rect screen)
        {
            if (drawn == null || (failed && on) || (on == isDrawn && screen == drawnAt)) return;
            isDrawn = on;
            drawnAt = screen;
            Try(() => drawn(on, screen));
        }

        /// <summary>What the mod calls the unit, or null when it has no name for it.</summary>
        public static string NameOf(Unit unit)
        {
            if (nameOf == null || failed) return null;
            try
            {
                string name = nameOf(unit);
                return string.IsNullOrEmpty(name) ? null : name;
            }
            catch (Exception e) { Fail(e); return null; }
        }

        private static void Try(Action call)
        {
            if (drawn == null) return;
            try { call(); }
            catch (Exception e) { Fail(e); }
        }

        private static void Fail(Exception e)
        {
            if (failed) return;
            failed = true;
            Plugin.Log.LogError($"Command bar: Theater Command's unit bar failed, it shows its own from now on: {e}");
            try { drawn(false, default); } catch { /* the mod is broken */ }
        }
    }
}
