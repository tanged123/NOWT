using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.Networking.Lobbies;
using NuclearOption.Workshop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The game's own popups while a NOWT menu is open. They sit under that menu, where they can't be clicked, so a
    /// message with a button or two (requisition queue, no free hangar, joining a friend...) is shown as a NOWT notice
    /// whose buttons press the game's. A popup a notice can't show (sliders, text fields, key pictures) is put above
    /// the menu as it is. Any other game or mod button that can be seen beside a menu's boxes is <see cref="MenuClicks"/>'.
    /// </summary>
    internal static class GameNotices
    {
        internal const int Order = 220; // above every NOWT menu (settings: 210), under the boot curtain
        private const float BoxW = 920f, Pad = 48f, BtnH = 80f, BtnGap = 32f, BodyY = 108f, MinBody = 90f;
        private const int MaxButtons = 3;

        private class Source
        {
            public string title; // null: the popup has its own
            public Func<GameObject> panel;
        }

        private static readonly Source[] sources =
        {
            new Source { title = "REQUISITION", panel = () => HangarScreen.GamePanel("inventoryNotice") },
            new Source { title = "REQUISITION", panel = () => HangarScreen.GamePanel("reserveNotice") },
            new Source { title = "NO HANGAR AVAILABLE", panel = () => HangarScreen.GamePanel("noHangarsPanel") },
            new Source { panel = () => HangarScreen.GamePanel("contributePanel") },
            new Source { title = "JOIN A FRIEND", panel = () => InviteJoinModal.Instance == null ? null : Holder(InviteJoinModal.Instance, "modalRoot") },
            new Source { panel = () => JoinOverlay?.GetValue(null) is JoinLobbyOverlay j && j != null ? Holder(j, "overlay") : null },
            new Source { panel = () => PasswordPrompt?.GetValue(null) is LobbyPasswordPromptSingleton p && p != null ? Holder(p, "panel") : null },
            new Source { panel = () => steamPopup == null ? null : Holder(steamPopup, "holder") },
            new Source { panel = () => Dialogue() },
        };

        private static readonly System.Reflection.FieldInfo JoinOverlay = AccessTools.Field(typeof(JoinLobbyOverlay), "Instance");
        private static readonly System.Reflection.FieldInfo PasswordPrompt = AccessTools.Field(typeof(LobbyPasswordPromptSingleton), "instance");

        /// <summary>One of the game's popups is up over a NOWT menu: the keys are for it.</summary>
        internal static bool Showing => !(shown is null) || !(lifted is null);

        internal static SteamErrorPopup steamPopup; // the last one the game showed

        private static GameObject Dialogue()
        {
            GameplayUI ui = SceneSingleton<GameplayUI>.i;
            return ui == null || ui.DialogueBox == null ? null : Holder(ui.DialogueBox, "holder");
        }

        private static readonly Dictionary<Type, System.Reflection.FieldInfo> holders = new Dictionary<Type, System.Reflection.FieldInfo>();

        private static GameObject Holder(Component c, string field)
        {
            if (!holders.TryGetValue(c.GetType(), out var fi))
                holders[c.GetType()] = fi = AccessTools.Field(c.GetType(), field);
            return fi?.GetValue(c) as GameObject;
        }

        // ---------- per frame ----------

        private static bool failed;
        private static GameObject shown;  // the popup our notice stands for
        private static GameObject lifted; // the popup put above the menu as it is
        private static readonly List<Button> buttons = new List<Button>();
        private static readonly List<string> texts = new List<string>();

        public static void LateUpdate()
        {
            if (failed) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Game notices error, turning them off for this session: {e}");
                try { Drop(); } catch { /* ignore */ }
            }
        }

        private static void Tick()
        {
            GameObject panel = null;
            Source source = null;
            if (MenuClicks.MenuOpen)
                foreach (Source s in sources)
                {
                    GameObject p = s.panel();
                    if (p == null || !OnScreen(p)) continue;
                    panel = p;
                    source = s;
                    break;
                }

            bool notice = panel != null && Read(panel);
            // by reference: a popup destroyed with its menu compares equal to null, and still has to be cleaned up after
            if (!(shown is null) && (!notice || shown != panel)) EndNotice();
            if (!(lifted is null) && (notice || lifted != panel)) EndLift();
            if (panel == null) return;
            if (!notice)
            {
                if (lifted is null) Lift(panel);
                return;
            }
            if (shown is null)
            {
                shown = panel;
                SetGroup(panel, 0f, false);
                Plugin.Log.LogInfo($"Game notice: {panel.name}");
            }
            Draw(source.title);
            Keys();
        }

        /// <summary>The game means it to be seen: on, in a canvas that draws (whatever NOWT faded around it).</summary>
        private static bool OnScreen(GameObject p)
        {
            if (!p.activeInHierarchy) return false;
            Canvas c = p.GetComponentInParent<Canvas>();
            return c != null && c.rootCanvas.isActiveAndEnabled;
        }

        /// <summary>Collects the popup's texts and buttons; false if it has parts a notice can't stand for.</summary>
        private static bool Read(GameObject panel)
        {
            buttons.Clear();
            texts.Clear();
            foreach (Selectable s in panel.GetComponentsInChildren<Selectable>())
            {
                if (!(s is Button b)) return false;
                buttons.Add(b);
            }
            if (buttons.Count > 1) buttons.RemoveAll(b => LabelOf(b).Length == 0); // a cross or a clickable backdrop beside the real ones
            if (buttons.Count == 0 || buttons.Count > MaxButtons) return false;
            foreach (TMP_Text t in panel.GetComponentsInChildren<TMP_Text>())
            {
                if (t.GetComponentInParent<Button>() != null) continue;
                if (NoticeText.HasPictures(t.text)) return false;
                texts.Add(t.text);
            }
            return texts.Exists(t => NoticeText.Plain(t).Length > 0);
        }

        private static string LabelOf(Button b)
        {
            var t = b.GetComponentInChildren<TMP_Text>();
            return t == null || NoticeText.HasPictures(t.text) ? "" : NoticeText.Plain(t.text);
        }

        /// <summary>In the hangar, which uses neither key itself, and over the server browser: Enter or Esc closes a message that has one button.</summary>
        private static void Keys()
        {
            if (buttons.Count != 1 || !(HangarScreen.Visible || ServersScreen.Active) || SettingsScreen.IsOpen) return;
            GameObject sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (sel != null && sel.TryGetComponent(out TMP_InputField f) && f.isFocused) return;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                HangarScreen.Press(buttons[0]);
        }

        private static void Drop()
        {
            if (!(shown is null)) EndNotice();
            if (root != null) root.SetActive(false);
            if (!(lifted is null)) EndLift();
        }

        // ---------- the notice ----------

        private static GameObject root;
        private static RectTransform box;
        private static TextMeshProUGUI titleL, bodyL;
        private static readonly HangarScreen.SBtn[] btns = new HangarScreen.SBtn[MaxButtons];

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.GameNotice", Order, S.Scale, menu: false);
            Image clicks = Ui.Image(root.transform, "Clicks", Color.clear); // only the notice can be clicked
            Ui.Fill(clicks.rectTransform);
            clicks.raycastTarget = true;
            Vector2 mid = new Vector2(0.5f, 0.5f);
            box = Ui.Place(Ui.Rect("Box", root.transform), mid, mid, Vector2.zero, new Vector2(BoxW, 400f));
            Neon.Add(box, false, true).SetFill(S.BoxBg);
            titleL = S.Label(box, "Title", Fc.Wide, 24, S.Gold, Pad, 48, BoxW - 2 * Pad, 34, 0.14f);
            bodyL = S.Label(box, "Text", Fc.Text, 34, S.White, Pad, BodyY, BoxW - 2 * Pad, MinBody, 0f, TextAlignmentOptions.TopLeft);
            bodyL.enableWordWrapping = true;
            for (int i = 0; i < MaxButtons; i++)
            {
                int n = i;
                btns[i] = HangarScreen.MakeBtn(box, "Button" + i, 0, 0, BtnH, "OK", false, () => { if (n < buttons.Count) HangarScreen.Press(buttons[n]); });
            }
        }

        private static void Draw(string given)
        {
            if (root == null) Build();
            if (!root.activeSelf) root.SetActive(true);
            NoticeText.Split(texts, given, out string title, out string body);
            Ui.SetText(titleL, title);
            Ui.SetText(bodyL, body);
            float textH = Mathf.Max(MinBody, MenuKit.Height(bodyL, body, BoxW - 2 * Pad));
            bodyL.rectTransform.sizeDelta = new Vector2(BoxW - 2 * Pad, textH);
            float btnY = BodyY + textH + 40f;
            box.sizeDelta = new Vector2(BoxW, btnY + BtnH + Pad);

            float x = BoxW - Pad; // right to left, so the game's first button is the leftmost
            for (int i = MaxButtons - 1; i >= 0; i--)
            {
                bool on = i < buttons.Count;
                if (btns[i].bg.gameObject.activeSelf != on) btns[i].bg.gameObject.SetActive(on);
                if (!on) continue;
                string label = LabelOf(buttons[i]);
                float w = HangarScreen.Relabel(btns[i], label.Length == 0 ? "OK" : label);
                x -= w;
                MenuKit.Move(btns[i].rt, x, btnY, w, BtnH);
                x -= BtnGap;
                HangarScreen.Paint(btns[i], buttons[i].interactable);
            }
        }

        private static void EndNotice()
        {
            shown = null;
            RestoreGroup();
            if (root != null) root.SetActive(false);
        }

        // ---------- lifting a popup above the menu as it is ----------

        private static Canvas liftCanvas;
        private static GraphicRaycaster liftRaycaster; // ours, if we had to add it
        private static bool liftAdded, liftOldOverride;
        private static int liftOldOrder;

        private static void Lift(GameObject panel)
        {
            lifted = panel;
            SetGroup(panel, 1f, true);
            liftCanvas = panel.GetComponent<Canvas>();
            liftAdded = liftCanvas == null;
            if (liftAdded)
            {
                Canvas around = panel.GetComponentInParent<Canvas>();
                liftCanvas = panel.AddComponent<Canvas>();
                if (around != null) liftCanvas.additionalShaderChannels = around.additionalShaderChannels; // what its texts need
            }
            liftOldOverride = liftCanvas.overrideSorting;
            liftOldOrder = liftCanvas.sortingOrder;
            // Unity ignores overrideSorting on a canvas that isn't active: this has to wait until the popup is up
            liftCanvas.overrideSorting = true;
            liftCanvas.sortingOrder = Order;
            liftRaycaster = panel.GetComponent<GraphicRaycaster>() == null ? panel.AddComponent<GraphicRaycaster>() : null;
            Plugin.Log.LogInfo($"Game popup put above the menu: {panel.name}");
        }

        private static void EndLift()
        {
            lifted = null;
            RestoreGroup();
            if (liftRaycaster != null) UnityEngine.Object.DestroyImmediate(liftRaycaster); // it requires the canvas: goes first
            if (liftCanvas != null)
            {
                if (liftAdded) UnityEngine.Object.DestroyImmediate(liftCanvas);
                else { liftCanvas.sortingOrder = liftOldOrder; liftCanvas.overrideSorting = liftOldOverride; }
            }
            liftRaycaster = null;
            liftCanvas = null;
        }

        // ---------- the popup's own CanvasGroup, put back afterwards ----------

        private static CanvasGroup group;
        private static bool groupAdded, oldRaycasts, oldIgnore;
        private static float oldAlpha;

        private static void SetGroup(GameObject panel, float alpha, bool raycasts)
        {
            group = panel.GetComponent<CanvasGroup>();
            groupAdded = group == null;
            if (groupAdded) group = panel.AddComponent<CanvasGroup>();
            else { oldAlpha = group.alpha; oldRaycasts = group.blocksRaycasts; oldIgnore = group.ignoreParentGroups; }
            group.alpha = alpha;
            group.blocksRaycasts = raycasts;
            group.ignoreParentGroups = true; // the hangar screen fades the whole game menu around it
        }

        private static void RestoreGroup()
        {
            if (group != null)
            {
                if (groupAdded) UnityEngine.Object.DestroyImmediate(group);
                else { group.alpha = oldAlpha; group.blocksRaycasts = oldRaycasts; group.ignoreParentGroups = oldIgnore; }
            }
            group = null;
        }
    }

    /// <summary>The game's short error messages close by themselves; they only have to be over NOWT's menus to be read.</summary>
    [HarmonyPatch(typeof(FlashErrorMessageSingleton), "Awake")]
    internal static class FlashErrorPatch
    {
        private static void Postfix(Canvas ____canvas)
        {
            if (____canvas != null && ____canvas.isRootCanvas) ____canvas.sortingOrder = Mathf.Max(____canvas.sortingOrder, GameNotices.Order);
        }
    }

    [HarmonyPatch(typeof(SteamErrorPopup), nameof(SteamErrorPopup.Show))]
    internal static class SteamPopupPatch
    {
        private static void Postfix(SteamErrorPopup __instance) => GameNotices.steamPopup = __instance;
    }
}
