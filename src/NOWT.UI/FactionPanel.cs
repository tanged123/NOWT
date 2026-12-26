using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using Player = NuclearOption.Networking.Player;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// The two faction panels beside the full-screen map (the map's top left and top right buttons) in NOWT's look:
    /// a side's score, funds, warheads and bases, and its forces, reserves, losses, bases, players or totals. Each is
    /// drawn inside the game's own panel (InfoPanel_Faction), which keeps opening, closing and placing it; only the
    /// game's contents are made invisible. Lists show what a side has, by name, instead of a cell for every aircraft
    /// that is installed. The numbers are the ones the game's panel reads. After an error the game's contents return.
    /// </summary>
    internal static class FactionPanel
    {
        private const float W = 450, Pad = 18, In = W - 2 * Pad;
        private const float TabsY = 126, TabH = 26, TabGap = 6, BodyY = TabsY + 2 * TabH + TabGap + 12;
        private const float MaxH = 880, FootPad = 14, ScrollW = 14; // the game gives its panels 900
        private const float MaxBody = MaxH - BodyY - FootPad;
        private const float Every = 1f; // seconds between two reads, like the game's panel

        private enum View { Forces, Reserves, Losses, Bases, Players, Totals }
        private static readonly string[] ViewNames = { "FORCES", "RESERVES", "LOSSES", "BASES", "PLAYERS", "TOTALS" };

        private static readonly List<Panel> panels = new List<Panel>();
        private static VirtualMFD mfd;
        private static float nextFind;
        private static bool failed;

        public static void LateUpdate()
        {
            if (failed || (!DynamicMap.mapMaximized && !panels.Exists(p => p.Shown))) return;
            try
            {
                bool on = DynamicMap.mapMaximized && Plugin.Cfg.NewHud.Value && !ModCompat.UiPlus.OwnsHud && Plugin.AllowedHere();
                if (on) Find();
                foreach (Panel p in panels) p.Update(on);
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Map faction panels error, using the game's own from now on: {e}");
                foreach (Panel p in panels)
                    try { p.Update(false); } catch { /* the scene is going away */ }
            }
        }

        /// <summary>The panels belong to the mission's scene, so every mission has new ones.</summary>
        private static void Find()
        {
            if (mfd != null || Time.unscaledTime < nextFind) return;
            nextFind = Time.unscaledTime + 1f;
            panels.Clear();
            mfd = UnityEngine.Object.FindObjectOfType<VirtualMFD>();
            if (mfd == null) return;
            foreach (InfoPanel_Faction f in mfd.GetComponentsInChildren<InfoPanel_Faction>(true))
                if (f.screen != null && f.screen.displayPanel != null) panels.Add(new Panel(f));
        }

        private sealed class Panel
        {
            private readonly InfoPanel_Faction game;
            private readonly Image gameBack;
            private readonly bool gameBackOn;
            private CanvasGroup veil;
            private bool shown;
            public bool Shown => shown && game != null;

            private RectTransform root, content;
            private ScrollRect scroll;
            private Image emblem;
            private TextMeshProUGUI name, side, score, funds, warheads, bases;
            private readonly HangarScreen.SBtn[] tabs = new HangarScreen.SBtn[ViewNames.Length];
            private View view;
            private float nextRead;

            public Panel(InfoPanel_Faction game)
            {
                this.game = game;
                gameBack = game.GetComponent<Image>();
                gameBackOn = gameBack != null && gameBack.enabled;
            }

            public void Update(bool on)
            {
                if (game == null) return;
                bool show = on && game.screen.isActive && game.factionHQ != null;
                if (show && root == null) Build();
                if (show != shown) Show(show);
                if (!show) return;
                for (int i = 0; i < tabs.Length; i++)
                {
                    tabs[i].gold = i == (int)view;
                    HangarScreen.Paint(tabs[i], true);
                }
                if (Time.unscaledTime < nextRead) return;
                nextRead = Time.unscaledTime + Every;
                Read(game.factionHQ);
            }

            private void Show(bool show)
            {
                shown = show;
                if (veil == null)
                {
                    GameObject g = game.screen.displayPanel;
                    veil = g.GetComponent<CanvasGroup>();
                    if (veil == null) veil = g.AddComponent<CanvasGroup>();
                }
                veil.alpha = show ? 0f : 1f;
                veil.blocksRaycasts = !show;
                if (gameBack != null) gameBack.enabled = gameBackOn && !show;
                if (root != null) root.gameObject.SetActive(show);
                nextRead = 0f;
            }

            // ---------- building ----------

            private void Build()
            {
                Image box = SS.NBox(game.screen.transform, "NOWT", 0, 0, W, 300, out _);
                box.raycastTarget = true; // clicks and the wheel stay off what is behind it
                root = box.rectTransform;
                Vector2 mid = new Vector2(0.5f, 0.5f);
                root.anchorMin = root.anchorMax = root.pivot = mid;
                root.anchoredPosition = Vector2.zero;

                emblem = MenuKit.Box(root, "Emblem", Pad, 14, 42, 42, Color.white);
                emblem.preserveAspect = true;
                name = SS.W(root, "Name", 14, S.White, Pad + 56, 12, In - 56, 26);
                name.overflowMode = TextOverflowModes.Ellipsis;
                side = SS.W(root, "Side", 9, S.Dim, Pad + 56, 36, In - 56, 20);

                score = Stat(0, "SCORE");
                funds = Stat(1, "FUNDS");
                warheads = Stat(2, "WARHEADS");
                bases = Stat(3, "BASES");

                float w = (In - 2 * TabGap) / 3f;
                for (int i = 0; i < tabs.Length; i++)
                {
                    View v = (View)i;
                    tabs[i] = HangarScreen.MakeBtn(root, "Tab" + v, Pad + i % 3 * (w + TabGap), TabsY + i / 3 * (TabH + TabGap), TabH,
                        ViewNames[i], false, () => Pick(v), w, 9f);
                }
                scroll = HangarScreen.Scroller(root, "Body", Pad, BodyY, In, 10, out content);
                Pick(view);
            }

            private TextMeshProUGUI Stat(int i, string caption)
            {
                float w = In / 4f, x = Pad + i * w;
                SS.W(root, caption, 8, S.Dim, x, 68, w, 18).text = caption;
                return S.Label(root, caption + "Value", Fc.TextMedium, 21, S.White, x, 86, w, 28);
            }

            private void Pick(View v)
            {
                view = v;
                content.anchoredPosition = Vector2.zero;
                nextRead = 0f;
            }

            // ---------- contents ----------

            private float y; // where the next line of the body goes
            private int usedWide, usedText, usedLines, usedHits;
            private readonly List<TextMeshProUGUI> wide = new List<TextMeshProUGUI>(), text = new List<TextMeshProUGUI>();
            private readonly List<Image> lines = new List<Image>();
            private readonly List<Hit> hits = new List<Hit>();
            private const float BodyW = In - ScrollW, LineH = 23, HeadH = 30;

            private void Read(FactionHQ hq)
            {
                FactionHQ mine = SceneSingleton<DynamicMap>.i != null ? SceneSingleton<DynamicMap>.i.HQ : null;
                emblem.sprite = hq.faction.factionColorLogo;
                emblem.enabled = emblem.sprite != null;
                Ui.SetText(name, hq.faction.factionName.ToUpperInvariant());
                Ui.SetText(side, mine == null ? hq.faction.factionTag : hq == mine ? "YOUR SIDE" : "OPPOSING SIDE");
                Airbase[] airbases = hq.GetAirbases().ToArray();
                Ui.SetText(score, hq.factionScore.ToString("N1"));
                Ui.SetText(funds, UnitConverter.ValueReading(hq.factionFunds));
                funds.color = hq.factionFunds < 0f ? S.Red : S.White;
                Ui.SetText(warheads, hq.GetWarheadStockpile().ToString());
                Ui.SetText(bases, airbases.Length.ToString());

                y = 0f;
                usedWide = usedText = usedLines = usedHits = 0;
                MissionStatsTracker stats = hq.missionStatsTracker;
                switch (view)
                {
                    case View.Forces:
                        Units(stats.currentUnits, stats.units.aircraft.current, stats.units.ships.current, stats.units.vehicles.current, stats.units.buildings.current, S.White);
                        break;
                    case View.Losses:
                        Units(stats.lostUnits, stats.units.aircraft.lost, stats.units.ships.lost, stats.units.vehicles.lost, stats.units.buildings.lost, S.Red);
                        break;
                    case View.Reserves: Reserves(hq); break;
                    case View.Bases: Bases(airbases); break;
                    case View.Players: Players(hq); break;
                    case View.Totals:
                        Table("VALUE", stats.value, UnitConverter.ValueReading);
                        Table("MANPOWER", stats.manpower, n => n.ToString("N0"));
                        break;
                }
                Hide(wide, usedWide);
                Hide(text, usedText);
                Hide(lines, usedLines);
                Hide(hits, usedHits);

                float body = Mathf.Clamp(y, LineH, MaxBody);
                content.sizeDelta = new Vector2(In, y);
                scroll.viewport.sizeDelta = new Vector2(In, body);
                ((RectTransform)scroll.verticalScrollbar.transform).sizeDelta = new Vector2(6, body);
                root.sizeDelta = new Vector2(W, BodyY + body + FootPad);
            }

            private void Units(IEnumerable<KeyValuePair<UnitDefinition, int>> units, float aircraft, float ships, float vehicles, float buildings, Color c)
            {
                KeyValuePair<UnitDefinition, int>[] all = units.Where(u => u.Key != null).ToArray();
                Group("AIRCRAFT", (int)aircraft, all.Where(u => u.Key is AircraftDefinition).Select(ByName), c);
                Group("SHIPS", (int)ships, all.Where(u => u.Key is ShipDefinition).Select(ByName), c);
                Group("VEHICLES", (int)vehicles, all.Where(u => u.Key is VehicleDefinition).Select(VehicleRow), c);
                Group("BUILDINGS", (int)buildings, all.Where(u => u.Key is BuildingDefinition)
                    .Select(u => new ForceRow(ForceTally.BuildingName(((BuildingDefinition)u.Key).buildingType.ToString()), u.Value)), c);
            }

            private static ForceRow ByName(KeyValuePair<UnitDefinition, int> u) => new ForceRow(u.Key.unitName, u.Value);

            private static ForceRow VehicleRow(KeyValuePair<UnitDefinition, int> u) =>
                new ForceRow(ForceTally.VehicleName(((VehicleDefinition)u.Key).vehicleType.ToString()), u.Value);

            private void Reserves(FactionHQ hq)
            {
                List<ForceRow> aircraft = ForceTally.Rows(hq.AircraftSupply.Where(a => a.Key != null).Select(a => new ForceRow(a.Key.unitName, a.Value.Count)));
                List<ForceRow> vehicles = ForceTally.Rows(hq.VehicleSupply.Where(v => v.Key != null)
                    .Select(v => VehicleRow(new KeyValuePair<UnitDefinition, int>(v.Key, v.Value.Count))));
                Group("AIRCRAFT", ForceTally.Total(aircraft), aircraft, S.White);
                Group("VEHICLES", ForceTally.Total(vehicles), vehicles, S.White);
            }

            /// <summary>A heading with the total, then the entries in two columns.</summary>
            private void Group(string title, int total, IEnumerable<ForceRow> counts, Color c)
            {
                Heading(title);
                Text(total.ToString("N0"), BodyW - 100, 100, 19, total > 0 ? c : S.Faint, true, HeadH);
                y += HeadH + 2;
                List<ForceRow> rows = ForceTally.Rows(counts);
                const float gap = 22;
                float w = (BodyW - gap) / 2f, top = y;
                for (int i = 0; i < rows.Count; i++)
                {
                    (int column, int line) = ForceTally.Slot(i, rows.Count, 2);
                    float x = column * (w + gap);
                    y = top + line * LineH;
                    Text(rows[i].Name, x, w - 40, 16, S.Body);
                    Text(rows[i].Count.ToString(), x + w - 40, 40, 16, c, true);
                }
                y = top + ForceTally.Lines(rows.Count, 2) * LineH + 6;
            }

            // the game's hangar codes, as its own panel counts them
            private static readonly string[] HangarCodes = { "HGR-H", "HGR-M", "REV", "HPAD" };
            private static readonly string[] BaseColumns = { "SHELT", "MED", "REV", "PAD", "NUKE" };

            private void Bases(Airbase[] airbases)
            {
                if (airbases.Length == 0) { Note("No bases."); return; }
                const float w = 46;
                float x0 = BodyW - BaseColumns.Length * w;
                Heading("BASE");
                for (int i = 0; i < BaseColumns.Length; i++) Wide(BaseColumns[i], 7.5f, S.Dim, x0 + i * w, w, true);
                y += HeadH + 2;
                foreach (Airbase a in airbases.OrderBy(a => a.TryGetAttachedUnit(out _)).ThenBy(a => a.SavedAirbase.DisplayName, StringComparer.OrdinalIgnoreCase))
                {
                    bool carrier = a.TryGetAttachedUnit(out _);
                    Hangar[] open = a.hangars.Where(h => h != null && !h.Disabled && h.attachedUnit != null).ToArray();
                    Text(a.SavedAirbase.DisplayName, 0, x0 - 4, 16, open.Length > 0 ? S.Body : S.Dim);
                    if (carrier) Text(open.Length == 1 ? "1 deck hangar" : $"{open.Length} deck hangars", x0, 4 * w, 15, open.Length > 0 ? S.White : S.Faint, true);
                    else
                        for (int i = 0; i < HangarCodes.Length; i++)
                            Number(open.Count(h => h.attachedUnit.definition.code == HangarCodes[i]), x0 + i * w, w);
                    Number(a.GetWarheads(), x0 + 4 * w, w);
                    y += LineH;
                }
            }

            private void Number(int n, float x, float w) => Text(n.ToString(), x, w, 16, n > 0 ? S.White : S.Faint, true);

            private void Players(FactionHQ hq)
            {
                Player[] players = hq.factionPlayers.Select(p => p.Player).Where(p => p != null).OrderByDescending(p => p.PlayerScore).ToArray();
                if (players.Length == 0) { Note("No players on this side."); return; }
                bool watching = SceneSingleton<DynamicMap>.i.HQ == null;
                Heading("PLAYER");
                Wide("AIRCRAFT", 7.5f, S.Dim, 160, 76, false);
                Wide("RANK", 7.5f, S.Dim, 232, 40, true);
                Wide("SCORE", 7.5f, S.Dim, 272, 56, true);
                Wide("FUNDS", 7.5f, S.Dim, 328, BodyW - 328, true);
                y += HeadH + 2;
                foreach (Player p in players)
                {
                    Aircraft ac = p.Aircraft;
                    bool followed = watching && ac != null && SceneSingleton<CameraStateManager>.i.followingUnit == ac;
                    Text(p.GetDisplayName(PlayerNameContext.Other), 0, 154, 16, followed ? S.Gold : S.White);
                    Text(ac != null ? ac.definition.code : "-", 160, 76, 16, S.Body);
                    Text(p.PlayerRank.ToString(), 232, 40, 16, S.Body, true);
                    Text(p.PlayerScore.ToString("N1"), 272, 56, 16, S.Body, true);
                    Text(UnitConverter.ValueReading(p.Allocation), 328, BodyW - 328, 16, S.Body, true);
                    if (watching && ac != null) Click(() => Follow(p, followed));
                    y += LineH;
                }
                if (watching) { y += 8; Note("Click a player to follow their aircraft."); }
            }

            /// <summary>What a click on a player does in the game's panel (InfoPanel_PlayerEntry), for spectators.</summary>
            private void Follow(Player p, bool stop)
            {
                DynamicMap map = SceneSingleton<DynamicMap>.i;
                if (map == null || map.HQ != null || p == null || p.Aircraft == null) return;
                SceneSingleton<GameplayUI>.i.SpectatorPanelDeselectAll();
                map.DeselectAllIcons();
                if (!stop) map.SelectIcon(p.Aircraft);
                SceneSingleton<CameraStateManager>.i.SetFollowingUnit(stop ? null : p.Aircraft);
                map.Maximize();
                nextRead = 0f;
            }

            private void Table(string title, MissionStatsTracker.TypeStat s, Func<float, string> show)
            {
                const float x0 = 84;
                float w = (BodyW - x0) / 4f;
                Heading(title);
                Wide("TOTAL", 7.5f, S.Dim, x0, w, true);
                Wide("NOW", 7.5f, S.Dim, x0 + w, w, true);
                Wide("SPENT", 7.5f, S.Dim, x0 + 2 * w, w, true);
                Wide("LOST", 7.5f, S.Dim, x0 + 3 * w, w, true);
                y += HeadH + 2;
                void Row(string what, MissionStatsTracker.Stat n)
                {
                    Text(what, 0, x0, 16, S.Body);
                    void Cell(int i, float v, Color c) => Text(show(v), x0 + i * w, w, 16, v > 0f ? c : S.Faint, true);
                    Cell(0, n.total, S.White);
                    Cell(1, n.current, S.White);
                    Cell(2, n.spent, S.White);
                    Cell(3, n.lost, S.Red);
                    y += LineH;
                }
                Row("All", s.total);
                Row("Aircraft", s.aircraft);
                Row("Ships", s.ships);
                Row("Vehicles", s.vehicles);
                Row("Buildings", s.buildings);
                y += 10;
            }

            // ---------- lines of the body, reused from one read to the next ----------

            private void Heading(string title)
            {
                Wide(title, 10, S.Gold, 0, 150, false);
                if (usedLines == lines.Count) lines.Add(MenuKit.Box(content, "Line", 0, 0, BodyW, 1, SS.RowLine));
                Image line = lines[usedLines++];
                line.gameObject.SetActive(true);
                MenuKit.Move(line.rectTransform, 0, y + HeadH - 1, BodyW, 1);
            }

            private void Wide(string s, float size, Color c, float x, float w, bool right)
            {
                if (usedWide == wide.Count) wide.Add(SS.W(content, "Caption", size, c, 0, 0, w, HeadH));
                Put(wide[usedWide++], s, size, c, x, w, right, HeadH);
            }

            private void Text(string s, float x, float w, float size, Color c, bool right = false, float h = LineH)
            {
                if (usedText == text.Count) text.Add(HangarScreen.Cut(content, "Text", Fc.Text, size, c, 0, 0, w, h));
                Put(text[usedText++], s, size, c, x, w, right, h);
            }

            private void Note(string s)
            {
                Text(s, 0, BodyW, 16, S.Dim);
                y += LineH;
            }

            private void Put(TextMeshProUGUI t, string s, float size, Color c, float x, float w, bool right, float h)
            {
                t.gameObject.SetActive(true);
                if (t.fontSize != size) t.fontSize = size;
                t.color = c;
                t.alignment = right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
                MenuKit.Move(t.rectTransform, x, y, w, h);
                Ui.SetText(t, s);
            }

            private void Click(Action click)
            {
                if (usedHits == hits.Count) hits.Add(MenuKit.Hit(MenuKit.Box(content, "Hit", 0, 0, BodyW, LineH, Color.clear), null));
                Hit hit = hits[usedHits++];
                hit.gameObject.SetActive(true);
                MenuKit.Move((RectTransform)hit.transform, 0, y, BodyW, LineH);
                hit.click = click;
            }

            private static void Hide<T>(List<T> pool, int used) where T : Component
            {
                for (int i = used; i < pool.Count; i++)
                    if (pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
            }
        }
    }
}
