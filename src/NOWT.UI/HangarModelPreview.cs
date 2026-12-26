using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The hangar's flat display on step 2: the hovered or fitted weapon's model, turning slowly under faint scanlines;
    /// drag to turn it by hand. It is drawn unlit, so the map's sun and night don't matter; its shading is worked out
    /// here and stored in the points of our copy of each mesh. A weapon without a model shows its icon. Only the models' meshes are copied (no game scripts run) onto a private layer
    /// far below the map, filmed by our own camera into a render texture the size of the box.
    /// Any failure turns the display off for the session and logs why; the hangar keeps working.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const int PreviewLayer = 31;
        private static readonly Vector3 PreviewOrigin = new Vector3(0f, -20000f, 0f);
        private static readonly RectTransform[] displays = new RectTransform[3];
        private static readonly TextMeshProUGUI[] displayLabels = new TextMeshProUGUI[3];
        private static RawImage previewView;
        private static RenderTexture previewRt;
        private static readonly Dictionary<Vector2Int, RenderTexture> previewRts = new Dictionary<Vector2Int, RenderTexture>();
        private static Camera previewCam;
        private static GameObject previewStage;
        private static Transform previewSpin;
        private static GameObject previewModel;
        private static float previewRadius;
        internal static WeaponMount previewHover; // set by the weapon list while a row is hovered
        private static WeaponMount previewWeapon;
        private static Image previewIcon; // for a weapon without a model, such as a built-in gun
        private static float previewInset, previewDragAt = -10f;
        private static Shader previewShader;
        private static Shader previewShadedShader; // unlit too, but multiplies by the colour stored in each point; null: no shading
        private static bool previewFailed, previewGlow;
        private static readonly Dictionary<Material, Material> previewMats = new Dictionary<Material, Material>();
        private static readonly Dictionary<Material, Material> previewShadedMats = new Dictionary<Material, Material>();
        private static readonly List<Mesh> previewMeshes = new List<Mesh>(); // our copies for the model on show
        private static readonly HashSet<Shader> previewLogged = new HashSet<Shader>();

        /// <summary>A display box: dark green-black, hairline edge, scanlines, a small label top left. Drag spins.</summary>
        private static void BuildDisplay(Transform p, int i, float x, float y, float w, float h)
        {
            Image bg = MenuKit.Box(p, "Display", x, y, w, h, new Color32(0x05, 0x08, 0x07, 255));
            displays[i] = bg.rectTransform;
            MenuKit.Hit(bg, null).drag = e =>
            {
                if (previewSpin == null || e.delta.x == 0f) return;
                previewSpin.Rotate(0f, -e.delta.x * 0.35f, 0f, Space.World);
                previewDragAt = Time.unscaledTime;
            };
            // green and dark scanlines with a band sweeping left to right (the screen's own band rolls down)
            bg.gameObject.AddComponent<RectMask2D>();
            displayLabels[i] = S.Label(bg.transform, "Label", Fc.Wide, 18, new Color(207 / 255f, 232 / 255f, 224 / 255f, 0.75f), 24, 18, w - 48, 24, 0.14f);
            // the lit outline goes over everything in the box, outside the box's clip so its glow shows
            displayNeon[i] = MenuKit.TL(p, "DisplayNeon", x, y, w, h);
            Neon.Add(displayNeon[i]);
            SetDisplaySize(i, w, h);
        }

        private static readonly RectTransform[] displayNeon = new RectTransform[3];

        private static void SetDisplaySize(int i, float w, float h)
        {
            RectTransform d = displays[i];
            if (d.sizeDelta.x == w && d.sizeDelta.y == h) return;
            d.sizeDelta = new Vector2(w, h);
            displayNeon[i].sizeDelta = new Vector2(w, h);
        }

        private static void BuildPreview(RectTransform host)
        {
            previewView = Ui.Rect("View", host).gameObject.AddComponent<RawImage>();
            previewView.raycastTarget = false;
            previewView.transform.SetAsFirstSibling();
            Ui.Fill(previewView.rectTransform, 2, 2, 2, 2);
            previewView.enabled = false;

            previewIcon = Ui.Rect("Icon", previewView.transform).gameObject.AddComponent<Image>();
            previewIcon.raycastTarget = false;
            previewIcon.preserveAspect = true;
            previewIcon.color = MenuKit.A(S.White, 0.75f);
            RectTransform icon = previewIcon.rectTransform;
            icon.anchorMin = new Vector2(0.25f, 0.25f);
            icon.anchorMax = new Vector2(0.75f, 0.75f);
            icon.offsetMin = icon.offsetMax = Vector2.zero;
            previewIcon.enabled = false;
        }

        private static void UpdatePreview(AircraftDefinition def)
        {
            if (previewFailed || previewView == null) return;
            try
            {
                // the view sits in the current step's display, under its scanlines (left of the weapon card on step 2)
                RectTransform host = displays[step];
                if (host == null) { HidePreview(); return; } // the check step has no display
                if (previewView.transform.parent != host)
                {
                    previewView.transform.SetParent(host, false);
                    previewView.transform.SetAsFirstSibling();
                }
                float inset = step == 1 ? previewInset : 0f;
                Ui.Fill(previewView.rectTransform, 2, 2, 2, 2 + inset); // above the weapon's figures on step 2

                // weapons only: the aircraft is the game's own hangar view
                if (def == null || def.unitPrefab == null || previewHover == null) { HidePreview(); return; }
                if (previewStage == null) MakeStage();
                if (!previewStage.activeSelf) previewStage.SetActive(true);
                SizeTarget(host.rect.width - 4f, host.rect.height - 4f - inset);

                if (previewHover != previewWeapon) ShowWeapon(previewHover);
                // turns slowly by itself, except for a moment after a drag
                if (previewSpin != null && Time.unscaledTime - previewDragAt > 2f) previewSpin.Rotate(0f, 20f * Time.unscaledDeltaTime, 0f, Space.World);
                FrameCamera();
                previewView.texture = previewRt;
                previewView.enabled = previewModel != null;
                previewIcon.enabled = previewModel == null && previewIcon.sprite != null;
            }
            catch (Exception e)
            {
                previewFailed = true;
                Plugin.Log.LogError($"Hangar display failed, turning it off: {e}");
                try { HidePreview(); } catch { /* ignore */ }
            }
        }

        /// <summary>A render texture as big (in screen pixels) as the box it shows in; one kept per size.</summary>
        private static void SizeTarget(float w, float h)
        {
            float sf = canvas != null ? canvas.scaleFactor : 1f;
            var size = new Vector2Int(Mathf.Clamp(Mathf.RoundToInt(w * sf), 16, 2048), Mathf.Clamp(Mathf.RoundToInt(h * sf), 16, 2048));
            if (previewRt != null && previewRt.width == size.x && previewRt.height == size.y) return;
            if (!previewRts.TryGetValue(size, out RenderTexture rt) || rt == null)
            {
                rt = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "NOWT.HangarDisplay" };
                previewRts[size] = rt;
            }
            previewRt = rt;
            previewCam.targetTexture = rt;
            previewCam.ResetAspect();
        }

        /// <summary>Camera at a fixed angle, far enough back that the model fits the box's narrower side.</summary>
        private static void FrameCamera()
        {
            if (previewModel == null || previewCam == null) return;
            float vHalf = previewCam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float hHalf = Mathf.Atan(Mathf.Tan(vHalf) * previewCam.aspect);
            float dist = previewRadius / Mathf.Sin(Mathf.Min(vHalf, hHalf)) * 0.95f;
            Vector3 dir = Quaternion.Euler(18f, -35f, 0f) * Vector3.back;
            previewCam.transform.position = previewSpin.position + dir * dist;
            previewCam.transform.LookAt(previewSpin.position);
            previewCam.nearClipPlane = Mathf.Max(0.05f, dist - previewRadius * 2f);
            previewCam.farClipPlane = dist + previewRadius * 2f;
        }

        private static void HidePreview()
        {
            if (previewView != null) previewView.enabled = false;
            if (previewIcon != null) previewIcon.enabled = false;
            if (previewStage != null && previewStage.activeSelf) previewStage.SetActive(false);
        }

        private static void MakeStage()
        {
            var names = new List<string>();
            foreach (Shader sh in Resources.FindObjectsOfTypeAll<Shader>())
                if (sh != null && (sh.name.Contains("Unlit") || sh.name.StartsWith("Universal Render Pipeline/"))) names.Add(sh.name);
            Plugin.Log.LogInfo($"Hangar model preview: loaded shaders: {string.Join(", ", names)}");
            foreach (string n in new[] { "Universal Render Pipeline/Unlit", "Unlit/Texture" })
                if ((previewShader = FindShader(n)) != null) break;
            if (previewShader == null) { previewShader = FindShader("Universal Render Pipeline/Lit"); previewGlow = previewShader != null; }
            Plugin.Log.LogInfo($"Hangar model preview: using {(previewShader != null ? previewShader.name : "nothing")}{(previewGlow ? " (texture as emission, no lighting)" : "")}.");
            if (previewShader == null) throw new InvalidOperationException("no usable shader in the build");
            previewShadedShader = FindShader("Universal Render Pipeline/Particles/Unlit");
            if (previewShadedShader == null) Plugin.Log.LogWarning("Hangar model preview: no shader for shading, models are drawn flat.");

            previewStage = new GameObject("NOWT.ModelPreview");
            UnityEngine.Object.DontDestroyOnLoad(previewStage);
            previewStage.transform.position = PreviewOrigin;
            previewSpin = new GameObject("Spin").transform;
            previewSpin.SetParent(previewStage.transform, false);

            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(previewStage.transform, false);
            previewCam = camGo.AddComponent<Camera>();
            previewCam.cullingMask = 1 << PreviewLayer;
            previewCam.clearFlags = CameraClearFlags.SolidColor;
            previewCam.backgroundColor = new Color32(0x05, 0x08, 0x07, 255);
            previewCam.fieldOfView = 25f;
            previewCam.depth = -50f;
            previewCam.allowHDR = false;
            previewCam.useOcclusionCulling = false;
        }

        /// <summary>
        /// Loads the first of the weapon's models that has something to show: the single round (missile, bomb), then
        /// the mount as it hangs on the pylon, then what NOWT knows of mods that build their models themselves.
        /// </summary>
        private static void ShowWeapon(WeaponMount mount)
        {
            previewWeapon = mount;
            previewIcon.sprite = mount.info != null ? mount.info.weaponIcon : null;
            string name = mount.mountName ?? mount.name;
            if (LoadModel(name, mount.info != null ? mount.info.weaponPrefab : null) || LoadModel(name, mount.prefab)) return;
            LoadModel(name, NavalStores.ModelOf(mount));
        }

        /// <summary>Puts a copy of this prefab's meshes on the turntable. False, and an empty turntable, if it has none.</summary>
        private static bool LoadModel(string name, GameObject prefab)
        {
            if (previewModel != null) UnityEngine.Object.Destroy(previewModel);
            previewModel = null;
            foreach (Mesh old in previewMeshes) if (old != null) UnityEngine.Object.Destroy(old);
            previewMeshes.Clear();
            if (prefab == null) return false;

            Transform root = prefab.transform;
            var model = new GameObject(name);
            model.layer = PreviewLayer;
            model.transform.SetParent(previewSpin, false);

            MeshRenderer[] mrs = prefab.GetComponentsInChildren<MeshRenderer>(true);
            SkinnedMeshRenderer[] srs = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            LODGroup[] lodGroups = prefab.GetComponentsInChildren<LODGroup>(true);

            // only the closest LOD of each LOD group
            var skip = new HashSet<Renderer>();
            foreach (LODGroup g in lodGroups)
            {
                LOD[] lods = g.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                    foreach (Renderer r in lods[i].renderers) if (r != null) skip.Add(r);
            }

            int meshes = 0, skinned = 0;
            foreach (MeshRenderer mr in mrs)
            {
                if (!mr.enabled || skip.Contains(mr) || !ActiveInPrefab(mr.transform, root)) continue;
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                AddPart(model.transform, root, mr.transform, mf.sharedMesh, mr.sharedMaterials);
                meshes++;
            }
            foreach (SkinnedMeshRenderer sr in srs)
            {
                if (!sr.enabled || skip.Contains(sr) || sr.sharedMesh == null || !ActiveInPrefab(sr.transform, root)) continue;
                // bake the bones into a plain mesh, at the renderer's own scale (raw bind-pose meshes come out ~100x)
                var baked = new Mesh { name = sr.sharedMesh.name + " (baked)" };
                try { sr.BakeMesh(baked, true); }
                catch (Exception e) { UnityEngine.Object.Destroy(baked); Plugin.Log.LogWarning($"Hangar model preview: could not bake {sr.name}: {e.Message}"); continue; }
                previewMeshes.Add(baked);
                GameObject part = AddPart(model.transform, root, sr.transform, baked, sr.sharedMaterials);
                part.transform.localScale = new Vector3(1f / root.lossyScale.x, 1f / root.lossyScale.y, 1f / root.lossyScale.z);
                skinned++;
            }

            // centre the model on the turntable and frame it; measured unturned, or the centre is off by the spin so far
            previewSpin.localRotation = Quaternion.identity;
            Bounds b = default;
            bool any = false;
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
            {
                if (r.bounds.size.magnitude > 120f)
                {
                    Plugin.Log.LogWarning($"Hangar model preview: dropped {r.name}, {r.bounds.size} m is too big for one part");
                    UnityEngine.Object.Destroy(r.gameObject);
                    continue;
                }
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            Plugin.Log.LogInfo($"Hangar model preview: {name} ({prefab.name}): {meshes} meshes, {skinned} skinned, {skip.Count} far-LOD skipped, size {b.size}.");
            if (!any) { UnityEngine.Object.Destroy(model); return false; }

            model.transform.position -= b.center - previewSpin.position;
            previewRadius = Mathf.Max(b.extents.magnitude, 0.5f);
            previewSpin.localRotation = Quaternion.Euler(0f, 30f, 0f);
            previewModel = model;
            FrameCamera();
            return true;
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
            go.layer = PreviewLayer;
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
            if (previewShadedShader == null) return null;
            Mesh copy = null;
            try
            {
                copy = mesh.isReadable ? UnityEngine.Object.Instantiate(mesh) : CopyFromCard(mesh);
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
                previewMeshes.Add(copy);
                return copy;
            }
            catch (Exception e)
            {
                if (copy != null) UnityEngine.Object.Destroy(copy);
                Plugin.Log.LogInfo($"Hangar model preview: {mesh.name} is drawn flat: {e.Message}");
                return null;
            }
        }

        private static float Safe(float scale) => Mathf.Abs(scale) < 1e-5f ? 1e-5f : scale;

        /// <summary>Most of the game's own meshes are kept on the graphics card only; this fetches one back from there.</summary>
        private static Mesh CopyFromCard(Mesh mesh)
        {
            var copy = new Mesh { name = mesh.name + " (preview)", indexFormat = mesh.indexFormat };
            try
            {
                copy.SetVertexBufferParams(mesh.vertexCount, mesh.GetVertexAttributes());
                for (int stream = 0; stream < mesh.vertexBufferCount; stream++)
                    using (GraphicsBuffer points = mesh.GetVertexBuffer(stream))
                    {
                        var data = new byte[points.count * points.stride];
                        points.GetData(data);
                        copy.SetVertexBufferData(data, 0, 0, data.Length, stream);
                    }
                using (GraphicsBuffer corners = mesh.GetIndexBuffer())
                {
                    var data = new byte[corners.count * corners.stride];
                    corners.GetData(data);
                    copy.SetIndexBufferParams(corners.count, mesh.indexFormat);
                    copy.SetIndexBufferData(data, 0, 0, data.Length);
                }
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

        /// <summary>Unlit copy of a material: its paint, or its colour if it has none. Glass is drawn solid and dark.</summary>
        private static Material Flat(Material src, bool shaded)
        {
            if (src == null) src = new Material(previewShader) { mainTexture = Texture2D.grayTexture };
            Dictionary<Material, Material> made = shaded ? previewShadedMats : previewMats;
            if (made.TryGetValue(src, out Material m)) return m;

            string[] textures = src.GetTexturePropertyNames();
            if (src.shader != null && previewLogged.Add(src.shader))
                Plugin.Log.LogInfo($"Hangar model preview: shader '{src.shader.name}' textures [{string.Join(", ", textures)}]");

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
            m = new Material(shaded ? previewShadedShader : previewShader) { name = src.name + " (flat)" };
            if (previewGlow && !shaded)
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
