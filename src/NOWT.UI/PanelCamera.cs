using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>How a HUD camera panel's picture looks.</summary>
    internal enum CameraLook
    {
        /// <summary>The cockpit screen's look: rendered like the game's target camera (its picture grading and IR mode), with screen-style text.</summary>
        Mfd,
        /// <summary>Full-colour picture graded like the main view, with NOWT's text over it.</summary>
        Hd,
    }

    /// <summary>
    /// A camera NOWT owns for a HUD panel (the missile camera, the target camera's HD look), with the picture it
    /// renders into. Made on first use and made again when the picture height or look changes; a failed build is
    /// tried again only at another height, look or aircraft. Renders only while <see cref="Render"/> is on.
    ///
    /// The MFD look copies the game's target camera: its camera settings, its render pipeline settings (renderer,
    /// post-processing volumes) and, while it renders, its IR mode's fog switch. The HD look copies the main view.
    /// Pipeline settings are copied by name, so NOWT needs no reference to the pipeline assembly.
    /// </summary>
    internal sealed class PanelCamera
    {
        private readonly string name;
        private Camera cam;
        private RenderTexture texture;
        private TargetCam irSource; // MFD look: the target camera whose IR mode turns fog off for this camera too
        private CameraLook builtLook;
        private Aircraft builtFor;
        private int failedAt = -1;
        private CameraLook failedLook;
        private Aircraft failedFor;
        private bool hooked, savedFog;
        private float nextFrame;

        public PanelCamera(string name) { this.name = name; }

        /// <summary>The camera, or null before it is made (or after it went with its scene).</summary>
        public Camera Cam => cam;

        /// <summary>The picture it renders into, or null.</summary>
        public RenderTexture Texture => texture;

        /// <summary>
        /// Make the camera if needed for this aircraft, picture height, aspect and look. False if it can't be made
        /// (the panel shows NO FEED).
        /// </summary>
        public bool Ensure(Aircraft ac, int height, float aspect, CameraLook look)
        {
            if (cam != null && texture != null && texture.height == height && builtLook == look && builtFor == ac) return true;
            if (failedAt == height && failedLook == look && failedFor == ac) return false;
            Destroy(); // gone with the last scene, or another size, look or aircraft: free the old picture too
            try
            {
                int w = Mathf.Max(16, Mathf.RoundToInt(height * aspect));
                texture = new RenderTexture(w, height, 24) { name = name };
                texture.Create();

                var csm = SceneSingleton<CameraStateManager>.i;
                Camera main = csm != null ? csm.mainCamera : Camera.main;
                TargetCam tc = ac != null ? ac.targetCam : null;
                Camera targetCam = tc != null ? TargetCamPanel.CamRef(tc) : null;
                if (targetCam == null) targetCam = null; // a destroyed camera counts as none

                cam = new GameObject(name).AddComponent<Camera>();
                // Layers, clear and near plane like the game's target camera (it leaves out the cockpit and HUD
                // layers), else like the main view.
                Camera like = targetCam != null ? targetCam : main;
                if (like != null) cam.CopyFrom(like);
                cam.enabled = false;
                cam.targetTexture = texture;
                cam.nearClipPlane = 0.3f;
                if (look == CameraLook.Mfd && targetCam != null)
                {
                    CopyPipelineSettings(targetCam, cam, renderer: true);
                    irSource = tc;
                }
                else
                {
                    CopyPipelineSettings(main != null ? main : like, cam, renderer: false);
                    // A small picture on the HUD doesn't need shadows, MSAA or HDR, and they cost the most.
                    SetPipelineSetting(cam, "renderShadows", false);
                    SetPipelineSetting(cam, "antialiasing", 0); // AntialiasingMode.None
                    cam.allowMSAA = false;
                    cam.allowHDR = false;
                }
                if (!hooked)
                {
                    RenderPipelineManager.beginCameraRendering += OnBegin;
                    RenderPipelineManager.endCameraRendering += OnEnd;
                    hooked = true;
                }
                builtLook = look;
                builtFor = ac;
                Plugin.Log.LogInfo($"HUD: {name} ready ({w}x{height}, {look}, like {(like != null ? like.name : "default")}).");
                return true;
            }
            catch (System.Exception e)
            {
                failedAt = height;
                failedLook = look;
                failedFor = ac;
                Plugin.Log.LogWarning($"HUD: {name} could not be made; its panel will show NO FEED. {e}");
                Destroy();
                return false;
            }
        }

        /// <summary>
        /// Render this frame or not. On: renders at most <paramref name="fps"/> times a second (the picture holds in
        /// between). Off whenever the panel hides. Returns true if it renders this frame (move it now).
        /// </summary>
        public bool Render(bool on, int fps = 0)
        {
            if (cam == null) return false;
            bool now = on;
            if (on && fps > 0)
            {
                float t = Time.unscaledTime;
                now = t >= nextFrame;
                if (now) nextFrame = Mathf.Max(nextFrame + 1f / fps, t); // keep the pace, but don't burst after a pause
            }
            if (cam.enabled != now) cam.enabled = now;
            return now;
        }

        /// <summary>Free the camera and its picture.</summary>
        public void Destroy()
        {
            if (cam != null) Object.Destroy(cam.gameObject);
            cam = null;
            irSource = null;
            if (texture != null)
            {
                texture.Release();
                Object.Destroy(texture);
            }
            texture = null;
            if (hooked)
            {
                RenderPipelineManager.beginCameraRendering -= OnBegin;
                RenderPipelineManager.endCameraRendering -= OnEnd;
                hooked = false;
            }
        }

        // The game's target camera turns fog off while it renders in IR mode; do the same for an MFD-look camera.
        private void OnBegin(ScriptableRenderContext context, Camera c)
        {
            if (c != cam || cam == null || irSource == null) return;
            savedFog = RenderSettings.fog;
            if (IrMode(irSource)) RenderSettings.fog = false;
        }

        private void OnEnd(ScriptableRenderContext context, Camera c)
        {
            if (c != cam || cam == null || irSource == null) return;
            RenderSettings.fog = savedFog;
        }

        private static System.Func<TargetCam, bool> irMode;

        /// <summary>TargetCam's IR mode flag, read by name (field or property, public or not); false if missing.</summary>
        private static bool IrMode(TargetCam tc)
        {
            if (irMode == null)
            {
                var f = AccessTools.Field(typeof(TargetCam), "IRMode");
                var p = f == null ? AccessTools.Property(typeof(TargetCam), "IRMode") : null;
                if (f != null && f.FieldType == typeof(bool)) irMode = t => (bool)f.GetValue(t);
                else if (p != null && p.PropertyType == typeof(bool) && p.CanRead) irMode = t => (bool)p.GetValue(t, null);
                else
                {
                    Plugin.Log.LogWarning("HUD: TargetCam.IRMode not found; MFD-look cameras keep the fog in IR mode.");
                    irMode = t => false;
                }
            }
            try { return irMode(tc); }
            catch { return false; }
        }

        /// <summary>
        /// Copy the render pipeline's per-camera settings: post-processing, volume layers, anti-aliasing, shadows,
        /// and with <paramref name="renderer"/> the renderer itself (the target camera may use its own).
        /// </summary>
        private static void CopyPipelineSettings(Camera from, Camera to, bool renderer)
        {
            try
            {
                System.Type type = AccessTools.TypeByName("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData");
                if (type == null || from == null) return;
                Component src = from.GetComponent(type);
                if (src == null) return;
                Component dst = to.GetComponent(type);
                if (dst == null) dst = to.gameObject.AddComponent(type);
                foreach (string prop in new[] { "renderPostProcessing", "volumeLayerMask", "antialiasing", "renderShadows" })
                {
                    var p = AccessTools.Property(type, prop);
                    if (p != null && p.CanRead && p.CanWrite) p.SetValue(dst, p.GetValue(src, null), null);
                }
                if (renderer)
                {
                    var f = AccessTools.Field(type, "m_RendererIndex");
                    if (f != null) f.SetValue(dst, f.GetValue(src));
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"HUD: a camera panel keeps the default look (render settings not copied: {e.Message}).");
            }
        }

        /// <summary>Set one of the render pipeline's per-camera settings by name (enums from their number); ignored if missing.</summary>
        private static void SetPipelineSetting(Camera to, string prop, object value)
        {
            try
            {
                System.Type type = AccessTools.TypeByName("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData");
                if (type == null) return;
                Component dst = to.GetComponent(type);
                if (dst == null) dst = to.gameObject.AddComponent(type);
                var p = AccessTools.Property(type, prop);
                if (p == null || !p.CanWrite) return;
                p.SetValue(dst, p.PropertyType.IsEnum ? System.Enum.ToObject(p.PropertyType, value) : value, null);
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"HUD: camera panel setting {prop} not applied: {e.Message}");
            }
        }

        /// <summary>Fill a view with a texture without stretching: crop the texture to the view's shape.</summary>
        public static void Crop(RawImage view, Texture tex)
        {
            Rect r = view.rectTransform.rect;
            if (tex == null || r.height < 1f || tex.height < 1) return;
            float viewAspect = r.width / r.height, texAspect = (float)tex.width / tex.height;
            Rect uv = texAspect < viewAspect
                ? new Rect(0f, (1f - texAspect / viewAspect) / 2f, 1f, texAspect / viewAspect)
                : new Rect((1f - viewAspect / texAspect) / 2f, 0f, viewAspect / texAspect, 1f);
            if (view.uvRect != uv) view.uvRect = uv;
        }
    }
}
