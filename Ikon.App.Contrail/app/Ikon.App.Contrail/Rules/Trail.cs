using System.Numerics;

public readonly record struct Dot(float X, float Y, float Z, double At);

/// <summary>The trail of one aeroplane. It stays in the sky for minutes, and a new stroke begins when it is turned on again.</summary>
public sealed class Trail
{
    /// <summary>Seconds that a trail stays.</summary>
    public const double Stays = 300;

    /// <summary>Metres between two dots.</summary>
    public const float Between = 22;

    // Degrees. A smaller turn between two dots is not something the pilot meant to draw
    private const float Shaking = 1;

    // The cosine of 25 degrees
    private const float StraightEnough = 0.906f;

    // Metres. A straight line inside a drawing is shorter
    private const float ShortestLeave = 600;
    private const float LongestLeave = 2000;

    private readonly List<List<Dot>> _strokes = [];
    private bool _isOn;

    public void Watch(Fix fix)
    {
        while (_strokes.Count > 0 && _strokes[0][^1].At < fix.At - Stays)
        {
            _strokes.RemoveAt(0);
        }

        if (!fix.Flags.HasFlag(FixFlags.Trail) || fix.IsOnGround || fix.IsInSea)
        {
            _isOn = false;
            return;
        }

        var dot = new Dot(fix.X, fix.Y, fix.Z, fix.At);

        if (!_isOn)
        {
            _isOn = true;
            _strokes.Add([dot]);
            return;
        }

        var last = _strokes[^1][^1];

        if (Geo.Distance(last.X, last.Z, dot.X, dot.Z) + MathF.Abs(last.Y - dot.Y) >= Between)
        {
            _strokes[^1].Add(dot);
        }
    }

    public void Clear()
    {
        _strokes.Clear();
        _isOn = false;
    }

    /// <summary>Lifts the pen, as when the server moves the aeroplane.</summary>
    public void Break() => _isOn = false;

    public IReadOnlyList<IReadOnlyList<Dot>> Strokes(double now) =>
        [.. _strokes.Select(s => (IReadOnlyList<Dot>)[.. s.Where(d => d.At >= now - Stays)]).Where(s => s.Count > 1)];

    /// <summary>The parts of strokes whose dots are all wanted.</summary>
    public static IReadOnlyList<IReadOnlyList<Dot>> Parts(IEnumerable<IReadOnlyList<Dot>> strokes, Func<Dot, bool> isWanted)
    {
        List<IReadOnlyList<Dot>> parts = [];

        foreach (var stroke in strokes)
        {
            List<Dot> part = [];

            foreach (var dot in stroke)
            {
                if (isWanted(dot))
                {
                    part.Add(dot);
                }
                else if (part.Count > 0)
                {
                    parts.Add(part);
                    part = [];
                }
            }

            parts.Add(part);
        }

        return [.. parts.Where(p => p.Count > 1)];
    }

    /// <summary>All turns added up after a moment, in degrees, whichever way they go.</summary>
    public static float Bend(IEnumerable<IReadOnlyList<Dot>> strokes, double since) => Turns(strokes).Where(t => t.At > since).Sum(t => t.Degrees);

    /// <summary>Where the newest piece of a trail begins: after the last flight that went straight on for longer than what was drawn before it is wide.</summary>
    public static double LastPiece(IReadOnlyList<IReadOnlyList<Dot>> strokes)
    {
        if (strokes.Count == 0)
        {
            return double.PositiveInfinity;
        }

        var piece = strokes[0][0];
        var (low, high) = (At(piece), At(piece));
        var (run, way) = (piece, (Vector3?)null);
        var last = piece;

        foreach (var dot in strokes.SelectMany(s => s).Skip(1))
        {
            var step = At(dot) - At(last);
            var far = Vector3.Distance(At(run), At(dot));

            if (step.Length() > 0 && way is { } straight && Vector3.Dot(straight, Vector3.Normalize(step)) < StraightEnough)
            {
                // What was flown straight up to here belongs to the piece
                (low, high) = (Vector3.Min(low, Vector3.Min(At(run), At(last))), Vector3.Max(high, Vector3.Max(At(run), At(last))));
                (run, way, far) = (last, Vector3.Normalize(step), step.Length());
            }

            if (way == null && step.Length() > 0)
            {
                way = Vector3.Normalize(step);
            }

            if (far >= Math.Clamp(Vector3.Distance(low, high) * 1.5f, ShortestLeave, LongestLeave) && run != piece)
            {
                piece = run;
                (low, high) = (At(run), At(run));
            }

            last = dot;
        }

        return piece.At;
    }

    /// <summary>The parts of strokes between two moments, each with the dot before it, so that they join what is there.</summary>
    public static IEnumerable<IReadOnlyList<Dot>> Since(IEnumerable<IReadOnlyList<Dot>> strokes, double from, double to) =>
        strokes.Select(s =>
        {
            var before = s.TakeWhile(d => d.At <= from).Count();
            return (IReadOnlyList<Dot>)[.. s.Skip(Math.Max(0, before - 1)).TakeWhile(d => d.At <= to)];
        }).Where(s => s.Count > 1 && s[^1].At > from);

    private static Vector3 At(Dot dot) => new(dot.X, dot.Y, dot.Z);

    /// <summary>A stroke that begins in another direction than the last one ended counts as a turn.</summary>
    private static IEnumerable<(double At, float Degrees)> Turns(IEnumerable<IReadOnlyList<Dot>> strokes)
    {
        Vector3? before = null;

        foreach (var stroke in strokes)
        {
            for (var i = 1; i < stroke.Count; i++)
            {
                var way = Vector3.Normalize(new Vector3(stroke[i].X - stroke[i - 1].X, stroke[i].Y - stroke[i - 1].Y, stroke[i].Z - stroke[i - 1].Z));

                if (before is { } last && MathF.Acos(Math.Clamp(Vector3.Dot(last, way), -1, 1)) * 180 / MathF.PI is var turn && turn > Shaking)
                {
                    yield return (stroke[i].At, turn);
                }

                before = way;
            }
        }
    }

    /// <summary>How far around a point the trail has gone since a moment, in degrees. A whole ring is 360.</summary>
    /// <param name="within">Dots that are farther away than this don't count.</param>
    public float Around(float x, float z, float within, double since)
    {
        var sum = 0f;

        foreach (var stroke in _strokes)
        {
            for (var i = 1; i < stroke.Count; i++)
            {
                var (a, b) = (stroke[i - 1], stroke[i]);

                if (a.At >= since && Geo.Distance(a.X, a.Z, x, z) < within && Geo.Distance(b.X, b.Z, x, z) < within)
                {
                    sum += Geo.Turn(Geo.Bearing(x, z, a.X, a.Z), Geo.Bearing(x, z, b.X, b.Z));
                }
            }
        }

        return MathF.Abs(sum);
    }
}
