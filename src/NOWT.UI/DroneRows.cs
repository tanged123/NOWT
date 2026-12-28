using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The drones a carrier aircraft has out, in style B in the bottom left corner: number, class, what it does, rounds
    /// left and fuel, one line each, and the reloads left under them. A drone without weapons or low on fuel is inverse.
    /// Nothing shows without drones. The lines come from Drone Orders, a plugin of the modpack
    /// (github.com/tanged123/maximum-yield, src/drone-orders). Lives in the bottom dock.
    /// </summary>
    internal class DroneRows
    {
        private const float X = 60f, Bottom = 1048f, W = 420f, LineH = 21f, Size = 14f;
        private const int Max = 9; // eight drones and the reloads

        private static readonly FreshRows sent = new FreshRows();

        private readonly RectTransform root;
        private readonly List<HudB.Tag> tags = new List<HudB.Tag>();

        public DroneRows(Transform parent)
        {
            root = HudB.ScreenBox(parent, "Drones", X, Bottom - Max * LineH, W, Max * LineH, bottom: true);
        }

        /// <summary>Once, at startup.</summary>
        internal static void Connect()
        {
            Type list = LoadedTypes.Find("DroneOrders.DroneList");
            if (list == null || !Plugin.Cfg.NewHud.Value) return;
            FieldInfo draw = AccessTools.Field(list, "Draw");
            if (draw?.FieldType != typeof(Action<string[], bool[]>))
            {
                Plugin.Log.LogWarning("Drone Orders is a different version: the C-75's drones have the list of their own mod.");
                return;
            }
            draw.SetValue(null, (Action<string[], bool[]>)((lines, warnings) => sent.Set(lines, warnings, Time.unscaledTime)));
        }

        public void Update()
        {
            int count = sent.Count(Time.unscaledTime, Max);
            for (int i = 0; i < count; i++)
            {
                if (i >= tags.Count)
                {
                    var made = new HudB.Tag(root, "Drone" + i, Size, TextAlignmentOptions.MidlineLeft);
                    made.Text.richText = false;
                    tags.Add(made);
                    HudPieces.Add(made.Rect);
                }
                HudB.Tag tag = tags[i];
                if (!tag.Rect.gameObject.activeSelf) tag.Rect.gameObject.SetActive(true);
                float width = tag.Set(sent.Text(i), sent.Warns(i));
                HudB.At(tag.Rect, -6f, (Max - count + i) * LineH, width, LineH - 1f); // the last line stays at the bottom
            }
            for (int i = count; i < tags.Count; i++)
                if (tags[i].Rect.gameObject.activeSelf) tags[i].Rect.gameObject.SetActive(false);
        }
    }
}
