using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// More variety in what NO Aces High's (1.7) generated squadrons and controllers say. For a line of theirs the mod
    /// draws, two times out of three, from its few lines for the squadron's faction (three openings each), and it
    /// forgets what was said when a mission ends, so the same ones keep coming back. Here all of an event's lines are in
    /// one draw, with those a voice pack adds (<c>lines.txt</c> in <see cref="AcesVoices"/>' folder,
    /// <see cref="ExtraLines"/>), and the ones said last rest (<see cref="FreshLines"/>), across missions too.
    /// Hand-made squadrons' own lines are untouched.
    /// </summary>
    internal static class AcesLines
    {
        private static bool looked, ready;
        private static Type library;
        private static FieldInfo lineText, lineKey, lineConditions, contextEncounter, contextEvent, eventController;
        private static IDictionary generics, sided;
        private static Type lineType, listType;
        private static readonly FreshLines fresh = new FreshLines();

        // the mod's line objects for the pack's lines, made once: the mod tells lines apart by reference
        private static List<(ExtraLines.Line line, object mods)> extra;

        /// <summary>What the line being drawn right now is for: may the pack's lines be in the draw?</summary>
        private static bool extras;

        /// <summary>The mod's line library is as expected. Looks once.</summary>
        internal static bool Available
        {
            get
            {
                if (looked) return ready;
                looked = true;
                library = LoadedTypes.Find("NOAcesHigh.RadioLibrary");
                if (library == null) return false; // no such mod, or one before 1.7
                try
                {
                    Bind();
                    ready = true;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"NO Aces High's lines can't be mixed ({(e.InnerException ?? e).Message}): its squadrons repeat themselves more.");
                }
                return ready;
            }
        }

        private static void Bind()
        {
            T Need<T>(T member, string name) where T : class => member ?? throw new MissingMemberException(name);
            FieldInfo Field(Type t, string name) => Need(AccessTools.Field(t, name), $"{t.Name}.{name}");
            Type Named(string name) => Need(LoadedTypes.Find("NOAcesHigh." + name), name);

            lineType = Named("RadioLine");
            listType = typeof(List<>).MakeGenericType(lineType);
            lineText = Field(lineType, "Text");
            lineKey = Field(lineType, "Key");
            lineConditions = Field(lineType, "Conditions");
            Type context = Named("RadioContext");
            contextEncounter = Field(context, "Enc");
            contextEvent = Field(context, "Event");
            eventController = Field(contextEvent.FieldType, "Controller");
            Need(Pick, "RadioDirector.Pick");
            Need(Say, "RadioDirector.Say");
            Need(Generic, "RadioLibrary.Generic");
            Need(For, "RadioLibrary.For");
        }

        internal static MethodBase Pick => AccessTools.Method("NOAcesHigh.RadioDirector:Pick");
        internal static MethodBase Generic => AccessTools.Method(library, "Generic");
        internal static MethodBase For => AccessTools.Method(library, "For");
        internal static MethodBase Say => AccessTools.GetDeclaredMethods(LoadedTypes.Find("NOAcesHigh.RadioDirector"))
            .Find(m => m.Name == "Say" && m.GetParameters().Length > 2 && m.GetParameters()[2].ParameterType == lineType);

        /// <summary>The mod starts to look for a line. Only the pool's voices and the controllers have the pack's lines recorded.</summary>
        internal static void Begin(object context) => extras = (bool)eventController.GetValue(contextEvent.GetValue(context))
            || !AcesVoices.HasOwn(contextEncounter.GetValue(context));

        internal static void End() => extras = false;

        /// <summary>Every line for the event, whichever of the mod's two lists it drew, less those said last; null if it has none.</summary>
        internal static object Mix(string key, object side)
        {
            extra ??= Load();
            var pool = new List<object>();
            object sidedKey = Activator.CreateInstance(typeof(ValueTuple<,>).MakeGenericType(side.GetType(), typeof(string)), side, key);
            foreach (IEnumerable lines in new[] { sided[sidedKey], generics[key] })
                if (lines != null) pool.AddRange(lines.Cast<object>());
            if (pool.Count == 0) return null;
            if (extras) pool.AddRange(extra.Where(e => e.line.Event == key && e.line.For(side.ToString())).Select(e => e.mods));
            return Rested(key, pool);
        }

        /// <summary>
        /// A list of the mod's lines less those said last on this occasion, as a new list of its type. With no pilot in a
        /// cockpit it is also without those said to one, as long as there are others.
        /// </summary>
        internal static object Rested(string key, IEnumerable lines)
        {
            var rested = (IList)Activator.CreateInstance(listType);
            List<object> all = lines.Cast<object>().ToList();
            if (AcesOverheard.NoCockpit)
            {
                List<object> fitting = all.Where(l => !Overheard.ToThePilot(key, lineText.GetValue(l) as string)).ToList();
                if (fitting.Count > 0) all = fitting; // else AcesOverheard drops it, unless it is a controller's
            }
            foreach (object line in fresh.Of(key, all, l => lineText.GetValue(l) as string ?? "", l => !(lineConditions.GetValue(l) is ICollection c) || c.Count == 0))
                rested.Add(line);
            return rested;
        }

        internal static void Said(object line)
        {
            if (lineKey.GetValue(line) is string key && lineText.GetValue(line) is string text) fresh.Said(key, text);
        }

        /// <summary>
        /// The mod's library is only looked into once it is first used: it reads its lines then, and logs what is wrong.
        /// </summary>
        private static List<(ExtraLines.Line, object)> Load()
        {
            generics = (IDictionary)AccessTools.Field(library, "Generics").GetValue(null);
            sided = (IDictionary)AccessTools.Field(library, "Sided").GetValue(null);
            var made = new List<(ExtraLines.Line, object)>();
            string file = Path.Combine(Paths.PluginPath, "AcesVoices", "lines.txt");
            if (!File.Exists(file)) return made;
            try
            {
                // the mod's own condition for a line said to others: somebody is left to hear it
                MethodInfo toOthers = AccessTools.Method(library, "IsToOthers");
                object company = generics.Values.Cast<IEnumerable>().SelectMany(l => l.Cast<object>())
                    .Where(l => lineConditions.GetValue(l) is ICollection c && c.Count == 1 && (bool)toOthers.Invoke(null, new[] { lineText.GetValue(l) }))
                    .Select(l => lineConditions.GetValue(l)).FirstOrDefault();
                int index = 1000; // clear of the mod's own numbers for an event's lines
                foreach (ExtraLines.Line line in ExtraLines.Parse(File.ReadAllLines(file)))
                {
                    object mods = Activator.CreateInstance(lineType);
                    lineKey.SetValue(mods, line.Event);
                    lineText.SetValue(mods, line.Text);
                    AccessTools.Field(lineType, "Index").SetValue(mods, index++);
                    AccessTools.Field(lineType, "From").SetValue(mods, "NOWT's voice pack");
                    if (line.ToOthers) lineConditions.SetValue(mods, company);
                    made.Add((line, mods));
                }
                Plugin.Log.LogInfo($"{made.Count} more radio lines for NO Aces High's generated squadrons.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"The voice pack's lines.txt can't be used: {(e.InnerException ?? e).Message}");
            }
            return made;
        }
    }

    /// <summary>The mod chooses a line for an event.</summary>
    [HarmonyPatch]
    internal static class AcesLinesPick
    {
        private static bool Prepare() => AcesLines.Available;
        private static MethodBase TargetMethod() => AcesLines.Pick;
        private static void Prefix(object __0) => AcesLines.Begin(__0);
        private static void Finalizer() => AcesLines.End();
    }

    /// <summary>It draws from the built-in lines for an event: from all of them now.</summary>
    [HarmonyPatch]
    internal static class AcesLinesGeneric
    {
        private static bool Prepare() => AcesLines.Available;
        private static MethodBase TargetMethod() => AcesLines.Generic;
        private static void Postfix(string __0, object __1, ref object __result) => __result = AcesLines.Mix(__0, __1) ?? __result;
    }

    /// <summary>It draws from the lines of the speaker's character: not the last one again.</summary>
    [HarmonyPatch]
    internal static class AcesLinesPersonal
    {
        private static bool Prepare() => AcesLines.Available;
        private static MethodBase TargetMethod() => AcesLines.For;
        private static void Postfix(string __1, ref object __result)
        {
            if (__result is IEnumerable lines) __result = AcesLines.Rested(__1, lines);
        }
    }

    /// <summary>A line goes on air.</summary>
    [HarmonyPatch]
    internal static class AcesLinesSaid
    {
        private static bool Prepare() => AcesLines.Available;
        private static MethodBase TargetMethod() => AcesLines.Say;
        private static void Postfix(object __2) => AcesLines.Said(__2);
    }
}
