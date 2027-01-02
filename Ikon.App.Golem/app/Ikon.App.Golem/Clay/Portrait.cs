/// <summary>
/// Draws a figure on the server from its clay, for the check before a link: from the front, from the side and from the back, next to each other.
/// The distances are those of frontend-node/src/lib/golem/clay.ts, so the picture shows the forms that a visitor's browser moulds from the same
/// lines. Unlike the browser it moulds all lumps as one piece, and the figure stands still.
/// </summary>
public static class Portrait
{
    public const string MimeType = "image/png";

    /// <summary>How many views are drawn next to each other.</summary>
    public const int Views = 3;

    private const double Far = 8;
    private const double Touch = 0.003;

    /// <summary>A drawn picture.</summary>
    /// <param name="Rgb">Red, green and blue for each point, row by row from the top.</param>
    public sealed record Drawn(int Width, int Height, byte[] Rgb);

    /// <summary>A lump as the field reads it. Colours are in linear light.</summary>
    private sealed record Solid(double[] Centre, double Reach, double Soft, bool Cut, double[] Color, Func<double, double, double, double> Distance);

    // Which way a view looks, and what is to its right
    private static readonly (double[] Forward, double[] Right)[] Looks = [([0, 0, -1], [1, 0, 0]), ([-1, 0, 0], [0, 0, -1]), ([0, 0, 1], [-1, 0, 0])];

    private static readonly uint[] Crcs = [.. Enumerable.Range(0, 256).Select(n => Enumerable.Range(0, 8).Aggregate((uint)n, (c, _) => (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1))];

    /// <param name="side">The width and height of one view, in points.</param>
    public static Drawn Draw(Figure figure, int side = 192)
    {
        var solids = Clay.ReadAll(figure.Parts).SelectMany(l => l.Mirror ? new[] { Of(l), Of(Mirrored(l)) } : [Of(l)]).ToList();

        var paper = Bytes(Linear(Clay.Paper(figure.Paper) ?? Figure.Raw.Paper), 1);
        var rgb = new byte[side * Views * side * 3];

        for (var i = 0; i < rgb.Length; i++)
        {
            rgb[i] = paper[i % 3];
        }

        // Only the clay says how much room the figure needs
        var whole = solids.Where(s => !s.Cut).ToList();

        if (whole.Count == 0)
        {
            return new Drawn(side * Views, side, rgb);
        }

        if (Clay.ReadFace(figure.Face) is { } face)
        {
            solids.AddRange(FaceOf(solids, face));
        }

        var span = Math.Max(0.5, Math.Max(whole.Max(s => s.Centre[1] + s.Reach), whole.Max(s => Math.Sqrt((s.Centre[0] * s.Centre[0]) + (s.Centre[2] * s.Centre[2])) + s.Reach) * 2)) * 1.06;

        for (var view = 0; view < Views; view++)
        {
            var (forward, right) = Looks[view];
            double[] light = Unit((-forward[0] * 0.6) - (right[0] * 0.35), 0.65, (-forward[2] * 0.6) - (right[2] * 0.35));

            for (var py = 0; py < side; py++)
            {
                // The figure stands on the table, a little above the lower edge
                var v = ((1 - ((py + 0.5) / side)) * span) - (span * 0.02);

                for (var px = 0; px < side && v >= 0; px++)
                {
                    var u = (((px + 0.5) / side) - 0.5) * span;
                    double[] from = [(right[0] * u) - (forward[0] * Far), v, (right[2] * u) - (forward[2] * Far)];

                    if (Hit(solids, from, forward) is not var (at, near))
                    {
                        continue;
                    }

                    const double e = 0.008;
                    var out3 = Unit(
                        Field(near, at[0] + e, at[1], at[2]) - Field(near, at[0] - e, at[1], at[2]),
                        Field(near, at[0], at[1] + e, at[2]) - Field(near, at[0], at[1] - e, at[2]),
                        Field(near, at[0], at[1], at[2] + e) - Field(near, at[0], at[1], at[2] - e));
                    var lit = 0.35 + (0.65 * Math.Max(0, (out3[0] * light[0]) + (out3[1] * light[1]) + (out3[2] * light[2])));
                    Bytes(Paint(near, at[0], at[1], at[2]), lit).CopyTo(rgb, ((py * side * Views) + (view * side) + px) * 3);
                }
            }
        }

        return new Drawn(side * Views, side, rgb);
    }

    /// <summary>The picture as a PNG file.</summary>
    public static byte[] Png(Drawn drawn)
    {
        using var packed = new MemoryStream();

        using (var zlib = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            for (var row = 0; row < drawn.Height; row++)
            {
                // Each row says first how it is filtered: not at all
                zlib.WriteByte(0);
                zlib.Write(drawn.Rgb, row * drawn.Width * 3, drawn.Width * 3);
            }
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        // Eight bits for each of red, green and blue
        Chunk(png, "IHDR", [.. Big((uint)drawn.Width), .. Big((uint)drawn.Height), 8, 2, 0, 0, 0]);
        Chunk(png, "IDAT", packed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, string kind, byte[] data)
    {
        byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(kind), .. data];
        png.Write(Big((uint)data.Length));
        png.Write(body);
        png.Write(Big(~body.Aggregate(0xFFFFFFFF, (c, b) => Crcs[(c ^ b) & 0xFF] ^ (c >> 8))));
    }

    private static byte[] Big(uint n) => [(byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n];

    /// <summary>Where a straight line first meets the clay, with the lumps that are near the line.</summary>
    private static (double[] At, List<Solid> Near)? Hit(List<Solid> solids, double[] from, double[] forward)
    {
        var near = new List<Solid>();
        var (begin, end) = (double.MaxValue, double.MinValue);

        foreach (var s in solids)
        {
            double[] to = [s.Centre[0] - from[0], s.Centre[1] - from[1], s.Centre[2] - from[2]];
            var along = (to[0] * forward[0]) + (to[1] * forward[1]) + (to[2] * forward[2]);
            var reach = s.Reach + Math.Max(s.Soft, 0.004) + 0.05;

            if ((to[0] * to[0]) + (to[1] * to[1]) + (to[2] * to[2]) - (along * along) > reach * reach)
            {
                continue;
            }

            near.Add(s);

            if (!s.Cut)
            {
                (begin, end) = (Math.Min(begin, along - reach), Math.Max(end, along + reach));
            }
        }

        for (var (t, step) = (Math.Max(0, begin), 0); t < end && step < 96; step++)
        {
            double[] at = [from[0] + (forward[0] * t), from[1] + (forward[1] * t), from[2] + (forward[2] * t)];
            var d = Field(near, at[0], at[1], at[2]);

            if (d < Touch)
            {
                return (at, near);
            }

            // The distance to a squashed ball is only roughly right, so a step stays short of it
            t += Math.Max(0.004, d * 0.7);
        }

        return null;
    }

    /// <summary>How far the clay is from a point. Below zero is inside.</summary>
    private static double Field(List<Solid> solids, double x, double y, double z)
    {
        var d = 1e3;

        foreach (var s in solids)
        {
            var far = Long(x - s.Centre[0], y - s.Centre[1], z - s.Centre[2]) - s.Reach;
            var k = Math.Max(s.Soft, 0.004);

            if (s.Cut)
            {
                if (far > 0.05 + k)
                {
                    continue;
                }

                var cut = -s.Distance(x, y, z);
                var c = Math.Clamp(0.5 + (0.5 * (cut - d) / k), 0, 1);
                d = d + ((cut - d) * c) + (k * c * (1 - c));
                continue;
            }

            if (far > d + k)
            {
                continue;
            }

            var e = s.Distance(x, y, z);
            var h = Math.Clamp(0.5 + (0.5 * (d - e) / k), 0, 1);
            d = d + ((e - d) * h) - (k * h * (1 - h));
        }

        return d;
    }

    /// <summary>The colour at a point of the surface.</summary>
    private static double[] Paint(List<Solid> solids, double x, double y, double z)
    {
        var d = 1e3;
        var color = solids[0].Color;

        foreach (var s in solids)
        {
            var e = s.Distance(x, y, z);

            if (s.Cut)
            {
                color = -e > d - 0.02 ? s.Color : color;
                continue;
            }

            var k = Math.Max(s.Soft, 0.004);

            // Clays of two colours smear only a little where they meet
            var smear = Math.Clamp(0.5 + (0.5 * (d - e) / Math.Max(k * 0.09, 0.012)), 0, 1);
            color = [color[0] + ((s.Color[0] - color[0]) * smear), color[1] + ((s.Color[1] - color[1]) * smear), color[2] + ((s.Color[2] - color[2]) * smear)];
            var h = Math.Clamp(0.5 + (0.5 * (d - e) / k), 0, 1);
            d = d + ((e - d) * h) - (k * h * (1 - h));
        }

        return color;
    }

    /// <summary>The eyes and the mouth as lumps that sit where the clay begins, seen from the front.</summary>
    private static IEnumerable<Solid> FaceOf(List<Solid> solids, Face face)
    {
        double[] Find(double x, double y)
        {
            for (var step = 0; step < 12; step++)
            {
                if (Hit(solids, [x * (1 - (step / 12.0)), y, Far], [0, 0, -1]) is var (at, _))
                {
                    return at;
                }
            }

            return [x, y, 0.3];
        }

        static Solid Ball(string color, double[] at, double[] size) => Of(new Lump("face", "head", "ball", color, at, size, [0, 0, 0], [], 0.08, 0.08, 0, false, false));

        var (count, size) = (face.Eyes.Count, face.Eyes.Size);
        var found = new List<Solid>();

        for (var i = 0; i < count; i++)
        {
            var at = Find((i - ((count - 1) / 2.0)) * face.Eyes.Gap, face.Eyes.Y + (count == 3 && i == 1 ? size * 0.7 : 0));
            found.Add(Ball("#f4ecdc", [at[0], at[1], at[2] - (size * 0.17)], [size, size, size]));
            found.Add(Ball(face.Eyes.Color, [at[0], at[1], at[2] + (size * 0.15)], [size * 0.5, size * 0.5, size * 0.5]));
        }

        var mouth = Find(0, face.Mouth.Y);
        found.Add(Ball("#4a2a26", mouth, [face.Mouth.Width, Math.Max(0.03, face.Mouth.Width * 0.18), 0.05]));
        return found;
    }

    private static Lump Mirrored(Lump lump) => lump with { At = Flip(lump.At), Points = [.. lump.Points.Select(Flip)], Turn = [lump.Turn[0], -lump.Turn[1], -lump.Turn[2]] };

    private static double[] Flip(double[] p) => [-p[0], p[1], p[2]];

    private static Solid Of(Lump part)
    {
        var color = Linear(part.Color);
        var (ax, ay, az) = (part.At[0], part.At[1], part.At[2]);

        if (part.Shape == "roll")
        {
            var points = part.Points.Length > 1 ? part.Points : [part.At, [ax, ay + 0.01, az]];
            var n = points.Length - 1;
            double[] middle = [.. Enumerable.Range(0, 3).Select(i => (points.Min(p => p[i]) + points.Max(p => p[i])) / 2)];
            var reach = points.Max(p => Long(p[0] - middle[0], p[1] - middle[1], p[2] - middle[2])) + Math.Max(part.R, part.R2);

            return new Solid(middle, reach, part.Soft, part.Cut, color, (x, y, z) =>
            {
                var best = 1e9;

                for (var i = 0; i < n; i++)
                {
                    var (a, b) = (points[i], points[i + 1]);
                    var (bx, by, bz) = (b[0] - a[0], b[1] - a[1], b[2] - a[2]);
                    var (px, py, pz) = (x - a[0], y - a[1], z - a[2]);
                    var h = Math.Clamp(((px * bx) + (py * by) + (pz * bz)) / ((bx * bx) + (by * by) + (bz * bz) + 1e-9), 0, 1);
                    best = Math.Min(best, Long(px - (bx * h), py - (by * h), pz - (bz * h)) - (part.R + ((part.R2 - part.R) * ((i + h) / n))));
                }

                return best;
            });
        }

        var m = Turned(part.Turn);
        var (w, h, d) = (Math.Max(0.012, part.Size[0] / 2), Math.Max(0.012, part.Size[1] / 2), Math.Max(0.012, part.Size[2] / 2));

        // Into the lump's own space, where it is not turned
        Func<double, double, double, double> Local(Func<double, double, double, double> f) => (x, y, z) =>
        {
            var (px, py, pz) = (x - ax, y - ay, z - az);
            return f((m[0] * px) + (m[1] * py) + (m[2] * pz), (m[3] * px) + (m[4] * py) + (m[5] * pz), (m[6] * px) + (m[7] * py) + (m[8] * pz));
        };

        if (part.Shape == "ball")
        {
            return new Solid(part.At, Math.Max(w, Math.Max(h, d)), part.Soft, part.Cut, color, Local((x, y, z) =>
            {
                var k = Long(x / w, y / h, z / d);
                return k < 1e-4 ? -Math.Min(w, Math.Min(h, d)) : k * (k - 1) / Long(x / (w * w), y / (h * h), z / (d * d));
            }));
        }

        if (part.Shape == "box")
        {
            var edge = Math.Clamp(part.R, 0.01, Math.Min(w, Math.Min(h, d)));

            return new Solid(part.At, Long(w, h, d), part.Soft, part.Cut, color, Local((x, y, z) =>
            {
                var (qx, qy, qz) = (Math.Abs(x) - w + edge, Math.Abs(y) - h + edge, Math.Abs(z) - d + edge);
                return Long(Math.Max(qx, 0), Math.Max(qy, 0), Math.Max(qz, 0)) + Math.Min(Math.Max(qx, Math.Max(qy, qz)), 0) - edge;
            }));
        }

        if (part.Shape == "ring")
        {
            var thick = Math.Max(0.012, part.R2);
            return new Solid(part.At, part.R + thick, part.Soft, part.Cut, color, Local((x, y, z) => Long(Long(x, 0, z) - part.R, y, 0) - thick));
        }

        // A drum: R at the bottom, R2 at the top
        var round = Math.Min(0.03, Math.Min(h * 0.5, Math.Max(part.R, part.R2) * 0.4));
        var slope = Long(1, (part.R2 - part.R) / (2 * h), 0);

        return new Solid(part.At, Long(h, Math.Max(part.R, part.R2), 0), part.Soft, part.Cut, color, Local((x, y, z) =>
        {
            var r = part.R + ((part.R2 - part.R) * Math.Clamp((y + h) / (2 * h), 0, 1));
            var a = ((Long(x, 0, z) - r) / slope) + round;
            var b = Math.Abs(y) - h + round;
            return Math.Min(Math.Max(a, b), 0) + Long(Math.Max(a, 0), Math.Max(b, 0), 0) - round;
        }));
    }

    /// <summary>Z then Y then X, as columns, so that multiplying by the rows goes back into the lump's own space.</summary>
    private static double[] Turned(double[] turn)
    {
        var (a, b, c) = (turn[0] * Math.PI / 180, turn[1] * Math.PI / 180, turn[2] * Math.PI / 180);
        var (ca, sa, cb, sb, cc, sc) = (Math.Cos(a), Math.Sin(a), Math.Cos(b), Math.Sin(b), Math.Cos(c), Math.Sin(c));
        return [cb * cc, cb * sc, -sb, (sa * sb * cc) - (ca * sc), (sa * sb * sc) + (ca * cc), sa * cb, (ca * sb * cc) + (sa * sc), (ca * sb * sc) - (sa * cc), ca * cb];
    }

    private static double Long(double x, double y, double z) => Math.Sqrt((x * x) + (y * y) + (z * z));

    private static double[] Unit(double x, double y, double z) => Long(x, y, z) is > 0 and var l ? [x / l, y / l, z / l] : [0, 1, 0];

    /// <param name="hex">A colour as <see cref="Clay.Paper"/> lets it through.</param>
    private static double[] Linear(string hex)
    {
        var n = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return [Math.Pow(((n >> 16) & 255) / 255.0, 2.2), Math.Pow(((n >> 8) & 255) / 255.0, 2.2), Math.Pow((n & 255) / 255.0, 2.2)];
    }

    private static byte[] Bytes(double[] linear, double lit) => [.. linear.Select(c => (byte)Math.Round(Math.Pow(Math.Clamp(c * lit, 0, 1), 1 / 2.2) * 255))];
}
