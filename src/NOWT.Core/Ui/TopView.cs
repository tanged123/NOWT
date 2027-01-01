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

        /// <summary>Where a point of the ground is in the picture: 0 to 1 from its left edge and from its top.</summary>
        public (float x, float y) Place(float x, float z) => ((Column(x) + 0.5f) / Size, (Row(z) + 0.5f) / Size);

        /// <summary>Adds a model piece: points as x, y (up), z triples, corners as triples of point numbers.</summary>
        public void Add(float[] points, int[] corners, int part)
        {
            byte number = Number(part);
            for (int i = 0; i + 2 < corners.Length; i += 3)
                Triangle(points, corners[i] * 3, corners[i + 1] * 3, corners[i + 2] * 3, number);
        }

        /// <summary>
        /// Adds one piece that several parts share: at each point the ground (x to the right, z to the front) says whose it is.
        /// Unlike a model cut up triangle by triangle, that gives straight borders.
        /// </summary>
        public void Add(float[] points, int[] corners, Func<float, float, int> partAt)
        {
            for (int i = 0; i + 2 < corners.Length; i += 3)
                Triangle(points, corners[i] * 3, corners[i + 1] * 3, corners[i + 2] * 3, 0, partAt);
        }

        /// <summary>Everything is added: lets go of what only the adding needed.</summary>
        public void Finish() => tops = null;

        private static byte Number(int part) => (byte)(Math.Max(0, Math.Min(MaxParts - 1, part)) + 1);

        private void Triangle(float[] p, int a, int b, int c, byte number, Func<float, float, int> partAt = null)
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
                    parts[at] = partAt == null ? number : Number(partAt(midX + (x - (Size - 1) / 2f) / scale, midZ + ((Size - 1) / 2f - y) / scale));
                }
        }

        private float Column(float x) => (x - midX) * scale + (Size - 1) / 2f;
        private float Row(float z) => (Size - 1) / 2f - (z - midZ) * scale;
        private static int Clamp(double v) => (int)Math.Max(0, Math.Min(Size - 1, v));

        /// <summary>
        /// The picture for these healths (0 to 1, or <see cref="Lost"/>), PictureSize square, 4 bytes a point (red,
        /// green, blue, opacity), the bottom row first as Unity wants it. Each part has an outline; a part that is gone
        /// keeps its place, in the colour of a loss. line: the outline's colour.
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
                        if (edge) Mix(lineR, lineG, lineB, 230, ref r, ref g, ref b, ref a);
                        else
                        {
                            Tint(h, out byte fr, out byte fg, out byte fb, out byte fa);
                            Mix(fr, fg, fb, fa, ref r, ref g, ref b, ref a);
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

        /// <summary>A piece of the picture: its place in it, from the bottom left, and its points (white, 4 bytes each, the bottom row first).</summary>
        internal sealed class Cut
        {
            public int X, Y, Width, Height;
            public byte[] Pixels;
        }

        /// <summary>The lines of the whole view, cut to what is drawn; null for an empty one.</summary>
        public Cut Outline() => Trim((column, row) =>
        {
            int number = parts[row * Size + column];
            return number != 0 && (Edge(column, row, number) || Rim(column, row));
        });

        /// <summary>Near the edge of the whole unit. Between two parts each draws half of the line; here one has to draw all of it.</summary>
        private bool Rim(int x, int y) => Ground(x - 2 * Line, y) || Ground(x + 2 * Line, y) || Ground(x, y - 2 * Line) || Ground(x, y + 2 * Line);

        private bool Ground(int x, int y) => x < 0 || y < 0 || x >= Size || y >= Size || parts[y * Size + x] == 0;

        /// <summary>One part filled in, cut to its own size; null when it can't be seen from above.</summary>
        public Cut Filled(int part)
        {
            byte number = Number(part);
            return Trim((column, row) => parts[row * Size + column] == number);
        }

        private static Cut Trim(Func<int, int, bool> on)
        {
            var light = new byte[PictureSize * PictureSize];
            int left = PictureSize, right = -1, low = PictureSize, high = -1;
            for (int y = 0; y < PictureSize; y++)
                for (int x = 0; x < PictureSize; x++)
                {
                    int column = x * 2, row = (PictureSize - 1 - y) * 2, lit = 0;
                    for (int s = 0; s < 4; s++) if (on(column + (s & 1), row + (s >> 1))) lit++;
                    if (lit == 0) continue;
                    light[y * PictureSize + x] = (byte)(lit * 255 / 4);
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    low = Math.Min(low, y); high = Math.Max(high, y);
                }
            if (right < 0) return null;
            var cut = new Cut { X = left, Y = low, Width = right - left + 1, Height = high - low + 1 };
            cut.Pixels = new byte[cut.Width * cut.Height * 4];
            for (int i = 0; i < cut.Pixels.Length; i += 4)
            {
                int at = i / 4;
                cut.Pixels[i] = cut.Pixels[i + 1] = cut.Pixels[i + 2] = 255;
                cut.Pixels[i + 3] = light[(low + at / cut.Width) * PictureSize + left + at % cut.Width];
            }
            return cut;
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

        /// <summary>
        /// A part's colour over the outline, the same as in the game's own damage diagram of the pilot's aircraft: nothing
        /// when whole, then yellow to red and ever stronger as it is shot up, and dark red once it is <see cref="Lost"/>.
        /// </summary>
        public static void Tint(float health, out byte r, out byte g, out byte b, out byte opacity)
        {
            if (health < 0f) { r = 0xB3; g = 0; b = 0x40; opacity = 255; return; }
            float h = Math.Min(1f, health);
            r = 255;
            g = (byte)(255f * Math.Min(1f, h * 2f));
            b = 0;
            opacity = (byte)(255f * (1f - h));
        }
    }
}
