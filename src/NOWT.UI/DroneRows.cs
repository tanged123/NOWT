using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The drones a carrier aircraft has out, in white words in the bottom left corner: number, class, what it does,
    /// rounds left and fuel, one line each, and the reloads left under them. One without weapons or low on fuel is red.
    /// Nothing shows without drones. The lines come from Drone Orders, a plugin of the modpack
    /// (github.com/tanged123/maximum-yield, src/drone-orders). Lives in the bottom dock.
    /// </summary>
    internal class DroneRows
    {
        private const float X = 60f, Bottom = 1048f, W = 420f, LineH = 21f;
        private const int Max = 9; // eight drones and the reloads

        private static readonly FreshRows sent = new FreshRows();

        private readonly RectTransform root;
        private readonly List<TextMeshProUGUI> rows = new List<TextMeshProUGUI>();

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
                if (i >= rows.Count)
                {
                    TextMeshProUGUI made = HudB.Words(root, "Drone" + i, BarLook.Caption);
                    made.richText = false;
                    rows.Add(made);
                    HudPieces.Add(made.rectTransform);
                }
                TextMeshProUGUI row = rows[i];
                if (!row.gameObject.activeSelf) row.gameObject.SetActive(true);
                string text = sent.Text(i);
                if (row.text != text) row.text = text;
                Color ink = sent.Warns(i) ? HudB.AlertWords : SortieKit.White;
                if (row.color != ink) row.color = ink;
                HudB.At(row.rectTransform, 0f, (Max - count + i) * LineH, W, LineH); // the last line stays at the bottom
            }
            for (int i = count; i < rows.Count; i++)
                if (rows[i].gameObject.activeSelf) rows[i].gameObject.SetActive(false);
        }
    }
}
