using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The game's aircraft damage diagram (StatusDisplay, parented to FlightHud.statusAnchor) is kept,
    /// (its own colours show the damage) but moved to the left middle of the screen as on the style B board
    /// ("Flight HUD · B Collimated": outline at 60, 470, 110x140), its bottom-left corner on the board's.
    /// The anchor's original position is restored when the new HUD hides.
    /// </summary>
    internal class StatusDisplayMover
    {
        private static readonly AccessTools.FieldRef<Aircraft, StatusDisplay> StatusRef =
            AccessTools.FieldRefAccess<Aircraft, StatusDisplay>("statusDisplay");
        private static readonly AccessTools.FieldRef<StatusDisplay, Image> BackgroundRef =
            AccessTools.FieldRefAccess<StatusDisplay, Image>("aircraftBackground");
        private static readonly AccessTools.FieldRef<StatusDisplay, float> TimerRef =
            AccessTools.FieldRefAccess<StatusDisplay, float>("displayTimer");

        private readonly RectTransform slot; // bottom-left corner the diagram should sit on
        private const float SlotX = 60f, SlotY = 540f - 610f; // board (60, 610), from the left edge's middle
        private readonly Vector3[] corners = new Vector3[4];
        private Transform anchor;
        private Vector3 origPos;
        private bool moved;

        // What the last Update aligned, for the pre-render re-check (null: nothing to hold in place).
        private StatusDisplay alignedSd;
        private RectTransform alignedRt;
        private Camera alignedCam;
        private Vector3 lastSetPos;     // anchor.localPosition as we last left it
        private Vector2 lastWant;
        private int lastAlignFrame = -1;

        // Diagnostics: the diagram has been seen flashing to the screen centre for about a second.
        private float nextLogTime;
        private int logsLeft = 30;

        public StatusDisplayMover(Transform parent)
        {
            Vector2 lm = new Vector2(0, 0.5f);
            slot = Ui.Place(Ui.Rect("StatusSlot", parent), lm, lm, new Vector2(SlotX, SlotY), Vector2.zero);
            Canvas.willRenderCanvases += BeforeRender;
        }

        public void Update(Aircraft ac)
        {
            alignedSd = null;
            StatusDisplay sd = StatusRef(ac);
            KeepVisible(sd);
            if (!Plugin.Cfg.HudMoveDamage.Value) { Restore(); return; }
            FlightHud fh = SceneSingleton<FlightHud>.i;
            if (fh == null || fh.statusAnchor == null || sd == null) return;

            if (anchor != fh.statusAnchor) { Restore(); anchor = fh.statusAnchor; }
            if (!moved) { origPos = anchor.localPosition; moved = true; lastAlignFrame = -1; }

            Image bg = BackgroundRef(sd);
            RectTransform rt = bg != null ? bg.rectTransform : sd.transform as RectTransform;
            if (rt == null) return;
            Canvas canvas = rt.GetComponentInParent<Canvas>();
            if (canvas == null) return;
            canvas = canvas.rootCanvas;
            Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

            Vector2 want = slot.position; // our canvas is an overlay: world position = screen pixels
            if (lastAlignFrame == Time.frameCount - 1) Check(sd, rt, cam, want, "since last frame");
            if (!Align(rt, cam, want)) return;
            alignedSd = sd; alignedRt = rt; alignedCam = cam;
            lastWant = want;
            lastAlignFrame = Time.frameCount;
        }

        /// <summary>
        /// Just before the canvases draw: anything that moved the diagram after our LateUpdate this frame
        /// (it would show for that frame) is logged and undone.
        /// </summary>
        private void BeforeRender()
        {
            if (alignedSd == null || lastAlignFrame != Time.frameCount || !moved || anchor == null) return;
            if (alignedRt == null) { alignedSd = null; return; }
            try
            {
                Vector2 want = slot.position;
                if (Check(alignedSd, alignedRt, alignedCam, want, "after LateUpdate")) Align(alignedRt, alignedCam, want);
            }
            catch (System.Exception e)
            {
                alignedSd = null;
                Plugin.Log.LogWarning($"HUD: damage diagram pre-render check failed: {e.Message}");
            }
        }

        /// <summary>Bottom-left of the diagram on screen (min x, min y over its corners: handles any flip).</summary>
        private Vector2 ScreenCorner(RectTransform rt, Camera cam)
        {
            rt.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (Vector3 c in corners)
            {
                Vector2 s = RectTransformUtility.WorldToScreenPoint(cam, c);
                min = Vector2.Min(min, s);
                max = Vector2.Max(max, s);
            }
            return min;
        }

        /// <summary>Move the anchor so the diagram's bottom-left sits on want. False if it can't be placed.</summary>
        private bool Align(RectTransform rt, Camera cam, Vector2 want)
        {
            var parent = anchor.parent as RectTransform;
            if (parent == null) return false;
            Vector2 have = ScreenCorner(rt, cam);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, want, cam, out Vector2 a)
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, have, cam, out Vector2 b))
                return false;
            Vector2 d = a - b;
            if (d.sqrMagnitude > 0.01f) anchor.localPosition += new Vector3(d.x, d.y, 0f);
            lastSetPos = anchor.localPosition;
            return true;
        }

        /// <summary>
        /// True if the diagram is out of place (more than 20 screen px from its slot) or the slot itself jumped.
        /// Logs what changed, at most twice a second and 30 times a session.
        /// </summary>
        private bool Check(StatusDisplay sd, RectTransform rt, Camera cam, Vector2 want, string when)
        {
            Vector2 have = ScreenCorner(rt, cam);
            bool off = (have - want).sqrMagnitude > 400f;
            bool slotJumped = (want - lastWant).sqrMagnitude > 400f;
            if (!off && !slotJumped) return false;
            if (logsLeft > 0 && Time.unscaledTime >= nextLogTime)
            {
                logsLeft--;
                nextLogTime = Time.unscaledTime + 0.5f;
                Transform sdt = sd.transform;
                Plugin.Log.LogWarning(
                    $"HUD: damage diagram out of place ({when}), frame {Time.frameCount}: at {have:F0}, slot {want:F0} (last slot {lastWant:F0}), screen {Screen.width}x{Screen.height}. " +
                    $"Anchor '{anchor.name}' local {anchor.localPosition:F0} (we left {lastSetPos:F0}), parent '{(anchor.parent != null ? anchor.parent.name : "-")}'. " +
                    $"Diagram parent '{(sdt.parent != null ? sdt.parent.name : "-")}', local {sdt.localPosition:F0}, scale {sdt.localScale:F2}, active {sd.gameObject.activeInHierarchy}. " +
                    $"Background local {rt.localPosition:F0}, size {rt.rect.size:F0}, scale {rt.localScale:F2}. NOWT canvas scale {(HudCanvas.Rect != null ? HudCanvas.Rect.localScale.x : 0f):F3}.");
            }
            return off;
        }

        /// <summary>
        /// The game shows the diagram after a hit and fades it out over displayTimer (10 s at full,
        /// alpha = timer * 0.1), then disables the component. Holding the timer at 10 keeps it fully
        /// shown; damaged parts keep their own alpha (1 - condition), as in the game's fresh display.
        /// </summary>
        private static void KeepVisible(StatusDisplay sd)
        {
            if (!Plugin.Cfg.HudDamageAlwaysOn.Value || sd == null) return;
            try
            {
                if (TimerRef(sd) < 10f) TimerRef(sd) = 10f;
                if (!sd.enabled) sd.enabled = true;
            }
            catch { /* field renamed in an update: leave the game's behaviour */ }
        }

        public void Restore()
        {
            if (!moved) return;
            moved = false;
            if (anchor != null) anchor.localPosition = origPos;
        }
    }
}
