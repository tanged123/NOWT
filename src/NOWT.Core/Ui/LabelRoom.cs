using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>A box on the screen, in board pixels from the top left corner (y down).</summary>
    internal struct ScreenRect
    {
        public float Left, Right, Top, Bottom;

        public ScreenRect(float left, float right, float top, float bottom)
        {
            Left = left; Right = right; Top = top; Bottom = bottom;
        }

        public ScreenRect Moved(float dx, float dy) => new ScreenRect(Left + dx, Right + dx, Top + dy, Bottom + dy);

        /// <summary>Whether the two are closer to each other than the gap, both ways.</summary>
        public bool Touches(ScreenRect o, float gap) =>
            Left < o.Right + gap && Right > o.Left - gap && Top < o.Bottom + gap && Bottom > o.Top - gap;
    }

    /// <summary>Finds room for a marker's label among the HUD's pieces and the labels already placed (game-free, unit tested).</summary>
    internal static class LabelRoom
    {
        /// <summary>Kept free between a label and what it makes room for.</summary>
        public const float Gap = 4f;

        private const float Slack = 0.01f; // so a label moved exactly next to a piece counts as clear of it

        /// <summary>
        /// The shortest move that takes a label clear of everything in taken without leaving the screen: straight up,
        /// down or sideways if one of those will do, else both ways. No move if it is clear already, or if there is no
        /// room anywhere.
        /// </summary>
        public static void Move(ScreenRect label, IReadOnlyList<ScreenRect> taken, float width, float height, out float dx, out float dy)
        {
            dx = dy = 0f;
            if (Clear(label, taken)) return;

            float best = float.MaxValue;
            for (int i = 0; i < taken.Count; i++)
            {
                Try(label, taken, width, height, 0f, Up(label, taken[i]), ref best, ref dx, ref dy);
                Try(label, taken, width, height, 0f, Down(label, taken[i]), ref best, ref dx, ref dy);
                Try(label, taken, width, height, ToLeft(label, taken[i]), 0f, ref best, ref dx, ref dy);
                Try(label, taken, width, height, ToRight(label, taken[i]), 0f, ref best, ref dx, ref dy);
            }
            if (best < float.MaxValue) return;

            foreach (ScreenRect a in taken)
                foreach (ScreenRect b in taken)
                {
                    Try(label, taken, width, height, ToLeft(label, a), Up(label, b), ref best, ref dx, ref dy);
                    Try(label, taken, width, height, ToLeft(label, a), Down(label, b), ref best, ref dx, ref dy);
                    Try(label, taken, width, height, ToRight(label, a), Up(label, b), ref best, ref dx, ref dy);
                    Try(label, taken, width, height, ToRight(label, a), Down(label, b), ref best, ref dx, ref dy);
                }
        }

        /// <summary>
        /// Joins the boxes from the given place in the list on that are closer to each other than the gap, so a row or a
        /// crowd of units counts as one piece.
        /// </summary>
        public static void Join(List<ScreenRect> boxes, int from, float gap)
        {
            for (int i = from; i < boxes.Count; i++)
                for (int j = from; j < i; j++)
                {
                    if (!boxes[i].Touches(boxes[j], gap)) continue;
                    ScreenRect a = boxes[i], b = boxes[j];
                    boxes[j] = new ScreenRect(Math.Min(a.Left, b.Left), Math.Max(a.Right, b.Right), Math.Min(a.Top, b.Top), Math.Max(a.Bottom, b.Bottom));
                    boxes.RemoveAt(i);
                    i = from - 1; // the larger box may reach others now
                    break;
                }
        }

        private static float Up(ScreenRect label, ScreenRect piece) => piece.Top - Gap - label.Bottom;
        private static float Down(ScreenRect label, ScreenRect piece) => piece.Bottom + Gap - label.Top;
        private static float ToLeft(ScreenRect label, ScreenRect piece) => piece.Left - Gap - label.Right;
        private static float ToRight(ScreenRect label, ScreenRect piece) => piece.Right + Gap - label.Left;

        private static void Try(ScreenRect label, IReadOnlyList<ScreenRect> taken, float width, float height, float x, float y,
            ref float best, ref float dx, ref float dy)
        {
            float length = Math.Abs(x) + Math.Abs(y);
            if (length >= best) return;
            ScreenRect at = label.Moved(x, y);
            if (at.Left < 0f || at.Right > width || at.Top < 0f || at.Bottom > height || !Clear(at, taken)) return;
            best = length;
            dx = x;
            dy = y;
        }

        private static bool Clear(ScreenRect label, IReadOnlyList<ScreenRect> taken)
        {
            for (int i = 0; i < taken.Count; i++)
                if (label.Touches(taken[i], Gap - Slack)) return false;
            return true;
        }
    }
}
