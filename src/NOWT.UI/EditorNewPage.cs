using System.Collections.Generic;
using NuclearOption.SavedMission;
using NuclearOption.SceneLoading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// A new mission: its name, who plays it, the sides they can join and its map. Every map the game knows is listed, the
    /// ones added by mods too, two to a row; more than fit scroll. Without a name it is the game's "Untitled Mission".
    /// </summary>
    internal sealed class EditorNewPage : EditorPage
    {
        private const float W = 880f, In = W - 2f * Pad, Half = (In - TileGap) / 2f;
        private const float NameY = Pad - 12f, PlayersY = NameY + HeadingH + ButtonH + Gap, SidesY = PlayersY + HeadingH + ButtonH + Gap;
        private const float MapY = SidesY + HeadingH + ButtonH + Gap, TilesY = MapY + HeadingH;
        private const float PictureH = 176f, TileH = PictureH + 56f;
        private static readonly string[] Players = { "Single player", "Multiplayer" }, Sides = { "Boscali", "Primeva" }; // the game's order and names

        private sealed class Choice { public Plate plate; public TextMeshProUGUI label; public Hit hit; public bool side; public int bit; }

        private sealed class Tile { public RectTransform rt; public Plate plate; public Image picture; public AspectRatioFitter fit; public TextMeshProUGUI name; public Hit hit; public MapDetails map; }

        private RectTransform box, tilesAt;
        private ScrollRect scroll;
        private TMP_InputField field;
        private TextMeshProUGUI taken;
        private readonly List<Choice> choices = new List<Choice>();
        private readonly List<Tile> tiles = new List<Tile>();

        private string name = "";
        private int players = 3, sides = 3;
        private MapDetails map;

        public override string Name => "New";
        public override string GoText => "CREATE MISSION";
        public override bool CanGo => map != null;
        public override TMP_InputField Field => field;

        public override void Build(RectTransform t)
        {
            choices.Clear();
            tiles.Clear();
            box = Panel(t, "New", Edge, PanelY, W, 200f);

            Caps(box, "Name", Pad, NameY, In);
            taken = S.Label(box, "Taken", Fc.Text, Caption, S.Red, Pad + 120f, NameY, In - 120f, HeadingH, 0f, TextAlignmentOptions.MidlineRight);
            H.ShrinkToFit(taken, 18f);
            field = H.SearchField(box, "NameField", Pad, NameY + HeadingH, In, ButtonH, MissionSaveLoad.UNTITLED_NAME, Reading, magnifier: false);
            field.text = name;
            field.onValueChanged.AddListener(s => { name = s ?? ""; CheckName(); });
            field.onEndEdit.AddListener(s =>
            {
                string safe = s ?? "";
                if (MissionSaveLoad.ValidateName(ref safe, allowEmpty: true)) field.text = safe; // no signs a file can't have
            });

            Caps(box, "Players", Pad, PlayersY, In);
            Caps(box, "Sides you can join", Pad, SidesY, In);
            for (int i = 0; i < 2; i++)
            {
                MakeChoice(Players[i], i, PlayersY + HeadingH, false);
                MakeChoice(Sides[i], i, SidesY + HeadingH, true);
            }

            Caps(box, "Map", Pad, MapY, In);
            scroll = Scroller(box, "Maps", Pad, TilesY, In, 100f, out tilesAt);
        }

        private void MakeChoice(string text, int i, float y, bool side)
        {
            var c = new Choice { side = side, bit = 1 << i };
            c.plate = SettingsScreen.NBtn(box, "Choice", Pad + i * (Half + TileGap), y, Half, ButtonH);
            c.label = S.Label(c.plate.transform, "T", Fc.TextMedium, 32f, S.Body, 0, 0, Half, ButtonH, 0f, TextAlignmentOptions.Center);
            c.label.text = text;
            c.hit = MenuKit.Hit(c.plate, () =>
            {
                if (side) sides = EditorText.Toggle(sides, c.bit);
                else players = EditorText.Toggle(players, c.bit);
            });
            choices.Add(c);
        }

        public override void Enter()
        {
            MapDetails[] maps = GameScenes.Loader != null ? GameScenes.Loader.Maps : new MapDetails[0];
            int n = 0;
            bool known = false;
            foreach (MapDetails m in maps)
            {
                if (m == null) continue;
                if (n >= tiles.Count) MakeTile();
                ShowMap(tiles[n], m, n);
                known |= m == map;
                n++;
            }
            for (int i = n; i < tiles.Count; i++) { tiles[i].map = null; tiles[i].rt.gameObject.SetActive(false); }
            if (!known) map = n > 0 ? tiles[0].map : null;

            int rows = (n + 1) / 2;
            float h = rows * TileH + Mathf.Max(0, rows - 1) * TileGap, view = PanelFit.Height(h, PanelMost - TilesY - Pad);
            tilesAt.sizeDelta = new Vector2(In, h);
            MoveScroller(scroll, Pad, TilesY, In, view);
            box.sizeDelta = new Vector2(W, TilesY + view + Pad);
            CheckName();
        }

        private void MakeTile()
        {
            var t = new Tile();
            t.plate = SettingsScreen.NBox(tilesAt, "Map", 0, 0, Half, TileH, Color.clear);
            t.rt = t.plate.rectTransform;
            Image frame = MenuKit.Box(t.rt, "Frame", 0, 0, Half, PictureH, S.Inset);
            frame.gameObject.AddComponent<RectMask2D>();
            t.picture = Ui.Image(frame.transform, "Picture", Color.white);
            t.picture.raycastTarget = false;
            RectTransform p = t.picture.rectTransform;
            p.anchorMin = p.anchorMax = p.pivot = new Vector2(0.5f, 0.5f);
            p.anchoredPosition = Vector2.zero;
            t.fit = t.picture.gameObject.AddComponent<AspectRatioFitter>();
            t.fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            t.name = H.Cut(t.rt, "Name", Fc.TextMedium, 30f, S.Body, 16f, PictureH, Half - 32f, TileH - PictureH);
            H.ShrinkToFit(t.name, 22f);
            t.hit = MenuKit.Hit(t.plate, () => map = t.map);
            tiles.Add(t);
        }

        private static void ShowMap(Tile t, MapDetails m, int at)
        {
            t.map = m;
            t.rt.gameObject.SetActive(true);
            t.rt.anchoredPosition = new Vector2(at % 2 * (Half + TileGap), -(at / 2) * (TileH + TileGap));
            Ui.SetText(t.name, MissionsScreen.Esc(string.IsNullOrEmpty(m.MapName) ? m.JsonKey.Path : m.MapName));
            t.picture.sprite = m.MapImage;
            t.picture.enabled = m.MapImage != null;
            if (m.MapImage != null && m.MapImage.rect.height > 0f) t.fit.aspectRatio = m.MapImage.rect.width / m.MapImage.rect.height;
        }

        /// <summary>A name that is already used is allowed, as in the game; saving then asks.</summary>
        private void CheckName()
        {
            string used = null;
            bool there = !string.IsNullOrWhiteSpace(name) && MissionGroup.UserGroup.Exist(name, out used);
            Ui.SetText(taken, there ? $"You already have “{MissionsScreen.Esc(used)}”" : "");
        }

        public override void Draw()
        {
            foreach (Choice c in choices)
            {
                bool on = ((c.side ? sides : players) & c.bit) != 0;
                SettingsScreen.PaintPlate(c.plate, on, c.hit.hover);
                c.label.color = on || c.hit.hover ? S.White : S.Dim;
            }
            foreach (Tile t in tiles)
            {
                if (t.map == null) continue;
                bool on = t.map == map;
                t.plate.SetPicked(on);
                t.plate.SetFill(t.hit.hover ? S.Hover : Color.clear);
                t.name.color = on || t.hit.hover ? S.White : S.Body;
                t.picture.color = on || t.hit.hover ? Color.white : new Color(0.72f, 0.72f, 0.72f);
            }
        }

        public override void Step(int by)
        {
            int n = tiles.FindIndex(t => t.map == null), at = tiles.FindIndex(t => t.map == map);
            if (n < 0) n = tiles.Count;
            if (n == 0) return;
            at = (at + by + n) % n;
            map = tiles[at].map;
            float top = at / 2 * (TileH + TileGap), room = scroll.viewport.sizeDelta.y, most = Mathf.Max(0f, tilesAt.sizeDelta.y - room);
            tilesAt.anchoredPosition = new Vector2(0f, Mathf.Clamp(Mathf.Clamp(tilesAt.anchoredPosition.y, top + TileH - room, top), 0f, most));
        }

        public override void Go()
        {
            if (map == null) return;
            string title = name;
            MissionSaveLoad.ValidateName(ref title, allowEmpty: false); // "Untitled Mission" without one
            var join = new List<string>();
            for (int i = 0; i < Sides.Length; i++) if ((sides & 1 << i) != 0) join.Add(Sides[i]);
            EditorScreen.Start(new NewMissionConfig(title, map.JsonKey, ((PlayerModeFlags)players).ToMode(), join));
        }
    }
}
