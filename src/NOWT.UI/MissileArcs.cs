using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Thin arcs around your aircraft in the outside view, one toward each missile the missile warning knows is aimed at
    /// you: the top is ahead of the view, the bottom behind it. Faint while the missile is far, longer and brighter as it
    /// comes (MissileArcMath). The colour is the danger (MissileDanger), the letters beside it the sort of missile: IR for
    /// a heat seeker, RDR for a radar missile. One that gave up on you has no arc. The idea is Ace Combat's, by way of UI Plus (deworadityapanji-ai, MIT).
    /// </summary>
    internal class MissileArcs
    {
        private const int MaxShown = 6;
        private const float Radius = 240f, KindRadius = 262f; // the letters stand just outside the arc

        private readonly Arc[] arcs = new Arc[MaxShown];
        private readonly TextMeshProUGUI[] kinds = new TextMeshProUGUI[MaxShown];

        public MissileArcs(Transform parent)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < MaxShown; i++)
            {
                RectTransform rt = Ui.Place(Ui.Rect("MissileArc" + i, parent), mid, mid, Vector2.zero, Vector2.zero);
                arcs[i] = rt.gameObject.AddComponent<Arc>();
                arcs[i].raycastTarget = false;
                rt.gameObject.SetActive(false);
                kinds[i] = HudB.Label(parent, "MissileKind" + i, 17f, TextAlignmentOptions.Center);
                Ui.Place(kinds[i].rectTransform, mid, mid, Vector2.zero, new Vector2(60f, 22f));
                HudB.Shadowed(kinds[i]);
                kinds[i].gameObject.SetActive(false);
            }
        }

        public void Hide() => HideFrom(0);

        private void HideFrom(int first)
        {
            for (int i = first; i < MaxShown; i++)
            {
                if (arcs[i].gameObject.activeSelf) arcs[i].gameObject.SetActive(false);
                if (kinds[i].gameObject.activeSelf) kinds[i].gameObject.SetActive(false);
            }
        }

        public void Update(Aircraft ac)
        {
            Camera cam = SceneSingleton<CameraStateManager>.i?.mainCamera;
            MissileWarning warning = ac.GetMissileWarningSystem();
            if (!Plugin.Cfg.HudMissileArcs.Value || !ChaseMarkersPatch.FlatOverride || cam == null || warning?.knownMissiles == null
                || !HudCanvas.WorldToCanvas(cam, ac.transform.position, out Vector2 centre)) // looking away from the aircraft
            {
                Hide();
                return;
            }
            Vector3 view = cam.transform.forward;
            float yaw = Mathf.Atan2(view.x, view.z) * Mathf.Rad2Deg;
            int n = 0;
            foreach (Missile m in warning.knownMissiles)
            {
                if (n == MaxShown) break;
                if (m == null || m.disabled) continue;
                Vector3 to = m.GlobalPosition() - ac.GlobalPosition();
                float distance = to.magnitude, close = MissileArcMath.Closeness(distance);
                float bearing = MissileArcMath.Bearing(to.x, to.z, yaw);
                TextMeshProUGUI kind = kinds[n];
                Arc arc = arcs[n++];
                if (!arc.gameObject.activeSelf) arc.gameObject.SetActive(true);
                arc.rectTransform.anchoredPosition = centre;
                arc.rectTransform.localEulerAngles = new Vector3(0f, 0f, -bearing);
                arc.Set(MissileArcMath.Span(close), MissileArcMath.Width(close));
                Color c = HudB.WithAlpha(MissileDanger.Colour(distance), MissileArcMath.Alpha(close));
                if (arc.color != c) arc.color = c;
                if (!kind.gameObject.activeSelf) kind.gameObject.SetActive(true);
                Ui.SetText(kind, KindOf(m));
                float a = bearing * Mathf.Deg2Rad;
                kind.rectTransform.anchoredPosition = centre + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * KindRadius;
                if (kind.color != c) kind.color = c;
            }
            HideFrom(n);
        }

        private static string KindOf(Missile m)
        {
            try { return MissileThreatMath.KindTag(m.GetSeekerType()); }
            catch { return MissileThreatMath.KindTag(""); } // no seeker
        }

        /// <summary>A piece of a circle around its own middle, at the top, with soft edges and ends that fade out.</summary>
        private sealed class Arc : MaskableGraphic
        {
            private const int Steps = 32;
            private const float Soft = 1f; // the edge's fade, in HUD pixels
            private float span, width;

            public void Set(float newSpan, float newWidth)
            {
                // A new mesh only for a change you could see.
                if (Mathf.Abs(newSpan - span) < 0.25f && Mathf.Abs(newWidth - width) < 0.05f) return;
                span = newSpan;
                width = newWidth;
                SetVerticesDirty();
            }

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                for (int i = 0; i <= Steps; i++)
                {
                    float along = 2f * i / Steps - 1f, fade = MissileArcMath.Fade(along);
                    float a = along * span / 2f * Mathf.Deg2Rad, half = width / 2f * (0.45f + 0.55f * fade);
                    Vector2 outward = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                    Color solid = HudB.WithAlpha(color, color.a * fade), clear = HudB.WithAlpha(color, 0f);
                    vh.AddVert(outward * (Radius - half - Soft), clear, Vector2.zero);
                    vh.AddVert(outward * (Radius - half), solid, Vector2.zero);
                    vh.AddVert(outward * (Radius + half), solid, Vector2.zero);
                    vh.AddVert(outward * (Radius + half + Soft), clear, Vector2.zero);
                    if (i == 0) continue;
                    int b = i * 4, p = b - 4;
                    for (int k = 0; k < 3; k++)
                    {
                        vh.AddTriangle(p + k, p + k + 1, b + k + 1);
                        vh.AddTriangle(p + k, b + k + 1, b + k);
                    }
                }
            }
        }
    }
}
