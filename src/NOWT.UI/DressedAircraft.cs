using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Two mods build their aircraft inside a copy of one of the game's and only show their own body, and their own damage
    /// picture, once it has been spawned. Until then their unit still looks like the game's aircraft: the KR-44 like
    /// the KR-67, the F-35A like the FS-12. This finds the real body and picture. When a mod changes so that they aren't
    /// where they were, everything stays as it would be without this, and the log says so once.
    /// </summary>
    internal static class DressedAircraft
    {
        private const string Revenant = "PALA_KR44_Revenant", Vector = "F35A_Vector2080";

        private static readonly HashSet<string> warned = new HashSet<string>();

        /// <summary>Puts the mod's own pictures into this switched-off copy of the aircraft's damage picture; false when it has none to give.</summary>
        public static bool Dress(AircraftDefinition kind, StatusDisplay copy, Func<Sprite> outline)
        {
            if (kind.jsonKey != Revenant || kind.unitPrefab == null) return false;
            return Try(kind, "damage picture", () =>
            {
                Sprite before = outline();
                Member(LoadedTypes.Find("Pala144.Plan")?.GetMethod("Status", AccessTools.all, null, new[] { typeof(StatusDisplay), typeof(Aircraft) }, null), "Plan.Status")
                    .Invoke(null, new object[] { copy, kind.unitPrefab.GetComponent<Aircraft>() });
                return outline() != null && outline() != before;
            });
        }

        /// <summary>The part of a mesh that several parts share.</summary>
        public const string Shared = "@";

        /// <summary>
        /// Whether this aircraft's own body is somewhere else than in its prefab; then its meshes, each with the name of
        /// the part it belongs to (null: the unit itself), and for the <see cref="Shared"/> ones which part is where.
        /// </summary>
        public static bool Body(UnitDefinition kind, out Transform body, out List<(Mesh mesh, Transform at, string part)> meshes, out Func<float, float, string> shared)
        {
            Transform found = null;
            var list = new List<(Mesh, Transform, string)>();
            shared = VectorPart;
            bool worked = false;
            if (kind.jsonKey == Revenant)
                worked = Try(kind, "body", () =>
                {
                    object visual = Member(LoadedTypes.Find("Pala144.Revenant")?.GetField("Visual", AccessTools.all), "Revenant.Visual").GetValue(null);
                    if (visual == null) return false;
                    found = (Member(visual.GetType().GetField("Prototype", AccessTools.all), "Model.Prototype").GetValue(visual) as GameObject)?.transform;
                    return found != null && Collect(found, _ => null, list);
                });
            else if (kind.jsonKey == Vector)
                worked = Try(kind, "body", () =>
                {
                    found = (Member(LoadedTypes.Find("Vector2080.Plugin")?.GetField("model", AccessTools.all), "Plugin.model").GetValue(null) as GameObject)?.transform;
                    if (found == null) return false;
                    MethodInfo part = Member(LoadedTypes.Find("Vector2080.Driver")?.GetMethod("KeyOf", AccessTools.all, null, new[] { typeof(string) }, null), "Driver.KeyOf");
                    // the mod cuts its skin into parts triangle by triangle, with ragged borders
                    return Collect(found, name => name.IndexOf('@') >= 0 ? Shared : part.Invoke(null, new object[] { name }) as string, list);
                });
            body = found;
            meshes = list;
            return worked;
        }

        /// <summary>The F-35A's part at a place seen from above, by the borders its mod cuts at (Driver.Region), in metres.</summary>
        private static string VectorPart(float x, float z)
        {
            string side = x < 0f ? "_L" : "_R";
            x = Mathf.Abs(x);
            if (x > 1.75f && z > -3.1f && z < 2.2f) return (x < 2.6f ? "wing1a" : x < 3.9f ? "wing2" : "wingtip") + side;
            if (x > 1f && z < -3f) return "wing1b" + side;
            if (z < -3.6f) return null;
            if (z < -1.5f) return "tail";
            if (z > 6.8f) return "nose";
            if (z > 3.2f) return x > 0.65f ? "cheek" + side : "cockpit";
            if (z > 1f && x > 0.65f) return "intake" + side;
            return x > 1.2f ? "wing1a" + side : "fuselage";
        }

        private static bool Collect(Transform body, Func<string, string> part, List<(Mesh, Transform, string)> into)
        {
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled) continue;
                Mesh mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
                if (mesh != null) into.Add((mesh, r.transform, part(r.name)));
            }
            return into.Count > 0;
        }

        private static T Member<T>(T member, string name) where T : MemberInfo => member ?? throw new MissingMemberException(name);

        private static bool Try(UnitDefinition kind, string what, Func<bool> work)
        {
            string why;
            try
            {
                if (work()) return true;
                why = "it isn't ready";
            }
            catch (Exception e) { why = (e as TargetInvocationException)?.InnerException?.Message ?? e.Message; }
            if (warned.Add(kind.jsonKey + what)) Plugin.Log.LogWarning($"{kind.unitName}'s own {what} can't be found, so it shows the aircraft it was made from: {why}");
            return false;
        }
    }
}
