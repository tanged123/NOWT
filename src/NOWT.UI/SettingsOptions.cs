using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The settings' options: the groups of the open tab in a column, the picked group's options beside it, one line each.
    /// What an option does shows beside the panel while the mouse is on it.
    /// </summary>
    internal static partial class SettingsScreen
    {
        private const float OptW = 900f, OptionsW = ListX + OptW + Pad;
        private const float TextX = 18f, CtlW = 368f, CtlX = OptW - 12f - CtlW, CtlH = 44f; // the controls stand in a column at the right
        private const float TrackW = 230f, ValueW = CtlW - TrackW - 12f, SegW = 84f;
        private const float HsvX = 32f, HsvW = CtlW - HsvX - 80f, HsvPitch = 36f, SwatchW = 76f;
        private const float HintW = 560f, KeySize = 27f;

        private class OptRow
        {
            public RectTransform rt, toggle, slider, select, entry, color, sTrack, key;
            public Image bg, line, sFill, sThumb, swatch;
            public TextMeshProUGUI label, desc, value, keyText, selText, btnText, offT, onT;
            public Neon offN, onN, keyNeon, prevN, nextN, btnNeon, removeN, profileN;
            public Hit offHit, onHit, sliderHit, keyHit, prevHit, nextHit, btnHit, removeHit, profileHit;
            public Image btn;
            public TMP_InputField field;
            public readonly Mini[] hsv = new Mini[3];
            public Opt opt;
        }
        private class Mini { public RectTransform track; public Image fill, thumb; public TextMeshProUGUI value; public Hit hit; }

        private static readonly List<RailRow> groupRows = new List<RailRow>();
        private static readonly List<OptRow> optRows = new List<OptRow>();
        private static RectTransform optPanel, optRule, railContent, optRowsRoot, hintBox;
        private static ScrollRect railScroll, optScroll;
        private static TextMeshProUGUI optTitle, optNote, hintText;
        private static HangarScreen.SBtn bindingsB;
        private static Opt armed, hinted;
        private static float armedUntil;
        private static readonly Dictionary<Opt, Vector3> hsvCache = new Dictionary<Opt, Vector3>();

        private static void ScrollTop()
        {
            if (optScroll == null) return;
            optScroll.StopMovement();
            optRowsRoot.anchoredPosition = Vector2.zero;
        }

        private static void BuildOptionsPage(Transform t)
        {
            optPanel = Panel(t, "Options", Edge, PanelY, OptionsW, 200f);
            optRule = MenuKit.Box(optPanel, "Rule", RailW, Pad, 2f, 10f, S.Line).rectTransform;
            railScroll = Scroller(optPanel, "Groups", 0, Pad, RailW - Pad, 100f, out railContent); // long with many mods
            bindingsB = H.MakeBtn(optPanel, "KeyBindings", Pad, 0, ButtonH, "KEY BINDINGS ›", false, () => SetPage(Page.Bindings), w: RailIn, size: Compact.Caption, spacing: 0.04f);
            optTitle = H.Cut(optPanel, "Title", Fc.Wide, 22f, S.White, ListX, Pad, OptW, HeadingH);
            H.ShrinkToFit(optTitle, 15f);
            optNote = S.Label(optPanel, "Note", Fc.Text, 26f, S.Dim, ListX, 0, OptW, HeadingH, 0f, TextAlignmentOptions.TopLeft);
            optNote.enableWordWrapping = true;
            optScroll = Scroller(optPanel, "Rows", ListX, 0, OptW, 100f, out optRowsRoot);

            hintBox = H.SBox(t, "Hint", Edge + OptionsW + Gap, 0, HintW, 100f);
            hintText = S.Label(hintBox, "Text", Fc.Text, 26f, S.Body, Pad, Gap, HintW - 2f * Pad, 10f, 0f, TextAlignmentOptions.TopLeft);
            hintText.enableWordWrapping = true;
            hintBox.gameObject.SetActive(false);
        }

        // ----- a row -----

        private static TextMeshProUGUI Caps(Transform p, string name, float x, float w, float h, string text = "")
        {
            TextMeshProUGUI l = H.Cut(p, name, Fc.Wide, Compact.Caption, S.White, x, 0, w, h, TextAlignmentOptions.Center);
            H.ShrinkToFit(l, 11f);
            l.text = text;
            return l;
        }

        /// <summary>A key's name: in the narrow face, as "LEFT SHIFT + KEYPAD MULTIPLY" has to fit.</summary>
        private static TextMeshProUGUI KeyName(Transform p, float w, float h)
        {
            TextMeshProUGUI l = H.Cut(p, "Key", Fc.Text, KeySize, S.White, 8f, 0, w - 16f, h, TextAlignmentOptions.Center);
            H.ShrinkToFit(l, 18f);
            return l;
        }

        /// <summary>An outlined button of a row, with its word.</summary>
        private static Image RowButton(Transform p, string name, float x, float w, string text, Action click, out Neon neon, out Hit hit, out TextMeshProUGUI label)
        {
            Image bg = NBtn(p, name, x, 0, w, CtlH, out neon);
            label = Caps(bg.transform, "Text", 8f, w - 16f, CtlH, text);
            hit = MenuKit.Hit(bg, click);
            return bg;
        }

        private static Image Arrow(Transform p, string name, float x, bool left, Action click, out Neon neon, out Hit hit)
        {
            Image bg = NBtn(p, name, x, 0, CtlH, CtlH, out neon, true);
            LineMark.Chevron(bg.transform, CtlH / 2f, CtlH / 2f, S.Gold, left);
            hit = MenuKit.Hit(bg, click);
            return bg;
        }

        private static OptRow MakeOptRow(Transform parent)
        {
            var r = new OptRow();
            r.bg = MenuKit.Box(parent, "Row", 0, 0, OptW, RowH, Color.clear);
            r.rt = r.bg.rectTransform;
            r.label = S.Label(r.rt, "Label", Fc.Text, Reading, S.White, TextX, 0, 100f, RowH);
            r.label.enableWordWrapping = true;
            r.desc = S.Label(r.rt, "Desc", Fc.Text, 26f, S.Dim, TextX, 0, 100f, 10f, 0f, TextAlignmentOptions.TopLeft);
            r.desc.enableWordWrapping = true;
            r.line = MenuKit.Box(r.rt, "Line", 0, 0, OptW, 2f, S.Line);

            r.toggle = MenuKit.TL(r.rt, "Toggle", OptW - 12f - 2f * SegW, 0, 2f * SegW, CtlH);
            RowButton(r.toggle, "Off", 0, SegW, "OFF", () => Switch(r, false), out r.offN, out r.offHit, out r.offT);
            RowButton(r.toggle, "On", SegW, SegW, "ON", () => Switch(r, true), out r.onN, out r.onHit, out r.onT);

            r.slider = MenuKit.TL(r.rt, "Slider", CtlX, 0, CtlW, CtlH);
            r.sliderHit = MakeSlider(r.slider, 0, 0, TrackW, CtlH, out r.sTrack, out r.sFill, out r.sThumb);
            r.sliderHit.drag = e => SlideTo(r, e);
            r.value = H.Cut(r.slider, "Value", Fc.Text, Reading, S.White, TrackW + 12f, 0, ValueW, CtlH, TextAlignmentOptions.MidlineRight);
            H.ShrinkToFit(r.value, 18f);

            r.key = RowButton(r.rt, "Key", CtlX, CtlW, "", () => { if (r.opt != null) { listenHit = r.keyHit; ListenOpt(r.opt); } },
                out r.keyNeon, out r.keyHit, out _).rectTransform;
            r.keyText = KeyName(r.key, CtlW, CtlH);

            r.select = MenuKit.TL(r.rt, "Select", CtlX, 0, CtlW, CtlH);
            Arrow(r.select, "Prev", 0, true, () => Cycle(r, -1), out r.prevN, out r.prevHit);
            Image mid = MenuKit.Box(r.select, "Mid", CtlH, 0, CtlW - 2f * CtlH, CtlH, Color.clear);
            r.selText = H.Cut(mid.transform, "Text", Fc.Text, Reading, S.White, 8f, 0, CtlW - 2f * CtlH - 16f, CtlH, TextAlignmentOptions.Center);
            H.ShrinkToFit(r.selText, 18f);
            MenuKit.Hit(mid, () => Cycle(r, 1));
            Arrow(r.select, "Next", CtlW - CtlH, false, () => Cycle(r, 1), out r.nextN, out r.nextHit);

            r.btn = RowButton(r.rt, "Button", CtlX, CtlW, "", () => Press(r), out r.btnNeon, out r.btnHit, out r.btnText);

            r.entry = MenuKit.TL(r.rt, "Entry", CtlX, 0, CtlW, CtlH); // a player on a block list
            const float half = (CtlW - TileGap) / 2f;
            RowButton(r.entry, "Profile", 0, half, "PROFILE", () => r.opt?.Profile?.Invoke(), out r.profileN, out r.profileHit, out _);
            RowButton(r.entry, "Remove", half + TileGap, half, "REMOVE", () => Press(r), out r.removeN, out r.removeHit, out TextMeshProUGUI remove);
            remove.color = S.Red;

            // a name, a number or a colour's hex
            r.field = H.SearchField(r.rt, "Field", CtlX, 0, CtlW, CtlH, "", 28f, magnifier: false);
            r.field.onEndEdit.AddListener(s => FieldDone(r, s));

            // colour: a swatch, the hex field and hue / saturation / value sliders, 0-255 like the game's
            r.color = MenuKit.TL(r.rt, "Color", CtlX, 0, CtlW, CtlH + TileGap + 3f * HsvPitch);
            r.swatch = MenuKit.Box(r.color, "Swatch", 0, 0, SwatchW, CtlH, Color.white);
            MenuKit.Frame(r.swatch.transform, MenuKit.A(S.White, 0.3f));
            for (int i = 0; i < 3; i++)
            {
                float y = CtlH + TileGap + i * HsvPitch;
                S.Label(r.color, "N", Fc.Text, 24f, S.Dim, 0, y, HsvX, HsvPitch).text = "HSV".Substring(i, 1);
                var m = new Mini();
                m.hit = MakeSlider(r.color, HsvX, y, HsvW, HsvPitch, out m.track, out m.fill, out m.thumb);
                m.value = S.Label(r.color, "Value", Fc.Text, 26f, S.White, CtlW - 70f, y, 70f, HsvPitch, 0f, TextAlignmentOptions.MidlineRight);
                int c = i;
                m.hit.drag = e => SlideHsv(r, m, c, e);
                r.hsv[i] = m;
            }
            return r;
        }

        private const float ThumbW = 12f, ThumbH = 26f;

        /// <summary>A track with a gold part and a grip; the whole height takes the mouse.</summary>
        private static Hit MakeSlider(Transform p, float x, float y, float w, float h, out RectTransform track, out Image fill, out Image thumb)
        {
            Image area = MenuKit.Box(p, "Slider", x, y, w, h, Color.clear);
            track = area.rectTransform;
            MenuKit.Box(track, "Track", 0, h / 2f - 2f, w, 4f, S.Edge);
            fill = MenuKit.Box(track, "Fill", 0, h / 2f - 3f, 0, 6f, S.Gold);
            thumb = MenuKit.Box(track, "Thumb", 0, (h - ThumbH) / 2f, ThumbW, ThumbH, S.Gold);
            return MenuKit.Hit(area, null);
        }

        private static void PaintSlider(RectTransform track, Image fill, Image thumb, Hit hit, float part, bool enabled)
        {
            float w = track.sizeDelta.x;
            fill.rectTransform.sizeDelta = new Vector2(w * part, 6f);
            thumb.rectTransform.anchoredPosition = new Vector2(w * part - ThumbW / 2f, thumb.rectTransform.anchoredPosition.y);
            thumb.color = !enabled ? S.Faint : hit.hover ? Neon.GoldCore : S.Gold;
            fill.color = enabled ? S.Gold : S.Faint;
        }

        private static void Switch(OptRow r, bool on)
        {
            if (r.opt == null || (bool)Value(r.opt) == on) return;
            Stage(r.opt, on);
            Changed();
        }

        private static void SlideTo(OptRow r, PointerEventData e)
        {
            Opt o = r.opt;
            if (o == null || !o.On || !RectTransformUtility.ScreenPointToLocalPointInRectangle(r.sTrack, e.position, e.pressEventCamera, out Vector2 p)) return;
            Rect rect = r.sTrack.rect;
            float f = Mathf.Clamp01((p.x - rect.xMin) / rect.width);
            float v = Mathf.Lerp(o.Min, o.Max, f);
            if (o.Step > 0) v = Mathf.Round((v - o.Min) / o.Step) * o.Step + o.Min;
            v = Mathf.Clamp(v, o.Min, o.Max);
            v = (float)Math.Round(v, 4);
            if (staged.TryGetValue(o, out object old) && old is float of && Mathf.Approximately(of, v)) return;
            Stage(o, v);
        }

        private static void Cycle(OptRow r, int d)
        {
            Opt o = r.opt;
            if (o == null || o.Options == null || o.Options.Length == 0) return;
            int v = ((int)Value(o) + d + o.Options.Length) % o.Options.Length;
            Stage(o, v);
            Changed();
        }

        private static void Press(OptRow r)
        {
            Opt o = r.opt;
            if (o == null || !o.On) return;
            if (o.Kind == Kind.Entry) { o.Remove?.Invoke(); return; }
            if (o.Twice && armed != o) { armed = o; armedUntil = Time.unscaledTime + 4f; return; }
            armed = null;
            try { o.Click?.Invoke(); }
            catch (Exception e) { Plugin.Log.LogWarning($"{o.Label}: {e}"); Say("THAT DIDN'T WORK · SEE THE LOG"); }
            layoutDirty = true;
        }

        private static void FieldDone(OptRow r, string s)
        {
            Opt o = r.opt;
            if (o == null || !o.On) return;
            if (o.Kind == Kind.Text)
            {
                s = (s ?? "").Trim();
                if ((s.Length > 0 || o.AllowEmpty) && s != (Value(o) as string ?? "")) { try { o.Commit?.Invoke(s); } catch (Exception e) { Plugin.Log.LogWarning($"{o.Label}: {e}"); } }
                layoutDirty = true;
                return;
            }
            if (o.Kind == Kind.Color)
            {
                string hex = (s ?? "").Trim().TrimStart('#');
                if (ColorUtility.TryParseHtmlString("#" + hex, out Color c) && (hex.Length == 6 || hex.Length == 8))
                {
                    if (hex.Length == 6) c.a = ((Color)Value(o)).a;
                    hsvCache.Remove(o);
                    Stage(o, c);
                    Changed();
                }
            }
        }

        private static Vector3 Hsv(Opt o)
        {
            if (hsvCache.TryGetValue(o, out Vector3 v)) return v;
            Color.RGBToHSV((Color)Value(o), out float h, out float s, out float b);
            return new Vector3(h, s, b);
        }

        private static void SlideHsv(OptRow r, Mini m, int comp, PointerEventData e)
        {
            Opt o = r.opt;
            if (o != null && !o.On) { Say("BUILT-IN THEME · PRESS NEW THEME TO EDIT A COPY"); return; }
            if (o == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(m.track, e.position, e.pressEventCamera, out Vector2 p)) return;
            Rect rect = m.track.rect;
            float f = Mathf.Round(Mathf.Clamp01((p.x - rect.xMin) / rect.width) * 255f) / 255f;
            Vector3 hsv = Hsv(o);
            hsv[comp] = f;
            hsvCache[o] = hsv;
            Color c = Color.HSVToRGB(hsv.x, hsv.y, hsv.z);
            c.a = ((Color)Value(o)).a;
            Stage(o, c);
        }

        // ----- layout -----

        private static void LayoutOptions()
        {
            LayoutSettingsTabs();
            foreach (Tab tb in tabs) tb.on = tb.id.HasValue && tb.id.Value == tab;
            float rail = LayOutGroups(), list = LayOutRows();
            float bottom = Mathf.Max(rail, list);
            optPanel.sizeDelta = new Vector2(OptionsW, bottom + Pad);
            optRule.sizeDelta = new Vector2(2f, bottom - Pad);
            hinted = null; // the rows have moved
            hintBox.gameObject.SetActive(false);
        }

        /// <summary>The tab's groups; the Controls tab has the way to the key bindings under them. Returns the column's bottom.</summary>
        private static float LayOutGroups()
        {
            while (groupRows.Count < groups.Count)
            {
                int i = groupRows.Count;
                groupRows.Add(new RailRow(railContent, "Group", RailW - Pad, () => PickGroup(i)));
            }
            for (int i = 0; i < groupRows.Count; i++)
            {
                RailRow row = groupRows[i];
                bool use = i < groups.Count;
                row.rt.gameObject.SetActive(use);
                if (!use) continue;
                row.rt.anchoredPosition = new Vector2(row.rt.anchoredPosition.x, -i * RailRow.Height);
                row.name.text = groups[i].Label;
                bool conflicts = IsConflictsGroup(i);
                row.Number = conflicts ? conflictKeys : groups[i].Opts.Count(o => o.Kind != Kind.Note && o.Kind != Kind.Heading);
                row.alarm = conflicts && conflictKeys > 0;
            }
            bool controls = tab == STab.Controls;
            bindingsB.rt.gameObject.SetActive(controls);
            float under = controls ? Gap + ButtonH : 0f, h = groups.Count * RailRow.Height;
            railContent.sizeDelta = new Vector2(RailW - Pad, h);
            float view = PanelFit.Height(h, Lowest - Pad - under);
            MoveScroller(railScroll, 0, Pad, RailW - Pad, view);
            bindingsB.rt.anchoredPosition = new Vector2(Pad, -(Pad + view + Gap));
            return Pad + view + under;
        }

        private static void PickGroup(int i)
        {
            KeyCapture.Cancel();
            armed = null;
            groupIndex = i;
            layoutDirty = true;
            ScrollTop();
        }

        /// <summary>The picked group's name, note and options. Returns their bottom.</summary>
        private static float LayOutRows()
        {
            Group grp = groups.Count > 0 ? groups[Mathf.Clamp(groupIndex, 0, groups.Count - 1)] : null;
            optTitle.text = (grp?.Label ?? TabLabels[(int)tab]).ToUpperInvariant();
            string note = grp?.Note ?? "";
            optNote.text = note;
            float noteH = note.Length > 0 ? Mathf.Ceil(MenuKit.Height(optNote, note, OptW)) : 0f;
            MenuKit.Move(optNote.rectTransform, ListX, Pad + HeadingH, OptW, noteH);
            float top = Pad + HeadingH + noteH + Gap;

            int n = grp?.Opts.Count ?? 0;
            while (optRows.Count < n) optRows.Add(MakeOptRow(optRowsRoot));
            float y = 0;
            for (int i = 0; i < optRows.Count; i++)
            {
                OptRow r = optRows[i];
                r.opt = i < n ? grp.Opts[i] : null;
                r.rt.gameObject.SetActive(r.opt != null);
                if (r.opt != null) y += LayoutRow(r, r.opt, y);
            }
            optRowsRoot.sizeDelta = new Vector2(OptW, y);
            float view = PanelFit.Height(y, Lowest - top);
            MoveScroller(optScroll, ListX, top, OptW, view);
            optRowsRoot.anchoredPosition = new Vector2(0, Mathf.Clamp(optRowsRoot.anchoredPosition.y, 0f, Mathf.Max(0f, y - view)));
            return top + view;
        }

        private static bool ShowsDesc(Opt o) => o.DescInView || o.Kind == Kind.Note || o.Kind == Kind.Entry;

        /// <summary>Place one option row at y; returns its height. A name that is too long takes a second line.</summary>
        private static float LayoutRow(OptRow r, Opt o, float y)
        {
            bool heading = o.Kind == Kind.Heading, note = o.Kind == Kind.Note;
            string name = o.Label ?? "", desc = ShowsDesc(o) ? o.Desc ?? "" : "";
            float x = o.Indent ? TextX + 28f : TextX, w = (heading || note ? OptW - 12f : CtlX - 24f) - x;
            r.label.fontSize = heading ? 26f : Reading;
            r.label.text = name;
            float nameH = name.Length > 0 ? Mathf.Ceil(MenuKit.Height(r.label, name, w)) : 0f;
            r.desc.text = desc;
            r.desc.color = note ? S.Body : S.Dim;
            float descH = desc.Length > 0 ? Mathf.Ceil(MenuKit.Height(r.desc, desc, w)) : 0f;
            float text = nameH + descH, h = Mathf.Max(RowH, text + 8f);
            if (o.Kind == Kind.Color) h = Mathf.Max(h, r.color.sizeDelta.y + 2f * TileGap);
            float ty = o.Kind == Kind.Color ? TileGap : heading ? h - text - 4f : (h - text) / 2f;
            MenuKit.Move(r.label.rectTransform, x, ty, w, nameH);
            MenuKit.Move(r.desc.rectTransform, x, ty + nameH, w, descH);
            MenuKit.Move(r.rt, 0, y, OptW, h);
            r.line.rectTransform.anchoredPosition = new Vector2(0, -(h - 2f));

            float cy = o.Kind == Kind.Color ? TileGap : (h - CtlH) / 2f;
            Show(r.toggle, o.Kind == Kind.Toggle, cy);
            Show(r.slider, o.Kind == Kind.Slider, cy);
            Show(r.key, o.Kind == Kind.Key, cy);
            Show(r.select, o.Kind == Kind.Select, cy);
            Show(r.btn.rectTransform, o.Kind == Kind.Button, cy);
            Show(r.entry, o.Kind == Kind.Entry, cy);
            Show(r.color, o.Kind == Kind.Color, cy);
            var field = (RectTransform)r.field.transform;
            Show(field, o.Kind == Kind.Text || o.Kind == Kind.Color, cy);
            float fx = o.Kind == Kind.Color ? SwatchW + TileGap : 0f;
            MenuKit.Move(field, CtlX + fx, cy, CtlW - fx, CtlH);
            r.field.interactable = o.On;
            if (o.Kind == Kind.Text && !r.field.isFocused) r.field.SetTextWithoutNotify(Value(o) as string ?? "");
            return h;
        }

        private static void Show(RectTransform control, bool on, float y)
        {
            control.gameObject.SetActive(on);
            control.anchoredPosition = new Vector2(control.anchoredPosition.x, -y);
        }

        // ----- paint -----

        private static void PaintOptions()
        {
            for (int i = 0; i < groupRows.Count && i < groups.Count; i++) groupRows[i].Paint(i == groupIndex);
            H.Paint(bindingsB, true);
            Vector2 mouse = Input.mousePosition;
            bool inList = RectTransformUtility.RectangleContainsScreenPoint(optScroll.viewport, mouse);
            OptRow at = null;
            foreach (OptRow r in optRows)
            {
                if (r.opt == null) continue;
                bool here = inList && r.opt.Kind != Kind.Heading && r.opt.Kind != Kind.Note && RectTransformUtility.RectangleContainsScreenPoint(r.rt, mouse);
                r.bg.color = here ? S.Hover : Color.clear;
                if (here) at = r;
                PaintRow(r, r.opt);
            }
            ShowHint(at);
        }

        /// <summary>What the option under the mouse does, beside the panel at its height.</summary>
        private static void ShowHint(OptRow r)
        {
            Opt o = r != null && !ShowsDesc(r.opt) && !string.IsNullOrWhiteSpace(r.opt.Desc) ? r.opt : null;
            if (o != hinted)
            {
                hinted = o;
                hintBox.gameObject.SetActive(o != null);
                if (o != null)
                {
                    hintText.text = o.Desc;
                    float h = Mathf.Ceil(MenuKit.Height(hintText, o.Desc, HintW - 2f * Pad));
                    hintText.rectTransform.sizeDelta = new Vector2(HintW - 2f * Pad, h);
                    hintBox.sizeDelta = new Vector2(HintW, h + 2f * Gap);
                }
            }
            if (o == null) return;
            float y = PanelY - optScroll.viewport.anchoredPosition.y - optRowsRoot.anchoredPosition.y - r.rt.anchoredPosition.y;
            hintBox.anchoredPosition = new Vector2(hintBox.anchoredPosition.x, -Mathf.Clamp(y, PanelY, Mathf.Max(PanelY, GoY - Gap - hintBox.sizeDelta.y)));
        }

        private static void PaintRow(OptRow r, Opt o)
        {
            bool en = o.On;
            r.label.color = o.Kind == Kind.Heading ? S.Gold : en ? S.White : S.Faint;
            switch (o.Kind)
            {
                case Kind.Button:
                {
                    bool arm = armed == o;
                    Ui.SetText(r.btnText, arm ? "PRESS AGAIN" : (o.BtnText ?? o.Label).ToUpperInvariant());
                    r.btnText.color = !en ? S.Faint : o.Twice ? S.Red : S.White;
                    PaintNeon(r.btnNeon, false, r.btnHit.hover, en, o.Twice ? S.Red : (Color?)null);
                    if (arm) r.btnNeon.SetFill(MenuKit.A(S.Red, 0.25f));
                    break;
                }
                case Kind.Entry:
                    PaintNeon(r.removeN, false, r.removeHit.hover, true, S.Red);
                    PaintNeon(r.profileN, false, r.profileHit.hover);
                    break;
                case Kind.Color:
                    PaintColor(r, o, en);
                    break;
                case Kind.Text:
                    r.field.textComponent.color = en ? S.White : S.Faint;
                    break;
                case Kind.Toggle:
                {
                    bool v = (bool)Value(o);
                    PaintNeon(r.offN, !v, r.offHit.hover, en);
                    PaintNeon(r.onN, v, r.onHit.hover, en);
                    r.offT.color = !en ? S.Faint : !v ? S.Gold : r.offHit.hover ? S.White : S.Dim;
                    r.onT.color = !en ? S.Faint : v ? S.Gold : r.onHit.hover ? S.White : S.Dim;
                    break;
                }
                case Kind.Slider:
                {
                    float v = Convert.ToSingle(Value(o));
                    PaintSlider(r.sTrack, r.sFill, r.sThumb, r.sliderHit, o.Max > o.Min ? Mathf.Clamp01((v - o.Min) / (o.Max - o.Min)) : 0f, en);
                    Ui.SetText(r.value, o.Fmt != null ? o.Fmt(v) : v.ToString("F" + o.Dec) + o.Unit);
                    break;
                }
                case Kind.Key:
                {
                    bool listening = KeyCapture.Active && listeningOpt == o;
                    string keyName = o.Row != null ? o.Row.Slots.ElementAtOrDefault((o as KeyOpt)?.Slot ?? 0)?.Text : CfgKeyText(Value(o));
                    string txt = listening ? "PRESS A KEY…" : keyName ?? "—";
                    if (r.keyText.text != txt)
                    {
                        r.keyText.fontSize = r.keyText.fontSizeMax = KeySize; // it is measured at the latter
                        r.keyText.text = txt;
                        float w = Mathf.Clamp(Mathf.Ceil(S.Width(r.keyText)) + 36f, 2f * SegW, CtlW);
                        r.key.sizeDelta = new Vector2(w, CtlH);
                        r.key.anchoredPosition = new Vector2(OptW - 12f - w, r.key.anchoredPosition.y);
                        r.keyText.rectTransform.sizeDelta = new Vector2(w - 16f, CtlH);
                    }
                    r.keyText.color = listening ? S.Gold : keyName != null && en ? S.White : S.Dim;
                    PaintNeon(r.keyNeon, listening, r.keyHit.hover, en);
                    break;
                }
                case Kind.Select:
                {
                    int v = (int)Value(o);
                    Ui.SetText(r.selText, o.Options != null && v >= 0 && v < o.Options.Length ? o.Options[v] : v.ToString());
                    r.selText.color = en ? S.White : S.Faint;
                    PaintNeon(r.prevN, true, r.prevHit.hover, en);
                    PaintNeon(r.nextN, true, r.nextHit.hover, en);
                    break;
                }
            }
        }

        private static void PaintColor(OptRow r, Opt o, bool en)
        {
            var c = (Color)Value(o);
            r.swatch.color = new Color(c.r, c.g, c.b);
            string hex = "#" + ColorUtility.ToHtmlStringRGB(c);
            if (!r.field.isFocused && r.field.text != hex) r.field.SetTextWithoutNotify(hex);
            r.field.textComponent.color = en ? S.White : S.Faint;
            Vector3 hsv = Hsv(o);
            for (int i = 0; i < 3; i++)
            {
                Mini m = r.hsv[i];
                PaintSlider(m.track, m.fill, m.thumb, m.hit, hsv[i], en);
                Ui.SetText(m.value, Mathf.RoundToInt(hsv[i] * 255f).ToString());
            }
        }
    }
}
