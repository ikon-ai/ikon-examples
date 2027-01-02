/// <summary>An empty, flat place ten metres above the sea, on which a test puts only what it is about.</summary>
internal sealed class FlatLand
{
    private const int Cell = 500;
    private const int Cols = 10;
    private const int Rows = 12;
    private const int BedrockCells = 250 * 300;

    private readonly List<object> _buildings = [];
    private readonly List<object> _roads = [];
    private readonly List<object> _water = [];
    private readonly List<object> _protected = [];

    /// <summary>Halfway along the straight line between the two ends.</summary>
    public static readonly Spot Middle = new((Plan.Start.X + Plan.End.X) / 2, (Plan.Start.Y + Plan.End.Y) / 2);

    public static double[][] Square(Spot at, double half) =>
        [[at.X - half, at.Y - half], [at.X + half, at.Y - half], [at.X + half, at.Y + half], [at.X - half, at.Y + half]];

    public FlatLand Building(Spot at, double half, double height, string kind = "apartments")
    {
        _buildings.Add(new { kind, h = height, @base = 10, area = half * half * 4, cx = at.X, cy = at.Y, rings = new[] { Square(at, half) } });
        return this;
    }

    public FlatLand Street(Spot from, Spot to)
    {
        _roads.Add(new { cls = "residential", w = 6, clear = 5, pts = new[] { new[] { from.X, from.Y }, [to.X, to.Y] } });
        return this;
    }

    public FlatLand Water(Spot at, double half)
    {
        _water.Add(new { rings = new[] { Square(at, half) } });
        return this;
    }

    /// <summary>A bay kept for its birds, right across the way of the line.</summary>
    public FlatLand BirdBay(double from, double to)
    {
        _protected.Add(new { kind = "natura", name = "lintuvesi", rings = new[] { new double[][] { [0, from], [5000, from], [5000, to], [0, to] } } });
        return this;
    }

    public Site Build() => new(
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            size = new { w = Cell * Cols, h = Cell * Rows },
            terrain = new { cell = Cell, cols = Cols, rows = Rows },
            buildings = _buildings,
            roads = _roads,
            rails = Array.Empty<object>(),
            water = _water,
            parks = Array.Empty<object>(),
            @protected = _protected,
            places = new[] { new { name = "Middle", x = Middle.X, y = Middle.Y } },
            sources = Array.Empty<string>(),
        }),
        Bytes(Cols * Rows, 10),
        Bytes(BedrockCells, 5));

    private static byte[] Bytes(int count, float value) => [.. Enumerable.Repeat(BitConverter.GetBytes(value), count).SelectMany(b => b)];
}
