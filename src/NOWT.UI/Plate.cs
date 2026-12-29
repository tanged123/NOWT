using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The flat fill behind a panel, a button or a row that can be picked: no frame, no line, no cut corner (the look
    /// rule in SortieKit). A picked one is lighter than the rest, whatever it is filled with otherwise.
    /// </summary>
    internal sealed class Plate : Image
    {
        private Color fill = Color.clear;
        private bool picked;

        /// <summary>Fills parent, under (or, with behind false, over) everything else in it.</summary>
        public static Plate Add(Transform parent, Color fill, bool behind = true)
        {
            RectTransform rt = Ui.Rect("Plate", parent);
            Ui.Fill(rt);
            if (behind) rt.SetAsFirstSibling();
            var p = rt.gameObject.AddComponent<Plate>();
            p.raycastTarget = false;
            p.SetFill(fill);
            return p;
        }

        public void SetFill(Color c)
        {
            fill = c;
            Draw();
        }

        public void SetPicked(bool on)
        {
            picked = on;
            Draw();
        }

        private void Draw()
        {
            Color c = picked ? SortieKit.Picked : fill;
            if (color != c) color = c;
        }
    }
}
