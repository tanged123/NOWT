using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Makes the game's damage diagram move with the aircraft: swing wings sweep and folding tips fold as they do in
    /// flight, tilting rotors turn from edge-on to open circles, vectoring nozzles and pusher fans show their jet.
    /// The game's diagram is one still picture, with a small filled picture per part for the damage colours. Those
    /// tell which pixels belong to a moving part: the still picture is cut into the moving pieces and the rest, once
    /// per aircraft, and each piece is turned about its real hinge. The damage pictures of the part turn along.
    /// Works from the game's own systems, so modded aircraft built on them move too. A part's place on the diagram is
    /// where its picture is painted, not where the picture's frame is: the game uses small pictures laid out like the
    /// aircraft, some mods full-size ones stacked on each other. When something needed can't be found the diagram stays
    /// the plain one and the log says why.
    /// </summary>
    internal class MovingGlyph
    {
        private const int MaxPixels = 512;   // the diagram is at most about 200 screen pixels
        private const int Edge = 3;          // pixels: the outline runs just outside the parts' filled pictures
        private const float MaxMiss = 0.06f; // of the diagram's size: how far off the parts may sit before we don't trust the fit
        private const float BoardW = 110f, BoardH = 140f; // the diagram's outline on the HUD board (StatusDisplayMover)

        private static readonly AccessTools.FieldRef<Aircraft, StatusDisplay> StatusRef =
            AccessTools.FieldRefAccess<Aircraft, StatusDisplay>("statusDisplay");
        private static readonly AccessTools.FieldRef<StatusDisplay, Image> BackgroundRef =
            AccessTools.FieldRefAccess<StatusDisplay, Image>("aircraftBackground");
        private static readonly AccessTools.FieldRef<StatusDisplay, List<PartStatusDisplay>> PartsRef =
            AccessTools.FieldRefAccess<StatusDisplay, List<PartStatusDisplay>>("statusDisplays");
        private static readonly FieldInfo AttachField = AccessTools.Field(typeof(UnitPart), "attachInfo");
        private static readonly FieldInfo ParentField = AttachField != null ? AccessTools.Field(AttachField.FieldType, "ParentPart") : null;
        private static readonly FieldInfo PropLength = AccessTools.Field(typeof(ConstantSpeedProp), "bladeLength");
        private static readonly FieldInfo RotorLength = AccessTools.Field(typeof(RotorShaft), "bladeLength");

        /// <summary>A part of the aircraft that turns on a hinge, with everything attached to it.</summary>
        private sealed class Piece
        {
            public object Rotator;
            public FieldInfo AngleField;
            public UnitPart Part;
            public Transform Hub;       // the hinge
            public Vector3 Axis;        // in aircraft space
            public Vector2 Hinge;       // on the diagram
            public float DrawnAt;       // the angle the diagram shows it at
            public GlyphLayer Layer;
            public readonly List<Image> Pictures = new List<Image>();
            public readonly List<GlyphTurn> Turns = new List<GlyphTurn>();
            public float LastAngle = float.NaN;
            public FlatMap Map = FlatMap.Identity;

            public float Angle => (float)AngleField.GetValue(Rotator);
        }

        /// <summary>Which pixels of a part's picture are filled.</summary>
        private sealed class Painting
        {
            public bool[] Lit;
            public int Width, Height;
        }

        private sealed class Disc
        {
            public Transform Hub;
            public Piece On;
            public Vector2 Centre;
            public float Radius;
        }

        private StatusDisplay forSd;
        private Aircraft aircraft;
        private Image background;
        private Image still;             // the diagram without its moving pieces
        private HudB.Lines jets;         // rotor circles, jets
        private readonly List<Piece> pieces = new List<Piece>();
        private readonly List<Disc> discs = new List<Disc>();
        private readonly List<Vector2> nozzles = new List<Vector2>(), fans = new List<Vector2>(), pushers = new List<Vector2>();
        private readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        private INozzleGauge nozzle;
        private Rect drawn;              // where the picture's pixels are, in the background's own units
        private Rect frame;              // the same with the empty margins Unity may have trimmed off the sprite
        private readonly Dictionary<Sprite, Painting> paintings = new Dictionary<Sprite, Painting>(); // while building
        private float lastJets = float.NaN;
        private bool shown = true;
        private bool building;           // a new aircraft's diagram isn't made yet

        /// <summary>The diagram shows the wings or rotors moving; the reading needs no picture of its own.</summary>
        public bool ShowsWings { get; private set; }
        public bool ShowsNozzles => nozzles.Count > 0;
        public bool ShowsPusher => pushers.Count > 0;

        /// <summary>What the first moving piece does: SWEEP, TILT or FOLD; null if none moves.</summary>
        public string Motion { get; private set; }

        /// <param name="pusher">The pusher's setting, -1..1.</param>
        public void Update(Aircraft ac, float pusher)
        {
            StatusDisplay sd = StatusRef(ac);
            if (sd != forSd || (sd != null && background == null))
            {
                Restore();
                forSd = sd;
                if (sd == null) return;
                aircraft = ac;
                background = BackgroundRef(sd);
                if (background == null) { forSd = null; return; }
                building = true;
            }
            if (building)
            {
                if (!OwnDiagram.Ready(ac, background, PartsRef(sd), sd)) return;
                // Redrawing its lines takes some 30 ms on another thread; until then the game's own picture shows.
                Sprite even = background.sprite == null ? null : EvenGlyph.WhenReady(background, PartsRef(sd).Select(p => p?.partImage));
                if (even == null && background.sprite != null) return;
                building = false;
                background.sprite = even;
                try { Build(sd); }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"HUD: the damage diagram of {ac.definition?.name} stays still: {e}");
                    Clear();
                }
                finally { paintings.Clear(); }
            }
            if (sd == null || background == null || (still == null && jets == null)) return;
            try { Show(true); Move(pusher); }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"HUD: the damage diagram of {ac.definition?.name} stopped moving: {e}");
                Clear();
            }
        }

        /// <summary>The game's own still diagram while NOWT's HUD is hidden; the pieces are kept for when it is back.</summary>
        public void Hide() => Show(false);

        private void Show(bool on)
        {
            if (on == shown || background == null) return;
            shown = on;
            if (still != null)
            {
                still.gameObject.SetActive(on);
                background.enabled = !on;
            }
            if (jets != null) jets.gameObject.SetActive(on);
            foreach (Piece p in pieces)
            {
                p.Layer.gameObject.SetActive(on);
                foreach (GlyphTurn t in p.Turns) if (t != null) t.enabled = on;
            }
        }

        private void Restore()
        {
            Clear();
            building = false;
            forSd = null;
            background = null;
            aircraft = null;
        }

        private void Clear()
        {
            foreach (Piece p in pieces)
                foreach (GlyphTurn t in p.Turns)
                    if (t != null)
                    {
                        t.Turn(null, FlatMap.Identity);
                        UnityEngine.Object.Destroy(t);
                    }
            if (still != null && background != null) background.enabled = true;
            foreach (UnityEngine.Object o in made) if (o != null) UnityEngine.Object.Destroy(o);
            made.Clear();
            pieces.Clear(); discs.Clear(); nozzles.Clear(); fans.Clear(); pushers.Clear();
            still = null;
            jets = null;
            nozzle = null;
            ShowsWings = false;
            Motion = null;
            shown = true;
            lastJets = float.NaN;
        }

        // ---- once per aircraft

        private void Build(StatusDisplay sd)
        {
            FindPieces();
            nozzle = aircraft.GetComponentInChildren<INozzleGauge>(true);
            bool pusher = aircraft.GetComponentInChildren<CompoundHeloController>(true) != null;
            if (pieces.Count == 0 && nozzle == null && !pusher) return;
            string name = aircraft.definition?.name;
            if (background.sprite == null || background.type != Image.Type.Simple)
            {
                Still(background.sprite == null ? "its damage diagram has no picture" : "its damage diagram isn't a plain picture");
                return;
            }

            frame = Frame(background);
            drawn = Drawn(background);
            var pictures = new Dictionary<string, Image>();
            foreach (PartStatusDisplay p in PartsRef(sd))
                if (p?.partImage != null && !pictures.ContainsKey(p.partImage.name)) pictures.Add(p.partImage.name, p.partImage);

            // Which moving piece each part belongs to, and where the still ones sit: that ties metres to the diagram.
            var stillPictures = new List<Image>();
            var byMiddle = new List<GlyphMath.Pair>();
            var byOrigin = new List<GlyphMath.Pair>();
            var byShape = new List<GlyphMath.Pair>();
            foreach (UnitPart part in aircraft.partLookup)
            {
                if (part == null || !pictures.TryGetValue(part.name, out Image picture)) continue;
                Piece on = PieceOf(part);
                if (on != null) { on.Pictures.Add(picture); continue; }
                if (picture.gameObject.activeSelf) stillPictures.Add(picture);
                if (!OnDiagram(picture, out Vector2 uv)) continue; // nothing painted
                Vector3 at = aircraft.transform.InverseTransformPoint(Middle(part));
                byMiddle.Add(new GlyphMath.Pair(at.x, at.z, uv.x, uv.y));
                at = aircraft.transform.InverseTransformPoint(part.transform.position);
                byOrigin.Add(new GlyphMath.Pair(at.x, at.z, uv.x, uv.y));
                at = aircraft.transform.InverseTransformPoint(HitMiddle(part));
                byShape.Add(new GlyphMath.Pair(at.x, at.z, uv.x, uv.y));
            }
            float size = Mathf.Max(frame.width, frame.height);
            string trouble = GlyphMath.Unusable(byMiddle);
            if (trouble != null) { Still(trouble); return; }
            bool fits = GlyphMath.Fit(byMiddle, out float scale, out float offsetU, out float offsetV, out float miss);
            // Some mods' parts carry a model that isn't just theirs; their origins may sit better then. A mod that dresses
            // one of the game's aircraft as another keeps the old origins, and only the shapes that shots hit are its own.
            foreach (List<GlyphMath.Pair> other in new[] { byOrigin, byShape })
            {
                if (!GlyphMath.Fit(other, out float scale2, out float offsetU2, out float offsetV2, out float miss2) || (fits && miss2 >= miss)) continue;
                fits = true;
                scale = scale2; offsetU = offsetU2; offsetV = offsetV2; miss = miss2;
            }
            if (!fits || miss > size * MaxMiss)
            {
                Still($"its part pictures aren't laid out like its parts ({byMiddle.Count} parts, off by {miss:F1} of {size:F0})");
                return;
            }
            Vector2 Place(Vector3 world)
            {
                Vector3 p = aircraft.transform.InverseTransformPoint(world);
                return new Vector2(p.x * scale + offsetU, p.z * scale + offsetV);
            }

            foreach (Piece p in pieces.Where(p => p.Pictures.Count == 0)) // the Alkyon's folding fins aren't on its diagram
                Plugin.Log.LogInfo($"HUD: {name}: {p.Part.name} moves, but has no picture on the damage diagram.");
            pieces.RemoveAll(p => p.Pictures.Count == 0);
            foreach (Piece p in pieces) p.Hinge = Place(p.Hub.position);
            if (pieces.Count > 0) Cut(stillPictures);
            ShowsWings = pieces.Count > 0;
            if (ShowsWings) Motion = GlyphMath.MotionName(pieces[0].Axis.x, pieces[0].Axis.y, pieces[0].Axis.z);

            foreach (Component c in aircraft.partLookup.Where(p => p != null).SelectMany(Rotors).Distinct())
            {
                UnitPart part = c.GetComponentInParent<UnitPart>();
                Piece on = part != null ? PieceOf(part) : null;
                if (on == null || !pieces.Contains(on) || !pictures.TryGetValue(part.name, out Image picture) || !OnDiagram(picture, out Vector2 centre)) continue;
                float blade = (float)(c is RotorShaft ? RotorLength : PropLength).GetValue(c);
                discs.Add(new Disc { Hub = c.transform, On = on, Centre = centre, Radius = blade * scale });
            }
            if (nozzle != null)
            {
                foreach (JetNozzle n in aircraft.partLookup.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<JetNozzle>(true)).Distinct())
                    nozzles.Add(Place(n.transform.position));
                foreach (KeyValuePair<string, Image> p in pictures)
                    if (p.Key.IndexOf("liftfan", StringComparison.OrdinalIgnoreCase) >= 0 && OnDiagram(p.Value, out Vector2 fan)) fans.Add(fan);
            }
            if (pusher)
                foreach (DuctedFan f in aircraft.partLookup.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<DuctedFan>(true)).Distinct())
                    pushers.Add(Place(f.transform.position));

            if (discs.Count + nozzles.Count + pushers.Count > 0)
            {
                jets = Child("Jets").AddComponent<HudB.Lines>();
                jets.raycastTarget = false;
                jets.Width = 1.5f * Mathf.Max(frame.width / BoardW, frame.height / BoardH); // 1.5 on the HUD board
                Ui.Fill(jets.rectTransform);
            }
            Plugin.Log.LogInfo($"HUD: {name}'s damage diagram moves: {pieces.Count} pieces ({Motion ?? "-"}), {discs.Count} rotors, {nozzles.Count} nozzles, {pushers.Count} pushers " +
                $"({scale:F2} per metre, off by {miss:F1} of {size:F0}).");
        }

        /// <summary>Leave the diagram as the game draws it, and say why in the log.</summary>
        private void Still(string why)
        {
            Plugin.Log.LogInfo($"HUD: {aircraft.definition?.name}'s damage diagram stays still: {why}.");
            pieces.Clear();
            nozzle = null;
        }

        private static IEnumerable<Component> Rotors(UnitPart p) =>
            p.GetComponentsInChildren<ConstantSpeedProp>(true).Cast<Component>().Concat(p.GetComponentsInChildren<RotorShaft>(true));

        /// <summary>
        /// The hinged parts of the game's swing wing and tilt wing systems, and of a mod's own swing wing if it lists its
        /// rotators as the game does (part, anchor, currentAngle).
        /// </summary>
        private void FindPieces()
        {
            // The game models swing wings spread and draws them so. Tilting rotors are modelled pointing up, at 0°, but
            // drawn pointing forward, at their upper limit.
            var systems = new List<Component>();
            foreach (UnitPart p in aircraft.partLookup)
                if (p != null) systems.AddRange(p.GetComponentsInChildren<SwingWingController>(true));
            systems.AddRange(aircraft.GetComponentsInChildren<SwingWingController>(true));
            systems.AddRange(aircraft.GetComponentsInChildren<TiltWingController>(true));
            systems.AddRange(aircraft.GetComponents<IWingAngleGauge>().OfType<MonoBehaviour>());
            foreach (Component system in systems.Distinct())
            {
                bool tilt = system is TiltWingController;
                if (!(AccessTools.Field(system.GetType(), tilt ? "rotatingJoints" : "rotators")?.GetValue(system) is IEnumerable rotators)) continue;
                foreach (object r in rotators)
                {
                    Type t = r.GetType();
                    var part = AccessTools.Field(t, "part")?.GetValue(r) as UnitPart;
                    var anchor = AccessTools.Field(t, "anchor")?.GetValue(r) as Transform;
                    FieldInfo angle = AccessTools.Field(t, "currentAngle");
                    if (part == null || anchor == null || angle == null) continue;
                    pieces.Add(new Piece
                    {
                        Rotator = r,
                        AngleField = angle,
                        Part = part,
                        Hub = anchor,
                        Axis = aircraft.transform.InverseTransformDirection(anchor.forward),
                        DrawnAt = tilt ? (float)AccessTools.Field(t, "maxAngle").GetValue(r) : 0f,
                    });
                }
            }
        }

        /// <summary>The hinged piece a part is on, going up what it is attached to; null for the rest of the aircraft.</summary>
        private Piece PieceOf(UnitPart part)
        {
            for (int depth = 0; part != null && depth < 30; depth++)
            {
                foreach (Piece p in pieces) if (p.Part == part) return p;
                part = ParentField.GetValue(AttachField.GetValue(part)) as UnitPart;
            }
            return null;
        }

        /// <summary>The middle of a part's own model, or its origin without one.</summary>
        private static Vector3 Middle(UnitPart part)
        {
            var filter = part.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            return mesh != null ? part.transform.TransformPoint(mesh.bounds.center) : part.transform.position;
        }

        /// <summary>The middle of the shape that shots hit; the part's origin if it has none of its own.</summary>
        private static Vector3 HitMiddle(UnitPart part)
        {
            var shape = part.GetComponent<MeshCollider>();
            Mesh mesh = shape != null ? shape.sharedMesh : null;
            return mesh != null ? part.transform.TransformPoint(mesh.bounds.center) : part.transform.position;
        }

        /// <summary>The middle of what a part's picture paints on the diagram; false if that is nothing.</summary>
        private bool OnDiagram(Image picture, out Vector2 at)
        {
            at = default;
            if (picture.sprite == null) return false;
            Painting p = PaintingOf(picture.sprite);
            if (!GlyphMath.Middle(p.Lit, p.Width, p.Height, out float x, out float y)) return false;
            Rect r = Drawn(picture);
            at = background.rectTransform.InverseTransformPoint(
                picture.rectTransform.TransformPoint(new Vector3(r.x + x * r.width, r.y + y * r.height, 0f)));
            return true;
        }

        private Painting PaintingOf(Sprite sprite)
        {
            if (paintings.TryGetValue(sprite, out Painting p)) return p;
            p = new Painting();
            p.Lit = Filled(sprite, out p.Width, out p.Height);
            paintings.Add(sprite, p);
            return p;
        }

        /// <summary>Which pixels of a part's picture are filled, at most 256 each way.</summary>
        internal static bool[] Filled(Sprite sprite, out int width, out int height)
        {
            Rect tex = sprite.textureRect;
            width = Mathf.Clamp(Mathf.RoundToInt(tex.width), 1, 256);
            height = Mathf.Clamp(Mathf.RoundToInt(tex.height), 1, 256);
            Color32[] pixels = Read(sprite, width, height);
            var lit = new bool[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c = pixels[i];
                // The game's pictures are light on solid black, mods' may be light on transparent.
                lit[i] = Mathf.Max(c.r, c.g, c.b) * c.a > 90 * 255;
            }
            return lit;
        }

        /// <summary>
        /// Where the pixels of an image's sprite are inside its rect. Unity trims a sprite's empty margins when it is
        /// imported with a tight mesh; the image still leaves room for them.
        /// </summary>
        internal static Rect Drawn(Image image)
        {
            Rect f = Frame(image);
            if (image.sprite == null) return f;
            Vector2 whole = image.sprite.rect.size, offset = image.sprite.textureRectOffset, kept = image.sprite.textureRect.size;
            return new Rect(f.x + offset.x / whole.x * f.width, f.y + offset.y / whole.y * f.height,
                kept.x / whole.x * f.width, kept.y / whole.y * f.height);
        }

        /// <summary>Where an image draws its whole sprite inside its rect, empty margins included.</summary>
        internal static Rect Frame(Image image)
        {
            Rect r = image.rectTransform.rect;
            if (!image.preserveAspect || image.sprite == null) return r;
            Vector2 s = image.sprite.rect.size;
            float k = Mathf.Min(r.width / s.x, r.height / s.y);
            Vector2 size = s * k, pivot = image.rectTransform.pivot;
            return new Rect(r.x + (r.width - size.x) * pivot.x, r.y + (r.height - size.y) * pivot.y, size.x, size.y);
        }

        /// <summary>Cut the diagram's picture into the moving pieces and the rest, and show those in its place.</summary>
        private void Cut(List<Image> stillPictures)
        {
            Rect sprite = background.sprite.textureRect;
            float shrink = Mathf.Min(1f, MaxPixels / Mathf.Max(sprite.width, sprite.height));
            int w = Mathf.Max(1, Mathf.RoundToInt(sprite.width * shrink)), h = Mathf.Max(1, Mathf.RoundToInt(sprite.height * shrink));
            Color32[] whole = Read(background.sprite, w, h);

            var rest = new bool[w * h];
            foreach (Image i in stillPictures) Stamp(i, rest, w, h);
            bool[] restEdge = GlyphMath.Grow(rest, w, h, Edge);
            var moves = new bool[w * h];
            foreach (Piece p in pieces)
            {
                var mask = new bool[w * h];
                foreach (Image i in p.Pictures) Stamp(i, mask, w, h);
                mask = GlyphMath.Grow(mask, w, h, Edge);
                var pixels = new Color32[w * h];
                int x0 = w, y0 = h, x1 = -1, y1 = -1;
                for (int i = 0; i < mask.Length; i++)
                {
                    if (!mask[i]) continue;
                    moves[i] = true;
                    pixels[i] = whole[i];
                    int x = i % w, y = i / w;
                    x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                }
                if (x1 < 0) throw new InvalidOperationException($"no pixels for {p.Part.name}");
                p.Layer = Child(p.Part.name).AddComponent<GlyphLayer>();
                p.Layer.raycastTarget = false;
                p.Layer.material = background.material;
                Ui.Fill(p.Layer.rectTransform).pivot = background.rectTransform.pivot; // same units as the background's
                p.Layer.transform.SetAsFirstSibling();
                p.Layer.Setup(Picture(pixels, w, h), new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1), drawn, rest);
                foreach (Image i in p.Pictures) p.Turns.Add(i.gameObject.AddComponent<GlyphTurn>());
            }
            // The seam between a wing and the body stays on the body too.
            for (int i = 0; i < whole.Length; i++) if (moves[i] && !restEdge[i]) whole[i] = default;

            still = Child("Still").AddComponent<Image>();
            still.raycastTarget = false;
            still.material = background.material;
            RectTransform at = Ui.Fill(still.rectTransform);
            Rect all = background.rectTransform.rect;
            at.offsetMin = drawn.min - all.min;
            at.offsetMax = drawn.max - all.max;
            still.transform.SetAsFirstSibling();
            Sprite s = Sprite.Create(Picture(whole, w, h), new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            made.Add(s);
            still.sprite = s;
            background.enabled = false; // the game keeps setting its colour; its children still draw
        }

        /// <summary>Something of ours on the diagram, on the layer its camera draws.</summary>
        private GameObject Child(string name)
        {
            GameObject go = Ui.Rect("NOWT." + name, background.transform).gameObject;
            go.layer = background.gameObject.layer;
            made.Add(go);
            return go;
        }

        private Texture2D Picture(Color32[] pixels, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            made.Add(t);
            t.SetPixels32(pixels);
            t.Apply(true, true);
            return t;
        }

        /// <summary>Mark the pixels a part's filled picture covers on the diagram.</summary>
        private void Stamp(Image picture, bool[] mask, int w, int h)
        {
            if (picture.sprite == null) return;
            Painting fill = PaintingOf(picture.sprite);
            int pw = fill.Width, ph = fill.Height;
            Rect r = Drawn(picture);
            Matrix4x4 to = background.rectTransform.worldToLocalMatrix * picture.rectTransform.localToWorldMatrix, back = to.inverse;

            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (Vector2 c in new[] { r.min, r.max, new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMin) })
            {
                Vector3 p = to.MultiplyPoint3x4(c);
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
            }
            int ix0 = Mathf.Max(0, Mathf.FloorToInt((x0 - drawn.xMin) / drawn.width * w)), ix1 = Mathf.Min(w - 1, Mathf.CeilToInt((x1 - drawn.xMin) / drawn.width * w));
            int iy0 = Mathf.Max(0, Mathf.FloorToInt((y0 - drawn.yMin) / drawn.height * h)), iy1 = Mathf.Min(h - 1, Mathf.CeilToInt((y1 - drawn.yMin) / drawn.height * h));
            for (int y = iy0; y <= iy1; y++)
                for (int x = ix0; x <= ix1; x++)
                {
                    Vector3 p = back.MultiplyPoint3x4(new Vector3(drawn.xMin + (x + 0.5f) / w * drawn.width, drawn.yMin + (y + 0.5f) / h * drawn.height, 0f));
                    int u = Mathf.FloorToInt((p.x - r.xMin) / r.width * pw), v = Mathf.FloorToInt((p.y - r.yMin) / r.height * ph);
                    if (u < 0 || v < 0 || u >= pw || v >= ph) continue;
                    if (fill.Lit[v * pw + u]) mask[y * w + x] = true;
                }
        }

        /// <summary>A sprite's pixels at that size. Goes through the graphics card: game textures can't be read directly.</summary>
        private static Color32[] Read(Sprite sprite, int w, int h)
        {
            Texture src = sprite.texture;
            Rect r = sprite.textureRect;
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture was = RenderTexture.active;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(src, rt, new Vector2(r.width / src.width, r.height / src.height), new Vector2(r.x / src.width, r.y / src.height));
                RenderTexture.active = rt;
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                return copy.GetPixels32();
            }
            finally
            {
                RenderTexture.active = was;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(copy);
            }
        }

        // ---- every frame

        private void Move(float pusher)
        {
            Color c = background.color; // the game fades it
            if (still != null && still.color != c) still.color = c;
            bool moved = false;
            foreach (Piece p in pieces)
            {
                if (p.Layer.color != c) p.Layer.color = c;
                float a = p.Angle;
                if (Mathf.Abs(a - p.LastAngle) < 0.25f) continue;
                p.LastAngle = a;
                moved = true;
                p.Map = GlyphMath.Turn(p.Axis.x, p.Axis.y, p.Axis.z, a - p.DrawnAt, p.Hinge.x, p.Hinge.y);
                p.Layer.Turn(p.Map);
                foreach (GlyphTurn t in p.Turns) if (t != null) t.Turn(background.rectTransform, p.Map);
            }
            if (jets == null) return;
            var ink = HudB.WithAlpha(HudB.Ink, HudB.Ink.a * c.a);
            if (jets.color != ink) jets.color = ink;
            float angle = nozzle is Component n && n != null ? nozzle.GetNozzleAngle() : 0f;
            float state = angle + pusher * 1000f;
            if (!moved && Mathf.Abs(state - lastJets) < 0.5f) return;
            lastJets = state;
            jets.Clear();
            foreach (Disc d in discs) if (d.Hub != null) AddDisc(d);
            float size = Mathf.Max(drawn.width, drawn.height);
            if (angle >= 1f)
            {
                float back = Mathf.Cos(angle * Mathf.Deg2Rad), down = Mathf.Sin(angle * Mathf.Deg2Rad);
                foreach (Vector2 at in nozzles) { AddJet(at, back * size * 0.16f); AddRing(at, down * size * 0.05f); }
                foreach (Vector2 at in fans) AddRing(at, down * size * 0.07f);
            }
            foreach (Vector2 at in pushers) AddJet(at, pusher * size * 0.14f);
        }

        /// <summary>A rotor as seen from above: a line while it faces forward, a circle while it holds the aircraft up.</summary>
        private void AddDisc(Disc d)
        {
            Vector3 axis = aircraft.transform.InverseTransformDirection(d.Hub.forward);
            var lean = new Vector2(axis.x, axis.z);
            lean = lean.sqrMagnitude > 1e-6f ? lean.normalized : Vector2.up;
            var along = new Vector2(-lean.y, lean.x);
            var at = new Vector2(d.On.Map.X(d.Centre.x, d.Centre.y), d.On.Map.Y(d.Centre.x, d.Centre.y));
            AddEllipse(at, along * d.Radius, lean * d.Radius * Mathf.Abs(axis.y));
        }

        private void AddRing(Vector2 at, float r)
        {
            if (r > jets.Width) AddEllipse(at, new Vector2(r, 0), new Vector2(0, r));
        }

        private void AddEllipse(Vector2 at, Vector2 a, Vector2 b)
        {
            const int n = 28;
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float t = i * 2f * Mathf.PI / n;
                pts[i] = Flip(at + a * Mathf.Cos(t) + b * Mathf.Sin(t));
            }
            jets.Add(true, pts);
        }

        /// <summary>A jet blowing back (or forward, below zero) from there, narrowing to a point.</summary>
        private void AddJet(Vector2 at, float length)
        {
            if (Mathf.Abs(length) < jets.Width * 2f) return;
            float half = Mathf.Min(Mathf.Abs(length) * 0.25f, jets.Width * 2.5f);
            jets.Add(false, Flip(at + new Vector2(-half, 0)), Flip(at + new Vector2(0, -length)), Flip(at + new Vector2(half, 0)));
        }

        /// <summary>From the background's units (up) to the lines' own, from the top left (down).</summary>
        private Vector2 Flip(Vector2 p)
        {
            Rect r = background.rectTransform.rect;
            return new Vector2(p.x - r.xMin, r.yMax - p.y);
        }
    }
}
