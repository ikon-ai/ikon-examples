using Strokes = System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<int>>;

/// <summary>
/// How somebody draws, measured from their own strokes: how many, how large, how shaky, and how far apart the ends of a ring stay. A model decides
/// what to draw, and this hand draws it.
/// </summary>
public sealed record Hand(double Count, double Size, double CenterX, double CenterY, double Shake, double Opening)
{
    /// <summary>The distance between two points of a stroke, the same for people and for the Ringer, so that the spacing gives nothing away.</summary>
    private const double Step = 14;

    public static Hand Of(IReadOnlyList<Strokes> drawings)
    {
        var all = drawings.Where(d => d.Count > 0).ToList();

        if (all.Count == 0)
        {
            return new Hand(8, 600, 500, 500, 3, 0.05);
        }

        var boxes = all.Select(BoxOf).ToList();
        var strokes = all.SelectMany(d => d).Select(Points).ToList();
        var rings = strokes.Where(IsRing).Select(s => Far(s[0], s[^1]) / Math.Max(1, LengthOf(s))).ToList();
        return new Hand(
            all.Average(d => d.Count),
            boxes.Average(b => Math.Max(b.Right - b.Left, b.Bottom - b.Top)),
            boxes.Average(b => (b.Left + b.Right) / 2),
            boxes.Average(b => (b.Top + b.Bottom) / 2),
            strokes.Select(ShakeOf).DefaultIfEmpty(0).Average(),
            rings.DefaultIfEmpty(0.03).Average());
    }

    /// <summary>The measures in words, for the Ringer.</summary>
    public string InWords() => $"about {Math.Round(Count)} strokes in a drawing";

    /// <summary>Draws what the model made up as this person would: their size, their shake, their open rings.</summary>
    public Strokes Draw(Strokes draft, Random random)
    {
        if (draft.Count == 0)
        {
            return draft;
        }

        var box = BoxOf(draft);
        var scale = Math.Clamp(Size, 250, 960) / Math.Max(1, Math.Max(box.Right - box.Left, box.Bottom - box.Top));
        var (x, y) = ((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);

        // Nobody draws a new thing in exactly the same place as the one before
        var (toX, toY) = (CenterX + random.Next(-25, 26), CenterY + random.Next(-25, 26));
        var drawn = draft.Select(stroke =>
        {
            var points = Even(Curve([.. Points(stroke).Select(p => ((p.X - x) * scale, (p.Y - y) * scale))]));

            if (IsRing(points) && points.Count > 8)
            {
                // Leaves the ring as open as this person does
                var open = (int)(points.Count * Math.Clamp(Opening * (0.6 + (random.NextDouble() * 0.8)), 0, 0.3));
                points = points[..(points.Count - open)];
            }

            var (tremor, slow) = (random.NextDouble() * 6.28, random.NextDouble() * 6.28);
            return points.Select((p, i) =>
            {
                // A hand shakes in waves of a few points, and is never exactly on its way
                var (dx, dy) = (Math.Sin((i * 1.25) + tremor) + (0.8 * Math.Sin((i * 0.45) + slow)), Math.Cos((i * 1.4) + slow) + (0.8 * Math.Sin((i * 0.4) + tremor)));
                return (X: p.X + (dx * Shake * 0.8), Y: p.Y + (dy * Shake * 0.8));
            }).ToList();
        }).ToList();

        // Kept on the paper as a whole, not squeezed at its edge
        var (left, right) = (drawn.Min(s => s.Min(p => p.X)), drawn.Max(s => s.Max(p => p.X)));
        var (top, bottom) = (drawn.Min(s => s.Min(p => p.Y)), drawn.Max(s => s.Max(p => p.Y)));
        toX = Math.Clamp(toX, 20 - left, Math.Max(20 - left, 980 - right));
        toY = Math.Clamp(toY, 20 - top, Math.Max(20 - top, 980 - bottom));
        return [.. drawn.Select(IReadOnlyList<int> (s) => [.. s.SelectMany(p => new[] { Whole(p.X + toX), Whole(p.Y + toY) })])];
    }

    /// <summary>The same drawing with its points at even distances.</summary>
    public static Strokes Even(Strokes ink) => [.. ink.Select(IReadOnlyList<int> (s) => [.. Even(Points(s)).SelectMany(p => new[] { Whole(p.X), Whole(p.Y) })])];

    private static int Whole(double v) => (int)Math.Round(Math.Clamp(v, 0, 1000));

    private static List<(double X, double Y)> Points(IReadOnlyList<int> stroke) => [.. Enumerable.Range(0, stroke.Count / 2).Select(i => ((double)stroke[2 * i], (double)stroke[(2 * i) + 1]))];

    private static double Far((double X, double Y) a, (double X, double Y) b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static double LengthOf(List<(double X, double Y)> points) => points.Zip(points.Skip(1), Far).Sum();

    private static bool IsRing(List<(double X, double Y)> points) => points.Count > 5 && LengthOf(points) > 60 && Far(points[0], points[^1]) < 0.28 * LengthOf(points) && WidthOf(points) > 0.15 * LengthOf(points);

    private static double WidthOf(List<(double X, double Y)> points) => Math.Min(points.Max(p => p.X) - points.Min(p => p.X), points.Max(p => p.Y) - points.Min(p => p.Y));

    private static (double Left, double Top, double Right, double Bottom) BoxOf(Strokes ink)
    {
        var points = ink.SelectMany(Points).ToList();
        return (points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
    }

    // How far each point lies from the middle of its neighbours, without the bend that a smooth curve has
    private static double ShakeOf(List<(double X, double Y)> stroke)
    {
        var points = Even(stroke);
        var off = Enumerable.Range(2, Math.Max(0, points.Count - 4)).Select(i =>
        {
            var near = ((points[i - 1].X + points[i + 1].X) / 2, (points[i - 1].Y + points[i + 1].Y) / 2);
            var wide = ((points[i - 2].X + points[i + 2].X) / 2, (points[i - 2].Y + points[i + 2].Y) / 2);
            var (bend, all) = (Far(points[i], wide) / 4, Far(points[i], near));
            return Math.Abs(all - bend);
        }).ToList();
        return off.Count == 0 ? 0 : Math.Min(14, off.Average() * 2);
    }

    private static List<(double X, double Y)> Even(List<(double X, double Y)> points)
    {
        if (points.Count < 2 || LengthOf(points) < Step)
        {
            return points;
        }

        var parts = (int)Math.Ceiling(LengthOf(points) / Step);
        var step = LengthOf(points) / parts;
        var even = new List<(double X, double Y)> { points[0] };
        var gone = 0.0;

        for (var i = 1; i < points.Count; i++)
        {
            var (a, b) = (points[i - 1], points[i]);
            var far = Far(a, b);

            while (even.Count < parts && (even.Count * step) <= gone + far)
            {
                var part = far == 0 ? 0 : ((even.Count * step) - gone) / far;
                even.Add((a.X + ((b.X - a.X) * part), a.Y + ((b.Y - a.Y) * part)));
            }

            gone += far;
        }

        even.Add(points[^1]);
        return even;
    }

    // A soft line through the few points a model gives. A sharp corner stays sharp
    private static List<(double X, double Y)> Curve(List<(double X, double Y)> points)
    {
        if (points.Count < 3)
        {
            return points;
        }

        var curve = new List<(double X, double Y)> { points[0] };

        for (var i = 0; i < points.Count - 1; i++)
        {
            var (b, c) = (points[i], points[i + 1]);
            var a = i == 0 || IsCorner(i) ? b : points[i - 1];
            var d = i == points.Count - 2 || IsCorner(i + 1) ? c : points[i + 2];

            for (var t = 0.2; t < 1.01; t += 0.2)
            {
                curve.Add((Bend(a.X, b.X, c.X, d.X, t), Bend(a.Y, b.Y, c.Y, d.Y, t)));
            }
        }

        return curve;

        bool IsCorner(int at)
        {
            if (at <= 0 || at >= points.Count - 1)
            {
                return false;
            }

            var (before, after) = ((X: points[at].X - points[at - 1].X, Y: points[at].Y - points[at - 1].Y), (X: points[at + 1].X - points[at].X, Y: points[at + 1].Y - points[at].Y));
            var turn = Math.Abs(Math.Atan2((before.X * after.Y) - (before.Y * after.X), (before.X * after.X) + (before.Y * after.Y)));
            return turn > 1.2;
        }

        static double Bend(double a, double b, double c, double d, double t) =>
            0.5 * ((2 * b) + ((c - a) * t) + (((2 * a) - (5 * b) + (4 * c) - d) * t * t) + (((3 * b) - a - (3 * c) + d) * t * t * t));
    }
}
