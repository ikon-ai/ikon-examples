/// <summary>How a landing went, from the best to the wildest. Nothing here is a failure.</summary>
public enum Grade
{
    Feather,
    Lovely,
    Good,
    Bumpy,
    Kangaroo,
}

/// <param name="Sink">Metres a second downwards when the wheels first touched.</param>
/// <param name="Beside">Metres from the middle line.</param>
/// <param name="Airfield">Where, or null for a meadow or a beach.</param>
public sealed record Touchdown(Grade Grade, float Sink, float Beside, int Bounces, Airfield? Airfield);

/// <summary>Watches the wheels of one aeroplane, from the first touch until it has slowed down.</summary>
public sealed class Wheels
{
    private const float Rolling = 16;

    private readonly Queue<float> _climbs = new();
    private bool _wasOnGround;
    private (float Sink, float X, float Z)? _first;
    private int _touches;

    /// <summary>Puts the aeroplane on the ground without a landing, as when the server places it there.</summary>
    public void Reset(bool isOnGround)
    {
        (_wasOnGround, _first, _touches) = (isOnGround, null, 0);
        _climbs.Clear();
    }

    /// <returns>The landing when it is over, else null.</returns>
    public Touchdown? Watch(Fix fix, World world)
    {
        if (fix.IsInSea)
        {
            Reset(false);
            return null;
        }

        if (fix.IsOnGround && !_wasOnGround)
        {
            _touches++;
            _first ??= (_climbs.Count > 0 ? -_climbs.Min() : 0, fix.X, fix.Z);
        }

        _wasOnGround = fix.IsOnGround;

        if (!fix.IsOnGround)
        {
            _climbs.Enqueue(fix.Climb);

            if (_climbs.Count > 3)
            {
                _climbs.Dequeue();
            }

            // Off again before it slowed down: that was a touch and go
            if (_first != null && fix.Y - world.Ground(fix.X, fix.Z) > 25)
            {
                (_first, _touches) = (null, 0);
            }

            return null;
        }

        if (_first is not { } first || fix.Speed > Rolling)
        {
            return null;
        }

        var airfield = world.Airfields.FirstOrDefault(a => a.IsOnRunway(first.X, first.Z, 25));
        var beside = airfield == null ? 0 : MathF.Abs(airfield.From(first.X, first.Z, airfield.Heading).Beside);
        var landing = new Touchdown(GradeOf(first.Sink, beside, _touches - 1), first.Sink, beside, _touches - 1, airfield);
        (_first, _touches) = (null, 0);
        return landing;
    }

    public static Grade GradeOf(float sink, float beside, int bounces) =>
        bounces >= 2 ? Grade.Kangaroo
        : bounces > 0 || sink > 5 ? Grade.Bumpy
        : sink > 2.8f || beside > 14 ? Grade.Good
        : sink > 1.3f || beside > 7 ? Grade.Lovely
        : Grade.Feather;
}
