/// <summary>A round hill.</summary>
/// <param name="Wide">In radians of the world's round.</param>
/// <param name="High">In the same unit as Globe.Radius.</param>
public sealed record Bump(float X, float Y, float Z, float Wide, float High)
{
    [JsonIgnore]
    public Vector3 At => new(X, Y, Z);
}

/// <summary>Where there is land and how high it is. Hills are added up and the sea covers what is low. ground.ts has the same sum.</summary>
public sealed class Land
{
    /// <summary>The village looks at the first camera and has the sun above it at noon.</summary>
    public static readonly Vector3 VillageAt = Vector3.Normalize(new Vector3(0, 0.47f, 0.88f));

    private const float SeaBed = 0.34f;
    private const float Dry = 0.09f;

    private readonly bool[] _isLand;

    public IReadOnlyList<Bump> Bumps { get; }

    /// <summary>The place of the fire, in the middle of the village.</summary>
    public int Village { get; }

    /// <summary>Every place that people can walk to from the village.</summary>
    public IReadOnlyList<int> Home { get; }

    public Land(int seed)
    {
        var random = new Random(seed);
        var bumps = new List<Bump> { Raise(VillageAt, 0.36f, 0.92f) };
        var turn = random.NextSingle() * MathF.Tau;

        for (var i = 0; i < 6; i++)
        {
            var isPeak = i == 0;
            var way = isPeak ? 1.1f + random.NextSingle() * 0.9f : turn + i * MathF.Tau / 6 + random.NextSingle() * 0.4f;
            bumps.Add(Raise(Away(VillageAt, way, isPeak ? 0.55f : 0.42f + random.NextSingle() * 0.3f), isPeak ? 0.21f : 0.2f + random.NextSingle() * 0.12f, isPeak ? 1.75f : 0.55f + random.NextSingle() * 0.4f));
        }

        for (var i = 0; i < 9; i++)
        {
            var at = Away(-VillageAt, random.NextSingle() * MathF.Tau, random.NextSingle() * 1.75f);
            bumps.Add(Raise(at, 0.13f + random.NextSingle() * 0.14f, 0.6f + random.NextSingle() * 0.6f));
        }

        Bumps = bumps;
        _isLand = [.. Globe.Places.Select(p => Height(p) > Dry)];
        Village = Globe.Nearest(VillageAt);
        Home = Reach(Village);
    }

    /// <summary>Above the sea, or below it when negative.</summary>
    public float Height(Vector3 at)
    {
        var sum = 0f;

        foreach (var bump in Bumps)
        {
            sum += bump.High * MathF.Exp((Vector3.Dot(at, bump.At) - 1) / (bump.Wide * bump.Wide));
        }

        return sum - SeaBed;
    }

    public bool IsLand(int place) => _isLand[place];

    public bool IsShore(int place) => _isLand[place] && Globe.Beside[place].Any(b => !_isLand[b]);

    /// <summary>The way from one place to another over land, without the place where it starts. Null when there is none.</summary>
    public List<int>? Way(int from, int to)
    {
        if (from == to)
        {
            return [];
        }

        var before = new Dictionary<int, int> { [from] = from };
        var next = new Queue<int>([from]);

        while (next.TryDequeue(out var at))
        {
            // Nearest first, so that the way is straight where several are equally long
            foreach (var beside in Globe.Beside[at].OrderByDescending(b => Vector3.Dot(Globe.Places[b], Globe.Places[to])))
            {
                if (!_isLand[beside] || !before.TryAdd(beside, at))
                {
                    continue;
                }

                if (beside == to)
                {
                    var way = new List<int>();

                    for (var step = to; step != from; step = before[step])
                    {
                        way.Add(step);
                    }

                    way.Reverse();
                    return way;
                }

                next.Enqueue(beside);
            }
        }

        return null;
    }

    private List<int> Reach(int from)
    {
        var seen = new HashSet<int> { from };
        var next = new Queue<int>([from]);

        while (next.TryDequeue(out var at))
        {
            foreach (var beside in Globe.Beside[at].Where(b => _isLand[b] && seen.Add(b)))
            {
                next.Enqueue(beside);
            }
        }

        return [.. seen.Order()];
    }

    /// <summary>The direction that lies so many radians from another one, some way round.</summary>
    public static Vector3 Away(Vector3 from, float way, float angle)
    {
        var side = Vector3.Normalize(Vector3.Cross(MathF.Abs(from.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY, from));
        var up = Vector3.Cross(from, side);
        return Vector3.Normalize(from * MathF.Cos(angle) + (side * MathF.Cos(way) + up * MathF.Sin(way)) * MathF.Sin(angle));
    }

    private static Bump Raise(Vector3 at, float wide, float high) => new(MathF.Round(at.X, 4), MathF.Round(at.Y, 4), MathF.Round(at.Z, 4), MathF.Round(wide, 3), MathF.Round(high, 3));
}
