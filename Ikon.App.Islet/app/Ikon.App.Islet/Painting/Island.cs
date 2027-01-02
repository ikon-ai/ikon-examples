/// <summary>A thing on the island: the program that paints it, and where its feet are, in pixels of the island's picture.</summary>
public sealed record Thing(string Id, string Program, int X, int Y);

/// <summary>Everything that is saved: an island is its programs. The pictures are painted from them again each time.</summary>
public sealed record IslandSave
{
    public const int CurrentVersion = 1;

    public int Version { get; init; }
    public IReadOnlyList<Thing> Things { get; init; } = [];
}

/// <summary>The ground, and where things may be on it.</summary>
public sealed class Island(Painting ground)
{
    public const int MostThings = 40;

    // What is on the island on the first visit
    private static readonly (string Name, int X, int Y)[] First =
    [
        ("pine", 72, 62), ("windmill", 204, 92), ("cottage", 92, 98), ("apple", 143, 122),
        ("garden", 74, 134), ("fire", 150, 152), ("jetty", 26, 108), ("gardener", 112, 142),
        ("dog", 170, 128), ("boat", 226, 174), ("whale", 34, 196), ("gull", 120, 34),
    ];

    public Painting Ground { get; } = ground;

    public static IslandSave Fresh() => new()
    {
        Version = IslandSave.CurrentVersion,
        Things = [.. First.Select(first => new Thing(first.Name, Studio.Read($"first/{first.Name}.js"), first.X, first.Y))]
    };

    /// <summary>Beach or grass. The low cliff at the front is neither land nor sea.</summary>
    public bool IsLand(int x, int y) => Letter(x, y) is (>= 'e' and <= 'g') or (>= 'j' and <= 'n');

    public bool IsSea(int x, int y) => Letter(x, y) == '.';

    private char Letter(int x, int y) =>
        x >= 0 && y >= 0 && x < Ground.Width && y < Ground.Height ? Ground.Frames[0][y * Ground.Width + x] : '.';

    /// <summary>Whether a painting may be put down with its feet here. The sea goes on a little past the island's picture.</summary>
    public bool Fits(Painting painting, int x, int y)
    {
        if (x < -20 || y < 0 || x > Ground.Width + 20 || y > Ground.Height + 24)
        {
            return false;
        }

        var side = painting.Width / 3;

        return painting.Lives switch
        {
            "flies" => true,
            "swims" => IsSea(x, y) && IsSea(x - side, y) && IsSea(x + side, y),
            // A jetty or a bridge has one end on the shore
            "water" => IsSea(x, y) && (IsSea(x - side, y) || IsSea(x + side, y)),
            _ => IsLand(x, y) && IsLand(x - side, y) && IsLand(x + side, y),
        };
    }

    /// <summary>The emptiest place a painting fits, or null when there is none.</summary>
    public (int X, int Y)? FindPlace(Painting painting, IReadOnlyList<(Painting Painting, int X, int Y)> others)
    {
        (int X, int Y)? best = null;
        var bestCrowd = double.MaxValue;

        for (var y = 24; y <= Ground.Height + 20; y += 6)
        {
            for (var x = 6; x <= Ground.Width - 6; x += 6)
            {
                if (!Fits(painting, x, y))
                {
                    continue;
                }

                var crowd = others.Sum(other => Overlap(painting, x, y, other)) + Math.Abs(x - Ground.Width / 2) * 0.4 + Math.Abs(y - Ground.Height * 0.62) * 0.4;

                if (crowd < bestCrowd)
                {
                    best = (x, y);
                    bestCrowd = crowd;
                }
            }
        }

        return best;
    }

    // How many pixels two things share, where standing on the same ground is far worse than standing behind
    private static double Overlap(Painting painting, int x, int y, (Painting Painting, int X, int Y) other)
    {
        if (other.Painting.Lives == "flies" != (painting.Lives == "flies"))
        {
            return 0;
        }

        var wide = Math.Min(x + painting.Width / 2, other.X + other.Painting.Width / 2) - Math.Max(x - painting.Width / 2, other.X - other.Painting.Width / 2);
        var high = Math.Min(y, other.Y) - Math.Max(y - painting.Height, other.Y - other.Painting.Height);

        if (wide <= 0)
        {
            return 0;
        }

        return (high > 0 ? wide * high : 0) + Math.Max(0, 14 - Math.Abs(y - other.Y)) * wide * 6.0;
    }
}
