using System.Collections.Generic;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The right side of hangar step 1, for families and tags: a strip of tiles with the selected aircraft's variants,
    /// between the aircraft and the information box, and the tier and nation in words under the name.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float VariantMinW = 200f, VariantMaxW = 300f, VariantHead = 46f, VariantPad = 14f;
        private static RectTransform variantBox;
        private static TextMeshProUGUI variantHead;
        private static readonly List<Tile> variantTiles = new List<Tile>();
        private static float variantsH; // with the gap under it; 0 for an aircraft without variants

        private static Image[] tagBars;
        private static TextMeshProUGUI tagText;

        /// <summary>Top edge of the boxes under the aircraft.</summary>
        private static float VariantsTop => InfoY - variantsH;

        private static void BuildVariants(RectTransform p)
        {
            variantBox = SBox(p, "Variants", S1RightX - 16f, InfoY, S1RightW + 32f, 10f);
            NeonOf(variantBox).SetFill(OverView);
            variantHead = Lbl(variantBox, "VARIANTS", 16, 12, 800);
        }

        private static void DrawVariants(Player player, AircraftDefinition selected)
        {
            Family f = CraftOf(selected)?.family;
            bool any = f != null && f.all.Count > 1;
            if (variantBox.gameObject.activeSelf != any) variantBox.gameObject.SetActive(any);
            variantsH = 0f;
            if (!any) return;

            float room = S1RightW + 32f - 2 * VariantPad;
            int row = Mathf.Min(f.all.Count, WideLayout.Columns(room, VariantMinW, TileGap, 1));
            float w = Mathf.Min(VariantMaxW, (room - (row - 1) * TileGap) / row);
            int rows = (f.all.Count + row - 1) / row;
            float h = VariantHead + rows * (TileH + TileGap) - TileGap + VariantPad;
            variantsH = h + 16f;
            MenuKit.Move(variantBox, S1RightX - 16f, VariantsTop, S1RightW + 32f, h);
            Ui.SetText(variantHead, $"{f.name} VARIANTS");

            for (int i = 0; i < f.all.Count; i++)
            {
                if (i >= variantTiles.Count) variantTiles.Add(new Tile(variantBox, "Variant" + i, false));
                Tile t = variantTiles[i];
                t.SetSize(w, TileH);
                t.rt.anchoredPosition = new Vector2(VariantPad + i % row * (w + TileGap), -VariantHead - i / row * (TileH + TileGap));
                t.Draw(f.all[i], player, selected, filteredOut: !Listed(f.all[i]));
            }
            for (int i = 0; i < variantTiles.Count; i++)
                if (variantTiles[i].rt.gameObject.activeSelf != i < f.all.Count) variantTiles[i].rt.gameObject.SetActive(i < f.all.Count);
        }

        // ---------- tier and nation ----------

        private static void BuildTagLine(RectTransform p)
        {
            if (!Tagged) return;
            RectTransform bars = MenuKit.TL(p, "TierBars", S1RightX, TagsY + 9f, 150f, 6f);
            tagBars = MakeBars(bars);
            for (int i = 0; i < tagBars.Length; i++) MenuKit.Move(tagBars[i].rectTransform, i * 30f, 0f, 26f, 6f);
            tagText = Lbl(p, "TAGS", S1RightX, TagsY, AboutW);
        }

        /// <summary>"ELITE · RUSSIA" beside its bars; only what is known.</summary>
        private static void DrawTagLine(AircraftDefinition selected)
        {
            if (!Tagged) return;
            AircraftTags tags = CraftOf(selected)?.tags ?? default;
            string tier = tags.Tier >= 0 ? AircraftTags.TierLabels[tags.Tier] : "";
            string nation = tags.Nation >= 0 ? AircraftTags.Nations[tags.Nation].ToUpperInvariant() : "";
            Ui.SetText(tagText, tier.Length > 0 && nation.Length > 0 ? $"{tier} · {nation}" : tier + nation);
            LightBars(tagBars, tags.LitBars, S.Gold);
            tagText.rectTransform.anchoredPosition = new Vector2(S1RightX + (tags.LitBars > 0 ? 164f : 0f), -TagsY);
        }

        /// <summary>The bars that show a tier; the caller places them.</summary>
        internal static Image[] MakeBars(Transform parent)
        {
            var bars = new Image[AircraftTags.Bars];
            for (int i = 0; i < bars.Length; i++) bars[i] = MenuKit.Box(parent, "Bar" + i, 0, 0, 10, 5, S.Line);
            return bars;
        }

        /// <summary>Lights the first bars; none lit hides them all, for an aircraft without a tier.</summary>
        internal static void LightBars(Image[] bars, int lit, Color color)
        {
            for (int i = 0; i < bars.Length; i++)
            {
                if (bars[i].gameObject.activeSelf != lit > 0) bars[i].gameObject.SetActive(lit > 0);
                bars[i].color = i < lit ? color : S.Line;
            }
        }

        private const string SignalName = "Signal";

        /// <summary>The same tier as rising bars, like a phone's signal, for the filter buttons.</summary>
        internal static RectTransform MakeSignal(RectTransform button, int lit)
        {
            RectTransform rt = MenuKit.TL(button, SignalName, 0, 0, BarsW, button.sizeDelta.y);
            for (int i = 0; i < AircraftTags.Bars; i++)
            {
                float h = 4f + i * 2.5f;
                MenuKit.Box(rt, "Bar" + i, i * 7f, button.sizeDelta.y * 0.5f + 7f - h, 4f, h, i < lit ? S.Gold : S.Line);
            }
            return rt;
        }
    }
}
