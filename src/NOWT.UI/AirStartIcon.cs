using System;
using NuclearOption.UIStyleSystem;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The air start on the map, as the game shows an airbase: a disc of the same size and colours, green once picked,
    /// with its name in the tooltip. A climbing plane is cut out of it in place of the runway.
    /// </summary>
    internal sealed class AirStartIcon : MapIcon
    {
        private Action click;
        private static Sprite sprite;

        /// <param name="like">An airbase's icon: this one goes on the same layer with the same shape.</param>
        public static AirStartIcon Make(AirbaseMapIcon like, Action click)
        {
            RectTransform from = like.iconImage.rectTransform;
            var rt = (RectTransform)new GameObject("NOWT.AirStartIcon", typeof(RectTransform)).transform;
            rt.SetParent(from.parent, false);
            rt.gameObject.layer = from.gameObject.layer;
            rt.anchorMin = from.anchorMin;
            rt.anchorMax = from.anchorMax;
            rt.pivot = from.pivot;
            rt.sizeDelta = from.sizeDelta;
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite != null ? sprite : sprite = Draw();
            var icon = rt.gameObject.AddComponent<AirStartIcon>();
            icon.iconImage = img;
            icon.click = click;
            return icon;
        }

        /// <summary>Follows the map's pan and zoom along with an airbase's icon, and shows when that does.</summary>
        public void Follow(DynamicMap map, AirbaseMapIcon like)
        {
            bool show = like.gameObject.activeSelf && like.iconImage.enabled;
            if (gameObject.activeSelf != show) gameObject.SetActive(show);
            if (!show) return;
            UpdateColor();
            UpdateIcon(map.mapDisplayFactor, 0f, null, true);
            transform.eulerAngles = Vector3.zero;
            transform.localScale = like.iconImage.transform.localScale;
        }

        public override void UpdateIcon(float mapDisplayFactor, float mapInverseScale, Transform mapTransform, bool mapMaximized)
        {
            globalPosition = AirStart.At.AsVector3() * mapDisplayFactor;
            transform.localPosition = new Vector3(globalPosition.x, globalPosition.z, 0f);
        }

        public override void ClickIcon(ClickSource clickSource) => click();
        public override string GetInfoText() => AirStart.Name;
        protected override Color GetColor() =>
            AirStart.On ? ThemeManager.Active.ColorTheme.MapIconFriendlySelected : ThemeManager.Active.ColorTheme.MapIconFriendly;
        protected override FactionHQ GetHQ() => null;
        protected override bool IsLocalPlayerAircraft() => false;
        protected override void OnSelectIcon() { }
        protected override void OnDeselectIcon() { }
        protected override void OnRemoveIcon() { }

        // ---------- the picture ----------

        // the right half of a plane seen from above, nose up, from nose to tail; the disc's radius is 1
        private static readonly Vector2[] Half =
        {
            new Vector2(0f, 0.60f), new Vector2(0.07f, 0.42f), new Vector2(0.09f, 0.20f), new Vector2(0.50f, -0.10f), new Vector2(0.50f, -0.24f),
            new Vector2(0.09f, -0.12f), new Vector2(0.075f, -0.36f), new Vector2(0.22f, -0.50f), new Vector2(0.22f, -0.60f), new Vector2(0f, -0.53f),
        };

        private static Sprite Draw()
        {
            const int N = 128, Sub = 4;
            var px = new Color32[N * N];
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    int filled = 0;
                    for (int s = 0; s < Sub * Sub; s++)
                    {
                        float x = (i + (s % Sub + 0.5f) / Sub) / N * 2f - 1f, y = (j + (s / Sub + 0.5f) / Sub) / N * 2f - 1f;
                        if (x * x + y * y <= 0.98f && !Cut(x, y)) filled++;
                    }
                    px[j * N + i] = new Color32(255, 255, 255, (byte)(255 * filled / (Sub * Sub)));
                }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(px);
            tex.Apply();
            DontDestroyOnLoad(tex);
            var made = Sprite.Create(tex, new UnityEngine.Rect(0, 0, N, N), new Vector2(0.5f, 0.5f));
            DontDestroyOnLoad(made);
            return made;
        }

        /// <summary>The plane, climbing to the upper right, and three streaks behind it.</summary>
        private static bool Cut(float x, float y)
        {
            float across = (x - y) * 0.7071f, along = (x + y) * 0.7071f;
            return InPlane(Mathf.Abs(across), along - 0.14f)
                || Streak(across, along, 0f, -0.50f, 0.30f) || Streak(Mathf.Abs(across), along, 0.22f, -0.56f, 0.16f);
        }

        private static bool Streak(float across, float along, float at, float top, float length) =>
            Mathf.Abs(across - at) < 0.035f && along < top && along > top - length;

        private static bool InPlane(float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = Half.Length - 1; i < Half.Length; j = i++)
                if (Half[i].y > y != Half[j].y > y && x < (Half[j].x - Half[i].x) * (y - Half[i].y) / (Half[j].y - Half[i].y) + Half[i].x)
                    inside = !inside;
            return inside;
        }
    }
}
