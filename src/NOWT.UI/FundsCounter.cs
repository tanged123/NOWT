using System;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Funds, GTA style (design artboard CFunds, placed on "C · Full HUD"): the whole amount with commas,
    /// "$ 12,040,000", no card behind it, soft drop shadows. Top of the screen, right of the target camera.
    /// A change shows as a tag under it (green "+$360,000" in, orange "-$180,000" out): it fades in, holds,
    /// then slides up into the counter and fades; the number pops (a quick zoom from its left edge; the $
    /// stays still) and counts to the new total in the tag's colour, then settles white.
    /// Changes that land while a tag is still waiting add up into it.
    /// Shown only with "Funds In Flight" = Counter. With Receipt (the default) it stays hidden and hands each
    /// change, with the game's confirmed new balance, to the status messages (<see cref="ActionLog.NoteFunds"/>).
    /// </summary>
    internal class FundsCounter
    {
        // Design positions, 1920x1080 reference px: counter line 190x48 at (1387, 20), tag 56px below its top.
        private const float X = 1387, Y = 20, W = 190, H = 48, TagTop = 56, TagH = 32, Pad = 14;
        private const float FadeIn = 0.15f, RiseAt = 0.9f, Rise = 0.35f, RiseBy = 44f;
        private const float PopUp = 0.12f, PopDown = 0.22f, PopScale = 1.12f, CountTime = 0.6f;

        private static readonly Color DollarColor = Ui.Green; // the same green as money coming in

        private readonly RectTransform root;
        private readonly TextMeshProUGUI dollar, value, tag;
        private readonly RectTransform tagRt;

        private bool have;
        private double last, shown, tagSum, countFrom, countTo;
        private float tagStart = -100f, countStart = -100f;
        private bool tagCounted = true;

        public FundsCounter(Transform parent)
        {
            Vector2 tl = new Vector2(0, 1);
            // Right of the top-centre target camera: pinned to the top centre so it stays beside it on any screen width.
            root = Ui.PlaceDesign(Ui.Rect("Funds", parent), new Vector2(0.5f, 1), new Vector2(0, 1), X, Y, W, H + TagTop + TagH);

            // Tag first, so it slides up under the counter.
            tag = Ui.Label(root, "Change", 22, Ui.Green, TextAlignmentOptions.MidlineLeft, bold: true);
            tag.overflowMode = TextOverflowModes.Overflow;
            tagRt = Ui.Place(tag.rectTransform, tl, tl, new Vector2(Pad, -TagTop), new Vector2(W - Pad, TagH));
            Ui.DropShadow(tag);

            dollar = Ui.Label(root, "Dollar", 26, DollarColor, TextAlignmentOptions.MidlineLeft, bold: true);
            dollar.overflowMode = TextOverflowModes.Overflow;
            dollar.text = "$";
            Ui.Place(dollar.rectTransform, tl, tl, new Vector2(Pad, 0), new Vector2(18, H));
            Ui.DropShadow(dollar);

            value = Ui.Label(root, "Value", 30, Ui.CText, TextAlignmentOptions.MidlineLeft, bold: true);
            value.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(value.rectTransform, tl, new Vector2(0, 0.5f), new Vector2(Pad + 19, -H / 2f), new Vector2(W - Pad - 19, H)); // pops from its left edge
            Ui.DropShadow(value);

            tag.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
        }

        private static string Fmt(double dollars) => Math.Round(Math.Abs(dollars)).ToString("N0", CultureInfo.InvariantCulture);

        public void Update()
        {
            NuclearOption.Networking.Player player = null;
            bool on = Plugin.Cfg.HudFunds.Value && GameManager.GetLocalPlayer(out player) && player != null;
            bool counter = on && Plugin.Cfg.FundsInFlight.Value == FundsDisplay.Counter;
            if (root.gameObject.activeSelf != counter) root.gameObject.SetActive(counter);
            if (!on) { have = false; return; }

            float now = Time.time;
            double actual = Math.Round((double)player.Allocation * 1e6); // the game keeps money in millions
            if (have && Math.Abs(actual - last) >= 1.0) ActionLog.NoteFunds(actual);
            if (!counter) { have = true; last = shown = actual; tagCounted = true; tagStart = countStart = -100f; return; }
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
            if (tag.gameObject.activeSelf != tagOn) tag.gameObject.SetActive(tagOn);
            Color tc = tagSum >= 0 ? Ui.Green : Ui.Orange;
            if (tagOn)
            {
                Ui.SetText(tag, (tagSum >= 0 ? "+$" : "-$") + Fmt(tagSum));
                float a = Mathf.Clamp01(tAge / FadeIn), y = 0f;
                if (tAge > RiseAt)
                {
                    float p = Mathf.Clamp01((tAge - RiseAt) / Rise);
                    y = RiseBy * p * p;
                    a = 1f - p;
                }
                tc.a = a;
                tag.color = tc;
                tagRt.anchoredPosition = new Vector2(Pad, -TagTop + y);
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
            Color vc = Ui.CText;
            if (countStart > 0f)
            {
                float c = now - countStart;
                if (c < PopUp) scale = 1f + (PopScale - 1f) * c / PopUp;
                else if (c < PopUp + PopDown) scale = PopScale - (PopScale - 1f) * (c - PopUp) / PopDown;
                float k = Mathf.Clamp01(c / CountTime);
                float eased = 1f - (1f - k) * (1f - k) * (1f - k);
                shown = countFrom + (countTo - countFrom) * eased;
                if (k >= 1f && c >= PopUp + PopDown) { shown = countTo; countStart = -100f; }
                else vc = countTo >= countFrom ? Ui.Green : Ui.Orange;
            }
            else if (tagCounted) shown = last; // idle: always the real amount

            Ui.SetText(value, (shown < 0 ? "-" : "") + Fmt(shown));
            if (value.color != vc) value.color = vc;
            Vector3 s = new Vector3(scale, scale, 1f);
            if (value.rectTransform.localScale != s) value.rectTransform.localScale = s;
        }
    }
}
