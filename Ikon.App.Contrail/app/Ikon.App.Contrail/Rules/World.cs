public sealed record Airfield(string Id, string Name, float X, float Z, float Height, float Heading, float Length, float Width)
{
    /// <summary>How far a point is along the runway from its middle, and beside it to the right, for somebody who lands in a direction.</summary>
    public (float Along, float Beside) From(float x, float z, float landing)
    {
        var (sin, cos) = MathF.SinCos(landing * MathF.PI / 180);
        return ((x - X) * sin - (z - Z) * cos, (x - X) * cos + (z - Z) * sin);
    }

    public bool IsOnRunway(float x, float z, float margin = 12)
    {
        var (along, beside) = From(x, z, Heading);
        return MathF.Abs(along) <= Length / 2 + margin && MathF.Abs(beside) <= Width / 2 + margin;
    }
}

/// <param name="Name">The name of a town. Empty for a place that is called by what it is, such as the lighthouse.</param>
public sealed record Place(string Id, string Name, string Kind, float X, float Z, float Height, float Size);

/// <summary>The archipelago: public/world/world.json and the heights that scripts/make-land.mjs makes from it. The page reads the same files.</summary>
public sealed class World
{
    /// <summary>From the middle to the edge, in metres. Beyond it there is only sea.</summary>
    public const float Half = 8192;

    private const int Size = 1025;
    private const float Cell = 16;

    private sealed record File(Airfield[] Airfields, Place[] Places);

    private readonly byte[] _land;

    public World(string json, byte[] land)
    {
        var file = JsonSerializer.Deserialize<File>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Airfields = file.Airfields;
        Places = file.Places;
        _land = land.Length == Size * Size * 2 ? land : throw new InvalidDataException("land.bin does not fit world.json: run scripts/make-land.mjs");
    }

    public IReadOnlyList<Airfield> Airfields { get; }

    public IReadOnlyList<Place> Places { get; }

    public Airfield? Airfield(string? id) => Airfields.FirstOrDefault(a => a.Id == id);

    public Place? Place(string? id) => Places.FirstOrDefault(p => p.Id == id);

    public Airfield Nearest(float x, float z) => Airfields.MinBy(a => Geo.Distance(x, z, a.X, a.Z))!;

    /// <summary>The height of the ground, or 0 over the sea.</summary>
    public float Ground(float x, float z)
    {
        var (i, j) = ((x + Half) / Cell, (z + Half) / Cell);

        if (i < 0 || j < 0 || i >= Size - 1 || j >= Size - 1)
        {
            return 0;
        }

        var (a, b) = ((int)i, (int)j);
        var (u, v) = (i - a, j - b);
        return MathF.Max(0, (At(a, b) * (1 - u) + At(a + 1, b) * u) * (1 - v) + (At(a, b + 1) * (1 - u) + At(a + 1, b + 1) * u) * v);
    }

    private float At(int i, int j) => BinaryPrimitives.ReadUInt16LittleEndian(_land.AsSpan((j * Size + i) * 2)) / 40f - 60;
}
