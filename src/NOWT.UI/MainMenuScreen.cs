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
    /// Main menu over the live menu world, as two thin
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
            (Item.Missions, "Missions", "Single-player missions and skirmishes"),
            (Item.Aces, "Aces", "Enemy ace squadrons: your record, rivals and difficulty"), // only with NO Aces High
            (Item.Multiplayer, "Multiplayer", "Browse servers or host your own"),
            (Item.Editor, "Mission editor", "Build your own missions"),
            (Item.Encyclopedia, "Encyclopedia", "Aircraft, weapons and vehicles"),
            (Item.Workshop, "Workshop", "Steam Workshop missions and liveries"),
            (Item.Settings, "Settings", "Graphics, audio, controls and key bindings"),
        };

        private static (Item item, string label, string desc)[] Items = AllItems; // the ones on the menu, set when it is built

        private enum Link { ChangeLog, ControlChanges, Community, Merch }

        private static readonly (Link link, string label, bool web)[] Links =
        {
            (Link.ChangeLog, "Change log", true),
            (Link.ControlChanges, "Control changes", false),
            (Link.Community, "Community", true),
            (Link.Merch, "Merch", true),
        };

        // The game's links and logo, captured while its main menu scene is loaded (MainMenu.Awake).
        internal static string ChangelogUrl = "https://store.steampowered.com/news/app/2168680";
        internal static string LinktreeUrl = "https://linktr.ee/shockfrontstudios";
        internal static string MerchUrl = "https://tr.ee/wuaapf";
        internal static Sprite Logo; // static: kept loaded after the main menu scene goes
        internal static GameObject WorkshopPrefab; // the game's Workshop window, for Upload and Update

        private const float TopH = Strip, BottomH = 176f, ItemPad = 28f, ItemGap = 8f, RowTop = 16f, ItemH = 76f, FootTop = RowTop + ItemH + 12f, FootH = 52f;
        private const float SlideTime = 0.3f;

        private static GameObject root;
        private static bool failed, hidden, wasUp;
        private static int sel;
        private static bool quitHot;
        private static float itemPad = ItemPad;
        private static float bands; // 0 = off screen, 1 = in place
        private static Action pending; // runs once the bands are off screen

        private static RectTransform top, bottom, showHint;
        private class Entry { public RectTransform rt; public TextMeshProUGUI label; public Plate plate; public Hit hit; }
        private static readonly List<Entry> entries = new List<Entry>();
        private static TextMeshProUGUI desc, quitLabel, classicLabel;
        private static Hit quitHit, classicHit, hideHit, showHit;
        private static Plate quitPlate;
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
                wasUp = false;
                pending = null;
                return;
            }
            if (MenuKit.Outdated(ref root)) Build();
            if (!wasUp) { wasUp = true; root.SetActive(true); hidden = false; bands = 0f; } // slide in on every return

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
            Image img = Ui.Image(t, name, S.Panel);
            img.raycastTarget = true; // clicks on the bands don't reach the world
            RectTransform rt = img.rectTransform;
            float y = atTop ? 1f : 0f;
            rt.anchorMin = new Vector2(0, y);
            rt.anchorMax = new Vector2(1, y);
            rt.pivot = new Vector2(0.5f, y);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0, h);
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
            // nothing of a page built before for another screen
            entries.Clear();
            linkBtns.Clear();
            clashRows.Clear();
            itemPad = ItemPad;
            clashShown = -1;
            clashSig = null;
            if (KeyCapture.Active && KeyCapture.Target is KeyBtn) KeyCapture.Cancel();
            Items = AllItems.Where(i => i.item != Item.Aces || AcesBridge.HasMenu).ToArray();
            root = MenuKit.Canvas("NOWT.MainMenu", 120, Scale);
            Transform t = root.transform;
            top = Band(t, "TopBand", true, TopH);
            bottom = Band(t, "BottomBand", false, BottomH);
            BuildTop(top);
            BuildBottom(bottom);
            BuildClashes(top);

            // with the bands hidden: a lone "H  Show menu" bottom left
            Image showBg = MenuKit.Box(t, "ShowMenu", Edge, FootY, 10, GoH, S.Panel);
            showHint = showBg.rectTransform;
            showHint.sizeDelta = new Vector2(S.KeyHint(showHint, Pad, 0f, "H", "Show menu", out _, GoH, Caption) + Pad, GoH);
            showHit = MenuKit.Hit(showBg, () => hidden = false);
            showHint.gameObject.SetActive(false);

            Plugin.Log.LogInfo("Main menu screen built.");
        }

        private const float LinkSize = 28f;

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
                var title = S.Label(band, "Title", F.TextMedium, 26, S.White, x, 0, 500, TopH);
                title.text = "Nuclear Option";
                x += S.Width(title);
            }
            x += 28;
            x += 12f;
            var ver = S.Label(band, "Versions", F.Text, LinkSize, S.Dim, x, 0, 900, TopH);
            ver.richText = true;
            string pack = ModpackLabel();
            ver.text = (pack != null ? $"<color=#FFFFFF>{pack}</color>,  " : "")
                       + $"NOWT {NowtCore.Version},  game {GameVersion()}";
            float verRight = x + S.Width(ver);

            // links from the right edge in, smaller until they clear the versions
            string web = S.Has(F.Text, "↗") ? "↗" : "";
            var labels = new List<TextMeshProUGUI>();
            var boxes = new List<RectTransform>();
            for (int i = 0; i < Links.Length; i++)
            {
                RectTransform box = Right(band, "Link", 0, 0, 10, TopH);
                var l = S.Label(box, "Label", F.Text, LinkSize, S.Body, 0, 0, 10, TopH);
                l.richText = true;
                l.text = Links[i].web ? $"{Links[i].label} {S.DimTag}{web}</color>" : Links[i].label;
                Image hitBg = box.gameObject.AddComponent<Image>();
                hitBg.color = Color.clear;
                Link link = Links[i].link;
                linkBtns.Add(new LinkBtn { label = l, hit = MenuKit.Hit(hitBg, () => OpenLink(link)) });
                labels.Add(l);
                boxes.Add(box);
            }
            RectTransform ea = Right(band, "EarlyAccess", 0, 0, 10, TopH);
            var eal = S.Label(ea, "Label", F.Text, LinkSize, S.Dim, 0, 0, 10, TopH);
            eal.text = "Early access";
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
                if (left >= verRight + 40f || fs <= 22f) break;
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

        private const float ItemSize = 38f;

        private static void BuildBottom(Transform band)
        {
            // the menu row, left to right; each entry is its label with room either side, on a plate when picked
            for (int i = 0; i < Items.Length; i++)
            {
                var e = new Entry();
                e.rt = MenuKit.TL(band, "Item", 0, RowTop, 10, ItemH);
                e.plate = e.rt.gameObject.AddComponent<Plate>();
                e.label = S.Label(e.rt, "Label", F.TextMedium, ItemSize, S.White, 0, 0, 10, ItemH);
                e.label.text = Items[i].label;
                int idx = i;
                e.hit = MenuKit.Hit(e.plate, () => { sel = idx; Open(Items[idx].item); });
                entries.Add(e);
            }
            RectTransform qb = Right(band, "Quit", Edge, RowTop, 10, ItemH);
            quitPlate = qb.gameObject.AddComponent<Plate>();
            quitLabel = S.Label(qb, "Label", F.TextMedium, ItemSize, S.Dim, 0, 0, 10, ItemH);
            quitLabel.text = "Quit";
            quitHit = MenuKit.Hit(quitPlate, Application.Quit);

            // on a narrow screen the gaps shrink first, then the type
            for (float fs = ItemSize; ; fs -= 1f)
            {
                float sum = 0f;
                foreach (Entry e in entries) { e.label.fontSize = fs; sum += S.Width(e.label) + 2; }
                quitLabel.fontSize = fs;
                float qw = S.Width(quitLabel) + 2;
                float avail = ScreenW - 2 * Edge - qw;
                float pad = Mathf.Min(ItemPad, (avail - sum - ItemGap * entries.Count) / (2 * entries.Count + 2));
                if (pad < 16f && fs > 26f) continue;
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
            desc = S.Label(band, "Desc", F.Text, 30f, S.Dim, Edge + itemPad, FootTop, 10, FootH);
            float dw = 0f;
            foreach (string d in Items.Select(i => i.desc)) { desc.text = d; dw = Mathf.Max(dw, S.Width(desc)); }
            desc.rectTransform.sizeDelta = new Vector2(dw + 4f, FootH);

            string lr = S.Has(F.TextMedium, "←→") ? "← →" : "Left Right";
            const float hy = FootTop, hintH = FootH, hintText = Caption, hintGap = 36f;
            float hx = Edge + itemPad + dw + 64f;
            hx = S.KeyHint(band, hx, hy, lr, "Select", out _, hintH, hintText) + hintGap;
            hx = S.KeyHint(band, hx, hy, "Enter", "Open", out _, hintH, hintText) + hintGap;
            S.KeyHint(band, hx, hy, "H", "Hide menu", out RectTransform hideG, hintH, hintText);
            Image hideBg = hideG.gameObject.AddComponent<Image>();
            hideBg.color = Color.clear;
            hideHit = MenuKit.Hit(hideBg, () => hidden = true);

            RectTransform cb = Right(band, "Classic", Edge + itemPad, FootTop, 10, FootH);
            classicLabel = S.Label(cb, "Label", F.Text, LinkSize, S.Dim, 0, 0, 10, FootH);
            classicLabel.text = "Classic menu";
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
        private const float ClashRowH = 124f, ClashW = 800f, ClashIn = ClashW - 2f * Pad, ClashHead = 92f;
        private const float ClashKeyW = 230f, ClashTextW = ClashIn - ClashKeyW - Gap;
        private static RectTransform clashPanel;
        private static HangarScreen.SBtn clashBtn;
        private static TextMeshProUGUI clashCount, clashNote;
        private class KeyBtn { public Plate plate; public TextMeshProUGUI text; public Hit hit; public ConfigEntryBase entry; public KeyCode key; }
        private class ClashRow { public RectTransform rt; public TextMeshProUGUI ours, theirs; public KeyBtn oursKey, theirsKey; }
        private static readonly List<ClashRow> clashRows = new List<ClashRow>();
        private static float clashNextCheck;
        private static int clashShown = -1;
        private static string clashSig, loggedSig;

        private static void BuildClashes(Transform band)
        {
            // hangs under the top band, so it slides away with it
            Image bg = Ui.Image(band, "KeyClashes", S.Panel);
            clashPanel = bg.rectTransform;
            Vector2 tr = new Vector2(1, 1);
            Ui.Place(clashPanel, new Vector2(1, 0), tr, new Vector2(-Edge, -Edge), new Vector2(ClashW, 100));
            Transform p = clashPanel;
            S.Label(p, "Title", F.TextMedium, Compact.Title, S.White, Pad, 0, 400, ClashHead).text = "Key clashes";
            clashCount = S.Label(p, "Count", F.TextMedium, Caption, S.Red, ClashW - Pad - 300, 0, 300, ClashHead, 0f, TextAlignmentOptions.MidlineRight);
            for (int i = 0; i < ClashRowsMax; i++)
            {
                var r = new ClashRow { rt = MenuKit.TL(p, "Clash", 0, 0, ClashW, ClashRowH) };
                r.ours = HangarScreen.Cut(r.rt, "Ours", F.Text, 30, S.White, Pad, 6, ClashTextW, 48);
                r.theirs = HangarScreen.Cut(r.rt, "Theirs", F.Text, 30, S.Body, Pad, 60, ClashTextW, 48);
                HangarScreen.ShrinkToFit(r.ours, 22f);
                HangarScreen.ShrinkToFit(r.theirs, 22f);
                r.oursKey = MakeKeyBtn(r.rt, 6);
                r.theirsKey = MakeKeyBtn(r.rt, 60);
                clashRows.Add(r);
            }
            clashNote = S.Label(p, "Note", F.Text, Caption, S.Dim, Pad, 0, ClashIn, 44, 0f, TextAlignmentOptions.TopLeft);
            clashNote.enableWordWrapping = true;
            clashBtn = HangarScreen.MakeBtn(p, "Open", Pad, 0, ButtonH, "All conflicts in settings", false, () =>
            {
                KeyCapture.Cancel();
                SettingsScreen.OpenOnConflicts = true;
                if (pending == null) pending = MainMenuWorld.OpenSettings;
            }, w: ClashIn);
            clashPanel.gameObject.SetActive(false);
        }

        private static KeyBtn MakeKeyBtn(Transform row, float y)
        {
            const float h = 48f;
            var b = new KeyBtn { plate = SettingsScreen.NBtn(row, "Key", ClashW - Pad - ClashKeyW, y, ClashKeyW, h) };
            b.text = HangarScreen.Cut(b.plate.transform, "K", F.Text, 28, S.White, 6, 0, ClashKeyW - 12, h, TextAlignmentOptions.Center);
            HangarScreen.ShrinkToFit(b.text, 20f);
            b.hit = MenuKit.Hit(b.plate, () => Listen(b));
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
            HangarScreen.Paint(clashBtn, true);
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
            string txt = listening ? "Press a key" : KeyCapture.Name(b.key);
            if (b.text.text != txt) b.text.text = txt;
            SettingsScreen.PaintPlate(b.plate, listening, b.hit.hover);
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

            clashCount.text = $"{count} {(count == 1 ? "Key" : "Keys")}";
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
            MenuKit.Move(clashBtn.rt, Pad, y, ClashIn, ButtonH);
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
            quitHot = quitHit.hover; // as on the board: lit only while the pointer is on QUIT

            for (int i = 0; i < entries.Count; i++)
            {
                Entry e = entries[i];
                bool on = i == sel && !quitHot;
                e.label.color = on ? S.White : S.Body;
                e.plate.SetPicked(on);
            }
            quitPlate.SetPicked(quitHot);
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
