using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT
{
    /// <summary>Colours from the design canvas, plus small helpers for building uGUI in code.</summary>
    internal static class Ui
    {
        public static readonly Color PanelBg = new Color32(8, 12, 16, 158);      // rgba(8,12,16,0.62)
        public static readonly Color PanelEdge = new Color32(255, 255, 255, 31); // rgba(255,255,255,0.12)
        public static readonly Color Text = new Color32(0xEE, 0xF3, 0xF6, 255);
        public static readonly Color TextDim = new Color32(0xC9, 0xD4, 0xDC, 255);
        public static readonly Color Green = new Color32(0x8F, 0xF0, 0xA4, 255);
        public static readonly Color Amber = new Color32(0xFF, 0xB5, 0x47, 255);
        public static readonly Color AmberLight = new Color32(0xFF, 0xD0, 0x8A, 255);
        public static readonly Color Orange = new Color32(0xFF, 0x7A, 0x45, 255);
        public static readonly Color SelectedBg = new Color(0x8F / 255f, 0xF0 / 255f, 0xA4 / 255f, 0.16f);

        // Style C ("weapon cards")
        public static readonly Color CText = new Color32(0xF2, 0xF5, 0xF7, 255);
        public static readonly Color CDim = new Color32(0xB8, 0xC3, 0xCC, 255);
        public static readonly Color CCard = new Color(12 / 255f, 16 / 255f, 20 / 255f, 0.72f);
        public static readonly Color CCardStrong = new Color(20 / 255f, 24 / 255f, 28 / 255f, 0.88f);
        public static readonly Color CEdge = new Color(1f, 1f, 1f, 0.18f);
        public static readonly Color CInk = new Color32(0x14, 0x11, 0x0A, 255);
        public static readonly Color CCash = new Color32(0x7B, 0xE4, 0x95, 255);
        public static readonly Color CKillEdge = new Color32(0xFF, 0xD2, 0xBE, 255);
        public static readonly Color CShadow = new Color(10 / 255f, 12 / 255f, 14 / 255f, 0.6f);

        // HUD theme (docs/hud-layout.md): open symbology on the world. No panel fills: off-white values under
        // small light-blue labels, each with a soft dark shadow (see ShadowAll) so they read over bright cloud,
        // thin light-blue rules, amber only for cautions and focus, orange for danger, peach for names in the feed.
        /// <summary>Panels have no fill: the old navy card colour, now fully clear (kept so a panel's layout box still exists).</summary>
        public static readonly Color HudOpen = new Color(0x14 / 255f, 0x26 / 255f, 0x39 / 255f, 0f);
        /// <summary>Faint dark wash, only behind pictures that need a ground (the minimap's own drawing).</summary>
        public static readonly Color HudScrim = new Color(0x06 / 255f, 0x0B / 255f, 0x10 / 255f, 0.45f);
        /// <summary>Thin rules and frame lines (corner brackets, the accent rule beside a block).</summary>
        public static readonly Color HudLine = new Color(0xC1 / 255f, 0xD2 / 255f, 0xE3 / 255f, 0.75f);
        /// <summary>Dark ink, for text on a solid amber or orange tag.</summary>
        public static readonly Color HudInk = new Color(0x0C / 255f, 0x15 / 255f, 0x1F / 255f, 1f);
        /// <summary>Values.</summary>
        public static readonly Color HudPaper = new Color32(0xF3, 0xF7, 0xFA, 255);
        /// <summary>Small labels above values, and units after them.</summary>
        public static readonly Color HudLabel = new Color32(0xC1, 0xD2, 0xE3, 255);
        /// <summary>Cautions (high AoA, afterburner) and focus.</summary>
        public static readonly Color HudCaution = new Color32(0xEF, 0xBB, 0x69, 255);
        /// <summary>Thin rules and empty tracks.</summary>
        public static readonly Color HudRule = new Color32(0x46, 0x55, 0x65, 255);
        /// <summary>Filled part of a slim gauge (throttle).</summary>
        public static readonly Color HudGauge = new Color32(0xA2, 0xC6, 0xDE, 255);
        /// <summary>Unit names in the kill feed.</summary>
        public static readonly Color HudPeach = new Color32(0xFF, 0xCD, 0x8B, 255);

        public static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGBA(c);

        /// <summary>A slanted card (leans right like italics, 10 degrees) with an optional coloured top edge.</summary>
        public static SlantCard Slant(Transform parent, string name, Color body, Color edge, float edgeH)
        {
            var c = Rect(name, parent).gameObject.AddComponent<SlantCard>();
            c.color = body;
            c.raycastTarget = false;
            c.Edge = edge;
            c.EdgeH = edgeH;
            return c;
        }

        private static TMP_FontAsset font;
        private static readonly AccessTools.FieldRef<CombatHUD, TextMeshProUGUI> CmNameRef =
            AccessTools.FieldRefAccess<CombatHUD, TextMeshProUGUI>("countermeasureName");

        private static int fontTries;

        /// <summary>
        /// The game's Barlow-Medium font (its menu/UI font, closest to the design's Barlow Condensed). If it isn't
        /// loaded yet, the game's HUD font from the countermeasure label stands in, and the lookup is retried for
        /// a while so later labels pick Barlow up once it loads.
        /// </summary>
        public static TMP_FontAsset Font
        {
            get
            {
                if (font != null && font.name == BarlowName) return font;
                if (fontTries < 600)
                {
                    fontTries++;
                    try
                    {
                        foreach (TMP_FontAsset f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                            if (f != null && f.name == BarlowName)
                            {
                                font = f;
                                NowtCore.Log.LogInfo("HUD: using the game's Barlow-Medium font.");
                                return font;
                            }
                    }
                    catch { }
                }
                if (font != null) return font;
                var hud = SceneSingleton<CombatHUD>.i;
                if (hud != null)
                {
                    try { font = CmNameRef(hud)?.font; } catch { /* field renamed in an update */ }
                }
                if (font == null) font = TMP_Settings.defaultFontAsset;
                return font;
            }
        }

        private const string BarlowName = "Barlow-Medium SDF";

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent != null ? parent.gameObject.layer : 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>Fixed-size box. anchor/pivot in 0..1, pos in reference pixels (1920x1080).</summary>
        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>
        /// Fixed-size box given by its top-left corner on the 1920x1080 design board (x, y in reference pixels,
        /// y down), pinned to anchor so that on wider or taller screens it keeps its designed distance from that
        /// anchor (for example (1, 1) for a top-right panel). Same spot as the design on a 16:9 screen.
        /// </summary>
        public static RectTransform PlaceDesign(RectTransform rt, Vector2 anchor, Vector2 pivot, float x, float y, float w, float h)
        {
            (float px, float py) = HudLayoutMath.DesignToAnchored(anchor.x, anchor.y, pivot.x, pivot.y, x, y, w, h);
            return Place(rt, anchor, pivot, new Vector2(px, py), new Vector2(w, h));
        }

        /// <summary>Fill the parent, inset by l/t/r/b.</summary>
        public static RectTransform Fill(RectTransform rt, float l = 0, float t = 0, float r = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        public static Image Image(Transform parent, string name, Color color)
        {
            var img = Rect(name, parent).gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Dark translucent panel with a 1px light edge, like the design.</summary>
        public static RectTransform Panel(Transform parent, string name)
        {
            Image bg = Image(parent, name, PanelBg);
            Border(bg.rectTransform, PanelEdge, 1f);
            return bg.rectTransform;
        }

        /// <summary>
        /// Open corner brackets round rt (the open HUD's frame for pictures: cameras, minimap): an L of two thin
        /// lines at each corner, <paramref name="arm"/> long, <paramref name="outset"/> px outside the rect.
        /// </summary>
        public static void Brackets(RectTransform rt, Color color, float arm = 18f, float w = 1.5f, float outset = 4f)
        {
            foreach (Vector2 c in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) })
            {
                Vector2 p = new Vector2(c.x == 0 ? -outset : outset, c.y == 0 ? -outset : outset);
                Place(Image(rt, "BracketH", color).rectTransform, c, c, p, new Vector2(arm, w));
                Place(Image(rt, "BracketV", color).rectTransform, c, c, p, new Vector2(w, arm));
            }
        }

        public static void Border(RectTransform rt, Color color, float w)
        {
            Edge(rt, color, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -w), Vector2.zero); // top
            Edge(rt, color, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, w));  // bottom
            Edge(rt, color, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(w, 0));  // left
            Edge(rt, color, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-w, 0), Vector2.zero); // right
        }

        private static void Edge(RectTransform parent, Color color, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
        {
            var e = Image(parent, "edge", color).rectTransform;
            e.anchorMin = aMin; e.anchorMax = aMax; e.offsetMin = oMin; e.offsetMax = oMax;
        }

        public static TextMeshProUGUI Label(Transform parent, string name, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool bold = false, bool outline = false)
        {
            var t = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = Font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            if (outline)
            {
                // Thin and soft: the old 0.3 solid black outline blobbed small bold text together.
                Outline(t, 0.15f);
                Smooth(t);
            }
            return t;
        }

        /// <summary>
        /// Soft drop shadow under a label: a dark, blurred copy of the text drawn just behind it (a sibling
        /// placed before the label, kept in step by <see cref="ShadowSync"/>). Colour tags are overridden so
        /// the copy is plain black. Replaces the TMP underlay, which the font atlas padding clipped into a
        /// hard, doubled edge.
        /// </summary>
        public static void DropShadow(TextMeshProUGUI t)
        {
            if (t == null || !shadowed.Add(t.GetInstanceID())) return; // one shadow per label
            try
            {
                Transform parent = t.transform.parent;
                var go = new GameObject(t.gameObject.name + "Shadow", typeof(RectTransform));
                go.transform.SetParent(parent, false);
                go.transform.SetSiblingIndex(t.transform.GetSiblingIndex()); // drawn first, i.e. under the label
                var sh = go.AddComponent<TextMeshProUGUI>();
                sh.raycastTarget = false;
                sh.extraPadding = true; // dilated + blurred: needs the room, or its edge is clipped hard
                sh.font = t.font;
                Material m = new Material(t.fontSharedMaterial);
                m.SetFloat("_FaceDilate", 0.25f);      // a touch fatter than the letters
                m.SetFloat("_OutlineSoftness", 0.35f); // blurred edge
                sh.fontSharedMaterial = m;
                sh.overrideColorTags = true;
                sh.richText = t.richText;
                go.AddComponent<ShadowSync>().Init(t, sh);
            }
            catch { t.outlineWidth = 0.15f; t.outlineColor = new Color32(0, 0, 0, 160); }
        }

        private static readonly System.Collections.Generic.HashSet<int> shadowed = new System.Collections.Generic.HashSet<int>();
        private static readonly System.Collections.Generic.List<TextMeshProUGUI> scan = new System.Collections.Generic.List<TextMeshProUGUI>();

        /// <summary>
        /// Gives every label under root that has none yet a <see cref="DropShadow"/>, so text on the open HUD
        /// reads over bright cloud. Cheap enough to call every second or so: labels made since (new rows) get
        /// theirs on the next call. The shadow copies themselves are skipped.
        /// </summary>
        public static void ShadowAll(Transform root)
        {
            if (root == null) return;
            scan.Clear();
            root.GetComponentsInChildren(true, scan);
            foreach (TextMeshProUGUI t in scan)
            {
                if (t == null || shadowed.Contains(t.GetInstanceID())) continue;
                if (t.GetComponent<ShadowSync>() != null) continue; // a shadow copy
                Color c = t.color;
                if (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f < 0.3f) continue; // dark text on a solid tag needs none
                DropShadow(t);
            }
            scan.Clear();
        }

        /// <summary>
        /// Smoother letter edges for small bold text with an outline: extra padding so the bold
        /// weight + outline aren't clipped at the glyph quads (that clipping is what made the edges look
        /// jagged), and a slightly soft outer edge on the label's own material.
        /// </summary>
        public static void Smooth(TextMeshProUGUI t, float softness = 0.08f)
        {
            try
            {
                t.extraPadding = true;
                Material m = t.fontMaterial; // the label's own instance
                if (m.HasProperty(ShaderUtilities.ID_OutlineSoftness)) m.SetFloat(ShaderUtilities.ID_OutlineSoftness, softness);
                t.UpdateMeshPadding();
            }
            catch { }
        }

        /// <summary>Thin dark outline round a label's letters (on the label's own material instance).</summary>
        public static void Outline(TextMeshProUGUI t, float width = 0.18f)
        {
            try
            {
                t.outlineColor = new Color32(8, 10, 12, 230);
                t.outlineWidth = width;
            }
            catch { }
        }

        /// <summary>
        /// Dark outline drawn outside the letters: TMP centres an outline on the glyph edge, so on
        /// small text it eats half the face and the colour goes muddy. Dilating the face by the same
        /// width pushes the edge out so the whole outline sits outside, like a CSS stroke under the fill.
        /// </summary>
        public static void OutlineOutside(TextMeshProUGUI t, float width = 0.2f)
        {
            try
            {
                t.extraPadding = true; // the fatter glyphs need the room, or their edges clip
                t.outlineColor = new Color32(8, 10, 12, 230);
                t.outlineWidth = width;
                Material m = t.fontMaterial; // the label's own instance
                if (m.HasProperty(ShaderUtilities.ID_FaceDilate)) m.SetFloat(ShaderUtilities.ID_FaceDilate, width);
                t.UpdateMeshPadding();
            }
            catch { }
        }

        public static void SetText(TextMeshProUGUI t, string s)
        {
            if (t.text != s) t.text = s;
        }

        // --- generated sprites ---
        private static Sprite ring;

        public static Sprite Ring
        {
            get
            {
                if (ring != null) return ring;
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.ARGB32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
                float c = (n - 1) / 2f, outer = n / 2f - 1f, inner = outer - 5f;
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01(outer - r + 0.5f) * Mathf.Clamp01(r - inner + 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                tex.Apply();
                ring = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
                ring.hideFlags = HideFlags.HideAndDontSave;
                return ring;
            }
        }

        private static readonly System.Collections.Generic.Dictionary<string, Sprite> soft = new System.Collections.Generic.Dictionary<string, Sprite>();

        /// <summary>
        /// Soft ring like the design's radial gradient: sharp white outer edge fading in toward the centre
        /// (transparent below s0, faint dark at s1, white 70% at s2, solid white from s3 to the edge; all as
        /// fractions of the ring radius), plus a thin dark outline outside. Size the image to the ring
        /// diameter + 2 x outline pixels; outlineFrac = outline / ring radius.
        /// </summary>
        public static Sprite SoftRing(float s0, float s1, float s2, float s3, float outlineFrac, float outlineA)
        {
            string key = $"{s0}/{s1}/{s2}/{s3}/{outlineFrac}/{outlineA}";
            if (soft.TryGetValue(key, out Sprite sp) && sp != null) return sp;
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.ARGB32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            float c = (n - 1) / 2f, edge = n / 2f, ringR = edge / (1f + outlineFrac);
            Color dark = new Color(0.04f, 0.05f, 0.06f);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                float t = r / ringR;
                Color col;
                if (t < s0) col = new Color(dark.r, dark.g, dark.b, 0f);
                else if (t < s1) col = new Color(dark.r, dark.g, dark.b, Mathf.Lerp(0f, 0.12f, (t - s0) / (s1 - s0)));
                else if (t < s2)
                {
                    float k = (t - s1) / (s2 - s1);
                    col = Color.Lerp(dark, Color.white, k);
                    col.a = Mathf.Lerp(0.12f, 0.7f, k);
                }
                else if (t < s3) col = new Color(1f, 1f, 1f, Mathf.Lerp(0.7f, 1f, (t - s2) / (s3 - s2)));
                else col = Color.white;

                // Sharp outer edge (anti-aliased over one texel), then the dark outline.
                float inRing = Mathf.Clamp01(ringR - r + 0.5f);
                Color outl = new Color(dark.r, dark.g, dark.b, outlineA * Mathf.Clamp01(edge - 0.5f - r + 0.5f));
                Color o = Color.Lerp(outl, col, inRing);
                o.a = Mathf.Lerp(outl.a, col.a, inRing);
                tex.SetPixel(x, y, o);
            }
            tex.Apply();
            sp = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
            sp.hideFlags = HideFlags.HideAndDontSave;
            soft[key] = sp;
            return sp;
        }

        private static readonly System.Collections.Generic.Dictionary<Sprite, Sprite> lineIcons = new System.Collections.Generic.Dictionary<Sprite, Sprite>();

        /// <summary>
        /// The game's weapon / countermeasure icon as white lines on a transparent ground: the icons are
        /// white line drawings on black, so brightness becomes alpha. Built once per sprite (copied through
        /// a RenderTexture, as the game's textures aren't readable) with mipmaps, so the thin lines stay
        /// smooth when drawn small. Falls back to the original sprite if the copy fails.
        /// onlyOnBlack: leave icons that already have a transparent ground as they are (aircraft map icons:
        /// most are white on clear, a few on black); an icon counts as on black if its corners are opaque.
        /// </summary>
        public static Sprite LineIcon(Sprite src, bool onlyOnBlack = false)
        {
            if (src == null) return null;
            if (lineIcons.TryGetValue(src, out Sprite done) && done != null) return done;
            Sprite result = src;
            RenderTexture rt = null, prev = RenderTexture.active;
            try
            {
                Texture2D st = src.texture;
                Rect r = src.textureRect;
                int w = Mathf.Max(1, Mathf.RoundToInt(r.width)), h = Mathf.Max(1, Mathf.RoundToInt(r.height));
                rt = RenderTexture.GetTemporary(st.width, st.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); // sRGB so the copy keeps the original values
                Graphics.Blit(st, rt);
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, true) { hideFlags = HideFlags.HideAndDontSave };
                tex.ReadPixels(new Rect(r.x, r.y, w, h), 0, 0, false);
                Color32[] px = tex.GetPixels32();
                if (onlyOnBlack)
                {
                    int cornerA = px[0].a + px[w - 1].a + px[px.Length - w].a + px[px.Length - 1].a;
                    if (cornerA < 4 * 128) { Object.Destroy(tex); lineIcons[src] = src; return src; }
                }
                for (int i = 0; i < px.Length; i++)
                {
                    Color32 c = px[i];
                    // The black ground isn't pure black (and some icons have a faint frame): anything this dark
                    // or darker becomes fully clear, the rest ramps up to solid, a touch stronger so lines hold.
                    int lum = Mathf.Max(c.r, Mathf.Max(c.g, c.b)) * c.a / 255;
                    const int floor = 48;
                    int a = lum <= floor ? 0 : Mathf.Min(255, (lum - floor) * 255 / (255 - floor) * 5 / 4);
                    px[i] = new Color32(255, 255, 255, (byte)a);
                }
                tex.SetPixels32(px);
                tex.filterMode = FilterMode.Trilinear;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.mipMapBias = -0.5f; // keep lines crisp rather than soft when shrunk
                tex.Apply(true, true);
                result = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), src.pixelsPerUnit);
                result.hideFlags = HideFlags.HideAndDontSave;
            }
            catch (System.Exception e) { NowtCore.Log.LogWarning($"HUD: couldn't convert icon {src.name}: {e.Message}"); result = src; }
            finally
            {
                RenderTexture.active = prev;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
            }
            lineIcons[src] = result;
            return result;
        }

        private static Sprite disc, bigDisc;

        /// <summary>Filled anti-aliased circle at 256 px, for large discs (the 32 px one goes blocky when stretched).</summary>
        public static Sprite BigDisc
        {
            get
            {
                if (bigDisc != null) return bigDisc;
                const int n = 256;
                var tex = new Texture2D(n, n, TextureFormat.ARGB32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                float c = (n - 1) / 2f, R = n / 2f - 1.5f;
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((R - r) / 1.5f + 0.5f)));
                }
                tex.Apply();
                bigDisc = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
                bigDisc.hideFlags = HideFlags.HideAndDontSave;
                return bigDisc;
            }
        }

        /// <summary>Filled anti-aliased circle.</summary>
        public static Sprite Disc
        {
            get
            {
                if (disc != null) return disc;
                const int n = 32;
                var tex = new Texture2D(n, n, TextureFormat.ARGB32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                float c = (n - 1) / 2f, R = n / 2f - 0.5f;
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(R - r + 0.5f)));
                }
                tex.Apply();
                disc = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
                disc.hideFlags = HideFlags.HideAndDontSave;
                return disc;
            }
        }

        /// <summary>A trapezoid card (see TrapCard) with a coloured top strip.</summary>
        public static TrapCard Trap(Transform parent, string name, Color body, Color edge, float edgeH)
        {
            var c = Rect(name, parent).gameObject.AddComponent<TrapCard>();
            c.color = body;
            c.raycastTarget = false;
            c.Edge = edge;
            c.EdgeH = edgeH;
            return c;
        }
    }

    /// <summary>
    /// Card cut like CSS clip-path: each corner pulled in horizontally by its own inset (pixels).
    /// Notifications: wide top, narrow bottom (bottom insets). Status messages: the reverse.
    /// The coloured top strip follows the cut.
    /// </summary>
    internal class TrapCard : MaskableGraphic
    {
        private Color edge = Color.clear;
        private float edgeH, tl, tr, bl, br;

        public Color Edge { get => edge; set { if (edge != value) { edge = value; SetVerticesDirty(); } } }
        public float EdgeH { get => edgeH; set { if (edgeH != value) { edgeH = value; SetVerticesDirty(); } } }

        /// <summary>Insets at the top-left, top-right, bottom-left and bottom-right corners.</summary>
        public void SetInsets(float topLeft, float topRight, float bottomLeft, float bottomRight)
        {
            if (tl == topLeft && tr == topRight && bl == bottomLeft && br == bottomRight) return;
            tl = topLeft; tr = topRight; bl = bottomLeft; br = bottomRight;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            float top = edgeH > 0f ? r.yMax - edgeH : r.yMax;
            Quad(vh, r, r.yMin, top, color);
            if (edgeH > 0f) Quad(vh, r, top, r.yMax, edge);
        }

        private void Quad(VertexHelper vh, Rect r, float y0, float y1, Color c)
        {
            float k0 = r.height > 0f ? (y0 - r.yMin) / r.height : 0f, k1 = r.height > 0f ? (y1 - r.yMin) / r.height : 1f;
            float l0 = Mathf.Lerp(bl, tl, k0), l1 = Mathf.Lerp(bl, tl, k1);
            float r0 = Mathf.Lerp(br, tr, k0), r1 = Mathf.Lerp(br, tr, k1);
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(r.xMin + l0, y0), c, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin + l1, y1), c, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax - r1, y1), c, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax - r0, y0), c, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }

    /// <summary>
    /// Parallelogram card: the top is shifted right, the bottom left (CSS skewX(-10deg)).
    /// A negative Slant leans the other way (right-side elements lean toward the screen centre).
    /// </summary>
    internal class SlantCard : MaskableGraphic
    {
        private Color edge = Color.clear;
        private float edgeH;
        public float Slant = 0.1763f; // tan(10 deg)

        public Color Edge { get => edge; set { if (edge != value) { edge = value; SetVerticesDirty(); } } }
        public float EdgeH { get => edgeH; set { if (edgeH != value) { edgeH = value; SetVerticesDirty(); } } }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            float cy = r.center.y;
            float top = edgeH > 0f ? r.yMax - edgeH : r.yMax;
            Quad(vh, r, r.yMin, top, cy, color);
            if (edgeH > 0f) Quad(vh, r, top, r.yMax, cy, edge);
        }

        private void Quad(VertexHelper vh, Rect r, float y0, float y1, float cy, Color c)
        {
            int i = vh.currentVertCount;
            float s0 = (y0 - cy) * Slant, s1 = (y1 - cy) * Slant;
            vh.AddVert(new Vector3(r.xMin + s0, y0), c, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin + s1, y1), c, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax + s1, y1), c, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax + s0, y0), c, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }

    /// <summary>Rectangle whose top edge is cut on a slant (left side lower), with a coloured strip along the cut.</summary>
    internal class CutCard : MaskableGraphic
    {
        public float Cut = 12f;
        public Color Edge = Color.clear;
        public float EdgeH = 3f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            AddQuad(vh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax - Cut), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin), color);
            if (EdgeH > 0f)
                AddQuad(vh, new Vector2(r.xMin, r.yMax - Cut - EdgeH), new Vector2(r.xMin, r.yMax - Cut), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMax - EdgeH), Edge);
        }

        private static void AddQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col)
        {
            int i = vh.currentVertCount;
            vh.AddVert(a, col, Vector2.zero);
            vh.AddVert(b, col, Vector2.zero);
            vh.AddVert(c, col, Vector2.zero);
            vh.AddVert(d, col, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }

    /// <summary>Solid triangle pointing right, filling its rect (the range bar's target caret).</summary>
    internal class TriangleRight : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            vh.AddVert(new Vector3(r.xMin, r.yMin), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin, r.yMax), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, r.center.y), color, Vector2.zero);
            vh.AddTriangle(0, 1, 2);
        }
    }
}
