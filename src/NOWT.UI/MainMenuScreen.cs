using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using NuclearOption.SavedMission;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C main menu over the menu world (design canvas "NOWT Main Menu", artboard Main Menu): the game's
    /// logo, its menu entries, its Early Access links and Hide Menu (H). Each entry runs
    /// the game's own action through MainMenuWorld.
    /// </summary>
    internal static class MainMenuScreen
    {
        private enum Item { Missions, Multiplayer, Editor, Encyclopedia, Workshop, Settings }

        private static readonly (Item item, string label, string desc)[] Items =
        {
            (Item.Missions, "MISSIONS", "Single-player missions and skirmishes"),
            (Item.Multiplayer, "MULTIPLAYER", "Browse servers or host your own"),
            (Item.Editor, "MISSION EDITOR", "Build your own missions"),
            (Item.Encyclopedia, "ENCYCLOPEDIA", "Aircraft, weapons and vehicles"),
            (Item.Workshop, "WORKSHOP", "Steam Workshop missions and liveries"),
            (Item.Settings, "SETTINGS", "Graphics, audio, controls and key bindings"),
        };

        private enum Link { ChangeLog, ControlChanges, Roadmap, Community, Merch }

        private static readonly (Link link, string label, bool web)[] Links =
        {
            (Link.ChangeLog, "Change Log", true),
            (Link.ControlChanges, "Control Changes", false),
            (Link.Roadmap, "Development Roadmap", false),
            (Link.Community, "Join our Community", true),
            (Link.Merch, "Merch Store", true),
        };

        // The game's links and logo, captured while its main menu scene is loaded (MainMenu.Awake).
        internal static string ChangelogUrl = "https://store.steampowered.com/news/app/2168680";
        internal static string LinktreeUrl = "https://linktr.ee/shockfrontstudios";
        internal static string MerchUrl = "https://tr.ee/wuaapf";
        internal static Sprite Logo; // static: kept loaded after the main menu scene goes
        internal static GameObject WorkshopPrefab; // the game's Workshop window, for Upload and Update

        private static GameObject root;
        private static bool failed, hidden;
        private static int sel;
        private static float shadeAlpha = 1f;

        private static StopShade shade;
        private static RectTransform menuGroup, rightCol;
        private static TextMeshProUGUI version;
        private class Entry { public Image bg, bar; public TextMeshProUGUI label, desc; public RectTransform chevron; public Hit hit; }
        private static readonly List<Entry> entries = new List<Entry>();
        private static Image quitBg, classicBg;
        private static TextMeshProUGUI quitLabel, quitSub, classicLabel;
        private static Hit quitHit, classicHit;
        private class LinkBtn { public Image bg; public TextMeshProUGUI label; public Hit hit; }
        private static readonly List<LinkBtn> linkBtns = new List<LinkBtn>();
        private class ModBtn { public string Name; public Image bg; public TextMeshProUGUI label; public Hit hit; }
        private static readonly List<ModBtn> modBtns = new List<ModBtn>(); // buttons other mods put on the game's menu
        private static int modBtnsBuiltFor = -1;
        private static TextMeshProUGUI hideLabel;
        private static Image hideBg;
        private static Hit hideHit;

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
                && UnityEngine.SceneManagement.SceneManager.GetActiveScene().path == NuclearOption.SceneLoading.MapLoader.MainMenu)
            {
                logoSearchFrame = Time.frameCount;
                Logo = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(x => x != null && x.name == "NewGameLogo2");
            }
            bool show = MainMenuWorld.MenuVisible;
            if (!show)
            {
                if (KeyCapture.Active && KeyCapture.Target is KeyBtn) KeyCapture.Cancel();
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }
            if (root == null) Build();
            if (!root.activeSelf) { root.SetActive(true); hidden = false; shadeAlpha = 1f; }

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
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null
                && EventSystem.current.currentSelectedGameObject.GetComponent<TMP_InputField>() != null) return;
            if (Input.GetKeyDown(KeyCode.H)) hidden = !hidden;
            if (hidden) return;
            if (Input.GetKeyDown(KeyCode.UpArrow)) sel = (sel + Items.Length - 1) % Items.Length;
            if (Input.GetKeyDown(KeyCode.DownArrow)) sel = (sel + 1) % Items.Length;
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Open(Items[sel].item);
        }

        private static void Open(Item it)
        {
            switch (it)
            {
                case Item.Missions: MissionsScreen.Open(); break;
                case Item.Multiplayer: MainMenuWorld.Go(MainMenuWorld.Dest.Multiplayer); break;
                case Item.Editor: MainMenuWorld.Go(MainMenuWorld.Dest.Editor); break;
                case Item.Encyclopedia: MainMenuWorld.Go(MainMenuWorld.Dest.Encyclopedia); break;
                case Item.Workshop: WorkshopScreen.Open(); break;
                case Item.Settings: MainMenuWorld.OpenSettings(); break;
            }
        }

        private static void OpenLink(Link l)
        {
            switch (l)
            {
                case Link.ChangeLog: Application.OpenURL(ChangelogUrl); break;
                case Link.Community: Application.OpenURL(LinktreeUrl); break;
                case Link.Merch: Application.OpenURL(MerchUrl); break;
                case Link.ControlChanges: MainMenuWorld.Go(MainMenuWorld.Dest.ControlChanges); break;
                case Link.Roadmap: MainMenuWorld.Go(MainMenuWorld.Dest.Roadmap); break;
            }
        }

        // ---------- build ----------

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.MainMenu", 120);
            modBtns.Clear();
            modBtnsBuiltFor = -1;
            Transform t = root.transform;

            shade = Ui.Rect("Shade", t).gameObject.AddComponent<StopShade>();
            Ui.Fill(shade.rectTransform);
            shade.raycastTarget = false;

            // left: logo, versions, menu
            menuGroup = MenuKit.TL(t, "Menu", 0, 0, 1920, 1080);
            Transform m = menuGroup;
            if (Logo != null)
            {
                Image logo = MenuKit.Box(m, "Logo", 76, 60, 447, 128, Color.white);
                logo.sprite = Logo;
                logo.preserveAspect = true;
                var sh = logo.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0, 0, 0.5f);
                sh.effectDistance = new Vector2(0, -3);
            }
            else
            {
                MenuKit.Label(m, "Title", 76, MenuKit.Text, 76, 60, 900, 128).text = "<cspace=0.06em>NUCLEAR OPTION</cspace>";
            }
            Image chip = MenuKit.Box(m, "NowtChip", 76, 200, 92, 18, MenuKit.A(MenuKit.Amber, 0.16f));
            var chipText = MenuKit.Label(chip.transform, "T", 12, MenuKit.Amber, 0, 0, 92, 18, TextAlignmentOptions.Center);
            chipText.text = $"<cspace=0.1em>NOWT {NowtCore.Version}</cspace>";
            float cw = chipText.GetPreferredValues(chipText.text).x + 14;
            chip.rectTransform.sizeDelta = new Vector2(cw, 18);
            chipText.rectTransform.sizeDelta = new Vector2(cw, 18);
            version = MenuKit.Label(m, "Game", 12, MenuKit.Dim, 76 + cw + 10, 200, 300, 18);
            version.text = $"<cspace=0.1em>GAME {Application.version.ToUpperInvariant()}</cspace>";

            for (int i = 0; i < Items.Length; i++)
            {
                var e = new Entry();
                e.bg = MenuKit.Box(m, "Item", 80, 0, 460, 60, MenuKit.Card);
                e.bar = MenuKit.Box(e.bg.transform, "Bar", 0, 0, 4, 60, Color.clear);
                Stretch(e.bar.rectTransform);
                e.label = MenuKit.Label(e.bg.transform, "Label", 32, MenuKit.Body, 24, 0, 380, 60);
                e.label.text = $"<cspace=0.08em>{Items[i].label}</cspace>";
                e.desc = MenuKit.Label(e.bg.transform, "Desc", 17, MenuKit.Sub, 24, 54, 420, 24, TextAlignmentOptions.MidlineLeft, false);
                e.desc.text = Items[i].desc;
                e.chevron = Chevron(e.bg.transform, 430, 30, MenuKit.Amber);
                int idx = i;
                e.hit = MenuKit.Hit(e.bg, () => { sel = idx; Open(Items[idx].item); });
                entries.Add(e);
            }

            quitBg = MenuKit.Box(m, "Quit", 80, 0, 460, 52, MenuKit.Card);
            quitLabel = MenuKit.Label(quitBg.transform, "Label", 24, MenuKit.Body, 24, 0, 200, 52);
            quitLabel.text = "<cspace=0.08em>QUIT</cspace>";
            quitSub = MenuKit.Label(quitBg.transform, "Sub", 12, MenuKit.Dim, 200, 0, 240, 52, TextAlignmentOptions.MidlineRight);
            quitSub.text = "<cspace=0.1em>TO DESKTOP</cspace>";
            quitHit = MenuKit.Hit(quitBg, Application.Quit);

            classicBg = MenuKit.Box(m, "Classic", 80, 0, 200, 24, Color.clear);
            classicLabel = MenuKit.Label(classicBg.transform, "Label", 12, MenuKit.Dim, 24, 0, 176, 24);
            classicLabel.text = "<cspace=0.1em>CLASSIC MENU ›</cspace>";
            classicHit = MenuKit.Hit(classicBg, () => MainMenuWorld.Go(MainMenuWorld.Dest.Classic));

            // key hints
            string updown = Has("↑↓") ? "↑ ↓" : "UP DOWN";
            float hx = 80;
            foreach (var (key, what) in new[] { (updown, "SELECT"), ("ENTER", "OPEN"), ("H", "HIDE MENU") })
                hx = Hint(m, hx, 1006, key, what) + 22;

            // right: Early Access panel and Hide Menu, on the right edge on wide screens
            rightCol = Ui.Place(Ui.Rect("Right", t), new Vector2(1, 1), new Vector2(1, 1), Vector2.zero, new Vector2(1920, 1080));
            BuildInfo(rightCol);
            BuildClashes(rightCol);
            BuildHideButton(rightCol);
            Plugin.Log.LogInfo("Main menu screen built.");
        }

        private static void BuildInfo(Transform t)
        {
            // header 40 + 14 + 5 buttons of 44 with 6 between + 14 bottom
            float h = 40 + 14 + Links.Length * 44 + (Links.Length - 1) * 6 + 14;
            Image panel = MenuKit.Box(t, "EarlyAccess", 1416, 60, 440, h, MenuKit.Panel);
            infoPanel = panel.rectTransform;
            MenuKit.Box(panel.transform, "Bar", 0, 0, 4, 40, MenuKit.Blue);
            MenuKit.Box(panel.transform, "Rule", 0, 38, 440, 2, MenuKit.Blue);
            MenuKit.Label(panel.transform, "Title", 18, MenuKit.Text, 14, 0, 220, 40).text = "<cspace=0.1em>EARLY ACCESS</cspace>";
            MenuKit.Label(panel.transform, "Version", 12, MenuKit.Sub, 220, 0, 204, 40, TextAlignmentOptions.MidlineRight).text =
                $"<cspace=0.06em>VERSION {Application.version.ToUpperInvariant()}</cspace>";
            string webMark = Has("↗") ? "↗" : "›";
            for (int i = 0; i < Links.Length; i++)
            {
                var b = new LinkBtn();
                b.bg = MenuKit.Box(panel.transform, "Link", 16, 54 + i * 50, 408, 44, MenuKit.A(MenuKit.Text, 0.06f));
                b.label = MenuKit.Label(b.bg.transform, "Label", 20, MenuKit.Body, 16, 0, 340, 44);
                b.label.text = Links[i].label;
                MenuKit.Label(b.bg.transform, "Mark", 14, MenuKit.Dim, 360, 0, 34, 44, TextAlignmentOptions.MidlineRight).text = Links[i].web ? webMark : "›";
                Link l = Links[i].link;
                b.hit = MenuKit.Hit(b.bg, () => OpenLink(l));
                linkBtns.Add(b);
            }
        }

        private static RectTransform infoPanel;

        // ---------- key clash warning ----------

        // Under the Early Access panel: our keys that another mod (ModCompat) also listens for. Nothing is rebound
        // on its own: each row shows both settings with a key button, so the player picks which to move right here
        // (click, press a key, Esc cancels; saved at once). Its button opens Settings > Controls > Conflicts, which
        // lists every conflict (the game's binds too).
        private const int ClashRowsMax = 5;
        private const float ClashRowH = 58f;
        private static Image clashPanel, clashBtnBg;
        private static TextMeshProUGUI clashCount, clashNote;
        private static Hit clashBtnHit;
        private class KeyBtn { public Image bg; public GameObject frame; public TextMeshProUGUI text; public Hit hit; public ConfigEntryBase entry; public KeyCode key; }
        private class ClashRow { public RectTransform rt; public TextMeshProUGUI ours, theirs; public KeyBtn oursKey, theirsKey; }
        private static readonly List<ClashRow> clashRows = new List<ClashRow>();
        private static float clashNextCheck;
        private static int clashShown = -1;
        private static string clashSig, loggedSig;

        private static void BuildClashes(Transform t)
        {
            clashPanel = MenuKit.Box(t, "KeyClashes", 1416, infoPanel.sizeDelta.y + 60 + 16, 440, 100, MenuKit.Panel);
            Transform p = clashPanel.transform;
            MenuKit.Box(p, "Bar", 0, 0, 4, 40, MenuKit.Orange);
            MenuKit.Box(p, "Rule", 0, 38, 440, 2, MenuKit.Orange);
            MenuKit.Label(p, "Title", 18, MenuKit.Text, 14, 0, 260, 40).text = "<cspace=0.1em>KEY CLASHES</cspace>";
            clashCount = MenuKit.Label(p, "Count", 12, MenuKit.Orange, 220, 0, 204, 40, TextAlignmentOptions.MidlineRight);
            for (int i = 0; i < ClashRowsMax; i++)
            {
                var r = new ClashRow { rt = MenuKit.TL(p, "Clash", 0, 0, 440, ClashRowH) };
                if (i > 0) MenuKit.Box(r.rt, "Rule", 16, 0, 408, 1, MenuKit.LineFaint);
                r.ours = MenuKit.Label(r.rt, "Ours", 15, MenuKit.Body, 16, 6, 290, 24, TextAlignmentOptions.MidlineLeft, false);
                r.theirs = MenuKit.Label(r.rt, "Theirs", 15, MenuKit.Sub, 16, 30, 290, 24, TextAlignmentOptions.MidlineLeft, false);
                r.oursKey = MakeKeyBtn(r.rt, 6);
                r.theirsKey = MakeKeyBtn(r.rt, 30);
                clashRows.Add(r);
            }
            clashNote = MenuKit.Para(p, "Note", 15, MenuKit.Sub, 16, 0, 408, 40);
            clashBtnBg = MenuKit.Box(p, "Open", 16, 0, 408, 44, MenuKit.A(MenuKit.Text, 0.06f));
            MenuKit.Label(clashBtnBg.transform, "Label", 20, MenuKit.Body, 16, 0, 340, 44).text = "All conflicts in Settings";
            MenuKit.Label(clashBtnBg.transform, "Mark", 14, MenuKit.Dim, 360, 0, 34, 44, TextAlignmentOptions.MidlineRight).text = "›";
            clashBtnHit = MenuKit.Hit(clashBtnBg, () => { KeyCapture.Cancel(); SettingsScreen.OpenOnConflicts = true; MainMenuWorld.OpenSettings(); });
            clashPanel.gameObject.SetActive(false);
        }

        private static KeyBtn MakeKeyBtn(Transform row, float y)
        {
            var b = new KeyBtn { bg = MenuKit.Box(row, "Key", 314, y + 1, 110, 22, MenuKit.KeyBg) };
            b.frame = MenuKit.Frame(b.bg.transform, MenuKit.Amber, 1f);
            b.frame.SetActive(false);
            b.text = MenuKit.Label(b.bg.transform, "K", 13, MenuKit.Text, 0, 0, 110, 22, TextAlignmentOptions.Center);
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
        private static void PaintClashes(bool menuOn)
        {
            if (Time.unscaledTime >= clashNextCheck && !KeyCapture.Active)
            {
                clashNextCheck = Time.unscaledTime + 2f;
                List<ModCompat.KeyClash> clashes;
                try { clashes = ModCompat.KeyClashes(); }
                catch (Exception e) { Plugin.Log.LogWarning($"Key clash check: {e.Message}"); clashes = new List<ModCompat.KeyClash>(); }
                LayoutClashes(clashes);
            }
            bool on = menuOn && clashShown > 0;
            if (clashPanel.gameObject.activeSelf != on) clashPanel.gameObject.SetActive(on);
            if (!on) return;
            clashBtnBg.color = MenuKit.A(MenuKit.Text, clashBtnHit.hover ? 0.12f : 0.06f);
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
            b.bg.color = listening ? MenuKit.A(MenuKit.Amber, 0.16f) : b.hit.hover ? MenuKit.A(MenuKit.Text, 0.16f) : MenuKit.KeyBg;
            string txt = listening ? "PRESS A KEY" : KeyCapture.Name(b.key);
            if (b.text.text != txt) b.text.text = txt;
            b.text.color = listening ? MenuKit.Amber : MenuKit.Text;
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

            clashCount.text = $"<cspace=0.06em>{count} {(count == 1 ? "KEY" : "KEYS")}</cspace>";
            float y = 44;
            for (int i = 0; i < clashRows.Count; i++)
            {
                ClashRow r = clashRows[i];
                bool on = i < count;
                if (r.rt.gameObject.activeSelf != on) r.rt.gameObject.SetActive(on);
                if (!on) { r.oursKey.entry = r.theirsKey.entry = null; continue; }
                MenuKit.Move(r.rt, 0, y, 440, ClashRowH);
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
            float nh = MenuKit.Height(clashNote, note, 408);
            MenuKit.Move(clashNote.rectTransform, 16, y + 6, 408, nh);
            y += 6 + nh + 12;
            MenuKit.Move(clashBtnBg.rectTransform, 16, y, 408, 44);
            y += 44 + 14;
            clashPanel.rectTransform.sizeDelta = new Vector2(440, y);
        }

        private static void BuildHideButton(Transform t)
        {
            hideBg = MenuKit.Box(t, "Hide", 1690, 952, 150, 84, MenuKit.Panel);
            hideLabel = MenuKit.Label(hideBg.transform, "Label", 21, MenuKit.Text, 0, 12, 150, 34, TextAlignmentOptions.Center);
            Image k = MenuKit.Box(hideBg.transform, "Key", 66, 50, 18, 18, MenuKit.A(MenuKit.Text, 0.1f));
            MenuKit.Label(k.transform, "H", 12, MenuKit.Text, 0, 0, 18, 18, TextAlignmentOptions.Center).text = "H";
            hideHit = MenuKit.Hit(hideBg, () => hidden = !hidden);
        }

        private static float Hint(Transform parent, float x, float y, string key, string what)
        {
            var probe = MenuKit.Label(parent, "Key", 12, MenuKit.Text, 0, 0, 10, 18, TextAlignmentOptions.Center);
            float kw = probe.GetPreferredValues(key).x + 12;
            UnityEngine.Object.Destroy(probe.gameObject);
            Image k = MenuKit.Box(parent, "Key", x, y, kw, 18, MenuKit.A(MenuKit.Text, 0.1f));
            MenuKit.Label(k.transform, "T", 12, MenuKit.Text, 0, 0, kw, 18, TextAlignmentOptions.Center).text = key;
            var l = MenuKit.Label(parent, "What", 12, MenuKit.Dim, x + kw + 8, y, 200, 18);
            l.text = $"<cspace=0.1em>{what}</cspace>";
            return x + kw + 8 + l.GetPreferredValues(l.text).x;
        }

        private static bool Has(string chars)
        {
            TMP_FontAsset f = Ui.Font;
            if (f == null) return false;
            foreach (char c in chars) if (!f.HasCharacter(c, true)) return false;
            return true;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(0, 1);
            rt.offsetMin = new Vector2(0, 0); rt.offsetMax = new Vector2(4, 0);
        }

        /// <summary>A chevron of two bars centred at (cx, cy) in the parent's top-left space.</summary>
        private static RectTransform Chevron(Transform parent, float cx, float cy, Color c, bool left = false, float scale = 1f)
        {
            RectTransform box = MenuKit.TL(parent, "Chevron", cx - 8 * scale, cy - 8 * scale, 16 * scale, 16 * scale);
            for (int i = 0; i < 2; i++)
            {
                Image bar = Ui.Image(box, "bar", c);
                bar.raycastTarget = false;
                RectTransform rt = bar.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(8.5f * scale, 2.6f * scale);
                bool top = i == 0;
                rt.anchoredPosition = new Vector2(0, (top ? 3f : -3f) * scale);
                rt.localRotation = Quaternion.Euler(0, 0, (left == top) ? 45f : -45f);
            }
            return box;
        }

        // ---------- other mods' menu buttons ----------

        // One small row per button another mod added to the game's main menu (UI Plus, Ground Control, ...).
        // Clicking it goes back to the game's menu and clicks that button there. Rebuilt when the list changes.
        private static void SyncModButtons()
        {
            IReadOnlyList<ModMenuButtons.Entry> found = ModMenuButtons.Found;
            if (found.Count == modBtnsBuiltFor) return;
            foreach (ModBtn b in modBtns) UnityEngine.Object.Destroy(b.bg.gameObject);
            modBtns.Clear();
            foreach (ModMenuButtons.Entry e in found)
            {
                var b = new ModBtn { Name = e.Name };
                b.bg = MenuKit.Box(menuGroup, "ModButton", 80, 0, 460, 24, Color.clear);
                b.label = MenuKit.Label(b.bg.transform, "Label", 14, MenuKit.Body, 24, 0, 436, 24);
                b.label.text = $"<cspace=0.08em>{e.Label.ToUpperInvariant()} ›</cspace>";
                string name = e.Name;
                b.hit = MenuKit.Hit(b.bg, () => MainMenuWorld.GoModButton(name));
                modBtns.Add(b);
            }
            modBtnsBuiltFor = found.Count;
        }

        // ---------- paint ----------

        private static void Paint()
        {
            shadeAlpha = Mathf.MoveTowards(shadeAlpha, hidden ? 0f : 1f, Time.unscaledDeltaTime / 0.25f);
            shade.SetAlpha(shadeAlpha);
            bool menuOn = !hidden;
            if (menuGroup.gameObject.activeSelf != menuOn) menuGroup.gameObject.SetActive(menuOn);
            if (infoPanel.gameObject.activeSelf != menuOn) infoPanel.gameObject.SetActive(menuOn);
            PaintClashes(menuOn);

            // pick the selection first: changing it mid-layout drew two entries expanded for a frame
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].hit.hover) { sel = i; break; }

            float y = 268;
            for (int i = 0; i < entries.Count; i++)
            {
                Entry e = entries[i];
                bool on = i == sel;
                float h = on ? 86 : 60;
                MenuKit.Move(e.bg.rectTransform, 80, y, 460, h);
                e.bg.color = on ? MenuKit.A(MenuKit.Amber, 0.16f) : MenuKit.Card;
                e.bar.color = on ? MenuKit.Amber : Color.clear;
                e.label.color = on ? MenuKit.Text : MenuKit.Body;
                if (e.desc.gameObject.activeSelf != on) e.desc.gameObject.SetActive(on);
                if (e.chevron.gameObject.activeSelf != on) e.chevron.gameObject.SetActive(on);
                y += h + 6;
            }
            y += 18;
            MenuKit.Move(quitBg.rectTransform, 80, y, 460, 52);
            quitBg.color = quitHit.hover ? MenuKit.A(MenuKit.Orange, 0.18f) : MenuKit.Card;
            quitLabel.color = quitHit.hover ? MenuKit.Orange : MenuKit.Body;
            y += 52 + 10;
            SyncModButtons();
            foreach (ModBtn b in modBtns)
            {
                MenuKit.Move(b.bg.rectTransform, 80, y, 460, 24);
                b.label.color = b.hit.hover ? MenuKit.Text : MenuKit.Body;
                y += 24 + 4;
            }
            MenuKit.Move(classicBg.rectTransform, 80, y, 200, 24);
            classicLabel.color = classicHit.hover ? MenuKit.Text : MenuKit.Dim;

            foreach (LinkBtn b in linkBtns)
            {
                b.bg.color = MenuKit.A(MenuKit.Text, b.hit.hover ? 0.12f : 0.06f);
                b.label.color = b.hit.hover ? MenuKit.Text : MenuKit.Body;
            }

            Ui.SetText(hideLabel, hidden ? "<cspace=0.06em>SHOW MENU</cspace>" : "<cspace=0.06em>HIDE MENU</cspace>");
            hideBg.color = hideHit.hover ? MenuKit.CardStrong : MenuKit.Panel;
        }
    }

    /// <summary>
    /// Horizontal shade with alpha stops: dark behind the menu on the left, clear over the middle where the
    /// carrier sits, a little darker again on the far right behind the panels. Stops in 1920-wide units;
    /// the last two are measured from the right edge so wide screens keep the clear middle wider.
    /// </summary>
    internal class StopShade : MaskableGraphic
    {
        private static readonly (float x, float a, bool fromRight)[] Stops =
        {
            (0, 0.9f, false), (560, 0.72f, false), (1100, 0.12f, false), (520, 0f, true), (0, 0.45f, true),
        };
        private float alpha = 1f;

        public void SetAlpha(float a)
        {
            if (Mathf.Approximately(a, alpha)) return;
            alpha = a;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            var c = new Color32(8, 10, 12, 255);
            float X(int i) => Stops[i].fromRight ? r.xMax - Stops[i].x : r.xMin + Stops[i].x;
            for (int i = 0; i < Stops.Length - 1; i++)
            {
                float x0 = X(i), x1 = Mathf.Max(X(i + 1), x0);
                int v = vh.currentVertCount;
                Color32 c0 = c, c1 = c;
                c0.a = (byte)(Stops[i].a * alpha * 255); c1.a = (byte)(Stops[i + 1].a * alpha * 255);
                vh.AddVert(new Vector3(x0, r.yMin), c0, Vector2.zero);
                vh.AddVert(new Vector3(x0, r.yMax), c0, Vector2.zero);
                vh.AddVert(new Vector3(x1, r.yMax), c1, Vector2.zero);
                vh.AddVert(new Vector3(x1, r.yMin), c1, Vector2.zero);
                vh.AddTriangle(v, v + 1, v + 2);
                vh.AddTriangle(v, v + 2, v + 3);
            }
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
