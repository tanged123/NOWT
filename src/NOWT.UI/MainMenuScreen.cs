using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOWT.Core.Ui;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using F = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Main menu over the live menu world, Sortie style (main menu canvas, board "Sortie · Main menu"): two thin black
    /// bands, the top one with the game's logo, versions and Early Access links, the bottom one with the menu in one
    /// row and, under it, the hovered entry's description, key hints and the classic menu link. The world stays in
    /// view between them (sizes: Compact). Opening an entry slides the bands off (top up, bottom down) and then runs the game's
    /// own action through MainMenuWorld; coming back slides them in again. H hides and shows them.
    /// </summary>
    internal static class MainMenuScreen
    {
        private enum Item { Missions, Aces, Multiplayer, Editor, Encyclopedia, Workshop, Settings }

        private static readonly (Item item, string label, string desc)[] AllItems =
        {
            (Item.Missions, "MISSIONS", "Single-player missions and skirmishes"),
            (Item.Aces, "ACES", "Enemy ace squadrons: your record, rivals and difficulty"), // only with NO Aces High
            (Item.Multiplayer, "MULTIPLAYER", "Browse servers or host your own"),
            (Item.Editor, "MISSION EDITOR", "Build your own missions"),
            (Item.Encyclopedia, "ENCYCLOPEDIA", "Aircraft, weapons and vehicles"),
            (Item.Workshop, "WORKSHOP", "Steam Workshop missions and liveries"),
            (Item.Settings, "SETTINGS", "Graphics, audio, controls and key bindings"),
        };

        private static (Item item, string label, string desc)[] Items = AllItems; // the ones on the menu, set when it is built

        private enum Link { ChangeLog, ControlChanges, Community, Merch }

        private static readonly (Link link, string label, bool web)[] Links =
        {
            (Link.ChangeLog, "CHANGE LOG", true),
            (Link.ControlChanges, "CONTROL CHANGES", false),
            (Link.Community, "COMMUNITY", true),
            (Link.Merch, "MERCH", true),
        };

        // The game's links and logo, captured while its main menu scene is loaded (MainMenu.Awake).
        internal static string ChangelogUrl = "https://store.steampowered.com/news/app/2168680";
        internal static string LinktreeUrl = "https://linktr.ee/shockfrontstudios";
        internal static string MerchUrl = "https://tr.ee/wuaapf";
        internal static Sprite Logo; // static: kept loaded after the main menu scene goes
        internal static GameObject WorkshopPrefab; // the game's Workshop window, for Upload and Update

        private const float TopH = Strip, BottomH = 152f, ItemPad = 32f, ItemGap = 12f, RowTop = 12f, ItemH = 64f, FootTop = RowTop + ItemH + 10f, FootH = 48f;
        private const float SlideTime = 0.3f;

        private static GameObject root;
        private static bool failed, hidden;
        private static int sel;
        private static bool quitHot;
        private static float itemPad = ItemPad;
        private static float bands; // 0 = off screen, 1 = in place
        private static Action pending; // runs once the bands are off screen

        private static RectTransform top, bottom, showHint;
        private class Entry { public RectTransform rt; public TextMeshProUGUI label; public Neon box; public Hit hit; }
        private static readonly List<Entry> entries = new List<Entry>();
        private static TextMeshProUGUI desc, quitLabel, classicLabel;
        private static Hit quitHit, classicHit, hideHit, showHit;
        private static Neon quitBox;
        private class LinkBtn { public TextMeshProUGUI label; public Hit hit; }
        private static readonly List<LinkBtn> linkBtns = new List<LinkBtn>();

        public static void LateUpdate()
        {
            if (failed) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Main menu screen error, using the plain menu from now on: {e}");
                if (root != null) root.SetActive(false);
            }
        }

        /// <summary>The menu couldn't be drawn: MainMenuWorld shows its plain fallback list.</summary>
        public static bool Failed => failed;

        private static int logoSearchFrame = -1000;

        private static void Tick()
        {
            // the plugin may have missed the main menu's Awake on first launch: look while its scene is up
            if (Logo == null && Time.frameCount - logoSearchFrame > 60
                && UnityEngine.SceneManagement.SceneManager.GetActiveScene().path == GameScenes.MainMenu)
            {
                logoSearchFrame = Time.frameCount;
                Logo = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(x => x != null && x.name == "NewGameLogo2");
            }
            bool show = MainMenuWorld.MenuVisible;
            if (!show)
            {
                if (KeyCapture.Active && KeyCapture.Target is KeyBtn) KeyCapture.Cancel();
                if (root != null && root.activeSelf) root.SetActive(false);
                pending = null;
                return;
            }
            if (root == null) Build();
            if (!root.activeSelf) { root.SetActive(true); hidden = false; bands = 0f; } // slide in on every return

            if (KeyCapture.Active && KeyCapture.Target is KeyBtn)
            {
                // a key button on the clash card is listening: the key is for it, not the menu
                NowtCore.EscOwnedFrame = Time.frameCount;
                KeyCapture.Tick();
            }
            else Keys();
            Paint();
        }

        private static void Keys()
        {
            if (pending != null || AcesBridge.OwnMenuOpen) return;
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null
                && EventSystem.current.currentSelectedGameObject.GetComponent<TMP_InputField>() != null) return;
            if (Input.GetKeyDown(KeyCode.H)) hidden = !hidden;
            if (hidden) return;
            int n = Items.Length;
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.UpArrow)) { sel = (sel + n - 1) % n; quitHot = false; }
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.DownArrow)) { sel = (sel + 1) % n; quitHot = false; }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Open(Items[sel].item);
        }

        /// <summary>Slides the bands off, then does what the entry does.</summary>
        private static void Open(Item it)
        {
            if (pending != null) return;
            pending = () =>
            {
                switch (it)
                {
                    case Item.Missions: MissionsScreen.Open(); break;
                    case Item.Aces: AcesScreen.Open(); break;
                    case Item.Multiplayer: MainMenuWorld.Go(MainMenuWorld.Dest.Multiplayer); break;
                    case Item.Editor: MainMenuWorld.Go(MainMenuWorld.Dest.Editor); break;
                    case Item.Encyclopedia: MainMenuWorld.Go(MainMenuWorld.Dest.Encyclopedia); break;
                    case Item.Workshop: WorkshopScreen.Open(); break;
                    case Item.Settings: MainMenuWorld.OpenSettings(); break;
                }
            };
        }

        private static void OpenLink(Link l)
        {
            switch (l)
            {
                case Link.ChangeLog: Application.OpenURL(ChangelogUrl); break;
                case Link.Community: Application.OpenURL(LinktreeUrl); break;
                case Link.Merch: Application.OpenURL(MerchUrl); break;
                case Link.ControlChanges: if (pending == null) pending = () => MainMenuWorld.Go(MainMenuWorld.Dest.ControlChanges); break;
            }
        }

        // ---------- build ----------

        private static RectTransform Band(Transform t, string name, bool atTop, float h)
        {
            Image img = Ui.Image(t, name, S.Black);
            img.raycastTarget = true; // clicks on the bands don't reach the world
            RectTransform rt = img.rectTransform;
            float y = atTop ? 1f : 0f;
            rt.anchorMin = new Vector2(0, y);
            rt.anchorMax = new Vector2(1, y);
            rt.pivot = new Vector2(0.5f, y);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0, h);
            // the lit rule on the edge facing the world: along the top band's bottom, the menu band's top
            NeonRule rule = NeonRule.Add(rt, 0, atTop ? h - 2f : 0f, 10f, !atTop);
            RectTransform rr = rule.rectTransform;
            rr.anchorMin = new Vector2(0, rr.anchorMin.y);
            rr.anchorMax = new Vector2(1, rr.anchorMax.y);
            rr.sizeDelta = new Vector2(0, rr.sizeDelta.y);
            return rt;
        }

        /// <summary>A box pinned to the band's right edge, x measured from that edge to the box's right side.</summary>
        private static RectTransform Right(Transform parent, string name, float right, float y, float w, float h)
        {
            RectTransform rt = Ui.Rect(name, parent);
            Vector2 tr = new Vector2(1, 1);
            return Ui.Place(rt, tr, tr, new Vector2(-right, -y), new Vector2(w, h));
        }

        private static void Build()
        {
            Items = AllItems.Where(i => i.item != Item.Aces || AcesBridge.HasMenu).ToArray();
            root = MenuKit.Canvas("NOWT.MainMenu", 120, Scale);
            Transform t = root.transform;
            top = Band(t, "TopBand", true, TopH);
            bottom = Band(t, "BottomBand", false, BottomH);
            BuildTop(top);
            BuildBottom(bottom);
            BuildClashes(top);

            // with the bands hidden: a lone "H  SHOW MENU" bottom left
            Image showBg = MenuKit.Box(t, "ShowMenu", 0, FootY, 10, Strip, S.Black);
            showHint = showBg.rectTransform;
            showHint.sizeDelta = new Vector2(S.KeyHint(showHint, Edge, 14f, "H", "SHOW MENU", out _, 40f, 19f) + 32f, Strip);
            showHit = MenuKit.Hit(showBg, () => hidden = false);
            showHint.gameObject.SetActive(false);

            Plugin.Log.LogInfo("Main menu screen built.");
        }

        private const float LinkSize = 20f;

        private static void BuildTop(Transform band)
        {
            float x = Edge;
            if (Logo != null)
            {
                Image logo = MenuKit.Box(band, "Logo", x, 8, 182, TopH - 16f, Color.white);
                logo.sprite = Logo;
                logo.preserveAspect = true;
                x += 182;
            }
            else
            {
                var title = S.Label(band, "Title", F.Wide, 26, S.White, x, 0, 500, TopH, 0.08f);
                title.text = "NUCLEAR OPTION";
                x += S.Width(title);
            }
            x += 28;
            MenuKit.Box(band, "Divider", x, 16, 2, TopH - 32f, S.Line);
            x += 2 + 28;
            var ver = S.Label(band, "Versions", F.Wide, LinkSize, S.Dim, x, 0, 900, TopH, 0.08f);
            ver.richText = true;
            string pack = ModpackLabel();
            ver.text = (pack != null ? $"<color=#FFFFFF>{pack}</color> · " : "")
                       + $"<color=#F2C14E>NOWT {NowtCore.Version}</color> · GAME {GameVersion()}";
            float verRight = x + S.Width(ver);

            // links from the right edge in, smaller until they clear the versions (Michroma is wide)
            string web = S.Has(F.Wide, "↗") ? "↗" : "›";
            var labels = new List<TextMeshProUGUI>();
            var boxes = new List<RectTransform>();
            for (int i = 0; i < Links.Length; i++)
            {
                RectTransform box = Right(band, "Link", 0, 0, 10, TopH);
                var l = S.Label(box, "Label", F.Wide, LinkSize, S.Body, 0, 0, 10, TopH, 0.08f);
                l.richText = true;
                l.text = $"{Links[i].label} <color=#8C9096>{(Links[i].web ? web : "›")}</color>";
                Image hitBg = box.gameObject.AddComponent<Image>();
                hitBg.color = Color.clear;
                Link link = Links[i].link;
                linkBtns.Add(new LinkBtn { label = l, hit = MenuKit.Hit(hitBg, () => OpenLink(link)) });
                labels.Add(l);
                boxes.Add(box);
            }
            RectTransform ea = Right(band, "EarlyAccess", 0, 0, 10, TopH);
            var eal = S.Label(ea, "Label", F.Wide, LinkSize, S.Faint, 0, 0, 10, TopH, 0.08f);
            eal.text = "EARLY ACCESS";
            labels.Add(eal);
            boxes.Add(ea);
            for (float fs = LinkSize; ; fs -= 1f)
            {
                float gap = fs * 1.6f, right = Edge;
                // right to left: links in reverse, then EARLY ACCESS (last in the lists, leftmost on screen)
                var order = new List<int>();
                for (int i = Links.Length - 1; i >= 0; i--) order.Add(i);
                order.Add(labels.Count - 1);
                foreach (int i in order)
                {
                    labels[i].fontSize = fs;
                    float w = S.Width(labels[i]) + 4;
                    labels[i].rectTransform.sizeDelta = new Vector2(w, TopH);
                    boxes[i].sizeDelta = new Vector2(w, TopH);
                    boxes[i].anchoredPosition = new Vector2(-right, 0);
                    right += w + gap;
                }
                float left = ScreenW - (right - gap);
                if (left >= verRight + 40f || fs <= 14f) break;
            }
        }

        /// <summary>The modpack's name and version from the file its installer writes; null when NOWT is installed without the pack.</summary>
        private static string ModpackLabel()
        {
            try
            {
                string path = Path.Combine(Paths.BepInExRootPath, PackVersion.FileName);
                return File.Exists(path) ? PackVersion.Label(File.ReadAllText(path)) : null;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Modpack version not read: {e.Message}");
                return null;
            }
        }

        /// <summary>The game's own version: other mods (Blueprinter, aircraft packs) append theirs after an underscore.</summary>
        private static string GameVersion()
        {
            string v = Application.version ?? "";
            int cut = v.IndexOfAny(new[] { '_', ' ' });
            return (cut > 0 ? v.Substring(0, cut) : v).ToUpperInvariant();
        }

        private const float ItemSize = 30f;

        private static void BuildBottom(Transform band)
        {
            // the menu row, left to right; each entry is its label with room either side, a gold neon box when picked
            for (int i = 0; i < Items.Length; i++)
            {
                var e = new Entry();
                Image bg = MenuKit.Box(band, "Item", 0, RowTop, 10, ItemH, Color.clear);
                e.rt = bg.rectTransform;
                e.box = Neon.Add(e.rt, true, true);
                e.box.enabled = false;
                e.label = S.Label(e.rt, "Label", F.Wide, ItemSize, S.White, 0, 0, 10, ItemH, 0.06f);
                e.label.text = Items[i].label;
                int idx = i;
                e.hit = MenuKit.Hit(bg, () => { sel = idx; Open(Items[idx].item); });
                entries.Add(e);
            }
            RectTransform qb = Right(band, "Quit", Edge, RowTop, 10, ItemH);
            quitBox = Neon.Add(qb, false, true);
            quitBox.enabled = false;
            quitLabel = S.Label(qb, "Label", F.Wide, ItemSize, S.Dim, 0, 0, 10, ItemH, 0.06f);
            quitLabel.text = "QUIT";
            Image qbg = qb.gameObject.AddComponent<Image>();
            qbg.color = Color.clear;
            quitHit = MenuKit.Hit(qbg, Application.Quit);

            // on a narrow screen the gaps shrink first, then the type
            for (float fs = ItemSize; ; fs -= 1f)
            {
                float sum = 0f;
                foreach (Entry e in entries) { e.label.fontSize = fs; sum += S.Width(e.label) + 2; }
                quitLabel.fontSize = fs;
                float qw = S.Width(quitLabel) + 2;
                float avail = ScreenW - 2 * Edge - qw;
                float pad = Mathf.Min(ItemPad, (avail - sum - ItemGap * entries.Count) / (2 * entries.Count + 2));
                if (pad < 16f && fs > 20f) continue;
                pad = Mathf.Max(pad, 8f);
                itemPad = pad;
                float x = Edge;
                foreach (Entry e in entries)
                {
                    float lw = S.Width(e.label) + 2;
                    MenuKit.Move(e.label.rectTransform, pad, 0, lw, ItemH);
                    MenuKit.Move(e.rt, x, RowTop, lw + 2 * pad, ItemH);
                    x += lw + 2 * pad + ItemGap;
                }
                MenuKit.Move(quitLabel.rectTransform, pad, 0, qw, ItemH);
                qb.sizeDelta = new Vector2(qw + 2 * pad, ItemH);
                break;
            }

            // under it: the description, the hints after the longest one, the classic menu link on the right
            desc = S.Label(band, "Desc", F.Text, Reading, S.Body, Edge + itemPad, FootTop, 10, FootH);
            float dw = 0f;
            foreach (string d in Items.Select(i => i.desc)) { desc.text = d; dw = Mathf.Max(dw, S.Width(desc)); }
            desc.rectTransform.sizeDelta = new Vector2(dw + 4f, FootH);

            string lr = S.Has(F.Wide, "←→") ? "← →" : "LEFT RIGHT";
            const float hy = FootTop + 4f, hintH = 40f, hintText = 19f, hintGap = 32f;
            float hx = Edge + itemPad + dw + 64f;
            hx = S.KeyHint(band, hx, hy, lr, "SELECT", out _, hintH, hintText) + hintGap;
            hx = S.KeyHint(band, hx, hy, "ENTER", "OPEN", out _, hintH, hintText) + hintGap;
            S.KeyHint(band, hx, hy, "H", "HIDE MENU", out RectTransform hideG, hintH, hintText);
            Image hideBg = hideG.gameObject.AddComponent<Image>();
            hideBg.color = Color.clear;
            hideHit = MenuKit.Hit(hideBg, () => hidden = true);

            RectTransform cb = Right(band, "Classic", Edge + itemPad, FootTop, 10, FootH);
            classicLabel = S.Label(cb, "Label", F.Wide, LinkSize, S.Dim, 0, 0, 10, FootH, 0.08f);
            classicLabel.text = "CLASSIC MENU ›";
            float cw = S.Width(classicLabel) + 4;
            classicLabel.rectTransform.sizeDelta = new Vector2(cw, FootH);
            cb.sizeDelta = new Vector2(cw, FootH);
            Image cbg = cb.gameObject.AddComponent<Image>();
            cbg.color = Color.clear;
            classicHit = MenuKit.Hit(cbg, () => { if (pending == null) pending = () => MainMenuWorld.Go(MainMenuWorld.Dest.Classic); });
        }

        // ---------- key clash warning ----------

        // Under the top band on the right: our keys that another mod (ModCompat) also listens for. Nothing is rebound
        // on its own: each row shows both settings with a key button, so the player picks which to move right here
        // (click, press a key, Esc cancels; saved at once). Its button opens Settings > Controls > Conflicts, which
        // lists every conflict (the game's binds too).
        private const int ClashRowsMax = 5;
        private const float ClashRowH = 88f, ClashW = 800f, ClashIn = ClashW - 2f * Pad, ClashHead = 60f;
        private const float ClashKeyW = 230f, ClashTextW = ClashIn - ClashKeyW - Gap;
        private static RectTransform clashPanel;
        private static Image clashBtnBg;
        private static TextMeshProUGUI clashCount, clashNote, clashBtnLabel;
        private static Hit clashBtnHit;
        private class KeyBtn { public Image bg; public GameObject frame; public TextMeshProUGUI text; public Hit hit; public ConfigEntryBase entry; public KeyCode key; }
        private class ClashRow { public RectTransform rt; public TextMeshProUGUI ours, theirs; public KeyBtn oursKey, theirsKey; }
        private static readonly List<ClashRow> clashRows = new List<ClashRow>();
        private static float clashNextCheck;
        private static int clashShown = -1;
        private static string clashSig, loggedSig;

        private static void BuildClashes(Transform band)
        {
            // hangs under the top band, so it slides away with it
            Image bg = Ui.Image(band, "KeyClashes", S.Black);
            clashPanel = bg.rectTransform;
            Vector2 tr = new Vector2(1, 1);
            Ui.Place(clashPanel, new Vector2(1, 0), tr, new Vector2(-Edge, -Edge), new Vector2(ClashW, 100));
            Transform p = clashPanel;
            MenuKit.Box(p, "Bar", 0, 0, 6, ClashHead, S.Red);
            S.Label(p, "Title", F.Wide, 24, S.White, Pad, 0, 400, ClashHead, 0.06f).text = "KEY CLASHES";
            clashCount = S.Label(p, "Count", F.Wide, Compact.Label, S.Red, ClashW - Pad - 300, 0, 300, ClashHead, 0.06f, TextAlignmentOptions.MidlineRight);
            MenuKit.Box(p, "Rule", 0, ClashHead - 2f, ClashW, 2, S.Line);
            for (int i = 0; i < ClashRowsMax; i++)
            {
                var r = new ClashRow { rt = MenuKit.TL(p, "Clash", 0, 0, ClashW, ClashRowH) };
                if (i > 0) MenuKit.Box(r.rt, "Rule", Pad, 0, ClashIn, 2, S.Line);
                r.ours = HangarScreen.Cut(r.rt, "Ours", F.Text, 28, S.White, Pad, 2, ClashTextW, 42);
                r.theirs = HangarScreen.Cut(r.rt, "Theirs", F.Text, 28, S.Body, Pad, 44, ClashTextW, 42);
                HangarScreen.ShrinkToFit(r.ours, 18f);
                HangarScreen.ShrinkToFit(r.theirs, 18f);
                r.oursKey = MakeKeyBtn(r.rt, 5);
                r.theirsKey = MakeKeyBtn(r.rt, 47);
                clashRows.Add(r);
            }
            clashNote = S.Label(p, "Note", F.Text, 26, S.Dim, Pad, 0, ClashIn, 40, 0f, TextAlignmentOptions.TopLeft);
            clashNote.enableWordWrapping = true;
            clashBtnBg = MenuKit.Box(p, "Open", Pad, 0, ClashIn, ButtonH, Color.clear);
            MenuKit.Frame(clashBtnBg.transform, S.Edge, 2f);
            clashBtnLabel = S.Label(clashBtnBg.transform, "Label", F.Wide, Compact.Label, S.White, 0, 0, ClashIn, ButtonH, 0.06f, TextAlignmentOptions.Center);
            clashBtnLabel.text = "ALL CONFLICTS IN SETTINGS ›";
            clashBtnHit = MenuKit.Hit(clashBtnBg, () =>
            {
                KeyCapture.Cancel();
                SettingsScreen.OpenOnConflicts = true;
                if (pending == null) pending = MainMenuWorld.OpenSettings;
            });
            clashPanel.gameObject.SetActive(false);
        }

        private static KeyBtn MakeKeyBtn(Transform row, float y)
        {
            var b = new KeyBtn { bg = MenuKit.Box(row, "Key", ClashW - Pad - ClashKeyW, y, ClashKeyW, 36, Color.clear) };
            MenuKit.Frame(b.bg.transform, S.Edge, 2f);
            b.frame = MenuKit.Frame(b.bg.transform, S.Gold, 2f);
            b.frame.SetActive(false);
            b.text = HangarScreen.Cut(b.bg.transform, "K", F.Text, 26, S.White, 6, 0, ClashKeyW - 12, 36, TextAlignmentOptions.Center);
            HangarScreen.ShrinkToFit(b.text, 17f);
            b.hit = MenuKit.Hit(b.bg, () => Listen(b));
            return b;
        }

        /// <summary>Click on a key button: the next key (or mouse button) becomes that setting's key.</summary>
        private static void Listen(KeyBtn b)
        {
            if (b.entry == null) return;
            if (KeyCapture.Active && KeyCapture.Target == b) { KeyCapture.Cancel(); return; } // second click: stop
            bool shortcut = b.entry is ConfigEntry<KeyboardShortcut>;
            KeyCapture.Begin(b, shortcut, () => b.hit.hover, (k, m) =>
            {
                try
                {
                    if (b.entry is ConfigEntry<KeyCode> kc) kc.Value = k;
                    else if (b.entry is ConfigEntry<KeyboardShortcut> ks) ks.Value = Shortcut(k, m);
                    Plugin.Log.LogInfo($"Key clash card: {b.entry.Definition.Key} is now {KeyCapture.Name(k, m)}.");
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Key clash card: couldn't set {b.entry.Definition.Key}: {e.Message}"); }
                clashNextCheck = 0f; // look again now
            });
        }

        private static KeyboardShortcut Shortcut(KeyCode k, ModifierKeyFlags m)
        {
            var mods = new List<KeyCode>();
            if ((m & (ModifierKeyFlags.LeftControl | ModifierKeyFlags.RightControl)) != 0) mods.Add(KeyCode.LeftControl);
            if ((m & (ModifierKeyFlags.LeftAlt | ModifierKeyFlags.RightAlt)) != 0) mods.Add(KeyCode.LeftAlt);
            if ((m & (ModifierKeyFlags.LeftShift | ModifierKeyFlags.RightShift)) != 0) mods.Add(KeyCode.LeftShift);
            return new KeyboardShortcut(k, mods.ToArray());
        }

        /// <summary>Checks again every couple of seconds (keys can change in Settings) and lays the card out.</summary>
        private static void PaintClashes()
        {
            if (Time.unscaledTime >= clashNextCheck && !KeyCapture.Active)
            {
                clashNextCheck = Time.unscaledTime + 2f;
                List<ModCompat.KeyClash> clashes;
                try { clashes = ModCompat.KeyClashes(); }
                catch (Exception e) { Plugin.Log.LogWarning($"Key clash check: {e.Message}"); clashes = new List<ModCompat.KeyClash>(); }
                LayoutClashes(clashes);
            }
            bool on = clashShown > 0;
            if (clashPanel.gameObject.activeSelf != on) clashPanel.gameObject.SetActive(on);
            if (!on) return;
            clashBtnLabel.color = clashBtnHit.hover ? S.Gold : S.White;
            foreach (ClashRow r in clashRows)
            {
                if (!r.rt.gameObject.activeSelf) continue;
                PaintKeyBtn(r.oursKey);
                PaintKeyBtn(r.theirsKey);
            }
        }

        private static void PaintKeyBtn(KeyBtn b)
        {
            bool listening = KeyCapture.Active && KeyCapture.Target == b;
            if (b.frame.activeSelf != listening) b.frame.SetActive(listening);
            string txt = listening ? "PRESS A KEY" : KeyCapture.Name(b.key);
            if (b.text.text != txt) b.text.text = txt;
            b.text.color = listening || b.hit.hover ? S.Gold : S.White;
        }

        private static void LayoutClashes(List<ModCompat.KeyClash> clashes)
        {
            string sig = string.Join("|", clashes.Select(c => $"{c.Key}{c.Ours}{c.Theirs}"));
            int count = clashes.Count;
            if (count == clashShown && sig == clashSig) return;
            clashShown = count;
            clashSig = sig;
            if (count == 0) return;
            if (sig != loggedSig) // each new set of clashes goes in the log once
            {
                loggedSig = sig;
                foreach (var c in clashes) Plugin.Log.LogWarning($"Key clash: {KeyCapture.Name(c.Key)} is bound in {c.Ours} and {c.Theirs}.");
            }

            clashCount.text = $"{count} {(count == 1 ? "KEY" : "KEYS")}";
            float y = ClashHead + TileGap;
            for (int i = 0; i < clashRows.Count; i++)
            {
                ClashRow r = clashRows[i];
                bool on = i < count;
                if (r.rt.gameObject.activeSelf != on) r.rt.gameObject.SetActive(on);
                if (!on) { r.oursKey.entry = r.theirsKey.entry = null; continue; }
                MenuKit.Move(r.rt, 0, y, ClashW, ClashRowH);
                ModCompat.KeyClash c = clashes[i];
                r.ours.text = c.Ours;
                r.theirs.text = c.Theirs;
                r.oursKey.entry = c.OursEntry; r.oursKey.key = c.Key;
                r.theirsKey.entry = c.TheirsEntry; r.theirsKey.key = c.Key;
                y += ClashRowH;
            }
            string note = (count > ClashRowsMax ? $"And {count - ClashRowsMax} more (see the log). " : "")
                + "Each key does both jobs. Click a key and press a new one to move it (Esc cancels).";
            clashNote.text = note;
            float nh = Mathf.Ceil(MenuKit.Height(clashNote, note, ClashIn));
            MenuKit.Move(clashNote.rectTransform, Pad, y + Gap, ClashIn, nh);
            y += nh + 2f * Gap;
            MenuKit.Move(clashBtnBg.rectTransform, Pad, y, ClashIn, ButtonH);
            y += ButtonH + Pad;
            clashPanel.sizeDelta = new Vector2(ClashW, y);
        }

        // ---------- paint ----------

        private static void Paint()
        {
            // bands: in place unless hidden or leaving; once off screen a pending action runs
            float target = hidden || pending != null ? 0f : 1f;
            bands = Mathf.MoveTowards(bands, target, Time.unscaledDeltaTime / SlideTime);
            float k = S.Ease(bands);
            top.anchoredPosition = new Vector2(0, (1f - k) * (TopH + 8f + (clashPanel.gameObject.activeSelf ? clashPanel.sizeDelta.y + Edge : 0f)));
            bottom.anchoredPosition = new Vector2(0, -(1f - k) * (BottomH + 8f));
            bool bandsOn = bands > 0f;
            if (top.gameObject.activeSelf != bandsOn) top.gameObject.SetActive(bandsOn);
            if (bottom.gameObject.activeSelf != bandsOn) bottom.gameObject.SetActive(bandsOn);
            bool showOn = hidden && pending == null && bands <= 0f;
            if (showHint.gameObject.activeSelf != showOn) showHint.gameObject.SetActive(showOn);
            if (pending != null && bands <= 0f)
            {
                Action a = pending;
                pending = null;
                a();
                return;
            }
            if (!bandsOn) return;

            PaintClashes();

            // hover picks the entry; QUIT takes the highlight while hovered
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].hit.hover) { sel = i; quitHot = false; break; }
            quitHot = quitHit.hover; // as on the board: the red box only while the pointer is on QUIT

            for (int i = 0; i < entries.Count; i++)
            {
                Entry e = entries[i];
                bool on = i == sel && !quitHot;
                e.label.color = on ? S.Gold : S.White;
                if (e.box.enabled != on) e.box.enabled = on;
            }
            if (quitBox.enabled != quitHot) quitBox.enabled = quitHot;
            quitLabel.color = quitHot ? S.Red : S.Dim;
            Ui.SetText(desc, quitHot ? "Close the game" : Items[sel].desc);
            foreach (LinkBtn b in linkBtns) b.label.color = b.hit.hover ? S.White : S.Body;
            classicLabel.color = classicHit.hover ? S.White : S.Dim;
        }
    }

    /// <summary>Keep the game's logo and link addresses while its main menu scene is loaded.</summary>
    [HarmonyPatch(typeof(MainMenu), "Awake")]
    internal static class MainMenuCapturePatch
    {
        private static void Postfix(MainMenu __instance)
        {
            try
            {
                var tr = Traverse.Create(__instance);
                string s;
                if (!string.IsNullOrEmpty(s = tr.Field("changelogURL").GetValue<string>())) MainMenuScreen.ChangelogUrl = s;
                if (!string.IsNullOrEmpty(s = tr.Field("linktreeURL").GetValue<string>())) MainMenuScreen.LinktreeUrl = s;
                if (!string.IsNullOrEmpty(s = tr.Field("merchStoreURL").GetValue<string>())) MainMenuScreen.MerchUrl = s;
                GameObject wp = tr.Field("workshopPrefab").GetValue<GameObject>();
                if (wp != null) MainMenuScreen.WorkshopPrefab = wp;
                if (MainMenuScreen.Logo == null)
                {
                    MainMenuScreen.Logo = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(x => x != null && x.name == "NewGameLogo2");
                    Plugin.Log.LogInfo(MainMenuScreen.Logo != null ? "Main menu: game logo found." : "Main menu: game logo not found, using a title.");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Main menu capture: {e.Message}"); }
        }
    }
}
