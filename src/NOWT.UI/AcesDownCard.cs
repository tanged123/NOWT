using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// "Squadron destroyed" card third of <see cref="AcesThreatRestyle"/>: NO Aces High keeps its own drawing (and its
    /// clock) whenever NOWT doesn't show the card.
    /// </summary>
    [HarmonyPatch]
    internal static class AcesDownRestyle
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = AccessTools.TypeByName("NOAcesHigh.SquadronDown");
            target = t != null ? AccessTools.Method(t, "OnGUI") : null;
            return target != null && AcesHud.Look() && AcesDownCard.Look();
        }

        private static MethodBase TargetMethod() => target;

        [HarmonyPriority(Priority.First)]
        private static bool Prefix() => !AcesHud.Restyling;
    }

    /// <summary>
    /// NO Aces High's card for a squadron you wiped out, in style B: centred between the game messages and the
    /// crosshair instead of a large stamp over the sight. The squadron's emblem, then beside it an inverse
    /// "SQUADRON DESTROYED", its name, its unit, the time it took and the aces that were yours, and a line per medal
    /// earned. Reads the card NO Aces High has up (SquadronDown's fields) and keeps its timing: 8 s, faded at both ends.
    /// </summary>
    internal class AcesDownCard
    {
        private const float Y = 322, W = 1200, H = 160, Length = 8f, FadeIn = 0.4f, FadeOut = 0.8f;
        private const float EmblemSize = 96, Gap = 20;

        private static bool looked, ok;
        private static FieldInfo fEnc, fStart, fTime, fAces, fMedals;
        private static FieldInfo eName, eUnit, eTitle, eEmblem;
        private static MethodInfo frameAt;

        internal static bool Look()
        {
            if (looked) return ok;
            looked = true;
            Type down = AccessTools.TypeByName("NOAcesHigh.SquadronDown");
            Type enc = AccessTools.TypeByName("NOAcesHigh.ActiveEncounter");
            Type emblem = AccessTools.TypeByName("NOAcesHigh.Emblem");
            if (down != null && enc != null && emblem != null)
            {
                fEnc = AccessTools.Field(down, "_enc");
                fStart = AccessTools.Field(down, "_start");
                fTime = AccessTools.Field(down, "_time");
                fAces = AccessTools.Field(down, "_aces");
                fMedals = AccessTools.Field(down, "_medals");
                eName = AccessTools.Field(enc, "SquadronName");
                eUnit = AccessTools.Field(enc, "Unit");
                eTitle = AccessTools.Field(enc, "Title");
                eEmblem = AccessTools.Field(enc, "Emblem");
                frameAt = AccessTools.Method(emblem, "FrameAt");
                ok = fEnc != null && fStart != null && fTime != null && fAces != null && fMedals != null
                     && eName != null && eUnit != null && eTitle != null && eEmblem != null && frameAt != null;
            }
            if (!ok) Plugin.Log.LogWarning("NO Aces High's squadron down card can't be read: it keeps its own look.");
            return ok;
        }

        /// <summary>Stops the card's clock for this frame: while the big map is open, it waits instead of covering the map.</summary>
        internal static void Hold()
        {
            if (ok && AcesHud.Restyling && fEnc.GetValue(null) != null)
                fStart.SetValue(null, (float)fStart.GetValue(null) + Time.unscaledDeltaTime);
        }

        private readonly RectTransform root, body;
        private readonly CanvasGroup group;
        private readonly RawImage emblem;
        private readonly HudB.Tag head;
        private readonly TextMeshProUGUI name, unit, result, medals;
        private object shown;
        private int layoutFrames;

        public AcesDownCard(Transform parent)
        {
            root = HudB.ScreenBox(parent, "AcesDown", (1920f - W) / 2f, Y, W, H);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            body = HudB.Box(root, "Body", 0, 0, W, H);
            emblem = Ui.Rect("Emblem", body).gameObject.AddComponent<RawImage>();
            emblem.raycastTarget = false;
            head = new HudB.Tag(body, "Head", 15, TextAlignmentOptions.Midline);
            HudB.At(head.Rect, 0, 0, 10, 22);
            name = Line("Name", 26);
            unit = Line("Unit", 14);
            result = Line("Result", 15);
            medals = Line("Medals", 15);
            root.gameObject.SetActive(false);
        }

        private TextMeshProUGUI Line(string n, float size)
        {
            var t = HudB.LabelAt(body, n, size, 0, 0, W);
            t.enableWordWrapping = false;
            t.richText = false;
            return t;
        }

        public void Update()
        {
            if (!ok) return;
            object enc = AcesHud.Restyling ? fEnc.GetValue(null) : null;
            float t = enc != null ? Time.unscaledTime - (float)fStart.GetValue(null) : -1f;
            if (t > Length) { fEnc.SetValue(null, null); enc = null; } // over: as its own drawing would
            bool show = enc != null && t >= 0f;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) { shown = null; return; }

            if (shown != enc) { shown = enc; layoutFrames = 2; } // twice: text first measured while hidden can come out too narrow
            if (layoutFrames > 0) { layoutFrames--; Layout(enc); }
            // Under the game messages: a stack of long lines can reach past the card's usual place.
            root.anchoredPosition = new Vector2(root.anchoredPosition.x, -Mathf.Max(Y, GameMessages.Bottom + Gap));
            group.alpha = Mathf.Clamp01(t / FadeIn) * Mathf.Clamp01((Length - t) / FadeOut);
        }

        private void Layout(object enc)
        {
            object em = eEmblem.GetValue(enc);
            var pic = em != null ? frameAt.Invoke(em, new object[] { 0f }) as Texture2D : null;
            emblem.texture = pic;
            emblem.gameObject.SetActive(pic != null);
            float x = 0f;
            if (pic != null)
            {
                float k = EmblemSize / Mathf.Max(1f, Mathf.Max(pic.width, pic.height));
                HudB.At(emblem.rectTransform, 0, 0, pic.width * k, pic.height * k);
                x = pic.width * k + Gap;
            }

            float y = 0f, w = head.Set("SQUADRON DESTROYED", true);
            HudB.At(head.Rect, x, y, w, 22);
            y += 28;
            string u = eUnit.GetValue(enc) as string;
            if (string.IsNullOrEmpty(u)) u = eTitle.GetValue(enc) as string;
            Put(name, eName.GetValue(enc) as string, x, ref y, ref w);
            Put(unit, u, x, ref y, ref w);
            var parts = new List<string>();
            foreach (FieldInfo f in new[] { fTime, fAces })
                if (f.GetValue(null) is string s && s.Length > 0) parts.Add(s.Replace("  ", " "));
            Put(result, string.Join("  \u00B7  ", parts), x, ref y, ref w);
            var won = fMedals.GetValue(null) as List<string>;
            Put(medals, won != null && won.Count > 0 ? "MEDAL  " + string.Join("  \u00B7  ", won) : "", x, ref y, ref w);
            body.anchoredPosition = new Vector2((W - x - w) / 2f, 0f); // centred as one piece
        }

        /// <summary>A line at (x, y), or none for an empty text; moves y below it and widens w to it.</summary>
        private static void Put(TextMeshProUGUI t, string text, float x, ref float y, ref float w)
        {
            bool use = !string.IsNullOrEmpty(text);
            t.gameObject.SetActive(use);
            if (!use) return;
            t.text = text.ToUpperInvariant();
            float h = t.fontSize * 1.4f;
            float tw = t.GetPreferredValues(t.text).x;
            HudB.At(t.rectTransform, x, y, tw + 4f, h);
            w = Mathf.Max(w, tw);
            y += h;
        }
    }
}
