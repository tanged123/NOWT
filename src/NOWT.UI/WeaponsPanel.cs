using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Weapons in style B (board "Flight HUD · B Collimated"): one centred line low on the screen (top 975),
    /// "NAME AMMO" per station in the aircraft's station order, 18px, 28px apart. The selected weapon is
    /// inverse (green block, dark text); a station with no ammo left is faded. Lives in the bottom dock.
    /// With Ace Combat Reloads, each count also shows its reserve and RLD while reloading (AceCombatReloadsCompat).
    /// Countermeasures, gear and brake: SystemsLine.
    /// </summary>
    internal class WeaponsPanel
    {
        private const float Y = 975, H = 26, Size = 18, Pad = 8, Gap = 28 - 2 * Pad; // text 28px apart

        private readonly RectTransform row;
        private readonly List<HudB.Tag> tags = new List<HudB.Tag>();

        public WeaponsPanel(Transform parent)
        {
            row = HudB.ScreenBox(parent, "Weapons", 0, Y, 1920, H, bottom: true);
        }

        public void Update(Aircraft ac)
        {
            WeaponStation current = ac.weaponManager != null ? ac.weaponManager.currentWeaponStation : null;
            int n = 0;
            float total = 0f;
            foreach (WeaponStation st in ac.weaponStations)
            {
                if (st == null || st.WeaponInfo == null) continue;
                if (n >= tags.Count)
                {
                    var t = new HudB.Tag(row, "W" + n, Size, TextAlignmentOptions.Midline);
                    HudB.At(t.Rect, 0, 0, 10, H);
                    tags.Add(t);
                    HudPieces.Add(t.Rect);
                }
                HudB.Tag tag = tags[n];
                if (!tag.Rect.gameObject.activeSelf) tag.Rect.gameObject.SetActive(true);
                total += tag.Set(WeaponName(st.WeaponInfo) + " " + AmmoCount(ac, st), st == current, st.Ammo <= 0, Pad);
                n++;
            }
            for (int k = n; k < tags.Count; k++)
                if (tags[k].Rect.gameObject.activeSelf) tags[k].Rect.gameObject.SetActive(false);
            if (n == 0) return;

            // Centre the line on the screen.
            float x = (1920f - (total + (n - 1) * Gap)) / 2f;
            for (int k = 0; k < n; k++)
            {
                RectTransform rt = tags[k].Rect;
                if (!Mathf.Approximately(rt.anchoredPosition.x, x)) rt.anchoredPosition = new Vector2(x, 0f);
                x += rt.sizeDelta.x + Gap;
            }
        }

        /// <summary>"12", or with Ace Combat Reloads "12+24" (reserve smaller) and RLD while it reloads the station.</summary>
        private static string AmmoCount(Aircraft ac, WeaponStation st)
        {
            bool tracked = AceCombatReloadsCompat.Station(ac, st, out int reserve, out float progress);
            return AmmoText.Format(st.Ammo, tracked, reserve) + (tracked && progress >= 0f ? " RLD" : "");
        }

        private static readonly Dictionary<WeaponInfo, string> names = new Dictionary<WeaponInfo, string>();

        /// <summary>Asked for every station in every frame. Names are settled before anyone flies.</summary>
        private static string WeaponName(WeaponInfo info)
        {
            if (!names.TryGetValue(info, out string name)) names[info] = name = AmmoText.WeaponName(info.shortName, info.weaponName);
            return name;
        }
    }
}
