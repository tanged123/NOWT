using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// The aces of both sides beside the spectator band: the same line as under the minimap in flight
    /// (<see cref="AcesHud"/>), in the band's look, at the bottom right. Shows only while an ace is up. Where the screen
    /// is too narrow for it beside the band, it stands on the band's right end.
    /// </summary>
    internal sealed class AcesLine
    {
        private const float W = 352, H = 44, Pad = 12, Gap = 14, Edge = 14;
        private const float HalfW = (W - 2 * Pad - Gap) / 2f, BarY = 32, BarH = 3, BarGap = 4;

        private readonly RectTransform root;
        private readonly Half ours, theirs;

        public AcesLine(Transform layer)
        {
            root = Ui.Rect("Aces", layer);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, 0f);
            root.sizeDelta = new Vector2(W, H);
            Transform panel = SS.NBox(root, "Panel", 0, 0, W, H, out _, 10f).transform;
            ours = new Half(panel, Pad);
            theirs = new Half(panel, Pad + HalfW + Gap);
            root.gameObject.SetActive(false);
        }

        /// <summary>bandW and bandTop: the band's width, centred on the screen, and its top edge.</summary>
        public void Update(float bandW, float bandTop)
        {
            bool show = Plugin.Cfg.HudRestyleAces.Value && NowtCore.Cfg.AcesHighIntegration.Value && AcesWatch.Update();
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;
            float beside = (HudCanvas.Rect.rect.width - bandW) / 2f;
            bool fits = beside >= W + 2 * Edge;
            root.anchoredPosition = fits ? new Vector2(-Edge, Edge) : new Vector2(-Mathf.Max(beside, Edge), bandTop + 8f);
            ours.Show(AcesWatch.Ours, AcesWatch.HasSide ? Ui.HudInk : S.White);
            theirs.Show(AcesWatch.Theirs, AcesWatch.HasSide ? Ui.HudHostile : S.White);
        }

        public void Hide()
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }

        private sealed class Half
        {
            private readonly RectTransform root;
            private readonly TextMeshProUGUI label, reading;
            private readonly List<(Image back, Image fill)> bars = new List<(Image, Image)>();

            public Half(Transform parent, float x)
            {
                root = HudB.Box(parent, "Side", x, 0, HalfW, H);
                label = HangarScreen.Cut(root, "Label", Fc.Wide, 10, S.Dim, 0, 4, HalfW - 46, 26);
                label.characterSpacing = 3f;
                reading = S.Label(root, "Reading", Fc.TextMedium, 17, S.White, HalfW - 46, 4, 46, 26, 0f, TextAlignmentOptions.MidlineRight);
            }

            public void Show(AcesWatch.Side side, Color color)
            {
                Ui.SetText(label, side.Label);
                Ui.SetText(reading, side.Reading);
                reading.color = side.Up > 0 ? color : S.Dim;
                int count = Mathf.Max(1, side.Bars.Count);
                float w = (HalfW - BarGap * (count - 1)) / count;
                while (bars.Count < count)
                    bars.Add((MenuKit.Box(root, "Bar", 0, BarY, 1, BarH, HudB.WithAlpha(S.White, 0.16f)), MenuKit.Box(root, "Fill", 0, BarY, 1, BarH, S.White)));
                for (int i = 0; i < bars.Count; i++)
                {
                    (Image back, Image fill) = bars[i];
                    bool use = i < count;
                    if (back.gameObject.activeSelf != use) { back.gameObject.SetActive(use); fill.gameObject.SetActive(use); }
                    if (!use) continue;
                    (float health, bool left) = i < side.Bars.Count ? side.Bars[i] : (0f, false);
                    MenuKit.Move(back.rectTransform, i * (w + BarGap), BarY, w, BarH);
                    MenuKit.Move(fill.rectTransform, i * (w + BarGap), BarY, w * health, BarH);
                    fill.color = HudB.WithAlpha(color, left ? 0.4f : 1f);
                }
            }
        }
    }
}
