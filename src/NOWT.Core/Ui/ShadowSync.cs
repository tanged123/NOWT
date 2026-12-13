using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// Keeps a drop-shadow label (see Ui.DropShadow) in step with its source label every frame.
    /// Synced from Core's LateUpdate hooks after every module has placed its labels (<see cref="SyncAll"/>). A
    /// LateUpdate of its own could run before the HUD moves the label, leaving the shadow a frame behind
    /// on moving text (it looked like a wobbling double edge).
    /// </summary>
    internal class ShadowSync : MonoBehaviour
    {
        private const float Alpha = 0.75f; // the open HUD has no panels behind its text, so the shadow carries legibility
        private static readonly Vector2 Offset = new Vector2(1f, -2f);
        private static readonly List<ShadowSync> all = new List<ShadowSync>();

        private TextMeshProUGUI src, dst;
        private RectTransform srt, drt;

        public void Init(TextMeshProUGUI source, TextMeshProUGUI shadow)
        {
            src = source; dst = shadow;
            srt = source.rectTransform; drt = shadow.rectTransform;
            all.Add(this);
            Sync();
        }

        /// <summary>Called from Core's LateUpdate hooks, after the HUD layers have placed their labels.</summary>
        public static void SyncAll()
        {
            for (int i = all.Count - 1; i >= 0; i--)
            {
                ShadowSync s = all[i];
                if (s == null) { all.RemoveAt(i); continue; } // destroyed with its HUD
                if (!s.isActiveAndEnabled) continue;
                try { s.Sync(); }
                catch (System.Exception e)
                {
                    all.RemoveAt(i);
                    NowtCore.Log.LogWarning($"HUD: shadow sync failed: {e.Message}");
                }
            }
        }

        private void OnDestroy() => all.Remove(this);

        private void Sync()
        {
            if (src == null) { Destroy(gameObject); return; }
            bool on = src.isActiveAndEnabled && src.alpha > 0.01f && !string.IsNullOrEmpty(src.text);
            if (dst.enabled != on) dst.enabled = on;
            if (!on) return;

            if (dst.text != src.text) dst.text = src.text;
            if (dst.fontSize != src.fontSize) dst.fontSize = src.fontSize;
            if (dst.enableAutoSizing != src.enableAutoSizing) dst.enableAutoSizing = src.enableAutoSizing;
            if (dst.fontStyle != src.fontStyle) dst.fontStyle = src.fontStyle;
            if (dst.alignment != src.alignment) dst.alignment = src.alignment;
            if (dst.characterSpacing != src.characterSpacing) dst.characterSpacing = src.characterSpacing;
            if (dst.enableWordWrapping != src.enableWordWrapping) dst.enableWordWrapping = src.enableWordWrapping;
            if (dst.overflowMode != src.overflowMode) dst.overflowMode = src.overflowMode;
            if (dst.margin != src.margin) dst.margin = src.margin;

            Color c = new Color(0f, 0f, 0f, Alpha * src.color.a);
            if (dst.color != c) dst.color = c;

            drt.anchorMin = srt.anchorMin; drt.anchorMax = srt.anchorMax; drt.pivot = srt.pivot;
            drt.sizeDelta = srt.sizeDelta;
            drt.anchoredPosition = srt.anchoredPosition + Offset;
            drt.localScale = srt.localScale; drt.localRotation = srt.localRotation;
        }
    }
}
