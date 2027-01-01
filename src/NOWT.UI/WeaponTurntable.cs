using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOWT.UI
{
    /// <summary>
    /// A weapon's model turning slowly on a turntable, filmed into a picture for a display box: the hangar's, and the
    /// loadout picker's over a running battle. There is one turntable, and it shows what was asked for last. It is drawn
    /// unlit, so the map's sun and night don't matter; its shading is worked out here and stored in the points of our copy
    /// of each mesh. Only the models' meshes are copied (no game scripts run) onto a private layer far below the map.
    /// Any failure turns it off for the session and logs why; the screens keep working.
    /// </summary>
    internal static class WeaponTurntable
    {
        /// <summary>Behind the model; a display box has it too, so the picture has no edge.</summary>
        public static readonly Color Backdrop = SortieKit.Inset;

        private const int Layer = 31;
        private static readonly Vector3 Origin = new Vector3(0f, -20000f, 0f);
        private static RenderTexture target;
        private static readonly Dictionary<Vector2Int, RenderTexture> targets = new Dictionary<Vector2Int, RenderTexture>();
        private static Camera cam;
        private static GameObject stage;
        private static Transform spin;
        private static GameObject model;
        private static float radius, draggedAt = -10f, filmAt;
        private static WeaponMount weapon, coming;
        private static Shader flatShader;
        private static Shader shadedShader; // unlit too, but multiplies by the colour stored in each point; null: no shading
        private static bool failed, glow;
        private static readonly Dictionary<Material, Material> flatMats = new Dictionary<Material, Material>();
        private static readonly Dictionary<Material, Material> shadedMats = new Dictionary<Material, Material>();
        private static readonly List<Mesh> meshes = new List<Mesh>(); // our copies for the model on show
        private static readonly HashSet<Shader> logged = new HashSet<Shader>();

        public static Texture Picture => target;

        /// <summary>The weapon asked for isn't on the turntable yet; until then the one before it stays.</summary>
        public static bool Loading => coming != null;

        /// <summary>
        /// Call it every frame while the display is up. True when there is a model to see in <see cref="Picture"/>; a
        /// weapon without one has only its icon.
        /// </summary>
        /// <param name="w">The display's size in units of its canvas.</param>
        /// <param name="scale">Screen pixels to a unit of that canvas.</param>
        /// <param name="most">Pictures a second at most, never two frames in a row; 0 for every frame.</param>
        public static bool Show(WeaponMount mount, float w, float h, float scale, float most = 0f)
        {
            if (failed || mount == null) { Hide(); return false; }
            try
            {
                if (stage == null) MakeStage();
                if (!stage.activeSelf) stage.SetActive(true);
                SizeTarget(w, h, scale);
                if (mount == weapon) coming = null;
                else if (mount != coming)
                {
                    coming = mount;
                    GameObject art = StandIns.ModelOf(mount);
                    if (art == null) art = mount.info != null && mount.info.weaponPrefab != null ? mount.info.weaponPrefab : mount.prefab;
                    Fetch(art);
                }
                if (coming != null && Arrived()) Load();
                // turns slowly by itself, except for a moment after a drag
                if (Time.unscaledTime - draggedAt > 2f) spin.Rotate(0f, 20f * Time.unscaledDeltaTime, 0f, Space.World);
                FrameCamera();
                cam.enabled = most <= 0f || (!cam.enabled && Time.unscaledTime >= filmAt);
                if (cam.enabled && most > 0f) filmAt = Time.unscaledTime + 1f / most;
                return model != null;
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Weapon display failed, turning it off: {e}");
                try { Hide(); } catch { /* ignore */ }
                return false;
            }
        }

        /// <summary>Dragging here with either mouse button turns the model.</summary>
        public static void TurnOn(UnityEngine.UI.Graphic picture)
        {
            Hit hit = MenuKit.Hit(picture, null);
            hit.eitherButton = true;
            hit.drag = e => Turn(e.delta.x);
        }

        /// <summary>Turns the model by hand, by this many pixels of dragging.</summary>
        public static void Turn(float pixels)
        {
            if (spin == null || pixels == 0f) return;
            spin.Rotate(0f, -pixels * 0.35f, 0f, Space.World);
            draggedAt = Time.unscaledTime;
        }

        public static void Hide()
        {
            coming = null;
            if (stage != null && stage.activeSelf) stage.SetActive(false);
        }

        /// <summary>
        /// Loads the first of the weapon's models that has something to show: the real one if the prefab only holds a
        /// stand-in, the single round (missile, bomb), then the mount as it hangs on the pylon, then what NOWT knows of
        /// mods that build their models themselves.
        /// </summary>
        private static void Load()
        {
            WeaponMount mount = weapon = coming;
            coming = null;
            string name = mount.mountName ?? mount.name;
            if (!LoadModel(name, StandIns.ModelOf(mount)) && !LoadModel(name, mount.info != null ? mount.info.weaponPrefab : null)
                && !LoadModel(name, mount.prefab))
                LoadModel(name, NavalStores.ModelOf(mount));
            fetched.Clear();
        }

        /// <summary>A render texture as big (in screen pixels) as the box it shows in; one kept per size.</summary>
        private static void SizeTarget(float w, float h, float sf)
        {
            var size = new Vector2Int(Mathf.Clamp(Mathf.RoundToInt(w * sf), 16, 2048), Mathf.Clamp(Mathf.RoundToInt(h * sf), 16, 2048));
            if (target != null && target.width == size.x && target.height == size.y) return;
            if (!targets.TryGetValue(size, out RenderTexture rt) || rt == null)
            {
                rt = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "NOWT.WeaponDisplay" };
                targets[size] = rt;
            }
            target = rt;
            cam.targetTexture = rt;
            cam.ResetAspect();
        }

        /// <summary>Camera at a fixed angle, far enough back that the model fits the box's narrower side.</summary>
        private static void FrameCamera()
        {
            if (model == null || cam == null) return;
            float vHalf = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float hHalf = Mathf.Atan(Mathf.Tan(vHalf) * cam.aspect);
            float dist = radius / Mathf.Sin(Mathf.Min(vHalf, hHalf)) * 0.95f;
            Vector3 dir = Quaternion.Euler(18f, -35f, 0f) * Vector3.back;
            cam.transform.position = spin.position + dir * dist;
            cam.transform.LookAt(spin.position);
            cam.nearClipPlane = Mathf.Max(0.05f, dist - radius * 2f);
            cam.farClipPlane = dist + radius * 2f;
        }

        private static void MakeStage()
        {
            var names = new List<string>();
            foreach (Shader sh in Resources.FindObjectsOfTypeAll<Shader>())
                if (sh != null && (sh.name.Contains("Unlit") || sh.name.StartsWith("Universal Render Pipeline/"))) names.Add(sh.name);
            Plugin.Log.LogInfo($"Weapon display: loaded shaders: {string.Join(", ", names)}");
            foreach (string n in new[] { "Universal Render Pipeline/Unlit", "Unlit/Texture" })
                if ((flatShader = FindShader(n)) != null) break;
            if (flatShader == null) { flatShader = FindShader("Universal Render Pipeline/Lit"); glow = flatShader != null; }
            Plugin.Log.LogInfo($"Weapon display: using {(flatShader != null ? flatShader.name : "nothing")}{(glow ? " (texture as emission, no lighting)" : "")}.");
            if (flatShader == null) throw new InvalidOperationException("no usable shader in the build");
            shadedShader = FindShader("Universal Render Pipeline/Particles/Unlit");
            if (shadedShader == null) Plugin.Log.LogWarning("Weapon display: no shader for shading, models are drawn flat.");

            stage = new GameObject("NOWT.ModelPreview");
            UnityEngine.Object.DontDestroyOnLoad(stage);
            stage.transform.position = Origin;
            spin = new GameObject("Spin").transform;
            spin.SetParent(stage.transform, false);

            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(stage.transform, false);
            cam = camGo.AddComponent<Camera>();
            cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Backdrop;
            cam.fieldOfView = 25f;
            cam.depth = -50f;
            cam.allowHDR = false;
            cam.useOcclusionCulling = false;
        }

        /// <summary>Puts a copy of this prefab's meshes on the turntable. False, and an empty turntable, if it has none.</summary>
        private static bool LoadModel(string name, GameObject prefab)
        {
            if (model != null) UnityEngine.Object.Destroy(model);
            model = null;
            foreach (Mesh old in meshes) if (old != null) UnityEngine.Object.Destroy(old);
            meshes.Clear();
            if (prefab == null) return false;

            Transform root = prefab.transform;
            var made = new GameObject(name);
            made.layer = Layer;
            made.transform.SetParent(spin, false);

            HashSet<Renderer> skip = Far(prefab);
            int plain = 0, skinned = 0;
            foreach (MeshRenderer mr in Shown(prefab))
            {
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                AddPart(made.transform, root, mr.transform, mf.sharedMesh, mr.sharedMaterials);
                plain++;
            }
            foreach (SkinnedMeshRenderer sr in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!sr.enabled || skip.Contains(sr) || sr.sharedMesh == null || !ActiveInPrefab(sr.transform, root)) continue;
                // bake the bones into a plain mesh, at the renderer's own scale (raw bind-pose meshes come out ~100x)
                var baked = new Mesh { name = sr.sharedMesh.name + " (baked)" };
                try { sr.BakeMesh(baked, true); }
                catch (Exception e) { UnityEngine.Object.Destroy(baked); Plugin.Log.LogWarning($"Weapon display: could not bake {sr.name}: {e.Message}"); continue; }
                meshes.Add(baked);
                GameObject part = AddPart(made.transform, root, sr.transform, baked, sr.sharedMaterials);
                part.transform.localScale = new Vector3(1f / root.lossyScale.x, 1f / root.lossyScale.y, 1f / root.lossyScale.z);
                skinned++;
            }

            // centre the model on the turntable and frame it; measured unturned, or the centre is off by the spin so far
            spin.localRotation = Quaternion.identity;
            Bounds b = default;
            bool any = false;
            foreach (Renderer r in made.GetComponentsInChildren<Renderer>())
            {
                if (r.bounds.size.magnitude > 120f)
                {
                    Plugin.Log.LogWarning($"Weapon display: dropped {r.name}, {r.bounds.size} m is too big for one part");
                    UnityEngine.Object.Destroy(r.gameObject);
                    continue;
                }
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            Plugin.Log.LogInfo($"Weapon display: {name} ({prefab.name}): {plain} meshes, {skinned} skinned, {skip.Count} far-LOD skipped, size {b.size}.");
            if (!any) { UnityEngine.Object.Destroy(made); return false; }

            made.transform.position -= b.center - spin.position;
            radius = Mathf.Max(b.extents.magnitude, 0.5f);
            spin.localRotation = Quaternion.Euler(0f, 30f, 0f);
            model = made;
            FrameCamera();
            return true;
        }

        private static IEnumerable<MeshRenderer> Shown(GameObject prefab)
        {
            HashSet<Renderer> far = Far(prefab);
            foreach (MeshRenderer r in prefab.GetComponentsInChildren<MeshRenderer>(true))
                if (r.enabled && !far.Contains(r) && ActiveInPrefab(r.transform, prefab.transform)) yield return r;
        }

        /// <summary>All but the closest LOD of each LOD group.</summary>
        private static HashSet<Renderer> Far(GameObject prefab)
        {
            var far = new HashSet<Renderer>();
            foreach (LODGroup g in prefab.GetComponentsInChildren<LODGroup>(true))
            {
                LOD[] lods = g.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                    foreach (Renderer r in lods[i].renderers) if (r != null) far.Add(r);
            }
            return far;
        }

        private static Shader FindShader(string name)
        {
            Shader s = Shader.Find(name);
            if (s != null) return s;
            foreach (Shader sh in Resources.FindObjectsOfTypeAll<Shader>())
                if (sh != null && sh.name == name) return sh;
            return null;
        }

        /// <summary>Whether this part shows once the prefab is in use. The prefab itself may be switched off until then.</summary>
        private static bool ActiveInPrefab(Transform t, Transform root)
        {
            for (Transform p = t; p != null && p != root; p = p.parent)
                if (!p.gameObject.activeSelf) return false;
            return true;
        }

        private static GameObject AddPart(Transform parent, Transform root, Transform src, Mesh mesh, Material[] mats)
        {
            var go = new GameObject(src.name);
            go.layer = Layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = root.InverseTransformPoint(src.position);
            go.transform.localRotation = Quaternion.Inverse(root.rotation) * src.rotation;
            Vector3 rs = root.lossyScale, s = src.lossyScale;
            go.transform.localScale = new Vector3(s.x / rs.x, s.y / rs.y, s.z / rs.z);
            Mesh shaded = Shaded(mesh, go.transform.localRotation, go.transform.localScale);
            go.AddComponent<MeshFilter>().sharedMesh = shaded != null ? shaded : mesh;
            var r = go.AddComponent<MeshRenderer>();
            var flat = new Material[mats.Length];
            for (int i = 0; i < mats.Length; i++) flat[i] = Flat(mats[i], shaded != null);
            r.sharedMaterials = flat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        /// <summary>
        /// A copy of the mesh with the light on each point stored as its colour. Null, and the part is drawn flat, if
        /// the shader is missing or the mesh can't be read.
        /// </summary>
        private static Mesh Shaded(Mesh mesh, Quaternion turn, Vector3 scale)
        {
            if (shadedShader == null) return null;
            Mesh copy = null;
            try
            {
                copy = mesh.isReadable ? UnityEngine.Object.Instantiate(mesh) : FromCard(mesh);
                Vector3[] normals = copy.normals;
                if (normals.Length != copy.vertexCount) { copy.RecalculateNormals(); normals = copy.normals; }
                if (normals.Length != copy.vertexCount || normals.Length == 0) throw new InvalidOperationException("it has no normals");
                var light = new Color[normals.Length];
                for (int i = 0; i < light.Length; i++)
                {
                    Vector3 n = normals[i];
                    n = turn * new Vector3(n.x / Safe(scale.x), n.y / Safe(scale.y), n.z / Safe(scale.z));
                    float v = PreviewPaint.Light(n.x, n.y, n.z);
                    light[i] = new Color(v, v, v, 1f);
                }
                copy.colors = light;
                meshes.Add(copy);
                return copy;
            }
            catch (Exception e)
            {
                if (copy != null) UnityEngine.Object.Destroy(copy);
                Plugin.Log.LogInfo($"Weapon display: {mesh.name} is drawn flat: {e.Message}");
                return null;
            }
        }

        private static float Safe(float scale) => Mathf.Abs(scale) < 1e-5f ? 1e-5f : scale;

        // ---------- meshes that only the graphics card has ----------

        /// <summary>Most of the game's own meshes are kept on the card only. This is one of them, on its way back.</summary>
        private sealed class Fetched
        {
            public byte[][] Points;
            public byte[] Corners;
            public int Waiting;
        }

        private const int Patience = 60; // frames; after that the meshes are fetched while the game waits
        private static readonly Dictionary<Mesh, Fetched> fetched = new Dictionary<Mesh, Fetched>();
        private static int waited;

        /// <summary>
        /// Asks the card for this weapon's meshes. Asking for them later and waiting would hold the whole game up for a
        /// frame, which shows in a battle.
        /// </summary>
        private static void Fetch(GameObject prefab)
        {
            fetched.Clear();
            waited = 0;
            if (prefab == null || !SystemInfo.supportsAsyncGPUReadback) return;
            foreach (MeshRenderer r in Shown(prefab))
            {
                MeshFilter f = r.GetComponent<MeshFilter>();
                Mesh mesh = f != null ? f.sharedMesh : null;
                if (mesh == null || mesh.isReadable || fetched.ContainsKey(mesh)) continue;
                var into = new Fetched { Points = new byte[mesh.vertexBufferCount][] };
                fetched[mesh] = into;
                try
                {
                    for (int stream = 0; stream < into.Points.Length; stream++)
                    {
                        int at = stream;
                        Ask(into, mesh.GetVertexBuffer(stream), bytes => into.Points[at] = bytes);
                    }
                    Ask(into, mesh.GetIndexBuffer(), bytes => into.Corners = bytes);
                }
                catch (Exception e) { Plugin.Log.LogInfo($"Weapon display: {mesh.name} can't be asked for: {e.Message}"); }
            }
        }

        private static void Ask(Fetched into, GraphicsBuffer from, Action<byte[]> done)
        {
            if (from == null) return;
            into.Waiting++;
            AsyncGPUReadback.Request(from, answer =>
            {
                try { if (!answer.hasError) done(answer.GetData<byte>().ToArray()); }
                finally
                {
                    into.Waiting--;
                    from.Dispose();
                }
            });
        }

        private static bool Arrived()
        {
            if (waited++ > Patience) return true;
            foreach (Fetched f in fetched.Values) if (f.Waiting > 0) return false;
            return true;
        }

        /// <summary>A copy we can read of a mesh that is on the card only.</summary>
        private static Mesh FromCard(Mesh mesh)
        {
            fetched.TryGetValue(mesh, out Fetched have);
            var copy = new Mesh { name = mesh.name + " (preview)", indexFormat = mesh.indexFormat };
            try
            {
                copy.SetVertexBufferParams(mesh.vertexCount, mesh.GetVertexAttributes());
                for (int stream = 0; stream < mesh.vertexBufferCount; stream++)
                {
                    byte[] data = have?.Points[stream] ?? Read(mesh.GetVertexBuffer(stream));
                    copy.SetVertexBufferData(data, 0, 0, data.Length, stream);
                }
                byte[] corners = have?.Corners ?? Read(mesh.GetIndexBuffer());
                copy.SetIndexBufferParams(corners.Length / (mesh.indexFormat == IndexFormat.UInt32 ? 4 : 2), mesh.indexFormat);
                copy.SetIndexBufferData(corners, 0, 0, corners.Length);
                copy.subMeshCount = mesh.subMeshCount;
                for (int i = 0; i < mesh.subMeshCount; i++) copy.SetSubMesh(i, mesh.GetSubMesh(i));
                // a card that hands nothing back gives zeros, not an error: every point in one spot
                copy.RecalculateBounds();
                if (copy.bounds.size.magnitude < 0.5f * mesh.bounds.size.magnitude) throw new InvalidOperationException("the graphics card did not hand it back");
                copy.bounds = mesh.bounds;
                return copy;
            }
            catch
            {
                UnityEngine.Object.Destroy(copy);
                throw;
            }
        }

        /// <summary>The slow way: the game stands still until the card has answered.</summary>
        private static byte[] Read(GraphicsBuffer from)
        {
            using (from)
            {
                var data = new byte[from.count * from.stride];
                from.GetData(data);
                return data;
            }
        }

        /// <summary>Unlit copy of a material: its paint, or its colour if it has none. Glass is drawn solid and dark.</summary>
        private static Material Flat(Material src, bool shaded)
        {
            if (src == null) src = new Material(flatShader) { mainTexture = Texture2D.grayTexture };
            Dictionary<Material, Material> made = shaded ? shadedMats : flatMats;
            if (made.TryGetValue(src, out Material m)) return m;

            string[] textures = src.GetTexturePropertyNames();
            if (src.shader != null && logged.Add(src.shader))
                Plugin.Log.LogInfo($"Weapon display: shader '{src.shader.name}' textures [{string.Join(", ", textures)}]");

            Texture tex = null;
            foreach (string n in PreviewPaint.PaintTextures(textures))
                if ((tex = src.GetTexture(n)) != null) break;
            Color c = src.HasColor("_BaseColor") ? src.GetColor("_BaseColor") : src.HasColor("_Color") ? src.GetColor("_Color") : Color.gray;
            bool glass = src.shader != null && src.shader.name.EndsWith("/glass", StringComparison.OrdinalIgnoreCase);
            if (glass || (tex == null && src.renderQueue >= (int)RenderQueue.AlphaTest + 100))
            {
                c = new Color(PreviewPaint.Glass(c.r, c.a), PreviewPaint.Glass(c.g, c.a), PreviewPaint.Glass(c.b, c.a));
                tex = null;
            }
            Color tint = tex != null && src.HasTexture("_BaseMap") ? c : Color.white; // the Lit shader's colour goes over its picture
            if (tex == null)
            {
                var px = new Texture2D(1, 1);
                px.SetPixel(0, 0, new Color(c.r, c.g, c.b, 1f));
                px.Apply();
                tex = px;
            }
            m = new Material(shaded ? shadedShader : flatShader) { name = src.name + " (flat)" };
            if (glow && !shaded)
            {
                // Lit shader made flat: black base (no light picked up), the texture drawn as emission at full strength
                m.SetTexture("_BaseMap", tex);
                m.SetColor("_BaseColor", Color.black);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_Smoothness", 0f);
                m.SetFloat("_SpecularHighlights", 0f);
                m.SetFloat("_EnvironmentReflections", 0f);
                m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.SetTexture("_EmissionMap", tex);
                m.SetColor("_EmissionColor", Color.white);
            }
            else
            {
                m.mainTexture = tex;
                float bright = shaded ? PreviewPaint.Exposure : 1f;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(tint.r * bright, tint.g * bright, tint.b * bright, 1f));
            }
            made[src] = m;
            return m;
        }
    }
}
