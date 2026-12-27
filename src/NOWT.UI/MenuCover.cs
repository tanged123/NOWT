using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Keeps the HUD pieces of other mods and of the game off NOWT's full-screen menus in a mission (pause, settings,
    /// hangar, spawn map, faction choice, test range) and off the screen after "Hide UI", and brings them back when the
    /// menu closes. A piece is put away for what it is, not by name:
    /// • what a mod draws in OnGUI, which Unity puts over every canvas: skipped, unless it has buttons, windows or fields
    ///   (<see cref="OverlayRules"/>). An OnGUI that calls other methods for both is judged call by call, so a mod's
    ///   gauges go and its menus stay;
    /// • a mod's own flat canvas that takes no clicks: switched off;
    /// • the game's few readouts that stay up beside a menu: the "+$" and "+1 aircraft" flashes, the free camera's panel.
    /// Popups and anything else with a button stay as they are, for <see cref="GameNotices"/> and <see cref="MenuClicks"/>.
    /// The game's big map puts the OnGUI pieces away too, but for the two mods NOWT shows beside it (<see cref="MapHud"/>).
    /// </summary>
    internal static class MenuCover
    {
        private const float CheckEvery = 0.25f;

        /// <summary>One of NOWT's menus is up in a mission, the pause menu's "Hide UI" is on, or the Hide HUD key was pressed.</summary>
        internal static bool Active => InMission && !MainMenuWorld.InWorld && (MenuClicks.MenuOpen || GameplayUI.UIHidden || HudToggle.Hiding);

        private static bool InMission => GameManager.gameState == GameState.SinglePlayer || GameManager.gameState == GameState.Multiplayer;

        private static bool failed;
        private static float next;
        private static bool forKey; // what is put away was for the Hide HUD key, which takes more than a menu does
        private static readonly List<Canvas> off = new List<Canvas>();
        private static readonly HashSet<Canvas> found = new HashSet<Canvas>();
        private static readonly FieldInfo DrawnGraphics = AccessTools.Field(typeof(GraphicRegistry), "m_Graphics");
        private static readonly HashSet<string> logged = new HashSet<string>();

        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                ModGui.Patch(InMission); // from the first frame, so with every plugin loaded
                if (forKey != HudToggle.Hiding)
                {
                    forKey = HudToggle.Hiding;
                    Restore();
                    next = 0f;
                }
                if (!Active)
                {
                    if (off.Count > 0 || GameReadouts.Hidden) Restore();
                    next = 0f;
                    return;
                }
                GameReadouts.Hide();
                foreach (Canvas c in off) if (c != null && c.enabled) c.enabled = false; // its mod switched it on again
                if (Time.unscaledTime < next) return;
                next = Time.unscaledTime + CheckEvery;
                FindCanvases();
                foreach (Canvas c in found)
                    if (c.enabled && Hides(c))
                    {
                        c.enabled = false;
                        off.Add(c);
                        if (logged.Add(c.name)) Plugin.Log.LogInfo($"Menus put away the canvas '{c.name}' while they are open.");
                    }
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Menu cover error, other mods' HUD pieces show over the menus again: {e}");
                try { Restore(); } catch { /* ignore */ }
            }
        }

        /// <summary>
        /// Every canvas that shows something, from Unity UI's own list of what it draws. Asking Unity to search the scene
        /// (FindObjectsByType) goes through every loaded object, about 11 ms each time with many mods.
        /// </summary>
        private static void FindCanvases()
        {
            found.Clear();
            foreach (object key in ((IDictionary)DrawnGraphics.GetValue(GraphicRegistry.instance)).Keys)
            {
                if (!(key is Canvas c) || c == null || !c.gameObject.activeInHierarchy) continue;
                found.Add(c);
                if (c.rootCanvas != null) found.Add(c.rootCanvas); // it may hold nothing but other canvases
            }
        }

        private static void Restore()
        {
            foreach (Canvas c in off) if (c != null) c.enabled = true;
            off.Clear();
            GameReadouts.Restore();
        }

        private static bool Hides(Canvas c)
        {
            if (!c.isRootCanvas && !c.overrideSorting) return false; // goes with the canvas it is on
            bool flat = c.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay;
            if (!OverlayRules.HidesCanvas(flat, false, false, false, c.sortingOrder)) return false; // the cheap part first
            bool ours = c.name.StartsWith("NOWT.") || c.rootCanvas.name.StartsWith("NOWT.");
            // with the key there is no cursor to click with, and many mods' plain readouts have a raycaster too
            bool clickable = !HudToggle.Hiding && c.GetComponentInChildren<GraphicRaycaster>(true) != null;
            return OverlayRules.HidesCanvas(flat, ours, HasGameScript(c), clickable, c.sortingOrder);
        }

        private static bool HasGameScript(Canvas c)
        {
            foreach (MonoBehaviour m in c.GetComponentsInChildren<MonoBehaviour>(true))
                if (m != null && m.GetType().Assembly == typeof(GameManager).Assembly) return true;
            return false;
        }

        /// <summary>The game's own readouts that a menu doesn't take off the screen, faded out with a CanvasGroup.</summary>
        private static class GameReadouts
        {
            private static readonly List<(CanvasGroup group, bool added, float alpha, bool raycasts)> groups =
                new List<(CanvasGroup, bool, float, bool)>();
            private static readonly HashSet<GameObject> seen = new HashSet<GameObject>();

            internal static bool Hidden => groups.Count > 0;

            internal static void Hide()
            {
                Hide(SceneSingleton<AllocationDisplay>.i);
                Hide(SceneSingleton<ReserveReport>.i);
                Hide(SceneSingleton<CameraControlUI>.i);
            }

            private static void Hide(Component c)
            {
                if (c == null || !seen.Add(c.gameObject)) return;
                var g = c.GetComponent<CanvasGroup>();
                bool added = g == null;
                if (added) g = c.gameObject.AddComponent<CanvasGroup>();
                groups.Add((g, added, g.alpha, g.blocksRaycasts));
                g.alpha = 0f;
                g.blocksRaycasts = false;
            }

            internal static void Restore()
            {
                foreach ((CanvasGroup g, bool added, float alpha, bool raycasts) in groups)
                {
                    if (g == null) continue;
                    if (added) { UnityEngine.Object.DestroyImmediate(g); continue; } // Destroy waits for the end of the frame
                    g.alpha = alpha;
                    g.blocksRaycasts = raycasts;
                }
                groups.Clear();
                seen.Clear();
            }
        }
    }

    /// <summary>The OnGUI half of <see cref="MenuCover"/>: finds the drawing that is only for looking at and skips it under a menu.</summary>
    internal static class ModGui
    {
        private const int MaxMethods = 4000; // a drawing call that reaches more of its mod than this isn't judged, and stays

        private const long FrameBudgetMs = 4;

        private static bool done;
        private static Task<List<(MethodBase method, bool beside)>> search;
        private static Harmony harmony;
        private static int next;
        private static long spent;
        private static readonly List<string> names = new List<string>();

        /// <summary>
        /// Patches the installed plugins' OnGUI pieces, once. Finding them means reading a good part of every mod's code,
        /// so that runs beside the loading of the game, and the patches are spread over frames. A mission that is
        /// already up gets what is left at once.
        /// </summary>
        internal static void Patch(bool now)
        {
            if (done) return;
            if (search == null)
            {
                List<(Assembly, bool)> mods = Mods();
                search = Task.Run(() => Find(mods));
            }
            if (!search.IsCompleted && !now) return;
            var watch = Stopwatch.StartNew();
            List<(MethodBase method, bool beside)> pieces = search.GetAwaiter().GetResult();
            harmony ??= new Harmony(Plugin.Guid + ".menucover");
            while (next < pieces.Count && (now || watch.ElapsedMilliseconds < FrameBudgetMs))
            {
                (MethodBase m, bool beside) = pieces[next++];
                try
                {
                    harmony.Patch(m, prefix: new HarmonyMethod(typeof(ModGui), beside ? nameof(InMenus) : nameof(InMenusAndMap)) { priority = Priority.First });
                    names.Add($"{m.DeclaringType?.Assembly.GetName().Name}: {m.DeclaringType?.Name}.{m.Name}");
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Can't keep {m.DeclaringType?.FullName}.{m.Name} off the menus: {e.Message}"); }
            }
            spent += watch.ElapsedMilliseconds;
            if (next < pieces.Count) return;
            done = true;
            Plugin.Log.LogInfo($"Kept off NOWT's menus ({spent} ms): {(names.Count > 0 ? string.Join(", ", names) : "nothing")}.");
        }

        /// <summary>The installed mods that may draw in OnGUI, and whether NOWT shows theirs beside the big map.</summary>
        private static List<(Assembly, bool)> Mods()
        {
            var mods = new List<(Assembly, bool)>();
            var seen = new HashSet<Assembly>();
            Assembly overwatch = ModCompat.Overwatch.Mod.Info?.Instance?.GetType().Assembly;
            foreach (var info in Chainloader.PluginInfos.Values)
            {
                Assembly a = info?.Instance == null ? null : info.Instance.GetType().Assembly;
                if (a == null || !seen.Add(a)) continue;
                // an RTS mod is drawn or not as a whole (CommanderView): its command view needs every piece
                if (a.GetName().Name.StartsWith("NOWT") || ModCompat.GroundControl.Owns(a) || !DrawsGui(a)) continue;
                // NOWT draws these two mods' pieces around the big map itself, from what their OnGUI hands over
                mods.Add((a, a == overwatch || a.GetName().Name == "NOAcesHigh"));
            }
            return mods;
        }

        /// <summary>Runs on another thread: reads code only, and touches nothing of Unity's.</summary>
        private static List<(MethodBase, bool)> Find(List<(Assembly, bool)> mods)
        {
            var pieces = new List<(MethodBase, bool)>();
            foreach ((Assembly a, bool beside) in mods)
                try { foreach (MethodBase m in Pieces(a)) pieces.Add((m, beside)); }
                catch (Exception e) { Plugin.Log.LogWarning($"Can't tell what {a.GetName().Name} draws, so it stays over the menus: {e.Message}"); }
            return pieces;
        }

        private static bool InMenus() => !MenuCover.Active;

        private static bool InMenusAndMap() => !MenuCover.Active && (!DynamicMap.mapMaximized || ModCompat.GroundControl.CommanderActive);

        private static bool DrawsGui(Assembly a)
        {
            foreach (AssemblyName n in a.GetReferencedAssemblies())
                if (n.Name == "UnityEngine.IMGUIModule" || n.Name == "UnityEngine") return true;
            return false;
        }

        /// <summary>The methods of a mod that draw things to look at: whole OnGUIs, or the harmless calls of one that has controls further down.</summary>
        internal static List<MethodBase> Pieces(Assembly a)
        {
            var pieces = new List<MethodBase>();
            foreach (Type t in AccessTools.GetTypesFromAssembly(a))
            {
                MethodInfo gui = OnGui(t);
                if (gui == null) continue;
                if (Judge(gui) == Kind.Look) { pieces.Add(gui); continue; }
                List<MethodBase> calls = Calls(gui);
                if (calls == null || calls.Exists(IsControl)) continue; // a window's own OnGUI: all of it stays
                foreach (MethodBase m in calls)
                    if (m.DeclaringType?.Assembly == a && !m.IsAbstract && !m.ContainsGenericParameters && m is MethodInfo i
                        && i.ReturnType == typeof(void) && !pieces.Contains(m) && Judge(m) == Kind.Look) pieces.Add(m);
            }
            return pieces;
        }

        /// <summary>The OnGUI Unity calls on this type, or null.</summary>
        private static MethodInfo OnGui(Type t)
        {
            try
            {
                if (t.IsGenericTypeDefinition || !typeof(MonoBehaviour).IsAssignableFrom(t)) return null;
                MethodInfo m = t.GetMethod("OnGUI", AccessTools.allDeclared, null, Type.EmptyTypes, null);
                return m == null || m.IsAbstract ? null : m;
            }
            catch (TypeLoadException) { return null; } // needs a mod that isn't installed: it never runs
        }

        private enum Kind { Nothing, Look, Use }

        /// <summary>What a method draws, with all it calls in its own mod. Anything that can't be read counts as in use.</summary>
        private static Kind Judge(MethodBase from)
        {
            Assembly own = from.DeclaringType.Assembly;
            var seen = new HashSet<MethodBase> { from };
            var todo = new Queue<MethodBase>();
            todo.Enqueue(from);
            bool draws = false;
            while (todo.Count > 0)
            {
                List<MethodBase> calls = Calls(todo.Dequeue());
                if (calls == null || seen.Count > MaxMethods) return Kind.Use;
                foreach (MethodBase m in calls)
                {
                    if (m.DeclaringType == null) continue;
                    if (IsControl(m)) return Kind.Use;
                    draws |= IsGui(m);
                    if (m.DeclaringType.Assembly == own && !m.IsAbstract && seen.Add(m)) todo.Enqueue(m);
                }
            }
            return draws ? Kind.Look : Kind.Nothing;
        }

        private static bool IsControl(MethodBase m) => OverlayRules.IsControl(m.DeclaringType?.FullName, m.Name);

        private static bool IsGui(MethodBase m) => OverlayRules.IsGui(m.DeclaringType?.FullName);

        /// <summary>The methods this one calls or takes the address of; null if its code can't be read.</summary>
        private static List<MethodBase> Calls(MethodBase m)
        {
            var calls = new List<MethodBase>();
            try
            {
                if (m.GetMethodBody() == null) return calls; // native, or made by the runtime (a delegate's)
                foreach (KeyValuePair<System.Reflection.Emit.OpCode, object> i in PatchProcessor.ReadMethodBody(m))
                    if (i.Value is MethodBase c) calls.Add(c);
                return calls;
            }
            catch { return null; }
        }
    }
}
