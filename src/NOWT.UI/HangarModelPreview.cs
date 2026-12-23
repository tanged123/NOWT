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
    /// The hangar's flat display (one box on each step): the selected aircraft's model drawn unlit, its textures at
    /// full brightness with no lighting or shading, turning slowly under faint scanlines; drag to turn it by hand.
    /// On step 2 a hovered weapon takes its place. Only the models' meshes are copied (no game scripts run) onto a
    /// private layer far below the map, filmed by our own camera into a render texture the size of the box.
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
        private static AircraftDefinition previewDef;
        private static Aircraft previewSrc;
        internal static WeaponMount previewHover; // set by the weapon list while a row is hovered
        private static GameObject previewWeapon;
        private static float previewRetakeAt = -1f, previewInset, previewDragAt = -10f;
        private static Shader previewShader;
        private static bool previewFailed, previewGlow;
        private static readonly Dictionary<Material, Material> previewMats = new Dictionary<Material, Material>();
        private static readonly HashSet<Shader> previewLogged = new HashSet<Shader>();

        private static readonly string[] AlbedoNames = { "_BaseMap", "_MainTex", "_BaseColorMap", "_Albedo", "_AlbedoMap", "_Diffuse", "_DiffuseMap", "_ColorMap", "_Texture" };
        private static readonly string[] NotAlbedo = { "normal", "bump", "mask", "metal", "rough", "occl", "emiss", "detail", "spec", "height", "noise" };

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
        }

        /// <summary>Film the hangar aircraft again after this many seconds (it carries a new loadout).</summary>
        private static void RetakePreview(float after)
        {
            if (previewSrc != null) previewRetakeAt = Time.unscaledTime + after;
        }

        private static void UpdatePreview(AircraftDefinition def)
        {
            if (previewFailed || previewView == null) return;
            try
            {
                // the view sits in the current step's display, under its scanlines (left of the weapon card on step 2)
                RectTransform host = displays[step];
                if (host == null) { previewView.enabled = false; HidePreview(); return; } // the check step has no display
                if (previewView.transform.parent != host)
                {
                    previewView.transform.SetParent(host, false);
                    previewView.transform.SetAsFirstSibling();
                }
                float inset = step == 1 ? previewInset : 0f;
                Ui.Fill(previewView.rectTransform, 2, 2, 2, 2 + inset); // above the weapon's figures on step 2

                if (def == null || def.unitPrefab == null) { previewView.enabled = false; return; }
                if (previewStage == null) MakeStage();
                if (!previewStage.activeSelf) previewStage.SetActive(true);
                SizeTarget(host.rect.width - 4f, host.rect.height - 4f - inset);

                // copy the live hangar aircraft (gear down, livery, fitted weapons); the prefab only until it exists.
                // Taken again a second after it appears, once its weapons are on.
                Aircraft live = F<Aircraft>(menu, "previewAircraft");
                if (live != null && live.definition != def) live = null;
                // a hovered weapon row takes over the display: the single round (missile, bomb), else the whole mount
                GameObject weapon = previewHover != null ? (previewHover.info != null && previewHover.info.weaponPrefab != null ? previewHover.info.weaponPrefab : previewHover.prefab) : null;
                if (weapon == null) { previewView.enabled = false; HidePreview(); return; } // weapons only: the aircraft is the game's own hangar view
                if (weapon != null)
                {
                    if (weapon != previewWeapon)
                    {
                        previewWeapon = weapon;
                        LoadModel(previewHover.mountName ?? weapon.name, weapon, null);
                        previewDef = null; // back to the aircraft when the hover ends
                    }
                }
                else if (def != previewDef || live != previewSrc)
                {
                    previewDef = def; previewSrc = live; previewWeapon = null;
                    LoadModel(def.name, def.unitPrefab, live);
                    previewRetakeAt = live != null ? Time.unscaledTime + 1f : -1f;
                }
                else if (previewRetakeAt > 0f && Time.unscaledTime >= previewRetakeAt)
                {
                    previewRetakeAt = -1f;
                    LoadModel(def.name, def.unitPrefab, live);
                }
                // turns slowly by itself, except for a moment after a drag
                if (previewSpin != null && Time.unscaledTime - previewDragAt > 2f) previewSpin.Rotate(0f, 20f * Time.unscaledDeltaTime, 0f, Space.World);
                FrameCamera();
                previewView.texture = previewRt;
                previewView.enabled = previewModel != null;
            }
            catch (Exception e)
            {
                previewFailed = true;
                Plugin.Log.LogError($"Hangar display failed, turning it off: {e}");
                try { HidePreview(); if (previewView != null) previewView.enabled = false; } catch { /* ignore */ }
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

        private static void LoadModel(string name, GameObject source, Aircraft live)
        {
            if (previewModel != null) UnityEngine.Object.Destroy(previewModel);
            previewModel = null;

            GameObject prefab = live != null ? live.gameObject : source;
            Transform root = prefab.transform;
            var model = new GameObject(name);
            model.layer = PreviewLayer;
            model.transform.SetParent(previewSpin, false);

            // The live aircraft's parts are split off into their own physics objects (SetComplexPhysics), so they are
            // no longer its children: take them from the menu's list of every transform, made before the split.
            var mrs = new List<MeshRenderer>();
            var srs = new List<SkinnedMeshRenderer>();
            var lodGroups = new List<LODGroup>();
            Transform[] parts = live != null ? F<Transform[]>(menu, "aircraftPreview") : null;
            if (parts != null)
            {
                // each listed part plus whatever hangs under it now (weapons are fitted after the list was made)
                var seen = new HashSet<Component>();
                foreach (Transform t in parts)
                {
                    if (t == null) continue;
                    foreach (MeshRenderer r0 in t.GetComponentsInChildren<MeshRenderer>(true)) if (seen.Add(r0)) mrs.Add(r0);
                    foreach (SkinnedMeshRenderer r0 in t.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (seen.Add(r0)) srs.Add(r0);
                    foreach (LODGroup g0 in t.GetComponentsInChildren<LODGroup>(true)) if (seen.Add(g0)) lodGroups.Add(g0);
                }
            }
            else
            {
                mrs.AddRange(prefab.GetComponentsInChildren<MeshRenderer>(true));
                srs.AddRange(prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true));
                lodGroups.AddRange(prefab.GetComponentsInChildren<LODGroup>(true));
            }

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
                if (!mr.enabled || skip.Contains(mr) || !(live != null ? mr.gameObject.activeInHierarchy : ActiveInPrefab(mr.transform, root))) continue;
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                AddPart(model.transform, root, mr.transform, mf.sharedMesh, mr.sharedMaterials);
                meshes++;
            }
            foreach (SkinnedMeshRenderer sr in srs)
            {
                if (!sr.enabled || skip.Contains(sr) || sr.sharedMesh == null || !(live != null ? sr.gameObject.activeInHierarchy : ActiveInPrefab(sr.transform, root))) continue;
                // bake the bones into a plain mesh, at the renderer's own scale (raw bind-pose meshes come out ~100x)
                var baked = new Mesh { name = sr.sharedMesh.name + " (baked)" };
                try { sr.BakeMesh(baked, true); }
                catch (Exception e) { Plugin.Log.LogWarning($"Hangar model preview: could not bake {sr.name}: {e.Message}"); continue; }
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
            Plugin.Log.LogInfo($"Hangar model preview: {name} ({(live != null ? "live" : "prefab")}): {meshes} meshes, {skinned} skinned, {skip.Count} far-LOD skipped, size {b.size}.");
            if (!any) { UnityEngine.Object.Destroy(model); return; }

            model.transform.position -= b.center - previewSpin.position;
            previewRadius = Mathf.Max(b.extents.magnitude, 0.5f);
            previewSpin.localRotation = Quaternion.Euler(0f, 30f, 0f);
            previewModel = model;
            FrameCamera();
        }

        private static Shader FindShader(string name)
        {
            Shader s = Shader.Find(name);
            if (s != null) return s;
            foreach (Shader sh in Resources.FindObjectsOfTypeAll<Shader>())
                if (sh != null && sh.name == name) return sh;
            return null;
        }

        private static bool ActiveInPrefab(Transform t, Transform root)
        {
            for (Transform p = t; p != null; p = p.parent)
            {
                if (!p.gameObject.activeSelf) return false;
                if (p == root) break;
            }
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
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            var flat = new Material[mats.Length];
            for (int i = 0; i < mats.Length; i++) flat[i] = Flat(mats[i]);
            r.sharedMaterials = flat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        /// <summary>Unlit copy of a material: its albedo texture at full brightness (or its colour if it has none).</summary>
        private static Material Flat(Material src)
        {
            if (src == null) src = new Material(previewShader) { mainTexture = Texture2D.grayTexture };
            if (previewMats.TryGetValue(src, out Material m)) return m;

            if (src.shader != null && previewLogged.Add(src.shader))
                Plugin.Log.LogInfo($"Hangar model preview: shader '{src.shader.name}' textures [{string.Join(", ", src.GetTexturePropertyNames())}]");

            Texture tex = null;
            foreach (string n in AlbedoNames)
                if (src.HasProperty(n) && (tex = src.GetTexture(n)) != null) break;
            if (tex == null)
                foreach (string n in src.GetTexturePropertyNames())
                {
                    string low = n.ToLowerInvariant();
                    bool bad = false;
                    foreach (string x in NotAlbedo) if (low.Contains(x)) { bad = true; break; }
                    if (!bad && (tex = src.GetTexture(n)) != null) break;
                }
            if (tex == null)
            {
                Color c = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : src.HasProperty("_Color") ? src.GetColor("_Color") : Color.gray;
                var px = new Texture2D(1, 1);
                px.SetPixel(0, 0, c);
                px.Apply();
                tex = px;
            }
            m = new Material(previewShader) { name = src.name + " (flat)" };
            if (previewGlow)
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
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            }
            previewMats[src] = m;
            return m;
        }
    }
}
