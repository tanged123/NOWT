using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.MissionEditorScripts.Buttons;
using NuclearOption.NodeGraph;
using NuclearOption.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Gives the game's mission editor NOWT's look: its windows stay the game's own, and only their plates, texts and
    /// colours change, by the rule in <see cref="EditorPaint"/>. This happens once when the editor comes up: to what is on
    /// the screen, and to the prefabs its windows and fields are made from, so that nothing has to be watched afterwards.
    /// Left as they are: icons, pictures, marks in the world, and the objective graph's nodes, whose colours mean something.
    /// The few places where the layout changes too are in <see cref="EditorLayout"/>, the unit list in <see cref="EditorUnitList"/>.
    /// </summary>
    internal static class EditorLook
    {
        private const float Multiplier = 1.5f; // a control's tint can only darken its plate, so its normal state is under the full one

        private static MissionEditor dressed;
        private static readonly HashSet<GameObject> prefabs = new HashSet<GameObject>(); // the ones changed, as long as they are loaded
        private static bool failed;

        /// <summary>The editor on the screen has the new look.</summary>
        public static bool On => dressed != null;

        public static void LateUpdate()
        {
            if (failed) return;
            MissionEditor editor = SceneSingleton<MissionEditor>.i;
            if (editor == null) return;
            if (editor == dressed) { EditorWater.LateUpdate(editor); return; }
            dressed = editor;
            try
            {
                prefabs.RemoveWhere(p => p == null);
                Dress(editor);
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Mission editor look error, the rest of it stays the game's: {e}");
            }
        }

        private static void Dress(MissionEditor editor)
        {
            GameObject top = editor.gameObject;
            var found = new List<GameObject>();
            Collect(top, found);
            int plates = Paint(top, false);
            EditorTidy.Apply(top);
            for (int i = 0; i < found.Count; i++) // grows: a window's prefab names the prefabs of its fields
            {
                Collect(found[i], found);
                plates += Paint(found[i], InPanel(found[i]));
                EditorTidy.Apply(found[i]);
            }
            EditorLayout.Apply(top.transform);
            EditorTools.Apply(top.transform);
            Plugin.Log.LogInfo($"Mission editor in NOWT's look: {plates} controls and plates, {found.Count} prefabs.");
        }

        /// <summary>Whether what a prefab makes stands on a panel already. All do but the window around them, the graph and the hints.</summary>
        private static bool InPanel(GameObject prefab) =>
            prefab.GetComponent<PanelScrollView>() == null && prefab.GetComponent<GraphEditor>() == null && prefab.GetComponent<HoverText>() == null;

        // ---------- what the editor makes its windows from ----------

        private static readonly Dictionary<Type, FieldInfo[]> fields = new Dictionary<Type, FieldInfo[]>();

        private static bool OfEditor(Type t) =>
            t.Namespace != null && (t.Namespace.StartsWith("NuclearOption.MissionEditorScripts") || t.Namespace == "NuclearOption.UI");

        /// <summary>The fields Unity fills in, the base classes' too.</summary>
        private static FieldInfo[] FieldsOf(Type type)
        {
            if (fields.TryGetValue(type, out FieldInfo[] known)) return known;
            var list = new List<FieldInfo>();
            for (Type t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(ScriptableObject) && t != typeof(object); t = t.BaseType)
                list.AddRange(t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(f => f.IsPublic || f.IsDefined(typeof(SerializeField), false)));
            return fields[type] = list.ToArray();
        }

        /// <summary>Adds the prefabs that the scripts on an object name and that aren't in the list yet.</summary>
        private static void Collect(GameObject from, List<GameObject> into)
        {
            foreach (MonoBehaviour m in from.GetComponentsInChildren<MonoBehaviour>(true))
                if (m != null && OfEditor(m.GetType())) CollectFields(m, into, 0);
        }

        private static void CollectFields(object owner, List<GameObject> into, int depth)
        {
            foreach (FieldInfo f in FieldsOf(owner.GetType()))
                if (!f.FieldType.IsPrimitive && f.FieldType != typeof(string)) CollectValue(f.GetValue(owner), into, depth);
        }

        private static void CollectValue(object value, List<GameObject> into, int depth)
        {
            switch (value)
            {
                case null: return;
                case GameObject go: Add(go, into); return;
                case Component c: if (c != null) Add(c.gameObject, into); return;
                case UIPrefabs set: if (set != null && depth < 3) CollectFields(set, into, depth + 1); return;
                case UnityEngine.Object _: return;
                case IList list when depth < 3: foreach (object o in list) CollectValue(o, into, depth + 1); return;
                default: if (depth < 3 && value.GetType().IsClass && OfEditor(value.GetType())) CollectFields(value, into, depth + 1); return;
            }
        }

        private static void Add(GameObject go, List<GameObject> into)
        {
            if (go == null || go.scene.IsValid()) return;
            go = go.transform.root.gameObject;
            if (go.transform is RectTransform && prefabs.Add(go)) into.Add(go);
        }

        // ---------- plates and texts ----------

        private static readonly Dictionary<Graphic, EditorPart> controls = new Dictionary<Graphic, EditorPart>();
        private static readonly HashSet<Graphic> marks = new HashSet<Graphic>();
        private static int painted;

        /// <summary>Gives everything under top the look; returns how many plates and controls changed.</summary>
        private static int Paint(GameObject top, bool onPanel)
        {
            controls.Clear();
            marks.Clear();
            painted = 0;
            foreach (Selectable s in top.GetComponentsInChildren<Selectable>(true)) Note(s);
            Walk(top.transform, EditorPart.None, onPanel, false);
            foreach (MonoBehaviour m in top.GetComponentsInChildren<MonoBehaviour>(true))
                if (m != null && OfEditor(m.GetType())) OwnColours(m);
            return painted;
        }

        private static EditorPart PartOf(Selectable s) =>
            s is Button ? EditorPart.Button : s is TMP_InputField || s is InputField ? EditorPart.Field
            : s is TMP_Dropdown || s is Dropdown ? EditorPart.Dropdown : s is Toggle ? EditorPart.Toggle
            : s is Slider ? EditorPart.Slider : s is Scrollbar ? EditorPart.ScrollBar : EditorPart.None;

        private static void Note(Selectable s)
        {
            if (s.targetGraphic != null) controls[s.targetGraphic] = PartOf(s);
            if (s is Toggle t && t.graphic != null) marks.Add(t.graphic);
            if (s is Slider slider && slider.fillRect != null && slider.fillRect.TryGetComponent(out Graphic fill)) marks.Add(fill);
            if (s.transition != Selectable.Transition.ColorTint) return;
            ColorBlock c = s.colors;
            float normal = 1f / Multiplier, hot = normal * S.ButtonHot.r / S.Button.r;
            c.normalColor = c.selectedColor = new Color(normal, normal, normal, normal);
            c.highlightedColor = new Color(hot, hot, hot, normal);
            c.pressedColor = new Color(normal * 0.8f, normal * 0.8f, normal * 0.8f, normal);
            c.disabledColor = new Color(normal, normal, normal, normal * 0.4f);
            c.colorMultiplier = Multiplier;
            s.colors = c;
        }

        private static void Walk(Transform t, EditorPart inside, bool onPanel, bool onGold)
        {
            if (t.GetComponent<GraphNode>() != null) return;
            // these open over a window or beside it, so they need a panel of their own
            if (t.GetComponent<ReferencePopup>() != null || t.GetComponent<InventoryInspector>() != null) onPanel = false;
            if (t.TryGetComponent(out Selectable s))
            {
                EditorPart part = PartOf(s);
                // the words beside a tick box aren't on a button
                if (part != EditorPart.None && !(part == EditorPart.Toggle && s.targetGraphic != null && s.targetGraphic.transform != t)) inside = part;
            }
            if (t.TryGetComponent(out Image image) && !t.TryGetComponent(out Mask _))
            {
                string sprite = image.sprite != null ? image.sprite.name : null;
                controls.TryGetValue(image, out EditorPart of);
                Color was = image.color;
                PlateLook look = EditorPaint.Plate(new EditorPlate
                {
                    sprite = sprite, r = was.r, g = was.g, b = was.b, a = was.a, of = of, inside = inside, onPanel = onPanel,
                    mark = marks.Contains(image), stretched = Stretched((RectTransform)t)
                });
                if (t.GetComponent<HoverText>() != null) look = PlateLook.Button; // a hint stands out from the panel under it
                if (look != PlateLook.Keep)
                {
                    image.sprite = null;
                    image.color = ColourOf(look);
                    painted++;
                }
                onPanel |= look == PlateLook.Panel;
                onGold |= look == PlateLook.Gold;
            }
            else if (t.TryGetComponent(out BetterBorder border) && (onPanel || inside != EditorPart.None) && !OnPicture(t))
            {
                // a field may have nothing but its frame, which then becomes its plate
                bool field = controls.TryGetValue(border, out EditorPart of) && of == EditorPart.Field;
                border.color = Color.clear;
                border.FillColor = field ? S.Field : Color.clear;
            }
            if (t.TryGetComponent(out TextMeshProUGUI text)) Write(text, inside, onGold);
            else if (t.TryGetComponent(out Text old)) old.color = ColourOf(EditorPaint.Text(old.color.r, old.color.g, old.color.b, old.fontSize, inside, false, onGold));
            if (t.TryGetComponent(out TMP_InputField input)) { input.caretColor = S.White; input.selectionColor = MenuKit.A(S.White, 0.25f); }
            if (t.GetComponent<Vector3DataField>() != null) // its three fields touched, which their frames hid
                foreach (HorizontalLayoutGroup row in t.GetComponentsInChildren<HorizontalLayoutGroup>(true))
                    if (row.spacing == 0f) row.spacing = 6f;
            foreach (Transform child in t) Walk(child, inside, onPanel, onGold);
        }

        /// <summary>A map's picture keeps its frame: it shows which one is picked.</summary>
        private static bool OnPicture(Transform t) =>
            t.parent != null && t.parent.TryGetComponent(out Image over) && over.sprite != null && !EditorPaint.IsPlate(over.sprite.name);

        private static bool Stretched(RectTransform t) => t.anchorMin == Vector2.zero && t.anchorMax == Vector2.one;

        private static void Write(TextMeshProUGUI text, EditorPart inside, bool onGold)
        {
            Color was = text.color;
            if (text.font != null && text.font.name.StartsWith("Material")) // its signs are icons
            {
                if (was.maxColorComponent < 0.5f || onGold) text.color = onGold ? S.Ink : S.Body;
                return;
            }
            bool heading = inside == EditorPart.None && EditorPaint.Heading(text.fontSize);
            S.SetFace(text, heading || inside == EditorPart.Button ? Fc.TextMedium : Fc.Text);
            bool placeholder = text.name.IndexOf("placeholder", StringComparison.OrdinalIgnoreCase) >= 0;
            text.color = ColourOf(EditorPaint.Text(was.r, was.g, was.b, text.fontSize, inside, placeholder, onGold));
            if (heading && text.transform.parent != null && text.transform.parent.GetComponent<VerticalLayoutGroup>() != null)
                text.horizontalAlignment = HorizontalAlignmentOptions.Left; // over what it names, as in NOWT's panels
            if (!text.enableAutoSizing) text.fontSize = EditorPaint.Size(text.fontSize, inside);
            if (onGold) text.fontStyle |= FontStyles.UpperCase;
        }

        private static Color ColourOf(PlateLook look)
        {
            switch (look)
            {
                case PlateLook.Panel: return S.Panel;
                case PlateLook.Button: return S.Button;
                case PlateLook.ButtonOn: return S.ButtonOn;
                case PlateLook.Field: return S.Field;
                case PlateLook.Gold: return S.Gold;
                case PlateLook.Knob: return S.Dim;
                default: return Color.clear;
            }
        }

        private static Color ColourOf(TextLook look)
        {
            switch (look)
            {
                case TextLook.White: return S.White;
                case TextLook.Dim: return S.Dim;
                case TextLook.Faint: return S.Faint;
                case TextLook.Red: return S.Red;
                case TextLook.Amber: return S.Amber;
                case TextLook.Ink: return S.Ink;
                default: return S.Body;
            }
        }

        // ---------- colours that the editor's scripts put on themselves ----------

        /// <summary>Script, field, colour. A name the game drops one day is passed over.</summary>
        private static readonly (Type type, string field, Color colour)[] own =
        {
            (typeof(HighlightButton), "_highlight", Color.clear), (typeof(HighlightButton), "_normal", Color.clear), // words, see EditorLayout
            (typeof(MissionSettingTabManager), "normalColor", S.Button), (typeof(MissionSettingTabManager), "openColor", S.ButtonOn),
            (typeof(EditorHandle), "activeColor", Color.clear), (typeof(EditorHandle), "deactiveColor", Color.clear), // words, see EditorTools
            (typeof(ToggleChangeTextColor), "onColor", S.White), (typeof(ToggleChangeTextColor), "offColor", S.Dim),
            (typeof(BoxToggle), "onColor", S.ButtonOn), (typeof(BoxToggle), "offColor", S.Field),
            (typeof(SliderToggle), "onColor", S.Dim), (typeof(SliderToggle), "offColor", S.Field),
            (typeof(HoverColor), "Normal", S.Button), (typeof(HoverColor), "Hover", S.ButtonHot),
            (typeof(UnitPanel), "factionDropdownLabelNormalColor", S.White), (typeof(UnitPanel), "factionDropdownLabelInactiveColor", S.Faint),
            (typeof(AirbasePanel), "captureRangeSliderLabelNormalColor", S.Body), (typeof(AirbasePanel), "captureRangeSliderLabelInactiveColor", S.Faint),
            (typeof(AirbasePanel), "captureRangeSliderFillNormalColor", S.ButtonOn), (typeof(AirbasePanel), "captureRangeSliderFillInactiveColor", S.Button),
        };

        private static void OwnColours(MonoBehaviour m)
        {
            foreach ((Type type, string field, Color colour) in own)
                if (type.IsInstanceOfType(m)) AccessTools.DeclaredField(type, field)?.SetValue(m, colour);
            foreach (FieldInfo f in FieldsOf(m.GetType()))
            {
                if (f.FieldType != typeof(ButtonStyle)) continue;
                var style = (ButtonStyle)f.GetValue(m);
                Restyle(ref style);
                f.SetValue(m, style);
            }
        }

        /// <summary>The File window's tabs and buttons: green was the one that is open or can go on, grey any other.</summary>
        private static void Restyle(ref ButtonStyle style)
        {
            Color c = style.ImageColor;
            PlateLook look = EditorPaint.Plate(new EditorPlate { r = c.r, g = c.g, b = c.b, a = Mathf.Max(c.a, 0.1f), of = EditorPart.Button });
            bool open = look != PlateLook.Gold && c.g > c.r + 0.15f;
            style.ImageColor = open ? S.ButtonOn : ColourOf(look);
            style.TextColor = look == PlateLook.Gold ? S.Ink : open ? S.White : S.Body;
            style.BorderColor = Color.clear;
        }
    }
}
