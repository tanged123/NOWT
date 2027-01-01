using System;
using Cysharp.Threading.Tasks;
using NuclearOption.MissionEditorScripts;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>One of the parts of the mission editor's screen. It is kept while its controls are built anew for another screen width.</summary>
    internal abstract class EditorPage
    {
        /// <summary>Its word in the strip at the top.</summary>
        public abstract string Name { get; }
        /// <summary>The gold button's word, or null without one.</summary>
        public virtual string GoText => null;
        public virtual bool CanGo => false;
        /// <summary>The player's own missions are on this page: the button that opens their folder shows.</summary>
        public virtual bool Folder => false;
        /// <summary>The field that may have the cursor, or null.</summary>
        public virtual TMP_InputField Field => null;

        /// <summary>Makes the page's controls. Nothing of an earlier build exists any more.</summary>
        public abstract void Build(RectTransform t);
        /// <summary>The page comes up, or its controls are new.</summary>
        public virtual void Enter() { }
        /// <summary>Once a frame while it is up.</summary>
        public abstract void Draw();
        public virtual void Go() { }
        /// <summary>The arrow keys; 1 is down.</summary>
        public virtual void Step(int by) { }
    }

    /// <summary>
    /// The way into the mission editor, over the menu world, in place of the game's window: a new mission, one to open, and
    /// how often the editor saves. The editor can only be started from the game's own main menu scene, so a pick is kept
    /// until the world is left (<see cref="Launch"/>). Sizes: <see cref="Compact"/>.
    /// </summary>
    internal static class EditorScreen
    {
        private static readonly EditorPage[] pages = { new EditorNewPage(), new EditorOpenPage(), new EditorSavingPage() };
        private static GameObject root;
        private static bool open, failed;
        private static int openedFrame = -1, page;

        public static bool IsOpen => open && !failed;

        /// <summary>The menu entry: this screen over the world, or the game's own window if this one is broken.</summary>
        public static void Open()
        {
            if (failed) { MainMenuWorld.Go(MainMenuWorld.Dest.Editor); return; }
            open = true;
            entering = true;
            openedFrame = Time.frameCount; // the key that opened it isn't for this screen
        }

        public static void Close()
        {
            open = false;
            if (root != null) root.SetActive(false);
            LetGoOfField();
        }

        public static void LateUpdate()
        {
            WatchStart();
            if (failed) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                open = false;
                Plugin.Log.LogError($"Mission editor screen error, using the game's window from now on: {e}");
                if (root != null) root.SetActive(false);
            }
        }

        private static bool entering; // the page on show has to read what it lists

        private static void Tick()
        {
            if (!open || !MainMenuWorld.WorldShown)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }
            if (MenuKit.Outdated(ref root)) Build();
            if (!root.activeSelf) root.SetActive(true);
            if (entering)
            {
                entering = false;
                for (int i = 0; i < pages.Length; i++) parts[i].gameObject.SetActive(i == page);
                pages[page].Enter();
                LayOutButtons();
            }
            if (Time.frameCount != openedFrame && !GameNotices.Showing) Keys();
            if (!open) return;
            pages[page].Draw();
            Paint();
        }

        // ---------- build ----------

        private static RectTransform[] parts;
        private static TextMeshProUGUI[] tabs;
        private static Hit[] tabHits;
        private static KeyStrip keys;
        private static H.SBtn goB, folderB;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.EditorScreen", 121, Scale);
            Transform t = root.transform;
            MenuKit.Clicks(t); // the world stays clear behind the panels
            Head(t, "Menu /", "Mission editor", out TextMeshProUGUI title);

            parts = new RectTransform[pages.Length];
            tabs = new TextMeshProUGUI[pages.Length];
            tabHits = new Hit[pages.Length];
            float x = Edge + 400f;
            x = Mathf.Max(x, title.rectTransform.anchoredPosition.x + S.Width(title) + 2f * Edge);
            title.rectTransform.sizeDelta = new Vector2(S.Width(title) + 2f, Strip);
            for (int i = 0; i < pages.Length; i++)
            {
                int n = i;
                tabs[i] = S.Label(t, "Tab", Fc.TextMedium, Label, S.Dim, x, 0, 10, Strip);
                tabs[i].text = pages[i].Name;
                float w = S.Width(tabs[i]) + 2f;
                tabs[i].rectTransform.sizeDelta = new Vector2(w, Strip);
                tabHits[i] = MenuKit.Hit(tabs[i], () => Turn(n));
                x += w + Edge;

                parts[i] = Ui.Rect("Page", t);
                Ui.Fill(parts[i]);
                pages[i].Build(parts[i]);
            }

            keys = new KeyStrip(t, "Main menu", Close, ("Esc", "Back"));
            goB = GoButton(t, "Go", "OPEN MISSION", true, () => pages[page].Go());
            folderB = GoButton(t, "Folder", "Open folder", false, OpenFolder);
            entering = true;
            Plugin.Log.LogInfo("Mission editor screen built.");
        }

        private static void Turn(int to)
        {
            if (to == page) return;
            LetGoOfField();
            page = to;
            entering = true;
        }

        private static void LayOutButtons()
        {
            EditorPage p = pages[page];
            goB.rt.gameObject.SetActive(p.GoText != null);
            folderB.rt.gameObject.SetActive(p.Folder);
            if (p.GoText != null) H.Relabel(goB, p.GoText);
            PlaceGo(goB, folderB);
        }

        private static void Paint()
        {
            for (int i = 0; i < tabs.Length; i++) S.PaintTab(tabs[i], i == page, tabHits[i].hover);
            keys.Paint();
            H.Paint(goB, pages[page].CanGo);
            H.Paint(folderB, true);
        }

        private static void OpenFolder()
        {
            try { MissionGroup.UserGroup.OpenFolder(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Mission editor: open folder: {e.Message}"); }
        }

        // ---------- input ----------

        private static bool typed;

        private static void LetGoOfField() => EventSystem.current?.SetSelectedGameObject(null);

        private static void Keys()
        {
            // Esc and Enter have already taken a field's focus by now, so last frame's counts too
            TMP_InputField field = pages[page].Field;
            bool now = field != null && field.isFocused, typing = now || typed;
            typed = now;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (typing) LetGoOfField();
                else Close();
                return;
            }
            int by = Input.GetKeyDown(KeyCode.DownArrow) ? 1 : Input.GetKeyDown(KeyCode.UpArrow) ? -1 : 0;
            if (by != 0) { pages[page].Step(by); return; }
            if (!Input.GetKeyDown(KeyCode.Return) && !Input.GetKeyDown(KeyCode.KeypadEnter)) return;
            if (typing) { LetGoOfField(); return; } // a name being typed is looked at once more first
            if (pages[page].CanGo) pages[page].Go();
        }

        // ---------- into the editor ----------

        private static Func<UniTask> start; // what was picked, until the game's main menu is there
        private static float startedAt = -1f;
        private const float StartMost = 6f; // s for the editor's map to begin loading

        /// <summary>A pick is on its way into the editor: the loading curtain stays up over the game's main menu.</summary>
        internal static bool HandingOff => start != null || startedAt >= 0f;

        /// <summary>Leaves the menu world for the editor with a new mission.</summary>
        internal static void Start(NewMissionConfig config)
        {
            Plugin.Log.LogInfo($"Mission editor: new mission '{config.Name}' on {config.Map}");
            Leave(() => MissionEditor.LoadEditor(config));
        }

        /// <summary>Leaves the menu world for the editor with a mission that was loaded.</summary>
        internal static void Start(Mission mission)
        {
            Plugin.Log.LogInfo($"Mission editor: opening {mission.LoadKey}");
            Leave(() => MissionEditor.LoadEditor(mission));
        }

        private static void Leave(Func<UniTask> how)
        {
            if (HandingOff) return;
            start = how;
            Close();
            MainMenuWorld.Go(MainMenuWorld.Dest.EditorStart);
        }

        /// <summary>The world is gone and the game's main menu is there (MainMenuWorld): start the editor.</summary>
        internal static void Launch()
        {
            Func<UniTask> how = start;
            start = null;
            if (how == null) return;
            startedAt = Time.unscaledTime;
            Run(how).Forget();
        }

        private static async UniTaskVoid Run(Func<UniTask> how)
        {
            try { await how(); }
            catch (Exception e) { Plugin.Log.LogError($"Mission editor: it did not start: {e}"); }
        }

        /// <summary>Lets the curtain go once the editor's map is loading, or when nothing came of it: then the world comes back.</summary>
        private static void WatchStart()
        {
            if (startedAt < 0f) return;
            if (SceneManager.GetActiveScene().path != GameScenes.MainMenu) { startedAt = -1f; return; }
            bool busy = NetworkManagerNuclearOption.IsLoadingScene
                || NetworkManagerNuclearOption.i != null && NetworkManagerNuclearOption.i.Server.Active;
            if (busy || Time.unscaledTime - startedAt < StartMost) return;
            startedAt = -1f;
            Plugin.Log.LogWarning("Mission editor: the game did not start it, back to the menu");
            MainMenuWorld.ComeBack();
        }
    }
}
