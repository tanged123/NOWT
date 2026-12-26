using System;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Funds in style B (board "Flight HUD · B Collimated"): "$12,040,000", right-aligned, 18px, at (1387, 30), right of
    /// the kill camera; it moves left when the missile radar's header line needs the room. A change shows as a line under it ("+$360,000" in, "-$180,000" out, inverse): it fades in,
    /// holds, then slides up into the counter and fades; the number pops (a quick zoom from its right edge) and
    /// counts to the new total.
    /// Changes that land while a tag is still waiting add up into it.
    /// </summary>
    internal class FundsCounter
    {
        // Board positions, 1920x1080 reference px: counter line 200x26 at (1387, 30), change line 28px below its top.
        private const float X = 1387, Y = 30, W = 200, H = 26, TagTop = 28, TagH = 22;
        private const float FadeIn = 0.15f, RiseAt = 0.9f, Rise = 0.35f, RiseBy = 24f;
        private const float PopUp = 0.12f, PopDown = 0.22f, PopScale = 1.12f, CountTime = 0.6f;

        private const float HeaderGap = 16f, YieldStep = 20f; // room to the missile radar's header line

        private readonly RectTransform root;
        private readonly float homeX;
        private readonly TextMeshProUGUI value;
        private readonly HudB.Tag tag;
        private readonly CanvasGroup tagGroup;
        private readonly RectTransform tagRt;

        private bool have;
        private double last, shown, tagSum, countFrom, countTo;
        private float tagStart = -100f, countStart = -100f;
        private bool tagCounted = true;

        public FundsCounter(Transform parent)
        {
            Vector2 tr = new Vector2(1, 1);
            root = HudB.ScreenBox(parent, "Funds", X, Y, W, H + TagTop + TagH);
            homeX = root.anchoredPosition.x;
            HudPieces.Add(root);

            // Change line first, so it slides up under the counter.
            tag = new HudB.Tag(root, "Change", 16, TextAlignmentOptions.Midline);
            tagRt = Ui.Place(tag.Rect, tr, tr, new Vector2(6, -TagTop), new Vector2(10, TagH)); // text's right edge on the counter's
            tagGroup = tag.Back.gameObject.AddComponent<CanvasGroup>();

            value = HudB.Label(root, "Value", 18, TextAlignmentOptions.MidlineRight);
            Ui.Place(value.rectTransform, tr, tr, Vector2.zero, new Vector2(W, H));
            value.rectTransform.pivot = new Vector2(1f, 0.5f); // pops from its right edge
            value.rectTransform.anchoredPosition = new Vector2(0f, -H / 2f);

            tag.Rect.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
        }

        private static string Fmt(double dollars) => Math.Round(Math.Abs(dollars)).ToString("N0", CultureInfo.InvariantCulture);

        /// <summary>neighbourLeft: how far the missile radar's header line reaches from the screen's right edge.</summary>
        public void Update(float neighbourLeft)
        {
            NuclearOption.Networking.Player player = null;
            bool on = Plugin.Cfg.HudFunds.Value && GameManager.GetLocalPlayer(out player) && player != null;
            if (root.gameObject.activeSelf != on) root.gameObject.SetActive(on);
            if (!on) { have = false; return; }

            float x = homeX - HudLayoutMath.YieldLeft(1920f - X - W, neighbourLeft, HeaderGap, YieldStep);
            if (!Mathf.Approximately(root.anchoredPosition.x, x)) root.anchoredPosition = new Vector2(x, root.anchoredPosition.y);

            float now = Time.time;
            double actual = Math.Round((double)player.Allocation * 1e6); // the game keeps money in millions
            if (!have)
            {
                have = true;
                last = shown = actual;
                tagStart = countStart = -100f;
                tagCounted = true;
            }

            if (Math.Abs(actual - last) >= 1.0)
            {
                double d = actual - last;
                last = actual;
                float age = now - tagStart;
                if (!tagCounted && age < RiseAt)
                {
                    tagSum += d;                                     // still waiting: add up
                    if (age > FadeIn) tagStart = now - FadeIn;       // and hold it a little longer
                }
                else
                {
                    if (countStart > 0f) { shown = countTo; countStart = -100f; } // finish a count in progress
                    tagSum = d;
                    tagStart = now;
                    tagCounted = false;
                }
            }

            // Tag: fade in, hold, slide up into the counter.
            float tAge = now - tagStart;
            bool tagOn = !tagCounted || tAge < RiseAt + Rise;
            if (tag.Rect.gameObject.activeSelf != tagOn) tag.Rect.gameObject.SetActive(tagOn);
            if (tagOn)
            {
                tag.Set((tagSum >= 0 ? "+$" : "-$") + Fmt(tagSum), tagSum < 0);
                float a = Mathf.Clamp01(tAge / FadeIn), y = 0f;
                if (tAge > RiseAt)
                {
                    float p = Mathf.Clamp01((tAge - RiseAt) / Rise);
                    y = RiseBy * p * p;
                    a = 1f - p;
                }
                tagGroup.alpha = a;
                tagRt.anchoredPosition = new Vector2(6, -TagTop + y);
            }

            // Once the tag has risen in: pop and count.
            if (!tagCounted && tAge >= RiseAt + Rise)
            {
                tagCounted = true;
                countFrom = shown;
                countTo = last;
                countStart = now;
            }

            float scale = 1f;
            if (countStart > 0f)
            {
                float c = now - countStart;
                if (c < PopUp) scale = 1f + (PopScale - 1f) * c / PopUp;
                else if (c < PopUp + PopDown) scale = PopScale - (PopScale - 1f) * (c - PopUp) / PopDown;
                float k = Mathf.Clamp01(c / CountTime);
                float eased = 1f - (1f - k) * (1f - k) * (1f - k);
                shown = countFrom + (countTo - countFrom) * eased;
                if (k >= 1f && c >= PopUp + PopDown) { shown = countTo; countStart = -100f; }
            }
            else if (tagCounted) shown = last; // idle: always the real amount

            Ui.SetText(value, (shown < 0 ? "-$" : "$") + Fmt(shown));
            Vector3 s = new Vector3(scale, scale, 1f);
            if (value.rectTransform.localScale != s) value.rectTransform.localScale = s;
        }
    }
}
