using System;

namespace NOWT
{
    /// <summary>
    /// A unit seen from straight above, as a square map that says for every point which of its parts is on top there.
    /// Built once from the triangles of its model, then painted again whenever a part's health changes.
    /// The nose points up. No game or Unity types.
    /// </summary>
    internal sealed class TopView
    {
        /// <summary>Points along a side of the map, and of the picture painted from it.</summary>
        public const int Size = 512, PictureSize = Size / 2;

        /// <summary>A part that is gone, in the healths given to <see cref="Paint"/>.</summary>
        public const float Lost = -1f;

        private const int Line = 2; // points: how far an outline reaches in from the edge of a part

        private readonly byte[] parts = new byte[Size * Size]; // 0 nothing, else the part's number + 1
        private float[] tops = new float[Size * Size];
        private readonly float midX, midZ, scale;

        /// <summary>Most parts a view can tell apart; the rest share the last number.</summary>
        public const int MaxParts = 254;

        /// <summary>The view of a model that covers this much ground (x to the right, z to the front).</summary>
        public TopView(float minX, float maxX, float minZ, float maxZ)
        {
            midX = (minX + maxX) / 2f;
            midZ = (minZ + maxZ) / 2f;
            float side = Math.Max(Math.Max(maxX - minX, maxZ - minZ), 0.01f);
            scale = (Size - 4) / side;
            for (int i = 0; i < tops.Length; i++) tops[i] = float.NegativeInfinity;
        }

        /// <summary>Which part is seen at a point of the map (0, 0 is the front left corner); -1 for none.</summary>
        public int PartAt(int column, int row) => parts[row * Size + column] - 1;

        /// <summary>Adds a model piece: points as x, y (up), z triples, corners as triples of point numbers.</summary>
        public void Add(float[] points, int[] corners, int part)
        {
            byte number = (byte)(Math.Max(0, Math.Min(MaxParts - 1, part)) + 1);
            for (int i = 0; i + 2 < corners.Length; i += 3)
                Triangle(points, corners[i] * 3, corners[i + 1] * 3, corners[i + 2] * 3, number);
        }

        /// <summary>Everything is added: lets go of what only the adding needed.</summary>
        public void Finish() => tops = null;

        private void Triangle(float[] p, int a, int b, int c, byte number)
        {
            float ax = Column(p[a]), ay = Row(p[a + 2]), bx = Column(p[b]), by = Row(p[b + 2]), cx = Column(p[c]), cy = Row(p[c + 2]);
            float area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
            if (!(Math.Abs(area) > 1e-6f)) return; // edge-on from above, or not a number
            int left = Clamp(Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)))), right = Clamp(Math.Floor(Math.Max(ax, Math.Max(bx, cx))));
            int top = Clamp(Math.Ceiling(Math.Min(ay, Math.Min(by, cy)))), bottom = Clamp(Math.Floor(Math.Max(ay, Math.Max(by, cy))));
            for (int y = top; y <= bottom; y++)
                for (int x = left; x <= right; x++)
                {
                    float u = ((bx - x) * (cy - y) - (cx - x) * (by - y)) / area;
                    float v = ((cx - x) * (ay - y) - (ax - x) * (cy - y)) / area;
                    float w = 1f - u - v;
                    if (u < -1e-4f || v < -1e-4f || w < -1e-4f) continue;
                    float height = u * p[a + 1] + v * p[b + 1] + w * p[c + 1];
                    int at = y * Size + x;
                    if (height <= tops[at]) continue;
                    tops[at] = height;
                    parts[at] = number;
                }
        }

        private float Column(float x) => (x - midX) * scale + (Size - 1) / 2f;
        private float Row(float z) => (Size - 1) / 2f - (z - midZ) * scale;
        private static int Clamp(double v) => (int)Math.Max(0, Math.Min(Size - 1, v));

        /// <summary>
        /// The picture for these healths (0 to 1, or <see cref="Lost"/>), PictureSize square, 4 bytes a point (red,
        /// green, blue, opacity), the bottom row first as Unity wants it. Each part has an outline; a part that is gone
        /// is only a broken one. line: the outline's colour.
        /// </summary>
        public byte[] Paint(float[] health, byte lineR, byte lineG, byte lineB)
        {
            var picture = new byte[PictureSize * PictureSize * 4];
            for (int y = 0; y < PictureSize; y++)
                for (int x = 0; x < PictureSize; x++)
                {
                    int r = 0, g = 0, b = 0, a = 0;
                    for (int s = 0; s < 4; s++) // four points of the map make one of the picture: smooth edges
                    {
                        int column = x * 2 + (s & 1), row = y * 2 + (s >> 1);
                        int number = parts[row * Size + column];
                        if (number == 0) continue;
                        float h = number <= health.Length ? health[number - 1] : 1f;
                        bool edge = Edge(column, row, number);
                        if (h < 0f)
                        {
                            if (!edge || (column + row) / 12 % 2 != 0) continue;
                            Mix(0xFF, 0x5A, 0x4D, 255, ref r, ref g, ref b, ref a);
                        }
                        else if (edge) Mix(lineR, lineG, lineB, 230, ref r, ref g, ref b, ref a);
                        else
                        {
                            Fill(h, out byte fr, out byte fg, out byte fb);
                            Mix(fr, fg, fb, 255, ref r, ref g, ref b, ref a);
                        }
                    }
                    if (a == 0) continue;
                    int to = ((PictureSize - 1 - y) * PictureSize + x) * 4;
                    picture[to] = (byte)(r / a);
                    picture[to + 1] = (byte)(g / a);
                    picture[to + 2] = (byte)(b / a);
                    picture[to + 3] = (byte)(a / 4);
                }
            return picture;
        }

        private static void Mix(byte r, byte g, byte b, int opacity, ref int sumR, ref int sumG, ref int sumB, ref int sumA)
        {
            sumR += r * opacity;
            sumG += g * opacity;
            sumB += b * opacity;
            sumA += opacity;
        }

        private bool Edge(int x, int y, int number) =>
            Other(x - Line, y, number) || Other(x + Line, y, number) || Other(x, y - Line, number) || Other(x, y + Line, number);

        private bool Other(int x, int y, int number) => x < 0 || y < 0 || x >= Size || y >= Size || parts[y * Size + x] != number;

        /// <summary>A part's colour: grey green when whole, then yellow, orange and red as it is shot up.</summary>
        public static void Fill(float health, out byte r, out byte g, out byte b)
        {
            if (health >= 0.995f) { r = 0x3C; g = 0x4A; b = 0x42; return; }
            float h = Math.Max(0f, Math.Min(1f, health));
            // yellow 0.8 and up, orange at 0.45, red at 0.1 and below
            if (h >= 0.45f) Between(Math.Min(1f, (h - 0.45f) / 0.35f), 0xD0, 0x7A, 0x28, 0xB0, 0x9A, 0x38, out r, out g, out b);
            else Between(Math.Max(0f, (h - 0.1f) / 0.35f), 0xDC, 0x34, 0x2C, 0xD0, 0x7A, 0x28, out r, out g, out b);
        }

        private static void Between(float t, int r0, int g0, int b0, int r1, int g1, int b1, out byte r, out byte g, out byte b)
        {
            r = (byte)(r0 + (r1 - r0) * t);
            g = (byte)(g0 + (g1 - g0) * t);
            b = (byte)(b0 + (b1 - b0) * t);
        }
    }
}
