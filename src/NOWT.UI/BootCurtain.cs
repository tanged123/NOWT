using System;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Covers the game's own main menu while the NOWT menu world loads: the studio logo (the game's startup
    /// splash image) on black with a loading bar, on top of everything including the game's loading screen.
    /// Shown from the main menu scene's first frame for as long as MainMenuWorld.WantsCurtain, then fades out
    /// onto the 3D menu (or onto the game's menu when the world isn't used this visit).
    /// </summary>
    internal static class BootCurtain
    {
        private static GameObject root;
        private static CanvasGroup group;
        private static RectTransform fill;
        private static TextMeshProUGUI caption;
        private static bool broken;
        private static float shown; // displayed bar progress 0..1
        private static float since;
        private static Traverse loadingSlider;

        private const float BarW = 640f;

        /// <summary>Put it up at once (the main menu scene's Awake), before the old menu draws a frame.</summary>
        public static void Raise()
        {
            if (broken || !MainMenuWorld.WantsCurtain) return;
            try
            {
                if (root == null) Build();
                if (!root.activeSelf || group.alpha < 0.99f)
                {
                    if (!root.activeSelf) { shown = 0f; since = Time.unscaledTime; }
                    root.SetActive(true);
                    group.alpha = 1f;
                }
            }
            catch (Exception e) { Fail(e); }
        }

        public static void LateUpdate()
        {
            if (broken) return;
            try
            {
                bool want = MainMenuWorld.WantsCurtain;
                if (want) Raise();
                if (root == null || !root.activeSelf) return;

                float target = Target();
                shown = Mathf.Max(shown, Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime * 0.8f));
                fill.sizeDelta = new Vector2(BarW * shown, fill.sizeDelta.y);
                Ui.SetText(caption, MainMenuWorld.CurtainCaption);

                if (!want)
                {
                    group.alpha = Mathf.MoveTowards(group.alpha, 0f, Time.unscaledDeltaTime / 0.45f);
                    if (group.alpha <= 0f) root.SetActive(false);
                }
            }
            catch (Exception e) { Fail(e); }
        }

        /// <summary>Where the bar should be: game preload, then the world's map load (the game's own loading bar), then full.</summary>
        private static float Target()
        {
            float t = Time.unscaledTime - since;
            float creep = 1f - Mathf.Exp(-t / 6f); // slow approach while nothing reports progress
            switch (MainMenuWorld.CurtainStage)
            {
                case 0: return 0.25f * creep;                       // the game preloading
                case 1:                                              // world loading
                {
                    float v = LoadingProgress();
                    return v >= 0f ? 0.3f + 0.65f * v : Mathf.Max(0.3f, 0.3f + 0.5f * creep);
                }
                default: return 1f;                                  // ready / leaving
            }
        }

        private static float LoadingProgress()
        {
            if (loadingSlider == null)
            {
                object ls = Traverse.Create(typeof(LoadingScreen)).Field("i").GetValue();
                if (ls == null) return -1f;
                loadingSlider = Traverse.Create(ls).Field("loadingProgress");
            }
            var s = loadingSlider.GetValue<Slider>();
            if (s == null || !s.gameObject.activeInHierarchy) return -1f;
            return Mathf.Clamp01(s.value);
        }

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.BootCurtain", 32000, wide: false, menu: false);
            root.GetComponent<Canvas>().sortingOrder = 32000;
            group = root.AddComponent<CanvasGroup>();
            group.blocksRaycasts = true;

            Image bg = Ui.Image(root.transform, "Black", Color.black);
            Ui.Fill(bg.rectTransform);
            bg.raycastTarget = true; // the old menu underneath takes no clicks

            Sprite logo = FindLogo(out Texture2D logoTex);
            if (logo != null || logoTex != null)
            {
                var go = new GameObject("Logo", typeof(RectTransform));
                go.transform.SetParent(root.transform, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(0, 40);
                float w, h;
                if (logo != null)
                {
                    var img = go.AddComponent<Image>();
                    img.sprite = logo; img.preserveAspect = true; img.raycastTarget = false;
                    w = logo.rect.width; h = logo.rect.height;
                }
                else
                {
                    var raw = go.AddComponent<RawImage>();
                    raw.texture = logoTex; raw.raycastTarget = false;
                    w = logoTex.width; h = logoTex.height;
                }
                float scale = Mathf.Min(900f / w, 420f / h, 1.5f);
                rt.sizeDelta = new Vector2(w * scale, h * scale);
            }
            else
            {
                var t = SortieKit.Label(root.transform, "NUCLEAR OPTION", SortieKit.Face.Wide, 44, SortieKit.White, 0, 0, 1200, 100, 0f, TextAlignmentOptions.Center);
                t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                t.rectTransform.sizeDelta = new Vector2(1200, 100);
                t.rectTransform.anchoredPosition = new Vector2(0, 40);
                t.text = "<cspace=0.12em>NUCLEAR OPTION</cspace>";
            }

            // bar: bottom centre
            RectTransform bar = Ui.Rect("Bar", root.transform);
            bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.sizeDelta = new Vector2(BarW, 4);
            bar.anchoredPosition = new Vector2(0, 150);
            Image track = Ui.Image(bar, "Track", MenuKit.A(SortieKit.White, 0.12f));
            Ui.Fill(track.rectTransform);
            track.raycastTarget = false;
            Image f = Ui.Image(bar, "Fill", SortieKit.White);
            f.raycastTarget = false;
            fill = f.rectTransform;
            fill.anchorMin = new Vector2(0, 0); fill.anchorMax = new Vector2(0, 1); fill.pivot = new Vector2(0, 0.5f);
            fill.anchoredPosition = Vector2.zero; fill.sizeDelta = new Vector2(0, 0);

            caption = SortieKit.Label(root.transform, "Caption", SortieKit.Face.TextMedium, 17, SortieKit.Body, 0, 0, BarW, 24, 0f, TextAlignmentOptions.Center);
            RectTransform c = caption.rectTransform;
            c.anchorMin = c.anchorMax = new Vector2(0.5f, 0f);
            c.pivot = new Vector2(0.5f, 0f);
            c.sizeDelta = new Vector2(BarW, 24);
            c.anchoredPosition = new Vector2(0, 116);
        }

        /// <summary>The studio logo from the game's startup splash, if it's still in memory; else the game logo.</summary>
        private static Sprite FindLogo(out Texture2D tex)
        {
            tex = null;
            string[] names = { "ShockfrontLogo", "NewGameLogo2", "NewLogo" };
            Sprite[] sprites = Resources.FindObjectsOfTypeAll<Sprite>();
            Texture2D[] texes = null;
            foreach (string n in names)
            {
                Sprite s = sprites.FirstOrDefault(x => x != null && x.name == n);
                if (s != null) { Plugin.Log.LogInfo($"Boot curtain: logo sprite '{n}'."); return s; }
                texes = texes ?? Resources.FindObjectsOfTypeAll<Texture2D>();
                Texture2D t = texes.FirstOrDefault(x => x != null && x.name == n);
                if (t != null) { Plugin.Log.LogInfo($"Boot curtain: logo texture '{n}'."); tex = t; return null; }
            }
            Plugin.Log.LogWarning("Boot curtain: no logo image found, using a title.");
            return null;
        }

        private static void Fail(Exception e)
        {
            broken = true;
            Plugin.Log.LogError($"Boot curtain error, turning it off: {e}");
            if (root != null) root.SetActive(false);
        }
    }

    /// <summary>The curtain goes up in the main menu scene's Awake, so the old menu never draws a frame under it.</summary>
    [HarmonyPatch(typeof(MainMenu), "Awake")]
    internal static class MainMenuAwakeCurtainPatch
    {
        [HarmonyPriority(Priority.Low)] // after MainMenuAwakePatch decides on the classic menu
        private static void Postfix() => BootCurtain.Raise();
    }
}
