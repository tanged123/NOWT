using System;
using System.Collections.Generic;
using NuclearOption.MissionEditorScripts;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>How often the editor saves by itself, and how many of those saves it keeps and for how long: the game's three settings.</summary>
    internal sealed class EditorSavingPage : EditorPage
    {
        private const float W = 880f, In = W - 2f * Pad, ThumbW = 14f, LineH = HeadingH + ButtonH + Gap;

        private sealed class Line
        {
            public int least, most;
            public Func<int> get;
            public Action<int> set;
            public Func<int, string> say;
            public TextMeshProUGUI value;
            public RectTransform track;
            public Image fill, thumb;
            public Hit hit;
        }

        private readonly List<Line> lines = new List<Line>();

        public override string Name => "Settings";

        public override void Build(RectTransform t)
        {
            lines.Clear();
            MissionAutoSaveSettings s = MissionAutoSaveSettings.GetOrLoad();
            RectTransform box = Panel(t, "Saving", Edge, PanelY, W, Pad + 3f * LineH + Pad - Gap);
            Add(box, "Autosave every", 1, 60, () => Mathf.RoundToInt(s.IntervalMinutes), v => s.IntervalMinutes = v, v => v == 1 ? "1 minute" : v + " minutes");
            Add(box, "Autosaves kept for each mission", 1, 20, () => s.MaxAutoSaves, v => s.MaxAutoSaves = v, v => v == 1 ? "1 save" : v + " saves");
            Add(box, "Autosaves are deleted after", 1, 365, () => s.RetentionDays, v => s.RetentionDays = v, v => v == 1 ? "1 day" : v + " days");
        }

        private void Add(RectTransform box, string what, int least, int most, Func<int> get, Action<int> set, Func<int, string> say)
        {
            float y = Pad - 12f + lines.Count * LineH;
            var l = new Line { least = least, most = most, get = get, say = say };
            l.set = v => { if (v == get()) return; set(v); MissionAutoSaveSettings.GetOrLoad().Save(); };
            S.Label(box, "What", Fc.Text, Reading, S.Body, Pad, y, In - 240f, HeadingH).text = what;
            l.value = S.Label(box, "Value", Fc.TextMedium, Reading, S.White, Pad + In - 240f, y, 240f, HeadingH, 0f, TextAlignmentOptions.MidlineRight);
            Image area = MenuKit.Box(box, "Slide", Pad, y + HeadingH, In, ButtonH, Color.clear);
            l.track = area.rectTransform;
            MenuKit.Box(l.track, "Track", 0, ButtonH / 2f - 2f, In, 4f, S.Edge);
            l.fill = MenuKit.Box(l.track, "Fill", 0, ButtonH / 2f - 3f, 0, 6f, S.White);
            l.thumb = MenuKit.Box(l.track, "Thumb", 0, ButtonH / 2f - 14f, ThumbW, 28f, S.White);
            l.hit = MenuKit.Hit(area, null);
            l.hit.drag = e => Drag(l, e);
            lines.Add(l);
        }

        private static void Drag(Line l, PointerEventData e)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(l.track, e.position, e.pressEventCamera, out Vector2 p)) return;
            l.set(Mathf.RoundToInt(Mathf.Lerp(l.least, l.most, (p.x - l.track.rect.xMin) / l.track.rect.width)));
        }

        public override void Draw()
        {
            foreach (Line l in lines)
            {
                int v = l.get();
                float at = Mathf.InverseLerp(l.least, l.most, v);
                l.fill.rectTransform.sizeDelta = new Vector2(In * at, 6f);
                l.thumb.rectTransform.anchoredPosition = new Vector2((In - ThumbW) * at, l.thumb.rectTransform.anchoredPosition.y);
                l.thumb.color = l.hit.hover ? S.White : S.Body;
                Ui.SetText(l.value, l.say(v));
            }
        }
    }
}
