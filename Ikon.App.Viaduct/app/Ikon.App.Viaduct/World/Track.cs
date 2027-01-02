public readonly record struct TrackPoint(double Ch, double X, double Y, double Heading);

/// <summary>
/// The line seen from above: straights joined by circular curves. Each bend gets the widest curve that fits between its
/// neighbours, so where the bends are is all there is to decide. "Ch" is the distance along the line in metres.
/// </summary>
public sealed class Track
{
    public const double WidestCurve = 900;
    private const double ShareOfStraight = 0.42;

    private abstract record Piece(double Start);

    private sealed record Straight(double Start, double X, double Y, double Heading) : Piece(Start);

    // Turn is +1 to the left and -1 to the right
    private sealed record Arc(double Start, double Cx, double Cy, double Radius, double Angle, int Turn) : Piece(Start);

    private readonly List<Piece> _pieces = [];

    public double Length { get; }

    /// <summary>The radius at each bend, in order.</summary>
    public IReadOnlyList<double> Radii { get; }

    /// <summary>The middle of the curve at each bend, as a distance along the line.</summary>
    public IReadOnlyList<double> Curves { get; }

    /// <summary>Where the line is straight.</summary>
    public IReadOnlyList<(double From, double To)> Straights { get; }

    public Track(IReadOnlyList<Spot> points)
    {
        var bends = points.Count - 2;
        var tangents = new double[points.Count];
        var turns = new double[points.Count];
        var radii = new double[Math.Max(bends, 0)];
        var curves = new double[radii.Length];
        var straights = new List<(double, double)>();

        for (var i = 1; i <= bends; i++)
        {
            turns[i] = Normalize(Heading(points[i], points[i + 1]) - Heading(points[i - 1], points[i]));
            var room = Math.Min(points[i - 1].To(points[i]), points[i].To(points[i + 1])) * ShareOfStraight;
            var half = Math.Max(Math.Tan(Math.Abs(turns[i]) / 2), 1e-6);
            radii[i - 1] = Math.Min(WidestCurve, room / half);
            tangents[i] = radii[i - 1] * half;
        }

        var ch = 0.0;
        var (x, y) = (points[0].X, points[0].Y);

        for (var i = 0; i + 1 < points.Count; i++)
        {
            var heading = Heading(points[i], points[i + 1]);
            var straight = Math.Max(points[i].To(points[i + 1]) - tangents[i] - tangents[i + 1], 0);
            _pieces.Add(new Straight(ch, x, y, heading));
            straights.Add((ch, ch + straight));
            ch += straight;
            x += Math.Cos(heading) * straight;
            y += Math.Sin(heading) * straight;

            if (i >= bends)
            {
                continue;
            }

            curves[i] = ch;

            if (Math.Abs(turns[i + 1]) < 1e-6)
            {
                continue;
            }

            var radius = radii[i];
            curves[i] += radius * Math.Abs(turns[i + 1]) / 2;
            var turn = turns[i + 1] > 0 ? 1 : -1;
            var cx = x - Math.Sin(heading) * radius * turn;
            var cy = y + Math.Cos(heading) * radius * turn;
            var angle = Math.Atan2(y - cy, x - cx);
            _pieces.Add(new Arc(ch, cx, cy, radius, angle, turn));
            ch += radius * Math.Abs(turns[i + 1]);
            angle += turns[i + 1];
            x = cx + Math.Cos(angle) * radius;
            y = cy + Math.Sin(angle) * radius;
        }

        Length = ch;
        Radii = radii;
        Curves = curves;
        Straights = straights;
    }

    public TrackPoint At(double ch)
    {
        ch = Math.Clamp(ch, 0, Length);
        var piece = _pieces.Last(p => p.Start <= ch + 1e-9);
        var along = ch - piece.Start;

        if (piece is Arc arc)
        {
            var angle = arc.Angle + arc.Turn * along / arc.Radius;
            return new TrackPoint(ch, arc.Cx + Math.Cos(angle) * arc.Radius, arc.Cy + Math.Sin(angle) * arc.Radius, angle + arc.Turn * Math.PI / 2);
        }

        var straight = (Straight)piece;
        return new TrackPoint(ch, straight.X + Math.Cos(straight.Heading) * along, straight.Y + Math.Sin(straight.Heading) * along, straight.Heading);
    }

    private static double Heading(Spot a, Spot b) => Math.Atan2(b.Y - a.Y, b.X - a.X);

    private static double Normalize(double angle) => Math.IEEERemainder(angle, 2 * Math.PI);
}
