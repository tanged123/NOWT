using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// War Thunder-style hit markers around the aim ring (design canvas: "C · Hit markers"):
    /// • 20 spikes in four groups of 5, one group on each diagonal, 12° apart; the top, bottom and sides stay clear.
    /// • Each spike is a slightly tapered wedge pointing in at the ring: 3.5px wide outside, 1.5px at the ring end,
    ///   white at "Hit Marker Opacity" (40%), no outline. Length and gap follow the ring (design: 20px long,
    ///   5px out, on a 124px ring).
    /// • Each gun hit lights one more spike in every group at once, clockwise; the 6th hit clears the set and
    ///   starts again from one, so a long burst loops 1 to 5. A new spike fades in over 80ms.
    /// • A missile hit pops all 5 in every group at once (they fade in together).
    /// • No hit for 0.5s: the whole marker fades out over 0.3s and the count resets.
    /// Gun hits come from the game's CombatHUD.DisplayHit, which it calls only for the local aircraft's bullets.
    /// Missile hits: the game sends every client the detonation (Missile RpcDetonate) with the target unit
    /// when it went off within 200m of it. It counts when it is our missile, armed, and it struck the target
    /// or went off within 6x the cube root of its yield of the target's outer radius (the game's blast
    /// reaches 20x that; damage falls off with the cube of the distance).
    /// </summary>
    internal class HitMarkers
    {
        private const int Groups = 4, Steps = 5;
        private const float Spread = 12f;                     // degrees between spikes in a group
        private const float WideW = 3.5f, TipW = 1.5f, Pad = 2f;
        private const float LenPerR = 20f / 62f, GapPerR = 5f / 62f;
        private const float FadeIn = 0.08f, Hold = 0.5f, FadeOut = 0.3f;

        // Shared by every instance: hits arrive from a Harmony patch.
        private static int count;
        private static float lastHit = -100f;
        private static readonly float[] stepOn = new float[Steps];

        private readonly RectTransform root;
        private readonly Image[,] spikes = new Image[Steps, Groups];
        private Sprite sprite;

        public HitMarkers(RectTransform parent)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f);
            root = Ui.Place(Ui.Rect("HitMarkers", parent), mid, mid, Vector2.zero, Vector2.zero);
            for (int k = 0; k < Steps; k++)
            for (int g = 0; g < Groups; g++)
            {
                Image im = spikes[k, g] = Ui.Image(root, "Spike" + k + "_" + g, Color.clear);
                im.raycastTarget = false;
            }
            root.gameObject.SetActive(false);
        }

        public static void OnHit()
        {
            float now = Time.time;
            if (now - lastHit >= Hold + FadeOut) count = 0; // the last marker had gone: start a new set
            count = count % Steps + 1;
            if (count == 1) for (int k = 0; k < Steps; k++) stepOn[k] = -100f;
            stepOn[count - 1] = now;
            lastHit = now;
        }

        public static void OnMissileHit()
        {
            float now = Time.time;
            count = Steps;
            for (int k = 0; k < Steps; k++) stepOn[k] = now;
            lastHit = now;
        }

        /// <summary>Bake the spike and lay the spikes out around a ring of radius r (reference px, line width ringLine).</summary>
        public void Layout(float aaPx, float r, float ringLine)
        {
            float len = r * LenPerR, r0 = r + ringLine / 2f + r * GapPerR;
            SpriteBaker.Free(sprite);
            // Along +x from the narrow end (x = 0) to the wide end (x = len).
            sprite = SpriteBaker.Bake(aaPx, -Pad, -WideW / 2f - Pad, len + 2f * Pad, WideW + 2f * Pad, (x, y) =>
            {
                float hw = TipW / 2f + (WideW - TipW) / 2f * Mathf.Clamp01(x / len);
                return Mathf.Max(Mathf.Abs(y) - hw, Mathf.Max(-x, x - len));
            }, 1f, 0f, 0f);
            Vector2 size = new Vector2(len + 2f * Pad, WideW + 2f * Pad);
            Vector2 pivot = new Vector2(Pad / size.x, 0.5f);
            Vector2 mid = new Vector2(0.5f, 0.5f);
            float[] centres = { 45f, 135f, 225f, 315f };
            for (int k = 0; k < Steps; k++)
            for (int g = 0; g < Groups; g++)
            {
                float a = centres[g] + (2 - k) * Spread; // step 0 is the most anticlockwise, so they light clockwise
                Vector2 dir = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
                Image im = spikes[k, g];
                im.sprite = sprite;
                Ui.Place(im.rectTransform, mid, pivot, dir * r0, size);
                im.rectTransform.localRotation = Quaternion.Euler(0, 0, a);
            }
        }

        public void Update(bool show)
        {
            float now = Time.time, t = now - lastHit;
            show &= Plugin.Cfg.ShowHitMarkers.Value && count > 0 && t < Hold + FadeOut;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;
            float group = t < Hold ? 1f : 1f - (t - Hold) / FadeOut;
            float op = Mathf.Clamp01(Plugin.Cfg.HitMarkerOpacity.Value) * Mathf.Clamp01(group);
            for (int k = 0; k < Steps; k++)
            {
                float a = k < count ? op * Mathf.Clamp01((now - stepOn[k]) / FadeIn) : 0f;
                for (int g = 0; g < Groups; g++)
                {
                    Image im = spikes[k, g];
                    if (im.color.a != a) im.color = new Color(Ui.HudInk.r, Ui.HudInk.g, Ui.HudInk.b, a);
                }
            }
        }
    }

    /// <summary>A missile's detonation, on every client. The method name is generated by the netcode, so it is looked up.</summary>
    [HarmonyPatch]
    internal static class MissileHitPatch
    {
        private const float HitRangePerCbrtYield = 6f;

        private static bool Prepare()
        {
            if (TargetMethod() != null) return true;
            Plugin.Log.LogWarning("Hit markers: can't find the missile detonation handler; missile hits won't show.");
            return false;
        }

        private static MethodBase TargetMethod()
        {
            foreach (MethodInfo m in AccessTools.GetDeclaredMethods(typeof(Missile)))
                if (m.Name.StartsWith("UserCode_RpcDetonate")) return m;
            return null;
        }

        private static void Prefix(Missile __instance, object[] __args)
        {
            try
            {
                if (__args == null || __args.Length < 5) return;
                Unit target = __args[0] as Unit;
                if (target == null || !(__args[2] is Vector3 pos) || !(__args[3] is bool armed) || !armed) return;
                bool hitArmor = __args[4] is bool b && b;
                Unit owner = __instance.owner;
                if (owner == null && !__instance.ownerID.TryGetUnit(out owner)) return;
                if (!GameManager.IsLocalAircraft(owner) || target == owner) return;
                // With a target unit, pos is in its local space.
                float miss = Vector3.Distance(target.transform.TransformPoint(pos), target.transform.position) - target.maxRadius;
                float reach = HitRangePerCbrtYield * Mathf.Pow(Mathf.Max(__instance.GetYield(), 1f), 1f / 3f);
                if (hitArmor || miss <= reach) HitMarkers.OnMissileHit();
            }
            catch (System.Exception e) { Plugin.Log.LogWarning($"Hit markers: missile hit check failed: {e.Message}"); }
        }
    }

    /// <summary>The game calls this for each of the local aircraft's bullets that hits a unit.</summary>
    [HarmonyPatch]
    internal static class HitMarkerPatch
    {
        // 0.35: with the 3D HUD on the game reports hits to PhysicalHMDCenter instead of CombatHUD.
        private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CombatHUD), nameof(CombatHUD.DisplayHit));
            yield return AccessTools.Method(typeof(NuclearOption.PhysicalHUD.PhysicalHMDCenter), nameof(NuclearOption.PhysicalHUD.PhysicalHMDCenter.DisplayHit));
        }

        private static void Prefix(Unit hitUnit)
        {
            if (hitUnit != null && Plugin.On) HitMarkers.OnHit();
        }
    }
}
