using System;
using System.Text.RegularExpressions;
using HarmonyLib;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using C = NOWT.UI.Compact;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The game's loading screen in NOWT's look: its own picture over the whole screen, and a low black strip at the
    /// bottom with the progress bar, the mission's name, map and time in one line with the percentage, and its description. Drawn over the game's
    /// loading screen for exactly as long as that is up, reading its picture and its bar. The boot curtain, which
    /// covers the menu world's loading, stays on top. After an error the game's own loading screen is seen again.
    /// </summary>
    internal static class LoadingLook
    {
        private const int Order = 31000; // over everything but the boot curtain (32000)
        private const float LineH = 56f, AboutH = 88f, FootH = C.Pad + LineH + AboutH + C.Gap, FootY = C.ScreenH - FootH, BarH = 8f, PercentW = 160f;

        private static readonly AccessTools.FieldRef<LoadingScreen, Image> Picture = AccessTools.FieldRefAccess<LoadingScreen, Image>("loadingImage");
        private static readonly AccessTools.FieldRef<LoadingScreen, Slider> Bar = AccessTools.FieldRefAccess<LoadingScreen, Slider>("loadingProgress");

        private static LoadingScreen game;
        private static GameObject root;
        private static Image picture;
        private static AspectRatioFitter fit;
        private static RectTransform fill;
        private static TextMeshProUGUI title, where, about, percent;
        private static Mission told;
        private static bool toldOnce, failed;
        private static float shown; // the bar as drawn: it never goes back

        /// <summary>The game's loading screen has just come up: cover it before it draws a frame.</summary>
        public static void Raise(LoadingScreen screen)
        {
            if (failed || screen == null || !screen.gameObject.activeSelf) return;
            try
            {
                if (root != null && root.activeSelf && game == screen) return; // shown again while it was still up
                game = screen;
                if (MenuKit.Outdated(ref root)) Build();
                shown = 0f;
                toldOnce = false;
                Sprite s = Picture(screen).sprite;
                picture.sprite = s;
                picture.enabled = s != null;
                if (s != null && s.rect.height > 0f) fit.aspectRatio = s.rect.width / s.rect.height;
                root.SetActive(true);
                Refresh();
            }
            catch (Exception e) { Fail(e); }
        }

        public static void LateUpdate()
        {
            if (failed || root == null || !root.activeSelf) return;
            try
            {
                if (game == null || !game.gameObject.activeInHierarchy) { root.SetActive(false); told = null; return; }
                if (MenuKit.Outdated(ref root)) Raise(game); // the screen has changed
                Refresh();
            }
            catch (Exception e) { Fail(e); }
        }

        private static void Refresh()
        {
            Mission m = MissionManager.CurrentMission; // a client is told its mission while the map loads
            if (!toldOnce || m != told)
            {
                toldOnce = true;
                told = m;
                bool known = m != null && m != Mission.NullMission && !string.IsNullOrEmpty(m.Name);
                Ui.SetText(title, known ? MissionsScreen.Esc(m.Name) : "Loading");
                Ui.SetText(where, known ? MissionsScreen.Esc(Where(m)) : "");
                PlaceLine();
                Ui.SetText(about, known ? MissionsScreen.Esc(OneParagraph(m.missionSettings?.description)) : "");
            }
            shown = Mathf.Max(shown, Mathf.Clamp01(Bar(game).value));
            fill.sizeDelta = new Vector2(C.ScreenW * shown, BarH);
            Ui.SetText(percent, Mathf.FloorToInt(shown * 100f) + "%");
        }

        /// <summary>The map and time right after the name, which gives way when the line is too short for both.</summary>
        private static void PlaceLine()
        {
            float room = C.ScreenW - 2f * C.Edge - PercentW, whereW = S.Width(where) + 4f, titleW = Mathf.Min(S.Width(title) + 4f, room - whereW - 2f * C.Edge);
            MenuKit.Move(title.rectTransform, C.Edge, FootY + C.Pad, titleW, LineH);
            MenuKit.Move(where.rectTransform, C.Edge + titleW + C.Edge, FootY + C.Pad, whereW, LineH);
        }

        private static string Where(Mission m)
        {
            string map = MissionsScreen.MapName(m.MapKey);
            string time = m.environment != null ? MissionsScreen.TimeOfDay(m.environment.timeOfDay) : "";
            return string.IsNullOrEmpty(map) ? time : string.IsNullOrEmpty(time) ? map : map + ", " + time;
        }

        private static string OneParagraph(string s) => string.IsNullOrEmpty(s) ? "" : Regex.Replace(s, @"\s+", " ").Trim();

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.Loading", Order, C.Scale, menu: false);
            Image back = Ui.Image(root.transform, "Black", S.Black);
            Ui.Fill(back.rectTransform);
            back.raycastTarget = true; // nothing underneath takes a click

            picture = Ui.Image(root.transform, "Picture", Color.white);
            picture.raycastTarget = false;
            fit = picture.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = 16f / 9f;

            RectTransform page = Ui.Rect("Page", root.transform);
            Vector2 mid = new Vector2(0.5f, 0.5f);
            Ui.Place(page, mid, mid, Vector2.zero, new Vector2(C.ScreenW, C.ScreenH));
            MenuKit.FootStrip(page, FootY);
            fill = MenuKit.Box(page, "Progress", 0, FootY - BarH / 2f, 0, BarH, S.White).rectTransform;

            title = S.Label(page, "Title", Fc.TextMedium, 38f, S.White, 0, 0, 10f, LineH);
            title.overflowMode = TextOverflowModes.Ellipsis;
            where = S.Label(page, "Where", Fc.Text, C.Reading, S.Dim, 0, 0, 10f, LineH);
            // two lines, wide enough for what three narrower ones would say
            about = S.Label(page, "About", Fc.Text, C.Reading, S.Body, C.Edge, FootY + C.Pad + LineH, Mathf.Min(C.ScreenW - 2f * C.Edge, 3800f), AboutH, 0f, TextAlignmentOptions.TopLeft);
            about.enableWordWrapping = true;
            about.overflowMode = TextOverflowModes.Ellipsis;
            percent = S.Label(page, "Percent", Fc.TextMedium, 38f, S.White, C.ScreenW - C.Edge - PercentW, FootY + C.Pad, PercentW, LineH, 0f, TextAlignmentOptions.MidlineRight);
        }

        private static void Fail(Exception e)
        {
            failed = true;
            Plugin.Log.LogError($"Loading screen error, using the game's own from now on: {e}");
            if (root != null) root.SetActive(false);
        }
    }

    [HarmonyPatch(typeof(LoadingScreen), nameof(LoadingScreen.ShowLoadingScreen))]
    internal static class LoadingLookPatch
    {
        private static void Postfix(LoadingScreen __instance) => LoadingLook.Raise(__instance);
    }
}
