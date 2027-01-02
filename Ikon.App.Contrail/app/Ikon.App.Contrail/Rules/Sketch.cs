using System.Numerics;

/// <summary>Draws strokes as a picture, white on a morning sky, from nothing but the dots that the server has. What is checked is therefore what others see.</summary>
public static class Sketch
{
    public const int Width = 1280;
    public const int Height = 800;
    public const int SheetSize = 768;

    private const int Curve = 4;
    private static readonly Vector3 High = new(74, 104, 176);
    private static readonly Vector3 Low = new(236, 190, 176);

    /// <summary>The picture of a kept drawing: rows of RGBA.</summary>
    public static byte[] Postcard(IReadOnlyList<IReadOnlyList<Dot>> strokes)
    {
        var ink = new float[Width * Height];
        Draw(ink, Width, new(0, 0, Width, Height), Drawing.Flatten(strokes, Drawing.Best(strokes)), 7);
        return Paint(ink, Width, Height);
    }

    /// <summary>Four views of one trail for a check: above the whole of it and below its unchecked part, each from its best side and from straight above.</summary>
    public static byte[] Sheet(TrailLook look)
    {
        const int Half = SheetSize / 2;
        var ink = new float[SheetSize * SheetSize];
        IReadOnlyList<IReadOnlyList<Dot>>[] rows = [look.Whole, look.Part];

        for (var row = 0; row < rows.Length; row++)
        {
            Draw(ink, SheetSize, new(0, row * Half, Half, Half), Drawing.Flatten(rows[row], Drawing.Best(rows[row])), 3);
            Draw(ink, SheetSize, new(Half, row * Half, Half, Half), Drawing.Flatten(rows[row], new Viewpoint(Vector3.UnitY, Vector3.Zero, -Vector3.UnitZ)), 3);
        }

        // A thin cross keeps the four apart
        for (var i = 0; i < SheetSize; i++)
        {
            ink[Half * SheetSize + i] = ink[i * SheetSize + Half] = 0.5f;
        }

        return Paint(ink, SheetSize, SheetSize);
    }

    private readonly record struct Frame(int X, int Y, int Width, int Height);

    private static void Draw(float[] ink, int width, Frame frame, IReadOnlyList<IReadOnlyList<Vector2>> strokes, float thick)
    {
        var all = strokes.SelectMany(s => s).ToList();
        var (low, high) = (all.Aggregate(Vector2.Min), all.Aggregate(Vector2.Max));
        var size = Vector2.Max(high - low, new Vector2(120));
        var scale = MathF.Min(frame.Width * 0.82f / size.X, frame.Height * 0.78f / size.Y);
        var (from, to) = ((low + high) / 2, new Vector2(frame.X + frame.Width / 2f, frame.Y + frame.Height / 2f));

        Vector2 At(Vector2 p) => to + new Vector2(p.X - from.X, from.Y - p.Y) * scale;

        foreach (var stroke in strokes)
        {
            var last = At(stroke[0]);

            for (var i = 1; i < stroke.Count; i++)
            {
                var (a, b, c, d) = (stroke[Math.Max(0, i - 2)], stroke[i - 1], stroke[i], stroke[Math.Min(stroke.Count - 1, i + 1)]);

                for (var k = 1; k <= Curve; k++)
                {
                    var next = At(CatmullRom(a, b, c, d, k / (float)Curve));
                    Line(ink, width, frame, last, next, thick);
                    last = next;
                }
            }
        }
    }

    private static Vector2 CatmullRom(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t) =>
        0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);

    /// <summary>A soft line, strongest in its middle.</summary>
    private static void Line(float[] ink, int width, Frame frame, Vector2 a, Vector2 b, float thick)
    {
        var (low, high) = (Vector2.Min(a, b) - new Vector2(thick), Vector2.Max(a, b) + new Vector2(thick));
        var along = b - a;
        var length = MathF.Max(along.LengthSquared(), 0.0001f);

        for (var y = Math.Max(frame.Y, (int)low.Y); y < Math.Min(frame.Y + frame.Height, high.Y); y++)
        {
            for (var x = Math.Max(frame.X, (int)low.X); x < Math.Min(frame.X + frame.Width, high.X); x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                var far = Vector2.Distance(p, a + along * Math.Clamp(Vector2.Dot(p - a, along) / length, 0, 1)) / thick;

                if (far < 1)
                {
                    ref var here = ref ink[y * width + x];
                    here = MathF.Max(here, MathF.Min(1, (1 - far * far) * 1.35f));
                }
            }
        }
    }

    private static byte[] Paint(float[] ink, int width, int height)
    {
        var pixels = new byte[width * height * 4];

        for (var y = 0; y < height; y++)
        {
            var sky = Vector3.Lerp(High, Low, y / (float)height);

            for (var x = 0; x < width; x++)
            {
                var color = Vector3.Lerp(sky, new Vector3(255), ink[y * width + x]);
                var at = pixels.AsSpan((y * width + x) * 4);
                (at[0], at[1], at[2], at[3]) = ((byte)color.X, (byte)color.Y, (byte)color.Z, 255);
            }
        }

        return pixels;
    }
}
