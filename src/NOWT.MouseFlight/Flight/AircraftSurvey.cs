using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Flight-rewrite research: writes what the game knows about every aircraft (controls filter, the AI's
    /// tuned PIDs, masses, wings, control surfaces, engines and thrust vectoring) to
    /// BepInEx/telemetry/aircraft_survey.txt, once per session from the encyclopedia's prefabs. Live values that
    /// only exist on a spawned aircraft (inertia, centre of mass) go to aircraft_survey_live.txt the first time
    /// each type is flown. Read only: nothing here changes how anything flies.
    /// </summary>
    internal static class AircraftSurvey
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static bool done, failed;
        private static readonly HashSet<string> liveDone = new HashSet<string>();

        private static string Dir => Path.Combine(Paths.BepInExRootPath, "telemetry");

        // Component types dumped in full (by type name, so missing types don't break the build).
        private static readonly HashSet<string> Full = new HashSet<string>
        {
            "ControlSurface", "MagicTorqueController", "ReactionControlSystem", "RelaxedStabilityController",
            "TiltWingController", "SwingWingController", "DuctedThrustSystem", "CompoundHeloController",
            "Repulsorlift", "Turbojet", "Turbofan", "ConstantSpeedProp", "DuctedFan", "RotorShaft", "AirCushion",
            "LiftFan", "Rotor", "HeloControlsFilter", "SwivelDuctSystem"
        };

        /// <summary>Called every frame; does the prefab survey once, when the encyclopedia has loaded.</summary>
        public static void Tick()
        {
            if (done || failed) return;
            // Encyclopedia.i logs "Encyclopedia was not preloaded by menu" each time it's read before the game has
            // loaded it: once a frame from launch, enough for Blueprinter's error-flood warning. Lookup is filled as
            // part of that load and reads silently, so wait for it first.
            if (Encyclopedia.Lookup == null) return;
            Encyclopedia enc;
            try { enc = Encyclopedia.i; } catch { return; }
            if (enc == null || enc.aircraft == null || enc.aircraft.Count == 0) return;
            done = true;
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"# NOWT aircraft survey, {DateTime.Now:yyyy-MM-dd HH:mm}, {enc.aircraft.Count} aircraft");
                foreach (AircraftDefinition def in enc.aircraft)
                {
                    try { Prefab(sb, def); }
                    catch (Exception e) { sb.AppendLine($"!! {def?.name}: {e.Message}"); }
                    sb.AppendLine();
                }
                Directory.CreateDirectory(Dir);
                string p = Path.Combine(Dir, "aircraft_survey.txt");
                File.WriteAllText(p, sb.ToString());
                Plugin.Log.LogInfo($"Aircraft survey: {enc.aircraft.Count} aircraft written to {p}");
            }
            catch (Exception e) { failed = true; Plugin.Log.LogWarning($"Aircraft survey failed: {e}"); }
        }

        private static void Prefab(StringBuilder sb, AircraftDefinition def)
        {
            GameObject go = def.unitPrefab;
            sb.AppendLine($"=== {def.name} ({def.unitName}) ===");
            if (go == null) { sb.AppendLine("no prefab"); return; }
            Transform root = go.transform;

            var counts = new SortedDictionary<string, int>();
            foreach (Component c in go.GetComponentsInChildren<Component>(true))
                if (c != null) { string n = c.GetType().Name; counts[n] = counts.TryGetValue(n, out int k) ? k + 1 : 1; }
            sb.AppendLine("components: " + string.Join(", ", counts.Select(kv => kv.Value > 1 ? $"{kv.Key} x{kv.Value}" : kv.Key)));

            AircraftParameters ap = def.aircraftParameters;
            if (ap != null)
            {
                sb.AppendLine("-- AircraftParameters");
                Dump(sb, ap, "  ", 0, skip: new[] { "airfoils", "loadouts", "StandardLoadouts", "liveries" });
                if (ap.airfoils != null)
                    for (int i = 0; i < ap.airfoils.Length; i++) Airfoil(sb, i, ap.airfoils[i]);
            }

            Aircraft ac = go.GetComponent<Aircraft>();
            if (ac != null)
            {
                ControlsFilter cf = null;
                try { cf = ac.GetControlsFilter(); } catch { }
                if (cf == null) cf = go.GetComponentInChildren<ControlsFilter>(true);
                if (cf != null) { sb.AppendLine($"-- {cf.GetType().Name}"); Dump(sb, cf, "  ", 0); }
                Autopilot auto = ac.autopilot != null ? ac.autopilot : go.GetComponentInChildren<Autopilot>(true);
                if (auto != null) { sb.AppendLine($"-- {auto.GetType().Name}"); Dump(sb, auto, "  ", 0); }
            }

            float totalMass = 0f;
            sb.AppendLine("-- parts (name: mass kg, pos m [right, up, fwd] from root)");
            foreach (UnitPart part in go.GetComponentsInChildren<UnitPart>(true))
            {
                totalMass += part.mass;
                Vector3 pos = root.InverseTransformPoint(part.transform.position);
                sb.Append($"  {part.name}: {F(part.mass)} kg at {V(pos)}");
                if (part is AeroPart aero)
                {
                    int airfoil = Get<int>(aero, "airfoil");
                    Transform ln = aero.LiftNormal;
                    sb.Append($"  wing {F(aero.WingArea)} m2 airfoil {airfoil} drag {F(aero.dragArea)} col {V(aero.CenterOfLift)}");
                    if (ln != null) sb.Append($" liftNormal {V(root.InverseTransformDirection(ln.forward))}");
                }
                Rigidbody rb = part.GetComponent<Rigidbody>();
                if (rb != null) sb.Append($"  rb {F(rb.mass)} kg drag {F(rb.drag)} angDrag {F(rb.angularDrag)}");
                sb.AppendLine();
            }
            sb.AppendLine($"  total part mass {F(totalMass)} kg");

            foreach (Component c in go.GetComponentsInChildren<Component>(true))
            {
                if (c == null || !Full.Contains(c.GetType().Name)) continue;
                Vector3 pos = root.InverseTransformPoint(c.transform.position);
                sb.AppendLine($"-- {c.GetType().Name} '{c.name}' at {V(pos)}");
                Dump(sb, c, "  ", 0);
            }
        }

        private static void Airfoil(StringBuilder sb, int i, Airfoil af)
        {
            sb.Append($"  airfoil {i} '{af?.name}'");
            if (af == null) { sb.AppendLine(); return; }
            foreach (FieldInfo f in Fields(af.GetType()))
            {
                if (!(f.GetValue(af) is AnimationCurve c)) continue;
                sb.Append($"\n    {f.Name} (deg:val):");
                for (int deg = -10; deg <= 90; deg += deg < 40 ? 2 : 10)
                    sb.Append($" {deg}:{F(c.Evaluate(deg * Mathf.Deg2Rad))}");
            }
            sb.AppendLine();
        }

        /// <summary>
        /// Live values for a spawned aircraft (first time per type per session): the physics body's
        /// mass, inertia and centre of mass, which a prefab doesn't have yet.
        /// </summary>
        public static void Live(Aircraft ac)
        {
            if (ac == null || failed) return;
            string key = Learner.KeyOf(ac);
            if (liveDone.Contains(key)) return;
            liveDone.Add(key);
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"=== {key} live {DateTime.Now:yyyy-MM-dd HH:mm} ===");
                Rigidbody rb = ac.rb;
                Transform root = ac.transform;
                sb.AppendLine($"  rb mass {F(rb.mass)} kg, com {V(rb.centerOfMass)}, inertia {V(rb.inertiaTensor)} rot {V(rb.inertiaTensorRotation.eulerAngles)}, drag {F(rb.drag)} angDrag {F(rb.angularDrag)} maxAngVel {F(rb.maxAngularVelocity)}");
                sb.AppendLine($"  cockpit fwd in root {V(root.InverseTransformDirection(ac.cockpit.transform.forward))}, fixedDt {F(Time.fixedDeltaTime)}");
                foreach (Rigidbody r in ac.GetComponentsInChildren<Rigidbody>())
                    if (r != rb) sb.AppendLine($"  extra rb '{r.name}': {F(r.mass)} kg, kinematic {r.isKinematic}, inertia {V(r.inertiaTensor)}");
                foreach (Joint j in ac.GetComponentsInChildren<Joint>())
                    sb.AppendLine($"  joint {j.GetType().Name} '{j.name}' -> '{(j.connectedBody != null ? j.connectedBody.name : "world")}'");
                Directory.CreateDirectory(Dir);
                File.AppendAllText(Path.Combine(Dir, "aircraft_survey_live.txt"), sb.ToString());
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Aircraft survey (live) {key}: {e.Message}"); }
        }

        // --- Generic serialized-field dump ---

        private static IEnumerable<FieldInfo> Fields(Type t)
        {
            var seen = new HashSet<string>();
            for (; t != null && t != typeof(MonoBehaviour) && t != typeof(ScriptableObject) && t != typeof(object); t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.Name.Contains("<") || f.IsNotSerialized) continue;
                    if (!f.IsPublic && f.GetCustomAttribute<SerializeField>() == null) continue;
                    if (seen.Add(f.Name)) yield return f;
                }
        }

        private static void Dump(StringBuilder sb, object o, string ind, int depth, string[] skip = null)
        {
            foreach (FieldInfo f in Fields(o.GetType()))
            {
                if (skip != null && skip.Contains(f.Name)) continue;
                object v;
                try { v = f.GetValue(o); } catch { continue; }
                Value(sb, f.Name, v, ind, depth);
            }
        }

        private static void Value(StringBuilder sb, string name, object v, string ind, int depth)
        {
            if (v == null) { sb.AppendLine($"{ind}{name}: null"); return; }
            Type t = v.GetType();
            if (Simple(v, out string s)) { sb.AppendLine($"{ind}{name}: {s}"); return; }
            if (v is UnityEngine.Object uo) { sb.AppendLine($"{ind}{name}: <{t.Name} '{(uo != null ? uo.name : "missing")}'>"); return; }
            if (v is AnimationCurve c)
            {
                sb.Append($"{ind}{name}: curve");
                foreach (Keyframe k in c.keys.Take(16)) sb.Append($" {F(k.time)}:{F(k.value)}");
                sb.AppendLine(c.length > 16 ? " ..." : "");
                return;
            }
            if (v is IList list)
            {
                if (list.Count == 0) { sb.AppendLine($"{ind}{name}: []"); return; }
                if (list.Cast<object>().All(x => x == null || Simple(x, out _) || x is UnityEngine.Object))
                {
                    sb.AppendLine($"{ind}{name}: [" + string.Join(", ", list.Cast<object>().Take(24).Select(Short)) + (list.Count > 24 ? ", ..." : "") + "]");
                    return;
                }
                sb.AppendLine($"{ind}{name}: [{list.Count}]");
                if (depth < 3) for (int i = 0; i < Math.Min(list.Count, 8); i++) Value(sb, $"[{i}]", list[i], ind + "  ", depth + 1);
                return;
            }
            if (t.IsSerializable && depth < 3 && !t.IsPrimitive)
            {
                sb.AppendLine($"{ind}{name}: {t.Name}");
                Dump(sb, v, ind + "  ", depth + 1);
                return;
            }
            sb.AppendLine($"{ind}{name}: ({t.Name})");
        }

        private static string Short(object x)
        {
            if (x == null) return "null";
            if (Simple(x, out string s)) return s;
            return x is UnityEngine.Object uo && uo != null ? uo.name : "missing";
        }

        private static bool Simple(object v, out string s)
        {
            s = null;
            switch (v)
            {
                case float f: s = F(f); return true;
                case double d: s = d.ToString("0.####", Inv); return true;
                case int or short or byte or long or bool: s = Convert.ToString(v, Inv); return true;
                case string str: s = "\"" + str + "\""; return true;
                case Enum e: s = e.ToString(); return true;
                case Vector2 v2: s = $"({F(v2.x)}, {F(v2.y)})"; return true;
                case Vector3 v3: s = V(v3); return true;
                case Vector4 v4: s = $"({F(v4.x)}, {F(v4.y)}, {F(v4.z)}, {F(v4.w)})"; return true;
                case Quaternion q: s = "euler " + V(q.eulerAngles); return true;
                case Color col: s = $"rgba({F(col.r)}, {F(col.g)}, {F(col.b)}, {F(col.a)})"; return true;
            }
            return false;
        }

        private static T Get<T>(object o, string field)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null) return (T)f.GetValue(o);
            }
            return default;
        }

        private static string F(float f) => f.ToString("0.####", Inv);
        private static string V(Vector3 v) => $"({F(v.x)}, {F(v.y)}, {F(v.z)})";
    }
}
