using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The damage picture a pilot has of their own aircraft (the game's StatusDisplay: an outline, and a filled picture
    /// for each part), for an aircraft the spectator watches. One that still carries the picture of the aircraft it was copied from
    /// has none of its own, so its real shape is drawn instead (<see cref="DressedAircraft"/> knows one that only gets its own later). The outline
    /// takes the HUD's colour and each hurt part the colour of its condition. Made once per kind of aircraft; after that
    /// switching to it costs next to nothing.
    /// </summary>
    internal sealed class SpectatorGlyph
    {
        private static readonly AccessTools.FieldRef<StatusDisplay, Image> BackgroundRef =
            AccessTools.FieldRefAccess<StatusDisplay, Image>("aircraftBackground");
        private static readonly AccessTools.FieldRef<StatusDisplay, List<PartStatusDisplay>> PartsRef =
            AccessTools.FieldRefAccess<StatusDisplay, List<PartStatusDisplay>>("statusDisplays");
        private static readonly AccessTools.FieldRef<StatusDisplay, List<GameObject>> FailuresRef =
            AccessTools.FieldRefAccess<StatusDisplay, List<GameObject>>("failureIndicators");

        private sealed class Piece
        {
            public Image Picture;
            public string Name;
            public float RedAt;      // the condition at which the game calls this part red
            public bool OnAircraft;  // the model has such a part, so when the unit hasn't, it was shot off
            public UnitPart Part;
            public bool Lost;
        }

        private static readonly Dictionary<UnitDefinition, SpectatorGlyph> glyphs = new Dictionary<UnitDefinition, SpectatorGlyph>();

        private GameObject root;
        private Image outline;
        private bool even; // the outline has the lines that all aircraft share
        private readonly List<Piece> pieces = new List<Piece>();

        /// <summary>The picture for this kind of unit, fitted into a square of this size around the holder's middle; null if it has none.</summary>
        public static SpectatorGlyph Of(UnitDefinition kind, RectTransform holder, float size)
        {
            if (!(kind is AircraftDefinition ac)) return null;
            if (glyphs.TryGetValue(kind, out SpectatorGlyph g) && (g == null || g.root != null)) return g;
            g = new SpectatorGlyph();
            try
            {
                string missing = g.Make(ac, holder, size);
                if (missing != null)
                {
                    Plugin.Log.LogInfo($"Spectator panel: {kind.unitName} has no damage picture of its own ({missing}); drawing one.");
                    g = null;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Spectator panel: {kind.unitName}'s own damage picture can't be used, drawing one: {e}");
                if (g.root != null) UnityEngine.Object.Destroy(g.root);
                g = null;
            }
            glyphs[kind] = g;
            return g;
        }

        /// <summary>Null when it worked, else what is missing.</summary>
        private string Make(AircraftDefinition kind, RectTransform holder, float size)
        {
            GameObject model = kind.aircraftParameters != null ? kind.aircraftParameters.StatusDisplay : null;
            if (model == null || model.GetComponent<StatusDisplay>() == null) return "no diagram";
            // Copied while switched off, so none of its scripts start: they belong to the pilot's own HUD.
            RectTransform off = Ui.Rect("Glyph", holder);
            off.gameObject.SetActive(false);
            root = off.gameObject;
            GameObject copy = UnityEngine.Object.Instantiate(model, off, false);
            StatusDisplay display = copy.GetComponent<StatusDisplay>();
            outline = BackgroundRef(display);
            string owner = Owner(kind);
            if (owner != null && !DressedAircraft.Dress(kind, display, () => outline != null ? outline.sprite : null))
            {
                UnityEngine.Object.Destroy(root);
                return $"it carries the {owner}'s";
            }
            List<PartStatusDisplay> parts = PartsRef(display);
            foreach (GameObject f in FailuresRef(display) ?? new List<GameObject>()) if (f != null) f.SetActive(false);
            if (outline == null || outline.sprite == null) { UnityEngine.Object.Destroy(root); return "no outline"; }

            var names = new HashSet<string>();
            if (kind.unitPrefab != null)
                foreach (UnitPart p in kind.unitPrefab.GetComponentsInChildren<UnitPart>(true)) names.Add(p.name);
            foreach (PartStatusDisplay p in parts ?? new List<PartStatusDisplay>())
                if (p != null && p.partImage != null && p.partImage.enabled) // a mod switches off what its aircraft doesn't have
                    pieces.Add(new Piece { Picture = p.partImage, Name = p.partImage.gameObject.name, RedAt = p.redStatusThreshold, OnAircraft = names.Contains(p.partImage.gameObject.name) });
            foreach (MonoBehaviour m in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (m != null && !(m is UIBehaviour)) UnityEngine.Object.DestroyImmediate(m);
            foreach (Graphic g in copy.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;

            Fit((RectTransform)copy.transform, off, size);
            return null;
        }

        /// <summary>The name of the aircraft whose picture this one carries; null when it is its own.</summary>
        internal static string Owner(AircraftDefinition kind)
        {
            List<AircraftDefinition> all = Encyclopedia.i.aircraft;
            int which = all.IndexOf(kind);
            if (which < 0) return null;
            var pictures = new List<object>(all.Count);
            var modded = new List<bool>(all.Count);
            foreach (AircraftDefinition a in all)
            {
                GameObject model = a != null && a.aircraftParameters != null ? a.aircraftParameters.StatusDisplay : null;
                StatusDisplay display = model != null ? model.GetComponent<StatusDisplay>() : null;
                Image back = display != null ? BackgroundRef(display) : null;
                pictures.Add(back != null && back.sprite != null ? back.sprite : null);
                modded.Add(a == null || RangePicker.IsModded(a.jsonKey));
            }
            int owner = BorrowedPictures.OwnerOf(which, pictures, modded);
            return owner < 0 ? null : all[owner].unitName;
        }

        /// <summary>Scales and moves the copy so that its outline fills the square, whatever size and place the aircraft gave it.</summary>
        private void Fit(RectTransform copy, RectTransform holder, float size)
        {
            copy.localPosition = Vector3.zero;
            copy.localScale = Vector3.one;
            var corners = new Vector3[4];
            Vector2 low = new Vector2(float.MaxValue, float.MaxValue), high = -low;
            outline.rectTransform.GetWorldCorners(corners);
            foreach (Vector3 c in corners)
            {
                Vector2 at = holder.InverseTransformPoint(c);
                low = Vector2.Min(low, at);
                high = Vector2.Max(high, at);
            }
            float longest = Mathf.Max(high.x - low.x, high.y - low.y);
            if (!(longest > 0.01f)) throw new InvalidOperationException("its outline has no size");
            float scale = size / longest;
            copy.localScale = Vector3.one * scale;
            Vector2 middle = (low + high) / 2f * scale;
            copy.localPosition = new Vector3(-middle.x, -middle.y, 0f);
        }

        public void Show(Unit unit)
        {
            foreach (Piece p in pieces)
            {
                p.Part = null;
                p.Lost = false;
                foreach (UnitPart u in unit.partLookup)
                    if (u != null && u.name == p.Name) { p.Part = u; break; }
                if (p.Part == null) p.Lost = p.OnAircraft;
            }
            root.SetActive(true);
        }

        public void Hide()
        {
            if (root != null) root.SetActive(false);
        }

        public void Paint(bool gone, bool known = true)
        {
            if (!even && EvenGlyph.WhenReady(outline, pieces.Select(p => p.Picture)) is Sprite redrawn)
            {
                outline.sprite = redrawn;
                even = true;
            }
            Set(outline, gone ? Ui.HudAlert : Ui.HudInk);
            foreach (Piece p in pieces)
            {
                if (!p.Lost && !ReferenceEquals(p.Part, null) && (p.Part == null || p.Part.IsDetached())) p.Lost = true;
                float left = gone || (p.Lost && known) ? TopView.Lost : !known || ReferenceEquals(p.Part, null) ? 1f
                    : Mathf.Clamp01((p.Part.hitPoints - p.RedAt) / Mathf.Max(1f, 100f - p.RedAt)); // as the game's own diagram
                TopView.Tint(left, out byte r, out byte g, out byte b, out byte opacity);
                Set(p.Picture, new Color32(r, g, b, opacity));
            }
        }

        private static void Set(Image i, Color c)
        {
            if (i.color != c) i.color = c;
        }
    }
}
