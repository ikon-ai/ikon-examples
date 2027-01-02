using System.IO.Compression;
using System.Text.Json;

public sealed record Source(string Title, string Publisher, string Licence, string Url);

public sealed record CityMeta(string Day, List<Source> Sources);

public sealed record Line(string Short, string Long, string Mode);

public sealed record Stop(string Name, double Lat, double Lon, double X, double Y);

public sealed record Pattern(int Route, int Dir, string Headsign, int[] Stops, int Shape, double[] Dist);

/// <summary>A square of 250 m: its centre and how many people live and work there.</summary>
public sealed record Square(double X, double Y, int Residents, int Jobs);

/// <summary>The region's public transport on one weekday, and where its people live and work. It never changes.</summary>
public sealed class City
{
    private const double IndexSize = 500;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly Dictionary<(int, int), List<int>> _stopsNear = [];
    private readonly Dictionary<(int, int), List<Square>> _squaresNear = [];

    public CityMeta Meta { get; }
    public IReadOnlyList<Line> Lines { get; }
    public IReadOnlyList<Stop> Stops { get; }
    public IReadOnlyList<Pattern> Patterns { get; }
    public IReadOnlyList<Square> Squares { get; }

    /// <summary>The trips of each pattern in the order they leave: arrival and departure at each stop in turn, in seconds after midnight.</summary>
    public IReadOnlyList<IReadOnlyList<int[]>> Trips { get; }

    /// <summary>The kinds of vehicle that call at each stop.</summary>
    public IReadOnlyList<HashSet<string>> ModesAt { get; }

    private sealed record NetworkFile(CityMeta Meta, List<Line> Routes, List<Stop> Stops, List<Pattern> Patterns);

    public City(CityMeta meta, IReadOnlyList<Line> lines, IReadOnlyList<Stop> stops, IReadOnlyList<Pattern> patterns, IReadOnlyList<IReadOnlyList<int[]>> trips, IReadOnlyList<Square> squares)
    {
        (Meta, Lines, Stops, Patterns, Trips, Squares) = (meta, lines, stops, patterns, trips, squares);
        var modes = stops.Select(_ => new HashSet<string>()).ToList();

        foreach (var pattern in patterns)
        {
            foreach (var stop in pattern.Stops)
            {
                modes[stop].Add(lines[pattern.Route].Mode);
            }
        }

        ModesAt = modes;

        for (var i = 0; i < stops.Count; i++)
        {
            Add(_stopsNear, stops[i].X, stops[i].Y, i);
        }

        foreach (var square in squares)
        {
            Add(_squaresNear, square.X, square.Y, square);
        }
    }

    public static City Read(byte[] network, byte[] trips, byte[] people)
    {
        var file = JsonSerializer.Deserialize<NetworkFile>(network, Json) ?? throw new InvalidDataException("network.json is empty");
        var squares = JsonSerializer.Deserialize<double[][]>(people) ?? throw new InvalidDataException("people.json is empty");
        var byPattern = file.Patterns.Select(_ => new List<int[]>()).ToList();

        using var zip = new GZipStream(new MemoryStream(trips), CompressionMode.Decompress);
        using var reader = new BinaryReader(zip);

        for (var left = reader.ReadInt32(); left > 0; left--)
        {
            var pattern = reader.ReadInt32();
            var times = new int[file.Patterns[pattern].Stops.Length * 2];

            for (var i = 0; i < times.Length; i++)
            {
                times[i] = reader.ReadInt32();
            }

            byPattern[pattern].Add(times);
        }

        foreach (var list in byPattern)
        {
            list.Sort((a, b) => a[1].CompareTo(b[1]));
        }

        return new City(file.Meta, file.Routes, file.Stops, file.Patterns, byPattern, [.. squares.Select(s => new Square(s[0], s[1], (int)s[2], (int)s[3]))]);
    }

    public IEnumerable<(int Stop, double Metres)> StopsWithin(double x, double y, double metres) =>
        Within(_stopsNear, x, y, metres).Select(i => (i, Distance(x, y, Stops[i].X, Stops[i].Y))).Where(s => s.Item2 <= metres);

    public IEnumerable<(Square Square, double Metres)> SquaresWithin(double x, double y, double metres) =>
        Within(_squaresNear, x, y, metres).Select(s => (s, Distance(x, y, s.X, s.Y))).Where(s => s.Item2 <= metres);

    public static double Distance(double x1, double y1, double x2, double y2) => Math.Sqrt((x1 - x2) * (x1 - x2) + (y1 - y2) * (y1 - y2));

    private static void Add<T>(Dictionary<(int, int), List<T>> index, double x, double y, T item)
    {
        var key = ((int)Math.Floor(x / IndexSize), (int)Math.Floor(y / IndexSize));

        if (!index.TryGetValue(key, out var list))
        {
            index[key] = list = [];
        }

        list.Add(item);
    }

    private static IEnumerable<T> Within<T>(Dictionary<(int, int), List<T>> index, double x, double y, double metres)
    {
        for (var i = (int)Math.Floor((x - metres) / IndexSize); i <= (int)Math.Floor((x + metres) / IndexSize); i++)
        {
            for (var j = (int)Math.Floor((y - metres) / IndexSize); j <= (int)Math.Floor((y + metres) / IndexSize); j++)
            {
                if (index.TryGetValue((i, j), out var list))
                {
                    foreach (var item in list)
                    {
                        yield return item;
                    }
                }
            }
        }
    }
}
