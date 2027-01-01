using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The kill feed, game messages and radio captions, on a layer of their own so they replace the game's top-left
    /// message box for the whole mission, not only while the flight HUD shows: just after spawning,
    /// while ejected, spectating or switching views, the game's box would otherwise pick the lines up
    /// and keep them for 8+ seconds.
    ///  - Active: lines are redirected here (in a mission the mod runs in, new HUD on, UI Plus not running it).
    ///  - Visible: drawn; not while paused or on the spawn screen (that has its own kill feed). Lines that arrive
    ///    meanwhile wait and show once it is visible again, if still fresh.
    ///  - On the big map in flight the captions and the kill feed move beside it (see <see cref="MapHud"/>); the game
    ///    messages, which would cover it, wait as above.
    ///  - In the RTS command view only the captions show, beside its windows (see <see cref="CommandHud"/>).
    ///  - NO Aces High's gauge and squadron bars while no other part of the HUD has them (shot down, ejected, watching).
    /// Anything that still lands in the game's kill feed (sent before this turned on, or by a path the
    /// redirect doesn't see) is moved here and cleared from the game's box. Chat stays in the game's box.
    /// </summary>
    internal static class Feeds
    {
        public static bool Active { get; private set; }
        public static bool Visible { get; private set; }

        private static GameObject root;
        private static KillLog killLog;
        private static GameMessages messages;
        private static RadioCaptions radio;
        private static RectTransform acesBox;
        private static AcesHud aces;
        private static float killTop = LeftColumn.Top;
        private static bool failed;

        /// <summary>Board y where the text in the top left corner ends; 0 while there is none.</summary>
        internal static float CornerBottom { get; private set; }

        /// <summary>The screen's top left corner in screen pixels, and how many of them a board pixel takes.</summary>
        internal static Vector2 Corner(out float scale)
        {
            var rt = (RectTransform)root.transform;
            rt.GetWorldCorners(corners);
            scale = rt.lossyScale.x;
            return corners[1];
        }
        private static readonly Vector3[] corners = new Vector3[4];

        public static void LateUpdate()
        {
            if (failed) return;
            CornerBottom = 0f;
            try
            {
                Active = Plugin.Cfg.NewHud.Value && !ModCompat.UiPlus.OwnsHud && Plugin.AllowedHere();
                bool show = Active && !GameplayUI.GameIsPaused && !SpawnScreen.Visible && !HangarScreen.Visible
                    && (ModCompat.GroundControl.CommanderActive ? CommandHud.Visible : !DynamicMap.mapMaximized || MapHud.Visible);
                if (Active && Plugin.Cfg.HudKillLog.Value) GameBox.MoveKillFeed();

                if (!show)
                {
                    if (Visible) { Visible = false; root.SetActive(false); }
                    return;
                }
                if (root == null)
                {
                    root = HudCanvas.Layer("NOWT.Feeds", 1).gameObject; // over the flight HUD, under the crosshair
                    killLog = new KillLog(root.transform);
                    messages = new GameMessages(root.transform);
                    radio = new RadioCaptions(root.transform);
                    acesBox = Ui.Fill(Ui.Rect("AcesBox", root.transform));
                    aces = new AcesHud(acesBox);
                }
                Visible = true;
                bool acesHere = !HudRoot.Visible && !MapHud.Visible && !CommandHud.Visible && !ModCompat.AcesHigh.IntroCinematic;
                if (acesBox.gameObject.activeSelf != acesHere) acesBox.gameObject.SetActive(acesHere);
                if (acesHere)
                {
                    float band = SpectatorPanel.Taken;
                    acesBox.offsetMin = new Vector2(0f, band);
                    aces.Update(sidesElsewhere: band > 0f);
                }
                if (CommandHud.Visible)
                {
                    // The RTS mod's alerts tell what happens; only what is said on the radio joins them.
                    root.SetActive(CommandHud.Room.Fits);
                    messages.Hide();
                    killLog.Hide();
                    CommandHud.Place((RectTransform)root.transform);
                    if (CommandHud.Room.Fits) radio.Update(LeftColumn.Top, true, CommandHud.Room.Rows);
                    return;
                }
                bool onMap = MapHud.Visible, fits = !onMap || MapHud.Side.Fits;
                if (root.activeSelf != fits) root.SetActive(fits);
                if (!fits) return; // panels open on both sides of the map
                MapHud.Place((RectTransform)root.transform);
                if (onMap) messages.Hide();
                else
                {
                    UndertowNotices.Collect();
                    messages.Update();
                }
                // The top left corner, from the top: Overwatch's radio panel (on the HUD's layer), the captions, the kill feed.
                radio.Update(LeftColumn.CaptionsTop(OverwatchPanel.Bottom), !SpectatorPanel.Flying);
                float want = LeftColumn.KillsTop(OverwatchPanel.Bottom, radio.Height);
                killTop = Mathf.Abs(want - killTop) < 0.5f ? want : Mathf.Lerp(killTop, want, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
                killLog.Update(killTop, onMap ? MapHud.Side.Room : float.MaxValue);

                float kills = KillLog.Height(killTop);
                CornerBottom = kills > 0f ? killTop + kills
                    : radio.Height > 0f ? LeftColumn.CaptionsTop(OverwatchPanel.Bottom) + radio.Height : OverwatchPanel.Bottom;
                if (!onMap || MapHud.Side.Shift == 0f) ObjectiveMarkers.KeepGameLabelsClear(); // it moves labels to the right: off the screen from there
            }
            catch (System.Exception e)
            {
                failed = true;
                Active = Visible = false;
                Plugin.Log.LogError($"Kill feed / game messages error, giving them back to the game for this session: {e}");
                try { if (root != null) root.SetActive(false); } catch { /* ignore */ }
            }
        }

        /// <summary>The game's MessageUI box: its kill feed queue, read and emptied by reflection.</summary>
        private static class GameBox
        {
            private static readonly FieldInfo KillFeedField = AccessTools.Field(typeof(MessageUI), "killFeed");
            private static readonly FieldInfo QueueField = AccessTools.Field(typeof(MessageFeed), "_queue");
            private static FieldInfo lineField;
            private static bool broken;

            public static void MoveKillFeed()
            {
                if (broken) return;
                MessageUI ui = SceneSingleton<MessageUI>.i;
                if (ui == null) return;
                try
                {
                    if (!(KillFeedField?.GetValue(ui) is MessageFeed feed) || feed.NoText) return;
                    if (QueueField?.GetValue(feed) is IEnumerable queue)
                        foreach (object m in queue)
                        {
                            if (lineField == null) lineField = AccessTools.Field(m.GetType(), "Line");
                            if (lineField?.GetValue(m) is string line) KillLog.Add(line);
                        }
                    feed.Clear();
                }
                catch (System.Exception e)
                {
                    broken = true;
                    Plugin.Log.LogWarning($"HUD: can't move lines out of the game's kill feed ({e.Message}); some may still show top-left.");
                }
            }
        }
    }
}
