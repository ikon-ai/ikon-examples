using SkiaSharp;

/// <summary>A line that somebody drew without lifting the pen.</summary>
/// <param name="Pen">Which pen, from 0, in the order of PENS in the browser.</param>
public sealed record Stroke(byte Pen, byte Color, IReadOnlyList<(double X, double Y, double Pressure)> Points);

/// <summary>
/// The lines of a pen as bytes, the way they travel and are kept. For each line: the pen, the color, the number of points in two bytes, and then five
/// bytes for each point: x and y in 1/64 of a unit, and the pressure.
/// </summary>
public static class Ink
{
    public const int MostStrokes = 700;
    public const int MostPoints = 40_000;
    public const int MostInStroke = 4_000;
    private const int Pens = 5;
    private const double Fine = 64;

    /// <summary>The colors of the browser's INKS, so that a picture of the ink has them too.</summary>
    private static readonly string[] Inks = ["#2B1B66", "#1D5AC4", "#D43128", "#17734A", "#E86A17", "#D93A86", "#6A3F22", "#F0AE1E"];

    /// <returns>Null when the bytes aren't ink, or are more than a signature may have.</returns>
    public static IReadOnlyList<Stroke>? Read(ReadOnlySpan<byte> bytes)
    {
        var strokes = new List<Stroke>();
        var total = 0;

        while (bytes.Length > 0)
        {
            if (bytes.Length < 4)
            {
                return null;
            }

            var (pen, color, count) = (bytes[0], bytes[1], BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]));
            total += count;

            if (pen >= Pens || color >= Inks.Length || count is 0 or > MostInStroke || total > MostPoints || strokes.Count >= MostStrokes || bytes.Length < 4 + (count * 5))
            {
                return null;
            }

            bytes = bytes[4..];
            var points = new (double, double, double)[count];

            for (var i = 0; i < count; i++, bytes = bytes[5..])
            {
                var (x, y) = (BinaryPrimitives.ReadUInt16LittleEndian(bytes) / Fine, BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]) / Fine);

                if (x > Layout.PieceWidth || y > CardRules.HighestPiece)
                {
                    return null;
                }

                points[i] = (x, y, bytes[4] / 255.0);
            }

            strokes.Add(new Stroke(pen, color, points));
        }

        return strokes;
    }

    public static byte[] Write(IEnumerable<Stroke> strokes)
    {
        using var bytes = new MemoryStream();
        Span<byte> two = stackalloc byte[2];

        foreach (var stroke in strokes)
        {
            bytes.WriteByte(stroke.Pen);
            bytes.WriteByte(stroke.Color);
            Put(bytes, two, stroke.Points.Count);

            foreach (var (x, y, pressure) in stroke.Points)
            {
                Put(bytes, two, (int)Math.Round(x * Fine));
                Put(bytes, two, (int)Math.Round(y * Fine));
                bytes.WriteByte((byte)Math.Round(pressure * 255));
            }
        }

        return bytes.ToArray();

        static void Put(MemoryStream to, Span<byte> two, int value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(two, (ushort)value);
            to.Write(two);
        }
    }

    /// <summary>A picture of the ink, for whoever checks and reads it. Every color is dark enough to be seen on white.</summary>
    /// <returns>A PNG.</returns>
    public static byte[] ToPicture(IReadOnlyList<Stroke> strokes)
    {
        const float Scale = 1.6f;
        const int Edge = 20;
        var high = strokes.SelectMany(s => s.Points).Select(p => p.Y).DefaultIfEmpty(0).Max();
        using var bitmap = new SKBitmap((int)(Layout.PieceWidth * Scale) + (2 * Edge), (int)(high * Scale) + (2 * Edge));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);

        foreach (var stroke in strokes)
        {
            using var paint = new SKPaint { Color = SKColor.Parse(Inks[stroke.Color]), StrokeWidth = 5, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true };

            for (var i = 0; i < stroke.Points.Count; i++)
            {
                var (from, to) = (stroke.Points[Math.Max(0, i - 1)], stroke.Points[i]);
                canvas.DrawLine(At(from.X), At(from.Y), At(to.X) + 0.1f, At(to.Y), paint);
            }
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();

        static float At(double v) => ((float)v * Scale) + Edge;
    }
}
