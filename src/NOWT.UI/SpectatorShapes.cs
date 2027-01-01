using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOWT.UI
{
    /// <summary>
    /// Every kind of unit seen from above (<see cref="TopView"/>), made from its own model the first time one is watched,
    /// so ships, vehicles and missiles have a damage diagram too (aircraft bring one, <see cref="SpectatorGlyph"/>). Most models are kept on the graphics
    /// card only and are asked back from there without waiting; the drawing is done off the main thread. A kind whose
    /// model can't be read has no shape, and the log says why.
    /// </summary>
    internal static class SpectatorShapes
    {
        private const double AskFor = 1.0; // ms a frame spent on asking for meshes; one is always asked for

        internal sealed class Shape
        {
            /// <summary>Null until the drawing is done, and for good when it failed.</summary>
            public TopView View;
            public bool Failed;
            /// <summary>The model's damageable parts, in the order of the view's numbers.</summary>
            public readonly List<string> Parts = new List<string>();
            /// <summary>The part on the unit's own object, whose name changes when the unit is spawned; -1 if none.</summary>
            public int Root = -1;

            internal string Name;
            internal float Longest;
            internal readonly List<Piece> Pieces = new List<Piece>();
            internal int Asked, Missing;
            internal Task Drawing;
        }

        /// <summary>One mesh of the model, on its way from the graphics card.</summary>
        internal sealed class Piece
        {
            public Mesh Mesh;
            public Matrix4x4 Place;
            public int Part;
            public Func<float, float, int> PartAt; // instead of Part, for a mesh that several parts share
            public byte[] Points, Corners;
            public Vector3[] ReadyPoints; // instead of Points and Corners, for a mesh the game keeps readable
            public int[] ReadyCorners;
            public int PointCount, Stride, Offset;
            public bool Half, Wide; // 16-bit points; 32-bit corners
            public SubMeshDescriptor[] Subs;
            public int Waiting;
            public bool Bad;
        }

        private static readonly Dictionary<UnitDefinition, Shape> shapes = new Dictionary<UnitDefinition, Shape>();

        /// <summary>The shape of this kind of unit. Call it every frame while its View is null: that moves the work along.</summary>
        public static Shape Of(UnitDefinition kind)
        {
            if (kind == null || kind.unitPrefab == null) return null;
            if (!shapes.TryGetValue(kind, out Shape s)) shapes[kind] = s = new Shape { Name = kind.unitName, Longest = Mathf.Max(kind.length, kind.width) };
            if (s.View != null || s.Failed) return s;
            try { Advance(s, kind); }
            catch (Exception e) { Fail(s, e.ToString()); }
            return s;
        }

        private static void Fail(Shape s, string why)
        {
            s.Failed = true;
            s.Pieces.Clear();
            Plugin.Log.LogWarning($"Spectator panel: no damage diagram for {s.Name}: {why}");
        }

        private static void Advance(Shape s, UnitDefinition kind)
        {
            if (s.Drawing != null)
            {
                if (!s.Drawing.IsCompleted) return;
                if (s.Drawing.IsFaulted) Fail(s, (s.Drawing.Exception?.InnerException ?? s.Drawing.Exception)?.ToString());
                else
                {
                    TopView view = ((Task<TopView>)s.Drawing).Result;
                    if (view == null) Fail(s, "its model has nothing to draw");
                    else
                    {
                        s.View = view;
                        Plugin.Log.LogInfo($"Spectator panel: damage diagram of {s.Name}: {s.Parts.Count} parts, {s.Pieces.Count} meshes{(s.Missing > 0 ? $", {s.Missing} unreadable" : "")}.");
                    }
                }
                s.Pieces.Clear();
                return;
            }
            if (s.Asked == 0 && s.Pieces.Count == 0)
            {
                Collect(s, kind);
                if (s.Pieces.Count == 0) Fail(s, "its model has no meshes");
                return; // the meshes from the next frame on
            }
            long begin = Stopwatch.GetTimestamp();
            while (s.Asked < s.Pieces.Count)
            {
                Ask(s.Pieces[s.Asked++]);
                if ((Stopwatch.GetTimestamp() - begin) * 1000.0 / Stopwatch.Frequency > AskFor) break;
            }
            if (s.Asked < s.Pieces.Count) return;
            foreach (Piece p in s.Pieces) if (p.Waiting > 0) return;
            foreach (Piece p in s.Pieces) if (p.Bad) s.Missing++;
            if (s.Missing == s.Pieces.Count) { Fail(s, "its meshes can't be read"); return; }
            List<Piece> pieces = s.Pieces;
            float longest = s.Longest;
            s.Drawing = Task.Run(() => Draw(pieces, longest));
        }

        // ---------- the model ----------

        private static void Collect(Shape s, UnitDefinition kind)
        {
            Transform root = kind.unitPrefab.transform;
            var numbers = new Dictionary<UnitPart, int>();
            foreach (UnitPart p in root.GetComponentsInChildren<UnitPart>(true))
            {
                if (p.transform == root) s.Root = numbers.Count;
                numbers[p] = numbers.Count;
                s.Parts.Add(p.name);
            }
            if (DressedAircraft.Body(kind, out Transform body, out List<(Mesh mesh, Transform at, string part)> own, out Func<float, float, string> shared))
            {
                int NumberOf(string part)
                {
                    int number = part != null ? s.Parts.IndexOf(part) : -1;
                    return number >= 0 ? number : s.Root >= 0 ? s.Root : s.Parts.Count;
                }
                Func<float, float, int> partAt = (x, z) => NumberOf(shared(x, z));
                Matrix4x4 toBody = body.worldToLocalMatrix;
                foreach ((Mesh mesh, Transform at, string part) in own)
                    s.Pieces.Add(new Piece
                    {
                        Mesh = mesh,
                        Place = toBody * at.localToWorldMatrix,
                        Part = NumberOf(part),
                        PartAt = part == DressedAircraft.Shared ? partAt : null,
                    });
                return;
            }
            var far = new HashSet<Renderer>(); // the coarser copies for a distance
            foreach (LODGroup g in root.GetComponentsInChildren<LODGroup>(true))
            {
                LOD[] lods = g.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                    foreach (Renderer r in lods[i].renderers) if (r != null) far.Add(r);
                if (lods.Length > 0)
                    foreach (Renderer r in lods[0].renderers) if (r != null) far.Remove(r);
            }
            Matrix4x4 toUnit = root.worldToLocalMatrix;
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled || r.forceRenderingOff || far.Contains(r) || !Shows(r.transform, root)) continue;
                MeshFilter f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null) continue;
                UnitPart on = PartOf(r.transform, root);
                s.Pieces.Add(new Piece
                {
                    Mesh = f.sharedMesh,
                    Place = toUnit * r.transform.localToWorldMatrix,
                    Part = on != null ? numbers[on] : numbers.Count, // no part of its own: shown as the unit itself
                });
            }
        }

        private static bool Shows(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent) if (!t.gameObject.activeSelf) return false;
            return true;
        }

        private static UnitPart PartOf(Transform t, Transform root)
        {
            for (; t != null; t = t.parent)
            {
                if (t.TryGetComponent(out UnitPart p)) return p;
                if (t == root) break;
            }
            return null;
        }

        // ---------- the meshes ----------

        private static void Ask(Piece p)
        {
            try
            {
                Mesh m = p.Mesh;
                if (m.isReadable)
                {
                    p.ReadyPoints = m.vertices;
                    p.ReadyCorners = m.triangles;
                    return;
                }
                int stream = m.GetVertexAttributeStream(VertexAttribute.Position);
                VertexAttributeFormat format = m.GetVertexAttributeFormat(VertexAttribute.Position);
                if (stream < 0 || (format != VertexAttributeFormat.Float32 && format != VertexAttributeFormat.Float16)) { p.Bad = true; return; }
                p.Half = format == VertexAttributeFormat.Float16;
                p.Stride = m.GetVertexBufferStride(stream);
                p.Offset = m.GetVertexAttributeOffset(VertexAttribute.Position);
                p.PointCount = m.vertexCount;
                p.Wide = m.indexFormat == IndexFormat.UInt32;
                p.Subs = new SubMeshDescriptor[m.subMeshCount];
                for (int i = 0; i < p.Subs.Length; i++) p.Subs[i] = m.GetSubMesh(i);
                Fetch(p, m.GetVertexBuffer(stream), bytes => p.Points = bytes);
                Fetch(p, m.GetIndexBuffer(), bytes => p.Corners = bytes);
            }
            catch (Exception e)
            {
                p.Bad = true;
                Plugin.Log.LogInfo($"Spectator panel: mesh {(p.Mesh != null ? p.Mesh.name : "?")} left out: {e.Message}");
            }
        }

        private static void Fetch(Piece p, GraphicsBuffer from, Action<byte[]> done)
        {
            if (from == null) { p.Bad = true; return; }
            if (!SystemInfo.supportsAsyncGPUReadback) { Wait(p, from, done); return; }
            p.Waiting++;
            AsyncGPUReadback.Request(from, answer =>
            {
                try
                {
                    if (answer.hasError) Wait(p, from, done);
                    else { done(answer.GetData<byte>().ToArray()); from.Dispose(); }
                }
                catch (Exception) { p.Bad = true; from.Dispose(); }
                finally { p.Waiting--; }
            });
        }

        /// <summary>The slow way, for a card that can't answer later: stands still until it has.</summary>
        private static void Wait(Piece p, GraphicsBuffer from, Action<byte[]> done)
        {
            using (from)
            {
                var bytes = new byte[from.count * from.stride];
                from.GetData(bytes);
                done(bytes);
            }
        }

        // ---------- off the main thread from here ----------

        private static TopView Draw(List<Piece> pieces, float longest)
        {
            var models = new List<(float[] points, int[] corners, Piece piece)>();
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (Piece p in pieces)
            {
                if (p.Bad) continue;
                float[] points = Points(p);
                int[] corners = p.ReadyCorners ?? Corners(p);
                if (points.Length == 0 || corners.Length == 0) continue;
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                for (int i = 0; i < points.Length; i += 3)
                {
                    x0 = Mathf.Min(x0, points[i]); x1 = Mathf.Max(x1, points[i]);
                    z0 = Mathf.Min(z0, points[i + 2]); z1 = Mathf.Max(z1, points[i + 2]);
                }
                // some models carry an effect or a helper far bigger than the unit
                if (longest > 1f && Mathf.Max(x1 - x0, z1 - z0) > 2f * longest) continue;
                // a card that hands nothing back gives zeros, not an error
                if (!(x1 - x0 > 0f) && !(z1 - z0 > 0f)) continue;
                minX = Mathf.Min(minX, x0); maxX = Mathf.Max(maxX, x1); minZ = Mathf.Min(minZ, z0); maxZ = Mathf.Max(maxZ, z1);
                models.Add((points, corners, p));
            }
            if (models.Count == 0) return null;
            var view = new TopView(minX, maxX, minZ, maxZ);
            foreach ((float[] points, int[] corners, Piece piece) in models)
                if (piece.PartAt != null) view.Add(points, corners, piece.PartAt);
                else view.Add(points, corners, piece.Part);
            view.Finish();
            return view;
        }

        /// <summary>A mesh's points where they sit on the unit, as x, y, z triples.</summary>
        private static float[] Points(Piece p)
        {
            int count = p.ReadyPoints != null ? p.ReadyPoints.Length : Mathf.Min(p.PointCount, p.Points.Length / p.Stride);
            var into = new float[count * 3];
            for (int i = 0; i < count; i++)
            {
                Vector3 v;
                if (p.ReadyPoints != null) v = p.ReadyPoints[i];
                else
                {
                    int at = i * p.Stride + p.Offset;
                    v = p.Half
                        ? new Vector3(Mathf.HalfToFloat(BitConverter.ToUInt16(p.Points, at)), Mathf.HalfToFloat(BitConverter.ToUInt16(p.Points, at + 2)), Mathf.HalfToFloat(BitConverter.ToUInt16(p.Points, at + 4)))
                        : new Vector3(BitConverter.ToSingle(p.Points, at), BitConverter.ToSingle(p.Points, at + 4), BitConverter.ToSingle(p.Points, at + 8));
                }
                v = p.Place.MultiplyPoint3x4(v);
                into[i * 3] = v.x;
                into[i * 3 + 1] = v.y;
                into[i * 3 + 2] = v.z;
            }
            return into;
        }

        private static int[] Corners(Piece p)
        {
            var into = new List<int>();
            int size = p.Wide ? 4 : 2, all = p.Corners.Length / size;
            foreach (SubMeshDescriptor s in p.Subs)
            {
                if (s.topology != MeshTopology.Triangles) continue;
                for (int i = s.indexStart; i + 2 < s.indexStart + s.indexCount && i + 2 < all; i += 3)
                {
                    int a = At(i), b = At(i + 1), c = At(i + 2);
                    if (a < p.PointCount && b < p.PointCount && c < p.PointCount) { into.Add(a); into.Add(b); into.Add(c); }
                }
                int At(int i) => s.baseVertex + (p.Wide ? BitConverter.ToInt32(p.Corners, i * 4) : BitConverter.ToUInt16(p.Corners, i * 2));
            }
            return into.ToArray();
        }
    }
}
