using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The J-20A's mod gives its pilot the KR-67's damage diagram. This puts the aircraft's own shape into it, the one the
    /// spectator sees (<see cref="SpectatorShapes"/>): the outline, and a filled picture for each part, which the game
    /// goes on colouring as it does for every aircraft. Parts the KR-67 doesn't have, such as the canards, get a picture too.
    /// Once the mod brings a diagram of its own, this leaves it alone.
    /// </summary>
    internal static class OwnDiagram
    {
        private const string Weilong = "J20_NativeMinimum";

        private sealed class Pictures
        {
            public TopView.Cut Outline;
            public TopView.Cut[] Parts;
            public Sprite Drawn;
            public Sprite[] Filled;
        }

        private static Task<Pictures> work; // one aircraft needs it, so one is kept
        private static bool given;          // it can't be drawn: the diagram stays as its mod made it

        /// <summary>Call it every frame until it says true: then the diagram is as it should be, whether or not it needed changing.</summary>
        public static bool Ready(Aircraft aircraft, Image background, List<PartStatusDisplay> displays, StatusDisplay diagram)
        {
            if (given || !(aircraft.definition is AircraftDefinition kind) || kind.jsonKey != Weilong) return true;
            try
            {
                if (work == null)
                {
                    if (SpectatorGlyph.Owner(kind) == null) return given = true;
                    SpectatorShapes.Shape asked = SpectatorShapes.Of(kind);
                    if (asked == null || asked.Failed) return given = true; // the log has the reason
                    if (asked.View == null) return false;
                    TopView view = asked.View;
                    int count = asked.Parts.Count;
                    work = Task.Run(() => Draw(view, count));
                }
                if (!work.IsCompleted) return false;
                Pictures pictures = work.GetAwaiter().GetResult();
                if (pictures.Outline == null) throw new InvalidOperationException("nothing was drawn");
                Apply(pictures, SpectatorShapes.Of(kind), aircraft, background, displays, diagram);
                Plugin.Log.LogInfo($"HUD: {kind.unitName}'s damage diagram shows its own shape.");
            }
            catch (Exception e)
            {
                given = true;
                Plugin.Log.LogWarning($"HUD: {kind.unitName} keeps another aircraft's damage diagram: {e}");
            }
            return true;
        }

        private static Pictures Draw(TopView view, int count)
        {
            var made = new Pictures { Outline = view.Outline(), Parts = new TopView.Cut[count] };
            for (int i = 0; i < count; i++) made.Parts[i] = view.Filled(i);
            return made;
        }

        private static void Apply(Pictures pictures, SpectatorShapes.Shape shape, Aircraft aircraft, Image background, List<PartStatusDisplay> displays, StatusDisplay diagram)
        {
            if (pictures.Drawn == null)
            {
                pictures.Drawn = Picture(pictures.Outline, "Outline");
                pictures.Filled = new Sprite[pictures.Parts.Length];
                for (int i = 0; i < pictures.Parts.Length; i++)
                    if (pictures.Parts[i] != null) pictures.Filled[i] = Picture(pictures.Parts[i], shape.Parts[i]);
            }
            TopView.Cut whole = pictures.Outline;
            RectTransform frame = background.rectTransform;
            float point = Mathf.Max(frame.rect.width, frame.rect.height) / Mathf.Max(whole.Width, whole.Height);
            frame.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, whole.Width * point);
            frame.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, whole.Height * point);
            background.sprite = pictures.Drawn;
            background.type = Image.Type.Simple;
            background.preserveAspect = false;

            var had = new Dictionary<string, PartStatusDisplay>();
            float redAt = 0f;
            Material material = null;
            foreach (PartStatusDisplay d in displays)
            {
                if (d == null || d.partImage == null) continue;
                had[d.partImage.gameObject.name] = d;
                redAt = d.redStatusThreshold;
                material = d.partImage.material;
                d.partImage.sprite = null; // until its own is found below
                d.partImage.enabled = false;
            }
            for (int i = 0; i < pictures.Filled.Length; i++)
            {
                if (pictures.Filled[i] == null) continue;
                string name = i == shape.Root ? aircraft.gameObject.name : shape.Parts[i]; // a spawned unit has another name than its model
                bool isNew = !had.TryGetValue(name, out PartStatusDisplay display);
                if (isNew)
                {
                    Image image = Ui.Rect(name, frame).gameObject.AddComponent<Image>();
                    image.gameObject.layer = background.gameObject.layer;
                    image.raycastTarget = false;
                    image.material = material;
                    image.color = new Color(1f, 1f, 0f, 0f); // unhurt, as the game starts its own
                    display = new PartStatusDisplay { partImage = image, redStatusThreshold = redAt };
                }
                Place(display.partImage, pictures.Filled[i], pictures.Parts[i], whole, point, frame);
                if (!isNew) continue;
                displays.Add(display);
                display.DamageSubscribe(aircraft, diagram);
            }
        }

        private static void Place(Image image, Sprite sprite, TopView.Cut cut, TopView.Cut whole, float point, RectTransform frame)
        {
            RectTransform at = image.rectTransform;
            at.SetParent(frame, false);
            at.localRotation = Quaternion.identity;
            at.localScale = Vector3.one;
            at.anchorMin = at.anchorMax = at.pivot = Vector2.zero;
            at.anchoredPosition3D = new Vector3((cut.X - whole.X) * point, (cut.Y - whole.Y) * point, 0f);
            at.sizeDelta = new Vector2(cut.Width, cut.Height) * point;
            image.type = Image.Type.Simple;
            image.preserveAspect = false;
            image.sprite = sprite;
            image.enabled = true;
        }

        private static Sprite Picture(TopView.Cut cut, string name)
        {
            var texture = new Texture2D(cut.Width, cut.Height, TextureFormat.RGBA32, true)
            {
                name = "NOWT.OwnDiagram." + name, hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear,
            };
            texture.SetPixelData(cut.Pixels, 0);
            texture.Apply(true, true);
            Sprite made = Sprite.Create(texture, new Rect(0, 0, cut.Width, cut.Height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            made.name = texture.name;
            made.hideFlags = HideFlags.HideAndDontSave;
            return made;
        }
    }
}
