using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C weapons, bottom-left (32px in). The selected weapon gets one large straight card (game
    /// weapon icon, ammo beside it in amber, name underneath, amber top edge). Every other station is a
    /// small one-line tile (small icon, name, ammo) to its right, stacked two rows high and filled
    /// column by column in cycling order (next weapon top-left, faint amber edge); tiles slide to their new slots when you swap. Countermeasures sit in a row above weapon 1 as square tiles
    /// (game icon, count, name; the active one has an amber border). The lock-rule line was dropped from
    /// the design (2026-12-03); the capacitor card sits to the right of the countermeasure row.
    /// </summary>
    internal class WeaponsPanel
    {
        private const float CardSelH = 78, Gap = 8, BigW = 170;
        private const float MiniW = 150, MiniH = 35, MiniGap = 8;
        private const float TileW = 62, TileH = 70;
        private const float IconW = 80, IconH = 32; // game weapon icon (user: bigger again)
        private const float MiniAmmoMax = 56; // widest a small tile's ammo gets before it shrinks (the name keeps the rest)

        private readonly RectTransform root;
        private Card big;
        private readonly List<Mini> minis = new List<Mini>();          // every tile made so far (pool)
        private readonly Dictionary<WeaponStation, Mini> tileOf = new Dictionary<WeaponStation, Mini>();
        private readonly List<WeaponStation> order = new List<WeaponStation>();
        private readonly List<WeaponStation> listed = new List<WeaponStation>();
        private readonly List<WeaponStation> gone = new List<WeaponStation>();
        private Aircraft lastAc;
        private readonly List<Tile> tiles = new List<Tile>();

        /// <summary>Right edge and top of the countermeasure row, in canvas px from the bottom-left.</summary>
        public float TilesRight { get; private set; }
        public float TilesTop { get; private set; }

        /// <summary>
        /// The area the panel draws in (large card, small tiles, countermeasure row), in the HUD canvas's local
        /// space. Zero size when nothing shows. Other HUD parts keep clear of it.
        /// </summary>
        public Rect Content(RectTransform canvas)
        {
            if (contentW <= 0f || contentH <= 0f || canvas == null) return default;
            Vector2 min = root.rect.min;
            Vector3 a = canvas.InverseTransformPoint(root.TransformPoint(new Vector3(min.x, min.y, 0f)));
            Vector3 b = canvas.InverseTransformPoint(root.TransformPoint(new Vector3(min.x + contentW, min.y + contentH, 0f)));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        private float contentW, contentH;

        private class Card
        {
            public SlantCard bg;
            public Image icon, reload;
            public TextMeshProUGUI name, ammo;
        }

        private class Mini
        {
            public bool used;
            public SlantCard bg;
            public CanvasGroup group;
            public Image icon, reload;
            public TextMeshProUGUI name, ammo;
        }

        private class Tile
        {
            public RectTransform rt;
            public Image[] border;
            public Image icon, reload;
            public TextMeshProUGUI count, name;
        }

        public WeaponsPanel(Transform parent)
        {
            root = Ui.Place(Ui.Rect("Weapons", parent), Vector2.zero, Vector2.zero, new Vector2(32, 32), new Vector2(900, 160));
        }

        private Card MakeCard(int i)
        {
            var c = new Card();
            c.bg = Ui.Slant(root, "Card" + i, Ui.CCard, Ui.CEdge, 0f);
            c.bg.Slant = 0f; // straight (design: no tilt)
            RectTransform rt = c.bg.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;

            c.icon = Ui.Image(rt, "Icon", Color.white);
            c.icon.preserveAspect = true;
            Ui.Place(c.icon.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(14, -9), new Vector2(IconW, IconH));

            c.name = Ui.Label(rt, "Name", 15, Ui.CText, TextAlignmentOptions.BottomLeft, bold: true);
            c.ammo = Ui.Label(rt, "Ammo", 22, Ui.CText, TextAlignmentOptions.MidlineLeft, bold: true);
            c.ammo.overflowMode = TextOverflowModes.Overflow;
            c.reload = ReloadBar(rt);
            return c;
        }

        private Mini MakeMini(int i)
        {
            var m = new Mini();
            m.bg = Ui.Slant(root, "Mini" + i, new Color(12 / 255f, 16 / 255f, 20 / 255f, 0.62f), Ui.CEdge, 0f);
            m.bg.Slant = 0f;
            RectTransform rt = m.bg.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
            rt.sizeDelta = new Vector2(MiniW, MiniH);
            m.group = m.bg.gameObject.AddComponent<CanvasGroup>();
            m.group.blocksRaycasts = false;
            Color fg = new Color32(0xC4, 0xCD, 0xD4, 255);

            m.icon = Ui.Image(rt, "Icon", fg);
            m.icon.preserveAspect = true;
            Ui.Place(m.icon.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(9, -1), new Vector2(38, 15));

            m.name = Ui.Label(rt, "Name", 12, fg, TextAlignmentOptions.MidlineLeft, bold: true);
            m.ammo = Ui.Label(rt, "Ammo", 17, Ui.CText, TextAlignmentOptions.MidlineRight, bold: true);
            m.ammo.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(m.ammo.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-9, -1), new Vector2(40, 24));
            m.reload = ReloadBar(rt);
            return m;
        }

        private Mini Take()
        {
            Mini m = null;
            foreach (Mini x in minis) if (!x.used) { m = x; break; }
            if (m == null) { m = MakeMini(minis.Count); minis.Add(m); }
            m.used = true;
            m.bg.gameObject.SetActive(true);
            m.bg.rectTransform.SetAsLastSibling(); // a tile sliding out of the large card draws on top
            return m;
        }

        private static void Release(Mini m)
        {
            m.used = false;
            if (m.bg.gameObject.activeSelf) m.bg.gameObject.SetActive(false);
        }

        private Tile MakeTile(int i)
        {
            var t = new Tile();
            Image bg = Ui.Image(root, "CM" + i, Ui.CCard);
            t.rt = bg.rectTransform;
            t.rt.anchorMin = t.rt.anchorMax = t.rt.pivot = Vector2.zero;
            t.rt.sizeDelta = new Vector2(TileW, TileH);
            Ui.Border(t.rt, Ui.Amber, 2f);
            t.border = new Image[4];
            for (int b = 0; b < 4; b++) t.border[b] = t.rt.GetChild(b).GetComponent<Image>();
            t.icon = Ui.Image(t.rt, "Icon", Color.white);
            t.icon.preserveAspect = true;
            Ui.Place(t.icon.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -4), new Vector2(30, 26));
            t.count = Ui.Label(t.rt, "Count", 22, Ui.CText, TextAlignmentOptions.Center, bold: true);
            t.count.overflowMode = TextOverflowModes.Overflow; // 22px text is taller than its 24px box: Ellipsis hid it all
            Ui.Place(t.count.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -7), new Vector2(TileW, 24));
            t.name = Ui.Label(t.rt, "Name", 11, Ui.CDim, TextAlignmentOptions.Bottom, bold: true);
            Ui.Fill(t.name.rectTransform, 2, 0, 2, 5);
            t.reload = ReloadBar(t.rt);
            return t;
        }

        /// <summary>
        /// A thin amber bar along the bottom of a card that fills as an in-flight reload (Ace Combat Reloads)
        /// comes in. Hidden when nothing is reloading.
        /// </summary>
        private static Image ReloadBar(RectTransform card)
        {
            Image bar = Ui.Image(card, "Reload", Ui.Amber);
            RectTransform rt = bar.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = Vector2.zero;
            rt.offsetMin = new Vector2(2f, 2f);
            rt.offsetMax = new Vector2(2f, 5f);
            bar.gameObject.SetActive(false);
            return bar;
        }

        private static void ShowReload(Image bar, float progress)
        {
            bool on = progress >= 0f;
            if (bar.gameObject.activeSelf != on) bar.gameObject.SetActive(on);
            if (on) bar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(progress), 0f);
        }

        /// <summary>Shrinks a text below maxSize (never under minSize) so it fits width; returns its drawn width.</summary>
        private static float Fit(TextMeshProUGUI t, float maxSize, float minSize, float width)
        {
            t.fontSize = maxSize;
            float w = t.GetPreferredValues(t.text).x;
            t.fontSize = HudLayoutMath.FitFontSize(maxSize, minSize, w, width);
            return w * t.fontSize / maxSize;
        }

        /// <summary>Ammo text with the reload reserve when Ace Combat Reloads tracks one, and the reload progress.</summary>
        private static string AmmoFor(Aircraft ac, WeaponStation st, out float progress)
        {
            bool tracked = AceCombatReloadsCompat.Station(ac, st, out int reserve, out progress);
            return AmmoText.Format(st.Ammo, tracked, reserve);
        }

        public void Update(Aircraft ac)
        {
            // --- weapons: selected one large, the rest small, two rows, column by column ---
            WeaponStation current = ac.weaponManager != null ? ac.weaponManager.currentWeaponStation : null;
            const float baseY = 0f;
            if (big == null) big = MakeCard(0);

            WeaponStation shown = null;
            foreach (WeaponStation st in ac.weaponStations)
                if (st != null && st.WeaponInfo != null && (shown == null || st == current)) { shown = st; if (st == current) break; }

            bool any = shown != null;
            if (big.bg.gameObject.activeSelf != any) big.bg.gameObject.SetActive(any);
            if (any) DrawBig(ac, shown, baseY);

            // Small tiles follow the cycling order: the station after the selected one first, wrapping
            // round, so the top-left tile is always what "next weapon" picks. Each tile belongs to one
            // station and slides to its new slot when the order changes; the weapon leaving the large
            // card starts from the large card's spot.
            if (ac != lastAc) { lastAc = ac; foreach (var kv in tileOf) Release(kv.Value); tileOf.Clear(); }
            listed.Clear();
            foreach (WeaponStation st in ac.weaponStations)
                if (st != null && st.WeaponInfo != null) listed.Add(st);
            order.Clear();
            int at = shown != null ? listed.IndexOf(shown) : -1;
            for (int step = 1; step <= listed.Count; step++)
            {
                WeaponStation st = listed[((at + step) % listed.Count + listed.Count) % listed.Count];
                if (st != shown && !order.Contains(st)) order.Add(st);
            }

            gone.Clear();
            foreach (var kv in tileOf) if (!order.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (WeaponStation st in gone) { Release(tileOf[st]); tileOf.Remove(st); }

            float ease = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
            for (int mi = 0; mi < order.Count; mi++)
            {
                WeaponStation st = order[mi];
                int col = mi / 2, row = mi % 2; // row 0 on top
                Vector2 slot = new Vector2(BigW + 10f + col * (MiniW + MiniGap), baseY + (row == 0 ? MiniH + MiniGap : 0f));
                if (!tileOf.TryGetValue(st, out Mini m))
                {
                    m = Take();
                    tileOf[st] = m;
                    // a weapon that just left the large card slides out from it; others appear in place
                    m.bg.rectTransform.anchoredPosition = big != null && big.bg.gameObject.activeSelf ? new Vector2(0f, baseY + MiniH + MiniGap) : slot;
                }
                RectTransform rt = m.bg.rectTransform;
                Vector2 p = Vector2.Lerp(rt.anchoredPosition, slot, ease);
                rt.anchoredPosition = (p - slot).sqrMagnitude < 0.04f ? slot : p;

                WeaponInfo info = st.WeaponInfo;
                m.icon.sprite = Ui.LineIcon(info.weaponIcon);
                m.icon.enabled = info.weaponIcon != null;
                Ui.SetText(m.name, WeaponName(info));
                Ui.SetText(m.ammo, AmmoFor(ac, st, out float reloading));
                ShowReload(m.reload, reloading);
                float ammoW = Fit(m.ammo, 17f, 10f, MiniAmmoMax); // "1000+3000" shrinks rather than covering the name
                m.ammo.rectTransform.sizeDelta = new Vector2(Mathf.Max(40f, ammoW), 24f);
                Ui.Place(m.name.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(51, -1), new Vector2(MiniW - 51 - 9 - ammoW - 5, 20));
                m.group.alpha = st.Ammo <= 0 ? 0.45f : 1f;
                m.bg.Edge = mi == 0 ? new Color(1f, 0.71f, 0.28f, 0.6f) : Ui.CEdge; // next weapon: faint amber edge
            }

            // --- countermeasure tiles: their own row above weapon 1 ---
            float ty = baseY + CardSelH + Gap;
            int t = 0;
            CountermeasureManager cm = ac.countermeasureManager;
            IList list = cm != null ? CmReflect.Stations(cm) : null;
            if (list != null)
            {
                for (int s = 0; s < list.Count; s++)
                {
                    object station = list[s];
                    if (station == null) continue;
                    if (t >= tiles.Count) tiles.Add(MakeTile(t));
                    Tile tile = tiles[t];
                    if (!tile.rt.gameObject.activeSelf) tile.rt.gameObject.SetActive(true);
                    tile.rt.anchoredPosition = new Vector2(t * (TileW + Gap), ty);
                    bool active = s == cm.activeIndex;
                    int ammo = CmReflect.Ammo(station);
                    Color col = active ? Ui.Amber : Ui.CText;
                    foreach (Image b in tile.border) b.color = active ? Ui.Amber : new Color(1, 1, 1, 0.14f);
                    tile.icon.sprite = Ui.LineIcon(CmReflect.Icon(station));
                    tile.icon.enabled = tile.icon.sprite != null;
                    tile.icon.color = col;
                    bool tracked = AceCombatReloadsCompat.Countermeasure(ac, CmReflect.RawName(station), out int reserve, out float reloading);
                    Ui.SetText(tile.count, AmmoText.Format(ammo, tracked, reserve));
                    Fit(tile.count, 22f, 12f, TileW - 6f);
                    ShowReload(tile.reload, reloading);
                    tile.count.color = ammo <= 0 ? new Color(1, 1, 1, 0.4f) : col;
                    Ui.SetText(tile.name, ShortCm(CmReflect.Name(station)));
                    t++;
                }
            }
            for (int k = t; k < tiles.Count; k++)
                if (tiles[k].rt.gameObject.activeSelf) tiles[k].rt.gameObject.SetActive(false);

            TilesTop = 32f + ty + TileH;
            TilesRight = 32f + (t > 0 ? t * (TileW + Gap) - Gap : 0f);

            int cols = (order.Count + 1) / 2;
            contentW = !any && order.Count == 0 && t == 0 ? 0f
                : Mathf.Max(any ? BigW : 0f, cols > 0 ? BigW + 10f + cols * (MiniW + MiniGap) - MiniGap : 0f, t > 0 ? t * (TileW + Gap) - Gap : 0f);
            contentH = t > 0 ? ty + TileH : any || order.Count > 0 ? Mathf.Max(CardSelH, 2f * MiniH + MiniGap) : 0f;
        }

        private void DrawBig(Aircraft ac, WeaponStation st, float baseY)
        {
            Card c = big;
            RectTransform rt = c.bg.rectTransform;
            rt.anchoredPosition = new Vector2(0f, baseY);
            rt.sizeDelta = new Vector2(BigW, CardSelH);
            c.bg.color = Ui.CCardStrong;
            c.bg.Edge = Ui.Amber;
            Color fg = st.Ammo <= 0 ? new Color(0.77f, 0.8f, 0.83f, 0.45f) : Color.white;

            WeaponInfo info = st.WeaponInfo;
            c.icon.sprite = Ui.LineIcon(info.weaponIcon);
            c.icon.enabled = info.weaponIcon != null;
            c.icon.color = fg;
            Ui.SetText(c.name, WeaponName(info));
            c.name.color = fg;
            Ui.Place(c.name.rectTransform, Vector2.zero, Vector2.zero, new Vector2(14, 6), new Vector2(BigW - 26, 22));
            Ui.SetText(c.ammo, AmmoFor(ac, st, out float reloading));
            ShowReload(c.reload, reloading);
            Fit(c.ammo, 30f, 14f, BigW - IconW - 24f);
            c.ammo.color = st.Ammo <= 0 ? fg : Ui.Amber;
            // ammo sits right of the icon, centred on it
            Ui.Place(c.ammo.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(14 + IconW + 6, -9 + (34 - IconH) / 2f), new Vector2(BigW - IconW - 24, 34));
        }

        private static string WeaponName(WeaponInfo info)
        {
            string name = string.IsNullOrEmpty(info.shortName) ? info.weaponName : info.shortName;
            return (name ?? "").ToUpperInvariant();
        }

        /// <summary>"IR FLARES" → "FLARE", "RADAR ECM" → "ECM"; else the last word.</summary>
        private static string ShortCm(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            if (name.Contains("FLARE")) return "FLARE";
            if (name.Contains("CHAFF")) return "CHAFF";
            if (name.Contains("ECM") || name.Contains("JAM")) return "ECM";
            int sp = name.LastIndexOf(' ');
            return sp >= 0 ? name.Substring(sp + 1) : name;
        }

        /// <summary>CountermeasureManager keeps its stations in a private list of a private class.</summary>
        private static class CmReflect
        {
            private static FieldInfo listField, nameField, iconField, ammoField;
            private static bool ready, broken;

            private static bool Init(object station)
            {
                if (ready) return true;
                if (broken || station == null) return false;
                try
                {
                    Type t = station.GetType();
                    nameField = AccessTools.Field(t, "displayName");
                    iconField = AccessTools.Field(t, "icon");
                    ammoField = AccessTools.Field(t, "ammo");
                    ready = nameField != null && ammoField != null;
                    if (!ready) Broken("station fields not found");
                }
                catch (Exception e) { Broken(e.Message); }
                return ready;
            }

            private static void Broken(string why)
            {
                broken = true;
                Plugin.Log.LogWarning($"HUD: can't read countermeasures ({why}); those tiles will stay hidden.");
            }

            public static IList Stations(CountermeasureManager cm)
            {
                if (broken) return null;
                if (listField == null)
                {
                    listField = AccessTools.Field(typeof(CountermeasureManager), "countermeasureStations");
                    if (listField == null) { Broken("list not found"); return null; }
                }
                var list = listField.GetValue(cm) as IList;
                if (list == null || list.Count == 0 || !Init(list[0])) return null;
                return list;
            }

            public static string Name(object s) => RawName(s).ToUpperInvariant();
            public static string RawName(object s) => nameField.GetValue(s) as string ?? "";
            public static Sprite Icon(object s) => iconField?.GetValue(s) as Sprite;
            public static int Ammo(object s) => Convert.ToInt32(ammoField.GetValue(s));
        }
    }
}
