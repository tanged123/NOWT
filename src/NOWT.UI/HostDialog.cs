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
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The last step of hosting a game, over the Missions screen: name, players, who can join, password. The game's own
    /// "create lobby" window does the hosting: it is filled in unseen and its Host button's method is called, so the
    /// lobby is made exactly as the game makes it. Sizes: <see cref="Compact"/>; it stands in the middle, between that
    /// screen's two panels.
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

        private const float W = 920f, InW = W - 2f * Pad, FieldH = 56f;
        private const float NameY = 124f, PlayersY = NameY + HeadingH + FieldH + Gap, SlideY = PlayersY + HeadingH, NoteY = SlideY + ButtonH;
        private const float AccessY = NoteY + 36f + Gap, PasswordY = AccessY + HeadingH + ButtonH + Gap;
        private const float ButtonsY = PasswordY + HeadingH + FieldH + Edge, BoxH = ButtonsY + GoH + Pad;
        private const float ThumbW = 14f;

        private class Chip { public Image bg; public Neon neon; public TextMeshProUGUI label; public Hit hit; }

        private static TextMeshProUGUI missionName, playersValue, note;
        private static TMP_InputField nameField, passwordField;
        private static RectTransform track;
        private static Image fill, thumb;
        private static Hit slide;
        private static readonly List<Chip> chips = new List<Chip>();
        private static H.SBtn cancelB, hostB;
        private static readonly string[] AccessNames = { "Everyone", "Friends only", "Invited only" }; // the game's order

        // kept until the game is closed, so hosting again needs no typing
        private static int players = -1, access = -1;
        private static string ownName; // null: named after the mission

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.HostGame", 126, Scale);
            Image block = Ui.Image(root.transform, "Block", Color.clear); // only the dialog can be clicked
            Ui.Fill(block.rectTransform);
            block.raycastTarget = true;
            RectTransform b = Panel(root.transform, "Box", Mathf.Round((ScreenW - W) / 2f), (ScreenH - BoxH) / 2f, W, BoxH);

            S.Label(b, "Title", Fc.Wide, 24f, S.White, Pad, Pad, InW, 44f, 0.04f).text = "HOST A GAME";
            missionName = H.Cut(b, "Mission", Fc.TextMedium, 32f, S.Gold, Pad, Pad + 46f, InW, 44f);
            H.ShrinkToFit(missionName, 22f);

            Caps(b, "NAME", Pad, NameY, InW);
            nameField = Field(b, NameY + HeadingH, "Name in the server list", LobbyInstance.MAX_LOBBY_NAME_LENGTH);
            nameField.onValueChanged.AddListener(s => { if (!filling) ownName = string.IsNullOrWhiteSpace(s) ? null : s; });

            Caps(b, "PLAYERS", Pad, PlayersY, InW);
            playersValue = S.Label(b, "Players", Fc.TextMedium, 32f, S.White, Pad + InW - 200f, PlayersY, 200f, HeadingH, 0f, TextAlignmentOptions.MidlineRight);
            Image hit = MenuKit.Box(b, "Slide", Pad, SlideY, InW, ButtonH, Color.clear);
            track = hit.rectTransform;
            MenuKit.Box(track, "Track", 0, ButtonH / 2f - 2f, InW, 4f, S.Edge);
            fill = MenuKit.Box(track, "Fill", 0, ButtonH / 2f - 3f, 0, 6f, S.Gold);
            thumb = MenuKit.Box(track, "Thumb", 0, ButtonH / 2f - 14f, ThumbW, 28f, S.Gold);
            slide = MenuKit.Hit(hit, null);
            slide.drag = Drag;
            note = S.Label(b, "Note", Fc.Text, 26f, S.Red, Pad, NoteY, InW, 36f);

            Caps(b, "WHO CAN JOIN", Pad, AccessY, InW);
            float w = (InW - 2f * TileGap) / 3f;
            for (int i = 0; i < AccessNames.Length; i++)
            {
                int n = i;
                var c = new Chip();
                c.bg = MenuKit.Box(b, "Access", Pad + i * (w + TileGap), AccessY + HeadingH, w, ButtonH, Color.clear);
                c.neon = Neon.Add(c.bg.transform, behind: true);
                c.label = S.Label(c.bg.transform, "T", Fc.Text, 28f, S.Body, 0, 0, w, ButtonH, 0f, TextAlignmentOptions.Center);
                c.label.text = AccessNames[i];
                c.hit = MenuKit.Hit(c.bg, () => { if (!creating) access = n; });
                chips.Add(c);
            }

            Caps(b, "PASSWORD", Pad, PasswordY, InW);
            passwordField = Field(b, PasswordY + HeadingH, "None", 64);

            cancelB = H.MakeBtn(b, "Cancel", Pad, ButtonsY, GoH, "CANCEL", false, Close, size: Label, spacing: 0.04f);
            hostB = H.MakeBtn(b, "Host", 0, ButtonsY, GoH, "HOST ›", true, Host, size: Label, spacing: 0.04f, shape: H.Shape.Next);
            Plugin.Log.LogInfo("Host a game dialog built.");
        }

        private static TMP_InputField Field(Transform b, float y, string hint, int most)
        {
            TMP_InputField f = H.SearchField(b, "Field", Pad, y, InW, FieldH, hint, 28f, magnifier: false);
            f.characterLimit = most;
            return f;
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
            fill.rectTransform.sizeDelta = new Vector2(InW * at, 6f);
            thumb.rectTransform.anchoredPosition = new Vector2((InW - ThumbW) * at, thumb.rectTransform.anchoredPosition.y);
            thumb.color = slide.hover ? Neon.GoldCore : S.Gold;
            Ui.SetText(playersValue, players.ToString());
            bool many = players > list.TooManyPlayerLimit;
            Ui.SetText(note, many ? $"The game advises {list.TooManyPlayerLimit} players or fewer." : "");
            for (int i = 0; i < chips.Count; i++)
            {
                Chip c = chips[i];
                bool on = i == access;
                c.neon.SetGold(on);
                c.neon.SetFill(c.hit.hover ? MenuKit.A(on ? S.Gold : S.White, on ? 0.14f : 0.07f) : Color.clear);
                c.label.color = on ? S.Gold : c.hit.hover ? S.White : S.Body;
            }
            float w = H.Relabel(hostB, creating ? "CREATING…" : "HOST ›");
            MenuKit.Move(hostB.rt, W - Pad - w, ButtonsY, w, GoH);
            H.Paint(cancelB, !creating);
            H.Paint(hostB, !creating);
        }
    }
}
