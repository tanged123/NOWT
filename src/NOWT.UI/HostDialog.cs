using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Networking.Lobbies;
using NuclearOption.SavedMission;
using NuclearOption.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// The last step of hosting a game, over the Missions screen: name, players, who can join, password. The game's own
    /// "create lobby" window does the hosting: it is filled in unseen and its Host button's method is called, so the
    /// lobby is made exactly as the game makes it.
    /// </summary>
    internal static class HostDialog
    {
        private static GameObject root;
        private static CreateLobbyModal modal; // the game's; null while this is closed
        private static LobbyList list;
        private static Mission mission;
        private static int openedFrame;

        private static readonly AccessTools.FieldRef<LobbyList, CreateLobbyModal> Modal = AccessTools.FieldRefAccess<LobbyList, CreateLobbyModal>("createLobbyModal");
        private static readonly AccessTools.FieldRef<CreateLobbyModal, TMP_InputField> GameName = AccessTools.FieldRefAccess<CreateLobbyModal, TMP_InputField>("inputLobbyName");
        private static readonly AccessTools.FieldRef<CreateLobbyModal, Slider> GamePlayers = AccessTools.FieldRefAccess<CreateLobbyModal, Slider>("maxPlayersSlider");
        private static readonly AccessTools.FieldRef<CreateLobbyModal, BetterToggleGroup> GameAccess = AccessTools.FieldRefAccess<CreateLobbyModal, BetterToggleGroup>("lobbyTypeGroup");
        private static readonly AccessTools.FieldRef<CreateLobbyModal, BoxToggle> GameUsePassword = AccessTools.FieldRefAccess<CreateLobbyModal, BoxToggle>("passwordInputToggle");
        private static readonly AccessTools.FieldRef<CreateLobbyModal, TMP_InputField> GamePassword = AccessTools.FieldRefAccess<CreateLobbyModal, TMP_InputField>("passwordInput");
        private static readonly AccessTools.FieldRef<CreateLobbyModal, GameObject> GameBusy = AccessTools.FieldRefAccess<CreateLobbyModal, GameObject>("creatingLobbyOverlay");
        private static readonly MethodInfo SetMission = AccessTools.Method(typeof(CreateLobbyModal), "OnMissionConfirmed");

        internal static bool IsOpen => !(modal is null);

        internal static void Open(LobbyList lobbies, Mission picked)
        {
            list = lobbies;
            mission = picked;
            modal = Modal(lobbies);
            if (modal == null) { Close(); Plugin.Log.LogWarning("Host a game: the game's own window was not found."); return; }
            openedFrame = Time.frameCount;
            creating = false;
            fresh = true;
        }

        internal static void Close()
        {
            modal = null;
            list = null;
            mission = null;
            creating = false;
            if (root != null) root.SetActive(false);
        }

        public static void LateUpdate()
        {
            if (!IsOpen) return;
            try { Tick(); }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Host a game: {e}");
                Close(); // the Missions screen is still there
            }
        }

        private static bool creating, fresh;

        private static void Tick()
        {
            if (modal == null || !MissionsScreen.IsOpen) { Close(); return; }
            if (ServersScreen.GameLoading) { if (root != null) root.SetActive(false); return; }
            if (root == null) Build();
            if (fresh) { fresh = false; Fill(); }
            if (!root.activeSelf) root.SetActive(true);
            if (creating && !GameBusy(modal).activeSelf) { creating = false; modal.Hide(); } // it failed; the game has said why
            if (Time.frameCount != openedFrame && !creating && !GameNotices.Showing && Keys()) return;
            Paint();
        }

        // ---------- build ----------

        private const float W = 760, H = 560, Pad = 40, InW = W - 2 * Pad;

        private class Chip { public Image bg; public Neon neon; public TextMeshProUGUI label; public Hit hit; }

        private static TextMeshProUGUI missionName, playersValue, note;
        private static TMP_InputField nameField, passwordField;
        private static RectTransform track;
        private static Image fill, thumb;
        private static Hit slide;
        private static readonly List<Chip> chips = new List<Chip>();
        private static HangarScreen.SBtn cancelB, hostB;
        private static readonly string[] AccessNames = { "Everyone", "Friends only", "Invited only" }; // the game's order

        // kept until the game is closed, so hosting again needs no typing
        private static int players = -1, access = -1;
        private static string ownName; // null: named after the mission

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.HostGame", 126);
            Image block = Ui.Image(root.transform, "Block", Color.clear); // only the dialog can be clicked
            Ui.Fill(block.rectTransform);
            block.raycastTarget = true;
            Transform b = SS.NBox(root.transform, "Box", Mathf.Round((MenuKit.Wide - W) / 2f), (1080 - H) / 2f, W, H, out _, SS.Cut).transform;

            SS.W(b, "Title", 17, S.White, Pad, 26, InW, 36).text = "HOST A GAME";
            missionName = SS.L(b, "Mission", 22, S.Gold, Pad, 62, InW, 32);
            missionName.overflowMode = TextOverflowModes.Ellipsis;
            missionName.enableWordWrapping = false;

            void Head(string text, float y) => SS.W(b, "Head", 10, S.Dim, Pad, y, InW, 24, TextAlignmentOptions.MidlineLeft, 0.18f).text = text;
            TMP_InputField Field(float y, string hint, int most)
            {
                TMP_InputField f = MenuKit.Field(b, Pad, y, InW, 42, hint);
                f.pointSize = 20;
                f.characterLimit = most;
                Ui.Fill((RectTransform)f.textViewport, 14, 4, 14, 4);
                SS.NeonField(f);
                return f;
            }

            Head("NAME", 108);
            nameField = Field(134, "Name in the server list", LobbyInstance.MAX_LOBBY_NAME_LENGTH);
            nameField.onValueChanged.AddListener(s => { if (!filling) ownName = string.IsNullOrWhiteSpace(s) ? null : s; });

            Head("PLAYERS", 194);
            playersValue = SS.L(b, "Players", 21, S.White, Pad, 190, InW, 32, TextAlignmentOptions.MidlineRight);
            Image hit = MenuKit.Box(b, "Slide", Pad, 218, InW, 34, Color.clear);
            track = hit.rectTransform;
            MenuKit.Box(hit.transform, "Track", 0, 16, InW, 3, S.Edge);
            fill = MenuKit.Box(hit.transform, "Fill", 0, 15, 0, 5, S.Gold);
            thumb = MenuKit.Box(hit.transform, "Thumb", 0, 10, 14, 14, S.Gold);
            slide = MenuKit.Hit(hit, null);
            slide.drag = Drag;
            note = SS.P(b, "Note", 16, S.Dim, Pad, 254, InW, 24);

            Head("WHO CAN JOIN", 290);
            float w = (InW - 2 * 10f) / 3f;
            for (int i = 0; i < AccessNames.Length; i++)
            {
                int n = i;
                var c = new Chip();
                c.bg = SS.NBtn(b, "Access", Pad + i * (w + 10f), 318, w, 40, out c.neon);
                c.label = SS.L(c.bg.transform, "T", 19, S.Body, 0, 0, w, 40, TextAlignmentOptions.Center);
                c.label.text = AccessNames[i];
                c.hit = MenuKit.Hit(c.bg, () => { if (!creating) access = n; });
                chips.Add(c);
            }

            Head("PASSWORD", 376);
            passwordField = Field(402, "None", 64);

            cancelB = HangarScreen.MakeBtn(b, "Cancel", Pad, H - 84, 52, "CANCEL", false, Close, size: 14f);
            hostB = HangarScreen.MakeBtn(b, "Host", 0, H - 84, 52, "HOST ›", true, Host, size: 14f, shape: HangarScreen.Shape.Next);
            Plugin.Log.LogInfo("Host a game dialog built.");
        }

        private static bool filling;

        private static void Fill()
        {
            Slider s = GamePlayers(modal);
            if (players < 0) players = Mathf.RoundToInt(s.value);
            players = Mathf.Clamp(players, Mathf.RoundToInt(s.minValue), Mathf.RoundToInt(s.maxValue));
            if (access < 0) access = Mathf.Clamp(GameAccess(modal).GetIndex(), 0, AccessNames.Length - 1);
            missionName.text = MissionsScreen.Esc(mission.Name);
            filling = true;
            nameField.text = ownName ?? $"{mission.Name} [Hosted by {PlayerSettings.playerName_Unsanitized}]"; // the game's own default
            filling = false;
        }

        private static void Drag(PointerEventData e)
        {
            if (creating || modal == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(track, e.position, e.pressEventCamera, out Vector2 p)) return;
            Slider s = GamePlayers(modal);
            players = Mathf.RoundToInt(Mathf.Lerp(s.minValue, s.maxValue, (p.x - track.rect.xMin) / track.rect.width));
        }

        private static bool typed;

        /// <summary>True when the dialog closed.</summary>
        private static bool Keys()
        {
            // Esc and Enter have already taken a field's focus by now, so last frame's counts too
            bool now = nameField.isFocused || passwordField.isFocused, typing = now || typed;
            typed = now;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (typing) { EventSystem.current?.SetSelectedGameObject(null); return false; }
                Close();
                return true;
            }
            if (typing) return false;
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) { Host(); return false; }
            int d = Input.GetKeyDown(KeyCode.RightArrow) ? 1 : Input.GetKeyDown(KeyCode.LeftArrow) ? -1 : 0;
            if (d != 0) players = Mathf.Clamp(players + d, Mathf.RoundToInt(GamePlayers(modal).minValue), Mathf.RoundToInt(GamePlayers(modal).maxValue));
            return false;
        }

        private static void Host()
        {
            if (creating) return;
            EventSystem.current?.SetSelectedGameObject(null);
            modal.Show(list); // its canvas is hidden; this wakes the window up
            SetMission.Invoke(modal, new object[] { mission });
            GameName(modal).text = nameField.text;
            GamePlayers(modal).value = players;
            GameAccess(modal).SetIndex(access, false);
            string password = passwordField.text;
            GamePassword(modal).text = password;
            GameUsePassword(modal).isOn = password.Length > 0;
            creating = true;
            modal.HostLobby().Forget();
            Plugin.Log.LogInfo($"Host a game: {mission.Name}, {players} players, {AccessNames[access].ToLowerInvariant()}{(password.Length > 0 ? ", with a password" : "")}");
        }

        // ---------- paint (every frame) ----------

        private static void Paint()
        {
            Slider s = GamePlayers(modal);
            float at = Mathf.InverseLerp(s.minValue, s.maxValue, players);
            fill.rectTransform.sizeDelta = new Vector2(InW * at, 5);
            thumb.rectTransform.anchoredPosition = new Vector2((InW - 14f) * at, -10f);
            thumb.color = slide.hover ? Neon.GoldCore : S.Gold;
            Ui.SetText(playersValue, players.ToString());
            bool many = players > list.TooManyPlayerLimit;
            Ui.SetText(note, many ? $"The game advises {list.TooManyPlayerLimit} players or fewer." : "");
            note.color = S.Red;
            for (int i = 0; i < chips.Count; i++)
            {
                Chip c = chips[i];
                bool on = i == access;
                c.neon.SetGold(on);
                c.neon.SetFill(c.hit.hover ? MenuKit.A(on ? S.Gold : S.White, on ? 0.14f : 0.07f) : Color.clear);
                c.label.color = on ? S.Gold : c.hit.hover ? S.White : S.Body;
            }
            float w = HangarScreen.Relabel(hostB, creating ? "CREATING…" : "HOST ›");
            MenuKit.Move(hostB.rt, W - Pad - w, H - 84, w, 52);
            HangarScreen.Paint(cancelB, !creating);
            HangarScreen.Paint(hostB, !creating);
        }
    }
}
